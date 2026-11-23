// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using EasyUO.Common.Interop;
using EasyUO.Engine.Client;
using NUnit.Framework;

namespace EasyUO.Engine.Tests
{
    /// <summary>
    /// What can be checked of <c>uo/uoscanver.pas</c> without a running client: the version-resource
    /// reader, and the "nothing to attach to" answers.
    ///
    /// The two fingerprint scans cannot be exercised here -- they need the client's own code in
    /// memory -- so they are verified against a live client, as the Pascal build's were. Everything
    /// that does not need one is nailed down, because the scanner is a fallback chain and a broken
    /// link in it shows up as "unknown client", which is easy to mistake for an unsupported build.
    /// </summary>
    [TestFixture]
    public class ClientVersionScannerTests
    {
        [Test]
        public void A_window_that_is_not_a_client_scans_to_nothing()
        {
            ClientVersionScanner scanner = new ClientVersionScanner();

            Assert.That(scanner.ScanVer(0), Is.Empty);
            Assert.That(ClientVersionScanner.ClientAccessDenied(0), Is.False);
            Assert.That(ClientVersionScanner.GetExePath(0), Is.Empty);
        }

        [Test]
        public void The_client_window_list_is_never_null()
        {
            // On a machine with no client running this is empty; the point is that the enumeration
            // itself is well formed and does not throw.
            IReadOnlyList<uint> windows = ClientVersionScanner.ClientWindows();

            Assert.That(windows, Is.Not.Null);
        }

        /// <summary>
        /// Reads a real version resource -- this assembly's own -- and compares it with what
        /// <see cref="FileVersionInfo"/> makes of the same file. That pins the two field offsets the
        /// scanner uses without needing a crafted <c>VS_VERSIONINFO</c> blob.
        /// </summary>
        [Test]
        public void A_version_resource_reads_back_as_four_dot_separated_numbers()
        {
            string path = typeof(ClientVersionScanner).Assembly.Location;
            Assert.That(File.Exists(path), Is.True, path);

            uint size = NativeMethods.GetFileVersionInfoSize(path, out uint ignored);
            if (size == 0)
            {
                Assert.Ignore("this build has no version resource to read");
            }

            byte[] block = new byte[size];
            Assert.That(NativeMethods.GetFileVersionInfo(path, 0, size, block), Is.True,
                "GetFileVersionInfo failed: " + size + " bytes");

            string scanned = ClientVersionScanner.ReadFixedFileVersion(block);

            FileVersionInfo expected = FileVersionInfo.GetVersionInfo(path);
            string expectedText = expected.FileMajorPart + "." +
                                  expected.FileMinorPart + "." +
                                  expected.FileBuildPart + "." +
                                  expected.FilePrivatePart;

            Assert.That(scanned, Is.EqualTo(expectedText));
        }

        /// <summary>
        /// The client picker's definition of a client: a top-level window whose class name is
        /// "Ultima Online". A real window with that class and a real window without it prove both
        /// halves -- the match, and that another class does not match.
        /// </summary>
        [Test]
        public void Only_a_window_of_the_client_class_is_picked_up()
        {
            using (TestWindow client = TestWindow.Create(TestWindow.ClientClass, "fake client for testing"))
            using (TestWindow other = TestWindow.Create("Not Ultima Online", "unrelated window"))
            {
                IReadOnlyList<uint> windows = ClientVersionScanner.ClientWindows();

                Assert.That(windows, Does.Contain(client.HandleValue),
                    "a window of the client's own class must be picked up");
                Assert.That(windows, Does.Not.Contain(other.HandleValue),
                    "a differently classed window must not be");
            }
        }

        /// <summary>
        /// The class name is read into a 14-character buffer, so only its first 13 characters are
        /// ever compared -- and 13 is exactly the length of "Ultima Online".
        ///
        /// Preserved rather than widened: the original passed 14, and a client's real class name is
        /// the whole 13 characters, so the truncation can only ever make some hypothetical longer
        /// class name look like a client. Widening it would be a behaviour change with no bug
        /// behind it, so it stays, and this test records that it is understood rather than missed.
        /// </summary>
        [Test]
        public void The_class_name_comparison_sees_only_its_first_thirteen_characters()
        {
            using (TestWindow longer = TestWindow.Create(TestWindow.ClientClass + "X", "longer class name"))
            {
                Assert.That(ClientVersionScanner.ClientWindows(), Does.Contain(longer.HandleValue));
            }
        }

        [Test]
        public void The_scanner_can_find_the_exe_behind_its_own_process()
        {
            uint handle = NativeMethods.ToHandleValue(
                NativeMethods.OpenProcess(NativeMethods.PROCESS_ALL_ACCESS, false, (uint)Environment.ProcessId));

            if (handle == 0)
            {
                Assert.Ignore("cannot open this process: " + System.Runtime.InteropServices.Marshal.GetLastWin32Error());
            }

            try
            {
                string path = ClientVersionScanner.GetExePath(handle);

                Assert.That(path, Is.Not.Empty);
                Assert.That(File.Exists(path), Is.True, path);
            }
            finally
            {
                NativeMethods.CloseHandle(NativeMethods.ToHandle(handle));
            }
        }
    }
}
