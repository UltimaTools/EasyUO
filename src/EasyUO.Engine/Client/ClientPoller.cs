// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Threading;
using EasyUO.Common.Text;
using EasyUO.Common.Threading;
using EasyUO.Engine.ClientData;

namespace EasyUO.Engine.Client
{
    /// <summary>
    /// One client window in the shared snapshot: the handle, and the sort key the Pascal
    /// <c>WndList</c> searched by -- the handle's own decimal text.
    ///
    /// The key is kept rather than recomputed because it is the list's ordering: a sorted
    /// <c>TStringList</c> of decimal handle strings sorts lexicographically, so <c>10</c> comes
    /// before <c>9</c>. That order is what a client index means, and every list here keeps it.
    /// </summary>
    internal readonly struct ClientWindow
    {
        internal ClientWindow(uint handle)
        {
            Handle = handle;
            Key = NumberText.IntToStr(handle);
        }

        internal uint Handle { get; }

        internal string Key { get; }
    }

    /// <summary>
    /// One row of the shared version snapshot: a discovered window and the version the scanner
    /// made of it, which is the empty string for a window that is not a client at all or cannot be
    /// opened.
    ///
    /// The list is kept in discovery order, as the Pascal <c>VerList</c> was, so that a window
    /// appearing mid-session lands at the end and nothing else moves.
    /// </summary>
    internal readonly struct ClientVersionEntry
    {
        internal ClientVersionEntry(uint window, string version)
        {
            Window = window;
            Version = version;
        }

        internal uint Window { get; }

        internal string Version { get; }
    }

    /// <summary>
    /// Port of <c>uo/uoselector.pas</c>'s process-wide state: which clients are running, what
    /// version each is, and the background thread that keeps that answer current.
    ///
    /// There is exactly one of these per process, because the Pascal unit had no object at all --
    /// its window list, version list, lock and poller were module globals, shared by every
    /// <see cref="ClientSelector"/> (one per open script tab). Making it a type with a single
    /// instance keeps that sharing explicit while removing the unit-finalization dance: the
    /// thread is a background thread, so process exit never waits for it.
    ///
    /// The poller exists because scanning a client is expensive (it opens the process and walks
    /// its image) while the answer is asked for constantly: <c>#CLICNT</c>, the picker's list, and
    /// every <see cref="ClientSelector.Nr"/> call, which happens on every executed script line.
    /// One scan per 100 ms, one shared snapshot, and a lock around the swap.
    /// </summary>
    public sealed class ClientPoller
    {
        /// <summary>The Pascal <c>Sleep(100)</c>: how often the client list is rebuilt.</summary>
        internal const int PollInterval = 100;

        private static readonly ClientPoller shared = new ClientPoller();

        private readonly EuoLock sync = new EuoLock();
        private readonly List<ClientSelector> instances = new List<ClientSelector>();
        private readonly ClientVersionScanner scanner = new ClientVersionScanner();
        private readonly ManualResetEvent stopped = new ManualResetEvent(false);

        private List<ClientWindow> windows = new List<ClientWindow>();
        private List<ClientVersionEntry> versions = new List<ClientVersionEntry>();

        /// <summary>
        /// Builds the first snapshot on the calling thread and then starts the poller, exactly as
        /// the unit's <c>initialization</c> called <c>TimerProc</c> once before creating the thread.
        /// Starting with an empty list instead would make the first script line after startup see
        /// no clients even when one is running.
        /// </summary>
        private ClientPoller()
        {
            Refresh();

            Thread thread = new Thread(Poll)
            {
                IsBackground = true,
                Name = "EasyUO client poller",
            };

            thread.Start();
        }

        internal static ClientPoller Shared
        {
            get { return shared; }
        }

        /// <summary>
        /// The lock every reader takes. Recursive, so <see cref="Refresh"/> can hold it while it
        /// asks each selector to re-read its index, which is what the Pascal comment on that line
        /// meant by "CS recursion".
        /// </summary>
        internal EuoLock Sync
        {
            get { return sync; }
        }

        /// <summary>Selectable clients, ordered by the decimal text of their window handle.</summary>
        internal List<ClientWindow> Windows
        {
            get { return windows; }
        }

        /// <summary>Every discovered window, selected or not. Callers hold <see cref="Sync"/>.</summary>
        internal List<ClientVersionEntry> Versions
        {
            get { return versions; }
        }

        /// <summary>Port of <c>TimerProc</c>: rebuilds both lists and re-points every selector.</summary>
        public void Refresh()
        {
            List<ClientWindow> windowList = EnumerateClientWindows();

            // Copy out from under the lock, then work on the copy: the original did the same so
            // that a nested UOSelUpdate could not see a half-built snapshot.
            List<ClientVersionEntry> versionList;
            sync.BeginRead();
            try
            {
                versionList = new List<ClientVersionEntry>(versions);
            }
            finally
            {
                sync.EndRead();
            }

            AddNewWindows(windowList, versionList);
            DropClosedWindows(windowList, versionList);
            DropUnsupportedWindows(windowList, versionList);

            sync.BeginWrite();
            try
            {
                versions = versionList;
                windows = windowList;

                // A selected client that has since closed must be noticed now, not at the next
                // script line: Nr is what closes its handle.
                for (int i = 0; i < instances.Count; i++)
                {
                    instances[i].RefreshSelection();
                }
            }
            finally
            {
                sync.EndWrite();
            }
        }

