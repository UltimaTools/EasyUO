// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using EasyUO.Common.Interop;
using EasyUO.Common.Text;
using EasyUO.Engine.ClientData;

namespace EasyUO.Engine.Client
{
    /// <summary>
    /// Port of <c>uo/uoselector.pas</c>'s <c>TUOSel</c>: one open script tab's view of the running
    /// clients, and the one client it has chosen to drive.
    ///
    /// The window list itself is not per instance. Every selector reads the same snapshot, kept
    /// current by <see cref="ClientPoller"/>, so two tabs always see the same clients in the same
    /// order and an attach in one tab does not disturb the other's index. What each selector owns
    /// is its own choice: a window handle, an open process handle, and the
    /// <see cref="ClientData.CstDb"/> resolved for that client.
    ///
    /// The class keeps two habits of the original on purpose:
    ///
    /// - <b>Reading <see cref="Nr"/> can close the process handle.</b> A selected client that has
    ///   closed is only discovered when someone asks where it went, and the answer is "nowhere",
    ///   so the selector lets go of it there and then. <see cref="ClientPoller"/> calls this after
    ///   every poll for exactly that reason.
    /// - <b>The window handle is parsed two ways.</b> <see cref="GetTitle"/> and
    ///   <see cref="GetPID"/> read the list's decimal text as a 32-bit <c>StrToInt</c>, while
    ///   <see cref="SelectClient"/> reads the same text as a 64-bit <c>StrToInt64</c>. That
    ///   inconsistency is in the original Delphi 7 source and is harmless -- real window handles
    ///   are small -- so it is preserved rather than tidied.
    /// </summary>
    public sealed class ClientSelector : IDisposable
    {
        /// <summary>Title buffer size the original used: 256 characters, and it asked for 255.</summary>
        private const int TitleCapacity = 256;

        private const int TitleMaxCount = 255;

        private uint clientWindow;
        private uint processHandle;
        private bool disposed;

        /// <summary>
        /// Registers with the shared poller, so this selector is re-pointed when clients come and
        /// go.
        /// </summary>
        public ClientSelector()
        {
            CstDb = new CstDb();
            ClientPoller.Shared.Register(this);
        }

        /// <summary>The client data table resolved for the selected client.</summary>
        public CstDb CstDb { get; }

        /// <summary>The selected client's window, or 0.</summary>
        public uint HWnd
        {
            get { return clientWindow; }
        }

        /// <summary>The open handle to the selected client, or 0.</summary>
        public uint HProc
        {
            get { return processHandle; }
        }

        /// <summary>
        /// How many selectable clients there are. Taken under the lock because the poller may be
        /// replacing the list at any moment.
        /// </summary>
        public uint Cnt
        {
            get
            {
                ClientPoller poller = ClientPoller.Shared;
                poller.Sync.BeginRead();
                try
                {
                    return (uint)poller.Windows.Count;
                }
                finally
                {
                    poller.Sync.EndRead();
                }
            }
        }

        /// <summary>
        /// How many running clients could not be opened for lack of privilege. They have no
        /// version, so they are not selectable and are absent from <see cref="Cnt"/>; this is how
        /// the "no client found" message can tell the user to re-run elevated instead of guessing.
        /// </summary>
        public uint DeniedCnt
        {
            get
            {
                ClientPoller poller = ClientPoller.Shared;

                uint count = 0;
                poller.Sync.BeginRead();
                try
                {
                    for (int i = 0; i < poller.Versions.Count; i++)
                    {
                        ClientVersionEntry entry = poller.Versions[i];
                        if (entry.Version.Length == 0 && ClientVersionScanner.ClientAccessDenied(entry.Window))
                        {
                            count++;
                        }
                    }
                }
                finally
                {
                    poller.Sync.EndRead();
                }

                return count;
            }
        }

        /// <summary>Where the selected client sits in the shared list, 1-based; 0 when it is gone.</summary>
        public uint Nr
        {
            get
            {
                ClientPoller poller = ClientPoller.Shared;

                uint result;
                poller.Sync.BeginRead();
                try
                {
                    // Nr runs on every script line, so the common "nothing selected" case skips the
                    // search entirely: a real window handle is never 0.
                    int index = clientWindow == 0 ? -1 : ClientPoller.FindWindow(poller.Windows, clientWindow);
                    result = index < 0 ? 0 : (uint)(index + 1);
                }
                finally
                {
                    poller.Sync.EndRead();
                }

                if (result > 0)
                {
                    return result;
                }

                // The client closed (or was never there): the handle is no longer going anywhere.
                ReleaseClient();
                return 0;
            }
        }

        /// <summary>The selected client's version, or the empty string.</summary>
        public string Ver
        {
            get { return GetVer(Nr); }
        }

