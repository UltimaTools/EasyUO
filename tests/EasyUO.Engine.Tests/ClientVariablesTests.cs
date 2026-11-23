// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System.Collections.Generic;
using EasyUO.Engine.Client;
using NUnit.Framework;

namespace EasyUO.Engine.Tests
{
    /// <summary>
    /// Port of the Pascal <c>UoVariablesTests.pas</c>: the accessors of <c>uo/uovariables.pas</c>
    /// against a real selector with no client attached.
    ///
    /// That is not a degenerate case to be skipped -- it is the state the interpreter is in before
    /// a script attaches, and every accessor must answer a default there rather than throw. The
    /// tests are a representative sample across the return shapes (integer, cardinal, boolean,
    /// string) plus the ignore list, which has real local logic worth checking directly.
    /// </summary>
    [TestFixture]
    public class ClientVariablesTests
    {
        private ClientSelector selector;
        private ClientVariables variables;

        [SetUp]
        public void SetUp()
        {
            selector = new ClientSelector();
            variables = new ClientVariables(selector);
        }

        [TearDown]
        public void TearDown()
        {
            selector.Dispose();
        }

        [Test]
        public void Position_is_zero_with_no_client()
        {
            Assert.That(variables.CharPosX, Is.Zero);
            Assert.That(variables.CharPosY, Is.Zero);
            Assert.That(variables.CharPosZ, Is.Zero);
        }

        [Test]
        public void A_character_is_not_a_ghost_with_no_client()
        {
            Assert.That(variables.CharGhost, Is.False);
        }

        /// <summary>
        /// <c>GetStat</c> answers "no character" and the accessor returns before it ever reaches
        /// memory, which is a different early exit from the accessors that rely on the read gate.
        /// </summary>
        [Test]
        public void The_character_name_is_empty_and_unresolved_with_no_client()
        {
            Assert.That(variables.CharName, Is.Empty);
            Assert.That(variables.VarRes, Is.False);
        }

        [Test]
        public void The_client_is_not_logged_in_with_no_client()
        {
            Assert.That(variables.CliLogged, Is.False);
        }

        [Test]
        public void The_shard_name_is_empty_with_no_client()
        {
            Assert.That(variables.Shard, Is.Empty);
        }

        [Test]
        public void There_is_no_container_to_locate_with_no_client()
        {
            uint address;
            Assert.That(variables.GetContAddr(out address), Is.False);
        }

        /// <summary>
        /// The two reset spellings the interpreter's <c>ignorecont</c> command uses: clear, then
        /// restore the built-in gumps. Both must leave a list the binary search can walk.
        /// </summary>
        [Test]
        public void Clearing_and_resetting_the_ignore_list_both_work()
        {
            variables.IgnoreCont(0u);
            Assert.That(variables.IgnoredContainers, Is.Empty);

            variables.IgnoreCont(0xFFFFFFFFu);

            IReadOnlyList<string> restored = variables.IgnoredContainers;
            Assert.That(restored.Count, Is.GreaterThan(0));
            Assert.That(restored, Does.Contain("BARK_GUMP"));
            Assert.That(restored, Does.Contain("UNICODE_BARK_GUMP"));
        }

        /// <summary>
        /// The default list is in ordinal order, which is the only reason the untouched list's
        /// binary search can work at all. If a future entry is added out of order, this fails.
        /// </summary>
        [Test]
        public void The_built_in_ignore_list_is_in_search_order()
        {
            AssertSorted(variables.IgnoredContainers);
        }

        [Test]
        public void Adding_to_a_cleared_list_works()
        {
            variables.IgnoreCont(0u);
            variables.IgnoreCont("SOME_GUMP");

            Assert.That(variables.IgnoredContainers, Is.EqualTo(new[] { "SOME_GUMP" }));
        }

        /// <summary>
        /// A name and a kind both go in, neither is added twice, and the list stays ordered. The
        /// duplicate case is the one the original's <c>if not FindSortedPos(...) then Insert</c>
        /// line exists for.
        /// </summary>
        [Test]
        public void A_name_and_a_kind_can_both_be_ignored_without_duplicates()
        {
            variables.IgnoreCont(0u);

            variables.IgnoreCont("MY_TEST_GUMP");
            variables.IgnoreCont("MY_TEST_GUMP");
            variables.IgnoreCont(12345u);
            variables.IgnoreCont(12345u);

            IReadOnlyList<string> list = variables.IgnoredContainers;
            Assert.That(list.Count, Is.EqualTo(2));
            Assert.That(list, Is.EquivalentTo(new[] { "12345", "MY_TEST_GUMP" }));
            AssertSorted(list);
        }

        /// <summary>
        /// A script's <c>ignorecont</c> may be spelled in lower case with spaces; the original
        /// upper-cased it and turned spaces into underscores before storing it, so that it matches
        /// the prepared container titles.
        /// </summary>
        [Test]
        public void An_ignored_name_is_normalised_before_it_is_stored()
        {
            variables.IgnoreCont(0u);
            variables.IgnoreCont("my test gump");

            Assert.That(variables.IgnoredContainers, Is.EqualTo(new[] { "MY_TEST_GUMP" }));
        }

        /// <summary>
        /// With no client, the writes are dropped by the same gate as the reads, and the reads
        /// answer their defaults -- so a script that assigns <c>#lshard</c> without a client does
        /// not corrupt anything.
        /// </summary>
        [Test]
        public void Reading_back_a_write_with_no_client_answers_the_default()
        {
            variables.LShard = 5;
            Assert.That(variables.LShard, Is.Zero);

            variables.CliXRes = 800;
            Assert.That(variables.CliXRes, Is.Zero);

            // Exercises the code-cave path: with no client there is no cursor block, so the write
            // returns before it defends a page or installs anything.
            variables.TargCurs = true;
            Assert.That(variables.TargCurs, Is.False);
        }

        private static void AssertSorted(IReadOnlyList<string> list)
        {
            for (int i = 1; i < list.Count; i++)
            {
                Assert.That(string.CompareOrdinal(list[i - 1], list[i]), Is.LessThan(0),
                    "out of order at " + i + ": " + list[i - 1] + " / " + list[i]);
            }
        }
    }
}