        /// <summary>
        /// Signals the poller to stop, without waiting for it. The Pascal shutdown called
        /// <c>TerminateThread</c> rather than a cooperative join for a real reason: this unit is
        /// also linked into <c>uo.dll</c>, whose finalization runs inside <c>DllMain</c> under the
        /// loader lock, and a thread exiting from there needs that same lock -- a wait that can
        /// never complete. A background thread has no such problem and needs no force.
        /// </summary>
        public void Shutdown()
        {
            stopped.Set();
        }

        private void Poll()
        {
            while (!stopped.WaitOne(PollInterval))
            {
                Refresh();
            }
        }

        internal void Register(ClientSelector selector)
        {
            sync.BeginWrite();
            try
            {
                instances.Add(selector);
            }
            finally
            {
                sync.EndWrite();
            }
        }

        internal void Unregister(ClientSelector selector)
        {
            sync.BeginWrite();
            try
            {
                instances.Remove(selector);
            }
            finally
            {
                sync.EndWrite();
            }
        }

        ////////////////////////////////////////////////////////////////////////////////
        // The snapshot, step by step
        ////////////////////////////////////////////////////////////////////////////////

        /// <summary>The Pascal <c>wList</c>: every client window, sorted by handle text.</summary>
        private static List<ClientWindow> EnumerateClientWindows()
        {
            IReadOnlyList<uint> handles = ClientVersionScanner.ClientWindows();

            List<ClientWindow> list = new List<ClientWindow>(handles.Count);
            for (int i = 0; i < handles.Count; i++)
            {
                InsertSorted(list, new ClientWindow(handles[i]));
            }

            return list;
        }

        /// <summary>
        /// Scans each window the snapshot has not seen yet. New ones are appended, so an existing
        /// client's version is never re-scanned just because another client appeared.
        /// </summary>
        private void AddNewWindows(List<ClientWindow> windowList, List<ClientVersionEntry> versionList)
        {
            for (int i = 0; i < windowList.Count; i++)
            {
                uint window = windowList[i].Handle;
                if (IndexOfWindow(versionList, window) >= 0)
                {
                    continue;
                }

                versionList.Add(new ClientVersionEntry(window, scanner.ScanVer(window)));
            }
        }

        /// <summary>
        /// Forgets windows that no longer exist.
        ///
        /// The original decided this by testing a loop counter against the list count after the
        /// scan loop had finished, which Object Pascal's counting <c>for</c> leaves at its last
        /// iterated value. When exactly one version was already known and a genuinely new window
        /// was being considered, that counter ended at 0, <c>0 &gt;= 1</c> was false, and the new
        /// window was taken to be known -- so it was never scanned, never got a version, and was
        /// silently filtered out for the rest of the session. The intent was plainly "was it
        /// found", so that is what is tested here, and the two-client bug is gone.
        /// </summary>
        private static void DropClosedWindows(List<ClientWindow> windowList, List<ClientVersionEntry> versionList)
        {
            for (int i = versionList.Count - 1; i >= 0; i--)
            {
                if (FindWindow(windowList, versionList[i].Window) < 0)
                {
                    versionList.RemoveAt(i);
                }
            }
        }

        /// <summary>
        /// Removes clients whose version the table cannot resolve, leaving their version rows in
        /// place so that "denied" can still be told apart from "not a client".
        ///
        /// The Pascal original tested the version against a flat list of supported strings. The
        /// floor lookup replaced it deliberately: a build newer than the newest known milestone, or
        /// one released inside a gap, is selectable instead of being hidden until someone adds a
        /// row for it by hand.
        /// </summary>
        private static void DropUnsupportedWindows(List<ClientWindow> windowList, List<ClientVersionEntry> versionList)
        {
            for (int i = 0; i < versionList.Count; i++)
            {
                if (ClientVersionKey.IsSupported(versionList[i].Version))
                {
                    continue;
                }

                int index = FindWindow(windowList, versionList[i].Window);
                if (index >= 0)
                {
                    windowList.RemoveAt(index);
                }
            }
        }

        ////////////////////////////////////////////////////////////////////////////////
        // The sorted window list
        ////////////////////////////////////////////////////////////////////////////////

        /// <summary>
        /// Where a handle sits, or the complement of where it would be inserted -- the shape of
        /// <see cref="List{T}.BinarySearch(T)"/>, so a miss distinguishes "absent" from "absent, and
        /// this is where it goes".
        /// </summary>
        internal static int FindWindow(List<ClientWindow> list, uint handle)
        {
            string key = NumberText.IntToStr(handle);

            int low = 0;
            int high = list.Count - 1;
            while (low <= high)
            {
                int middle = low + ((high - low) >> 1);
                int order = string.CompareOrdinal(list[middle].Key, key);
                if (order == 0)
                {
                    return middle;
                }

                if (order < 0)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle - 1;
                }
            }

            return ~low;
        }

        private static void InsertSorted(List<ClientWindow> list, ClientWindow window)
        {
            int index = FindWindow(list, window.Handle);
            if (index < 0)
            {
                // A sorted TStringList ignores a duplicate key on Add, which is what this does.
                list.Insert(~index, window);
            }
        }

        private static int IndexOfWindow(List<ClientVersionEntry> list, uint window)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Window == window)
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
