// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Threading;

namespace EasyUO.Common.Threading
{
    /// <summary>
    /// Thrown when <c>EndRead</c>/<c>EndWrite</c> is called without a matching begin on the same
    /// thread. Port of the Pascal <c>ELockError</c>.
    /// </summary>
    public class ELockError : Exception
    {
        public ELockError(string message) : base(message)
        {
        }
    }

    /// <summary>
    /// Port of common/EuoLock.pas: the recursive exclusive lock the interpreter takes around
    /// every script line, the client data table around every offset read, and the client
    /// selector around every client-gated command.
    ///
    /// The Pascal type replaced FPC's multi-read/exclusive synchronizer because the read side was
    /// never used concurrently: every holder wants exclusion. It keeps the same
    /// <c>BeginRead</c>/<c>EndRead</c>/<c>BeginWrite</c>/<c>EndWrite</c> surface and the same
    /// recursion rules -- one thread may nest any mix of errors -- while the uncontended path
    /// costs one monitor operation, no syscall and no allocation.
    ///
    /// The owner/depth bookkeeping is not decoration: a plain recursive monitor would silently
    /// accept an unbalanced <c>End</c> and corrupt its count, whereas FPC's synchronizer raised,
    /// and callers were written expecting that diagnostic.
    /// </summary>
    public sealed class EuoLock
    {
        private readonly object monitor = new object();
        private int ownerThreadId;      // meaningful only while depth > 0, written while held
        private int depth;

        /// <summary>How deep the current holder has nested. Zero when the lock is free.</summary>
        public int Depth
        {
            get { return Volatile.Read(ref depth); }
        }

        public void BeginRead()
        {
            Acquire();
        }

        public void EndRead()
        {
            Release("EndRead");
        }

        public void BeginWrite()
        {
            Acquire();
        }

        /// <summary>
        /// Takes the lock only if it is free within <paramref name="millisecondsTimeout"/>. The
        /// caller must still pair a true answer with <see cref="EndWrite"/>; a false answer owns
        /// nothing. This is for readers that must never stall the UI thread behind a script line
        /// which is itself waiting for that thread.
        /// </summary>
        public bool TryBeginWrite(int millisecondsTimeout)
        {
            if (!Monitor.TryEnter(monitor, millisecondsTimeout))
            {
                return false;
            }

            ownerThreadId = Environment.CurrentManagedThreadId;
            depth++;
            return true;
        }

        public void EndWrite()
        {
            Release("EndWrite");
        }

        private void Acquire()
        {
            Monitor.Enter(monitor);
            ownerThreadId = Environment.CurrentManagedThreadId;
            depth++;
        }

        private void Release(string what)
        {
            // Reading owner/depth without the lock is the same benign race as in the Pascal build:
            // another thread can only ever observe a value that is not its own thread id.
            if (depth <= 0 || ownerThreadId != Environment.CurrentManagedThreadId)
            {
                // Message shape preserved: "EndWrite called before BeginWrite".
                throw new ELockError(what + " called before Begin" + what.Substring(3));
            }

            depth--;
            Monitor.Exit(monitor);
        }
    }
}
