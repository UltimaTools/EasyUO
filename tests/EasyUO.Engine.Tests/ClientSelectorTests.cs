// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using EasyUO.Engine.Client;
using NUnit.Framework;

namespace EasyUO.Engine.Tests
{
    /// <summary>
    /// Port of the Pascal <c>UoSelectorTests.pas</c>, plus the poller's own list diffing, which the
    /// Pascal suite left to a live client.
    ///
    /// The selector tests assume no client is selected, which is the state a test machine is in.
    /// They are about the answers a selector gives when there is nothing to drive -- the collection
    /// of "out of range means empty, not an exception" rules the interpreter relies on when it
    /// probes <c>#CLICNT</c> before every client-gated command.
    /// </summary>
    [TestFixture]
    public class ClientSelectorTests
    {
        [Test]
        public void With_no_client_selected_the_index_is_zero()
        {
            using (ClientSelector selector = new ClientSelector())
            {
                Assert.That(selector.Nr, Is.Zero);
            }
        }

        [Test]
        public void An_out_of_range_title_is_empty()
        {
            using (ClientSelector selector = new ClientSelector())
            {
                Assert.That(selector.GetTitle(0), Is.Empty);
                Assert.That(selector.GetTitle(999), Is.Empty);
            }
        }

        [Test]
        public void An_out_of_range_process_id_is_zero()
        {
            using (ClientSelector selector = new ClientSelector())
            {
                Assert.That(selector.GetPID(0), Is.Zero);
                Assert.That(selector.GetPID(999), Is.Zero);
            }
        }

        [Test]
        public void An_out_of_range_version_is_empty()
        {
            using (ClientSelector selector = new ClientSelector())
            {
                Assert.That(selector.GetVer(0), Is.Empty);
                Assert.That(selector.GetVer(999), Is.Empty);
            }
        }

        [Test]
        public void Selecting_an_out_of_range_client_fails_completely()
        {
            using (ClientSelector selector = new ClientSelector())
            {
                Assert.That(selector.SelectClient(0), Is.False);
                Assert.That(selector.SelectClient(999), Is.False);
                Assert.That(selector.HWnd, Is.Zero);
                Assert.That(selector.HProc, Is.Zero);
            }
        }

        [Test]
        public void An_unselected_instance_reports_no_version_and_no_exe()
        {
            using (ClientSelector selector = new ClientSelector())
            {
                Assert.That(selector.Ver, Is.Empty);
                Assert.That(selector.ExePath, Is.Empty);
            }
        }

        [Test]
        public void Two_instances_share_one_client_list()
        {
            using (ClientSelector first = new ClientSelector())
            {
                using (ClientSelector second = new ClientSelector())
                {
                    Assert.That(second.Cnt, Is.EqualTo(first.Cnt));
                }
            }
        }

        /// <summary>
        /// Both windows must be discovered, and a window that closes must be forgotten.
        ///
        /// The "both" part is the regression test for a real bug the Pascal port found and fixed:
        /// the discovery loop decided whether a window was new by testing a <c>for</c> counter
        /// against the list count after the loop, and when exactly one client was already known
        /// that counter read as "already known". With two clients appearing in the same poll, the
        /// second was never scanned, never got a version, and stayed unsupported for the rest of
        /// the session. Asserting on the version list rather than on the selectable list keeps the
        /// test about discovery, not about whether this host's own exe version happens to resolve.
        /// </summary>
        [Test]
        public void Two_new_client_windows_are_both_scanned_and_a_closed_one_is_forgotten()
        {
            ClientPoller poller = ClientPoller.Shared;

            using (TestWindow first = TestWindow.Create(TestWindow.ClientClass, "first"))
            using (TestWindow second = TestWindow.Create(TestWindow.ClientClass, "second"))
            {
                poller.Refresh();

                Assert.That(IsScanned(poller, first), Is.True, "the first window must be scanned");
                Assert.That(IsScanned(poller, second), Is.True,
                    "the second window must be scanned too -- this is the counter bug's regression test");

                first.Dispose();
                poller.Refresh();

                Assert.That(IsScanned(poller, first), Is.False, "a closed window must be forgotten");
                Assert.That(IsScanned(poller, second), Is.True, "a window that is still open must be kept");
            }
        }

        private static bool IsScanned(ClientPoller poller, TestWindow window)
        {
            poller.Sync.BeginRead();
            try
            {
                for (int i = 0; i < poller.Versions.Count; i++)
                {
                    if (poller.Versions[i].Window == window.HandleValue)
                    {
                        return true;
                    }
                }

                return false;
            }
            finally
            {
                poller.Sync.EndRead();
            }
        }
    }
}