        /// <summary>The selected client's exe path, or the empty string.</summary>
        public string ExePath
        {
            get { return ClientVersionScanner.GetExePath(processHandle); }
        }

        /// <summary>
        /// The title of the client at <paramref name="nr"/> (1-based), or the empty string. The
        /// title is read as bytes and kept as one char per byte, like every other string here.
        /// </summary>
        public string GetTitle(uint nr)
        {
            ClientPoller poller = ClientPoller.Shared;

            poller.Sync.BeginRead();
            try
            {
                if (nr == 0 || nr > (uint)poller.Windows.Count)
                {
                    return "";
                }

                byte[] buffer = new byte[TitleCapacity];
                NativeMethods.GetWindowText(
                    NativeMethods.ToHandle(poller.Windows[(int)(nr - 1)].Handle), buffer, TitleMaxCount);

                return Latin1.FromZString(buffer);
            }
            finally
            {
                poller.Sync.EndRead();
            }
        }

        /// <summary>The process id of the client at <paramref name="nr"/>, or 0.</summary>
        public uint GetPID(uint nr)
        {
            ClientPoller poller = ClientPoller.Shared;

            poller.Sync.BeginRead();
            try
            {
                if (nr == 0 || nr > (uint)poller.Windows.Count)
                {
                    return 0;
                }

                NativeMethods.GetWindowThreadProcessId(
                    NativeMethods.ToHandle(poller.Windows[(int)(nr - 1)].Handle), out uint processId);

                return processId;
            }
            finally
            {
                poller.Sync.EndRead();
            }
        }

        /// <summary>The version of the client at <paramref name="nr"/>, or the empty string.</summary>
        public string GetVer(uint nr)
        {
            ClientPoller poller = ClientPoller.Shared;

            poller.Sync.BeginRead();
            try
            {
                if (nr == 0 || nr > (uint)poller.Windows.Count)
                {
                    return "";
                }

                uint window = poller.Windows[(int)(nr - 1)].Handle;
                for (int i = 0; i < poller.Versions.Count; i++)
                {
                    if (poller.Versions[i].Window == window)
                    {
                        return poller.Versions[i].Version;
                    }
                }

                return "";
            }
            finally
            {
                poller.Sync.EndRead();
            }
        }

        /// <summary>
        /// Attaches to the client at <paramref name="nr"/> and resolves the client data table for
        /// it. <paramref name="version"/> is the version to resolve against; when empty, the
        /// version the poller scanned is used.
        ///
        /// A failure is complete: no window, no process handle and a reset table, so a caller that
        /// ignores the answer cannot go on driving the previously selected client by accident.
        ///
        /// Note what is <i>not</i> a failure. <c>CstDb.Update</c> answers nothing, so a client whose
        /// version floored to a milestone is indistinguishable here from one resolved exactly --
        /// and, as in the original, an unknown version still reports a successful attach.
        /// </summary>
        public bool SelectClient(uint nr)
        {
            return SelectClient(nr, "");
        }

        public bool SelectClient(uint nr, string version)
        {
            if (version == null)
            {
                version = "";
            }

            ClientPoller poller = ClientPoller.Shared;

            poller.Sync.BeginRead();
            try
            {
                if (nr != 0 && nr <= (uint)poller.Windows.Count)
                {
                    // StrToInt64 in the original, against StrToInt everywhere else. The list holds
                    // the text of a handle, so both readings agree.
                    clientWindow = poller.Windows[(int)(nr - 1)].Handle;

                    NativeMethods.GetWindowThreadProcessId(
                        NativeMethods.ToHandle(clientWindow), out uint processId);

                    processHandle = NativeMethods.ToHandleValue(
                        NativeMethods.OpenProcess(NativeMethods.PROCESS_ALL_ACCESS, false, processId));

                    if (processHandle != 0)
                    {
                        // Held across the resolve on purpose: the resolve can scan the client, and
                        // another tab must not re-point the list underneath it.
                        CstDb.Update(version.Length == 0 ? Ver : version, processHandle);
                        return true;
                    }
                }
            }
            finally
            {
                poller.Sync.EndRead();
            }

            ReleaseClient();
            CstDb.Update("");
            return false;
        }

        /// <summary>Unregisters from the poller. Port of <c>TUOSel.Free</c>.</summary>
        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            ClientPoller.Shared.Unregister(this);
            ReleaseClient();
        }

        /// <summary>Where the poller's swap re-reads the index: <c>TUOSel(Insts[N]).Nr</c>.</summary>
        internal void RefreshSelection()
        {
            _ = Nr;
        }

        /// <summary>Forgets the selected client and closes its handle.</summary>
        private void ReleaseClient()
        {
            if (processHandle > 0)
            {
                NativeMethods.CloseHandle(NativeMethods.ToHandle(processHandle));
                processHandle = 0;
            }

            clientWindow = 0;
        }
    }
}
