// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System.Collections.Generic;
using EasyUO.App.Settings;
using NUnit.Framework;

namespace EasyUO.App.Tests
{
    /// <summary>
    /// The File &gt; Reopen list's storage rules: newest first, no duplicates, eight entries.
    /// </summary>
    [TestFixture]
    public class RecentFilesTests
    {
        [Test]
        public void A_stored_list_keeps_its_order()
        {
            List<string> files = RecentFiles.Parse("one.euo\ntwo.euo\nthree.euo");

            Assert.That(files, Is.EqualTo(new[] { "one.euo", "two.euo", "three.euo" }));
        }

        [Test]
        public void An_added_file_moves_to_the_front()
        {
            List<string> files = RecentFiles.Parse("one.euo\ntwo.euo");

            RecentFiles.Add(files, "two.euo");

            Assert.That(files, Is.EqualTo(new[] { "two.euo", "one.euo" }));
        }

        [Test]
        public void A_different_case_is_the_same_file()
        {
            List<string> files = RecentFiles.Parse("C:\\Scripts\\One.euo");

            RecentFiles.Add(files, "c:\\scripts\\one.euo");

            Assert.That(files, Is.EqualTo(new[] { "c:\\scripts\\one.euo" }));
        }

        [Test]
        public void The_list_stops_at_eight()
        {
            List<string> files = new List<string>();
            for (int i = 0; i < 10; i++)
            {
                RecentFiles.Add(files, "file" + i + ".euo");
            }

            Assert.That(files.Count, Is.EqualTo(RecentFiles.Limit));
            Assert.That(files[0], Is.EqualTo("file9.euo"));
            Assert.That(files[7], Is.EqualTo("file2.euo"));
        }

        [Test]
        public void Store_and_parse_round_trip()
        {
            List<string> files = RecentFiles.Parse("one.euo\ntwo.euo");

            Assert.That(RecentFiles.Parse(RecentFiles.Store(files)), Is.EqualTo(files));
        }

        [Test]
        public void Empty_lines_are_ignored()
        {
            List<string> files = RecentFiles.Parse("\r\none.euo\r\n\r\ntwo.euo\r\n");

            Assert.That(files, Is.EqualTo(new[] { "one.euo", "two.euo" }));
        }
    }
}
