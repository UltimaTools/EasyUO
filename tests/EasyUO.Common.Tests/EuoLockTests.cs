// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Threading;
using EasyUO.Common.Threading;
using NUnit.Framework;

namespace EasyUO.Common.Tests
{
    /// <summary>
    /// Port of tests/EuoLockTests.pas. These pin what the lock's callers rely on: recursion on one
    /// thread across any mix of begin/end, exclusion between threads, and the "end without begin"
    /// diagnostic that FPC's synchronizer raised.
    /// </summary>
    [TestFixture]
    public class EuoLockTests
    {
        [Test]
        public void Nested_reads_and_writes_on_one_thread_are_allowed()
        {
            EuoLock target = new EuoLock();

            target.BeginWrite();
            target.BeginRead();
            target.BeginWrite();
            target.EndWrite();
            target.EndRead();
            target.EndWrite();

            Assert.That(target.Depth, Is.EqualTo(0));

            // Fully unwound: another full cycle must still work.
            target.BeginRead();
            target.EndRead();
            Assert.That(target.Depth, Is.EqualTo(0));
        }

        [Test]
        public void End_without_begin_raises_and_leaves_the_lock_usable()
        {
            EuoLock target = new EuoLock();

            ELockError write = Assert.Throws<ELockError>(() => target.EndWrite());
            Assert.That(write.Message, Is.EqualTo("EndWrite called before BeginWrite"));

            ELockError read = Assert.Throws<ELockError>(() => target.EndRead());
            Assert.That(read.Message, Is.EqualTo("EndRead called before BeginRead"));

            // The failed end must not unbalance it.
            target.BeginWrite();
            target.EndWrite();
            Assert.That(target.Depth, Is.EqualTo(0));
        }

        [Test]
        public void End_from_another_thread_raises()
        {
            EuoLock target = new EuoLock();
            target.BeginWrite();          // held by this thread

            try
            {
                ELockError error = null;
                Thread other = new Thread(() =>
                {
                    try
                    {
                        target.EndWrite();
                    }
                    catch (ELockError caught)
                    {
                        error = caught;
                    }
                });

                other.Start();
                Assert.That(other.Join(10000), Is.True, "the probe thread did not finish");

                Assert.That(error, Is.Not.Null, "releasing a lock held by another thread must raise");
            }
            finally
            {
                target.EndWrite();
            }
        }

        /// <summary>
        /// The UI's variable refresh uses this so a script line that is waiting for the UI can
        /// never be waiting on a lock the UI is itself blocked on.
        /// </summary>
        [Test]
        public void Try_begin_write_gives_up_while_another_thread_holds_the_lock()
        {
            EuoLock target = new EuoLock();
            target.BeginWrite();

            try
            {
                bool acquired = true;
                Thread other = new Thread(() => { acquired = target.TryBeginWrite(20); });

                other.Start();
                Assert.That(other.Join(10000), Is.True, "the probe thread did not finish");
                Assert.That(acquired, Is.False, "the held lock must not be taken");
            }
            finally
            {
                target.EndWrite();
            }

            Assert.That(target.TryBeginWrite(20), Is.True);
            target.EndWrite();
            Assert.That(target.Depth, Is.Zero);
        }

        [Test]
        public void Another_thread_acquires_after_a_full_unwind()
        {
            EuoLock target = new EuoLock();
            target.BeginWrite();
            target.BeginRead();
            target.EndRead();
            target.EndWrite();

            bool acquired = false;
            Thread other = new Thread(() =>
            {
                target.BeginWrite();
                acquired = true;
                target.EndWrite();
            });

            other.Start();
            Assert.That(other.Join(10000), Is.True, "the probe thread did not finish");
            Assert.That(acquired, Is.True);
        }

        [Test]
        public void Two_threads_do_not_lose_updates()
        {
            const int Rounds = 20000;

            EuoLock target = new EuoLock();
            int counter = 0;

            // A non-atomic read-modify-write with a yield in the middle: it only stays correct if
            // the lock really excludes the other thread.
            void Count()
            {
                for (int i = 1; i <= Rounds; i++)
                {
                    target.BeginWrite();
                    int value = counter;
                    if ((i & 63) == 0)
                    {
                        Thread.Yield();
                    }

                    counter = value + 1;
                    target.EndWrite();
                }
            }

            Thread first = new Thread(Count);
            Thread second = new Thread(Count);
            first.Start();
            second.Start();

            Assert.That(first.Join(60000), Is.True, "the first counter thread did not finish");
            Assert.That(second.Join(60000), Is.True, "the second counter thread did not finish");

            Assert.That(counter, Is.EqualTo(2 * Rounds), "no lost updates");
        }
    }
}
