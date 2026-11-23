// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using EasyUO.Engine.ClientData;
using NUnit.Framework;

namespace EasyUO.Engine.Tests
{
    /// <summary>
    /// Port of the Pascal suite's <c>CstDbTests.pas</c>, minus its all-versions golden test, which
    /// is <see cref="CstDbParityTests"/> in the fixture file.
    ///
    /// These tests are about the resolving behaviour, not the data: which of the four paths
    /// <see cref="CstDb.Update"/> takes for a given version string, and what each path does to the
    /// state. The unrecognised-string case in particular pins down the original's own quirk --
    /// it exits before touching any slot, leaving stale values behind -- which is exactly the kind
    /// of detail a tidy-up would silently invert.
    /// </summary>
    [TestFixture]
    public class CstDbTests
    {
        [Test]
        public void A_new_table_resolves_nothing()
        {
            CstDb client = new CstDb();

            Assert.That(client.BLOCKINFO, Is.Zero);
            Assert.That(client.FFLAGS, Is.Zero);
            Assert.That(client.IMAGEBASE, Is.EqualTo(0x00400000u));
            Assert.That(client.ISMODERN, Is.False);
        }

        [Test]
        public void Unrecognized_version_string_leaves_the_previous_resolution_alone()
        {
            CstDb client = new CstDb();

            client.Update("7.0.47.0");
            Assert.That(client.BLOCKINFO, Is.Not.Zero, "sanity: a real version resolves something");

            client.Update("not-a-real-version-string");

            // $005901B0 is 7.0.47.0's own value: the original's Exit-before-assignment quirk.
            Assert.That(client.BLOCKINFO, Is.EqualTo(0x005901B0u));
        }

        [Test]
        public void Empty_version_string_resets_every_slot()
        {
            CstDb client = new CstDb();

            client.Update("7.0.47.0");
            Assert.That(client.BLOCKINFO, Is.Not.Zero);

            client.Update("");

            Assert.That(client.BLOCKINFO, Is.Zero);
            Assert.That(client.FFLAGS, Is.Zero);
        }

        [Test]
        public void A_known_version_resolves_the_same_every_time()
        {
            CstDb client = new CstDb();

            client.Update("7.0.47.0");
            Assert.That(client.BLOCKINFO, Is.EqualTo(0x005901B0u));

            client.Update("");
            client.Update("7.0.47.0");          // the "no prior state" path
            Assert.That(client.BLOCKINFO, Is.EqualTo(0x005901B0u));

            client.Update("7.0.47.0");          // re-selecting the same version again
            Assert.That(client.BLOCKINFO, Is.EqualTo(0x005901B0u));
        }

        [Test]
        public void A_version_string_matches_regardless_of_case()
        {
            CstDb client = new CstDb();

            client.Update("5.0.1D1");

            // The fixture's own value for 5.0.1d1; the table stores the version as it appears in
            // the client's version resource and matches case-insensitively.
            Assert.That(client.CLILOGGED, Is.EqualTo(0x005ABCD4u));
        }

        [Test]
        public void Switching_versions_re_resolves_from_scratch()
        {
            CstDb client = new CstDb();

            client.Update("7.0.47.0");
            Assert.That(client.BLOCKINFO, Is.EqualTo(0x005901B0u));

            client.Update("2.0.0");
            Assert.That(client.BLOCKINFO, Is.Not.EqualTo(0x005901B0u));
        }

        /// <summary>
        /// The five fields the Lazarus migration added cannot appear in a fixture extracted from the
        /// original Delphi 7 source, so their values are pinned here, from the milestone comments
        /// that established them: live disassembly for 7.0.108.0, static PE analysis for 7.0.99.1.
        /// </summary>
        [Test]
        public void Migration_added_fields_resolve_for_7_0_108_0_and_7_0_99_1()
        {
            CstDb client = new CstDb();

            client.Update("7.0.108.0");
            Assert.That(client.BJCOL, Is.EqualTo(0x00000800u));
            Assert.That(client.BJKIND, Is.EqualTo(0x00000804u));
            Assert.That(client.BJNEXTPTR, Is.EqualTo(0x00000818u));
            Assert.That(client.FSYSMSGDIRECT, Is.EqualTo(1u));
            Assert.That(client.FJOURNALDIRECT, Is.EqualTo(1u));
            Assert.That(client.BSYSMSGSTR, Is.EqualTo(0x00000800u),
                "the real embedded-text offset, not the old $100");

            client.Update("7.0.99.1");
            Assert.That(client.FSYSMSGDIRECT, Is.EqualTo(1u));
            Assert.That(client.BSYSMSGSTR, Is.EqualTo(0x00000800u));
            Assert.That(client.FJOURNALDIRECT, Is.Zero,
                "7.0.99.1's journal layout was deliberately left on the old one (investigation gap)");
            Assert.That(client.BJCOL, Is.Zero, "unused while FJOURNALDIRECT is 0");
        }

        /// <summary>
        /// 7.0.117.1 is the newest milestone: its addresses came from a live scan of the real
        /// client, and its structural fields are inherited from the two older milestones. Also
        /// checks that adding it left 7.0.108.0's data alone.
        /// </summary>
        [Test]
        public void The_newest_milestone_resolves_and_inherits_the_older_layouts()
        {
            CstDb client = new CstDb();

            client.Update("7.0.117.1");
            Assert.That(client.BLOCKINFO, Is.EqualTo(0x005A74B0u));
            Assert.That(client.SYSMSG, Is.EqualTo(0x008DD434u));
            Assert.That(client.JOURNALPTR, Is.EqualTo(0x01E248CCu));
            Assert.That(client.EREDIR, Is.EqualTo(0x005AFC6Du));
            Assert.That(client.ESTATBAR, Is.EqualTo(0x00557D10u));
            Assert.That(client.EITEMCHECKADDR, Is.EqualTo(0x0043F0A0u), "unchanged since 7.0.108.0");
            Assert.That(client.FSYSMSGDIRECT, Is.EqualTo(1u));
            Assert.That(client.BSYSMSGSTR, Is.EqualTo(0x00000800u));
            Assert.That(client.FJOURNALDIRECT, Is.EqualTo(1u));
            Assert.That(client.BJCOL, Is.EqualTo(0x00000800u));
            Assert.That(client.BJKIND, Is.EqualTo(0x00000804u));
            Assert.That(client.BJNEXTPTR, Is.EqualTo(0x00000818u));

            client.Update("7.0.108.0");
            Assert.That(client.BLOCKINFO, Is.EqualTo(0x005A5A70u));
            Assert.That(client.SYSMSG, Is.EqualTo(0x008DAC34u));
        }

        /// <summary>
        /// The capability the milestone redesign exists for: a version newer than every milestone
        /// floors to the newest one instead of being refused.
        /// </summary>
        [Test]
        public void An_unknown_newer_version_floors_to_the_newest_milestone()
        {
            CstDb client = new CstDb();

            client.Update("7.0.117.1");
            uint expected = client.BLOCKINFO;
            Assert.That(expected, Is.Not.Zero, "sanity");

            client.Update("7.0.200.0");

            Assert.That(client.BLOCKINFO, Is.EqualTo(expected));
        }

        [Test]
        public void A_version_older_than_the_earliest_milestone_is_unrecognized()
        {
            CstDb client = new CstDb();

            client.Update("7.0.47.0");
            uint stale = client.BLOCKINFO;
            Assert.That(stale, Is.Not.Zero, "sanity");

            client.Update("1.0.0.0");

            Assert.That(client.BLOCKINFO, Is.EqualTo(stale),
                "older than 2.0.0 behaves like any other unrecognized string: state preserved");
        }

        /// <summary>
        /// <see cref="ClientVersionKey.IsSupported"/> replaces the original flat
        /// <c>SupportedCli</c> string as the client picker's gate, and wraps the same two-pass
        /// lookup without mutating anything.
        /// </summary>
        [Test]
        public void The_support_gate_follows_the_floor_lookup()
        {
            Assert.That(ClientVersionKey.IsSupported("7.0.117.1"), Is.True, "a known version");
            Assert.That(ClientVersionKey.IsSupported("7.0.200.0"), Is.True, "newer than any milestone");
            Assert.That(ClientVersionKey.IsSupported("1.0.0.0"), Is.False, "older than the oldest");
            Assert.That(ClientVersionKey.IsSupported("not-a-real-version-string"), Is.False);
            Assert.That(ClientVersionKey.IsSupported(""), Is.False);
        }

        /// <summary>
        /// The sort key the floor lookup walks: suffixed builds keep their suffix and every segment
        /// is zero-padded to three digits.
        ///
        /// <c>5.0.1d1</c> and <c>5.0.1d</c> normalize to the same key, and so do <c>5.0.1a1</c> and
        /// <c>5.0.1a</c> -- the two irregular strings the original had to live with. That ambiguity
        /// is precisely why resolution tries an exact string match before it ever normalizes
        /// anything.
        /// </summary>
        [Test]
        public void Version_strings_normalize_to_a_fixed_width_key()
        {
            AssertNormalizes("5.0.1d1", "005.000.001.d");
            AssertNormalizes("5.0.1d", "005.000.001.d");
            AssertNormalizes("5.0.1a1", "005.000.001.a");
            AssertNormalizes("7.0.108.0", "007.000.108.000");
            AssertNormalizes("5.0.3", "005.000.003");
            AssertNormalizes("12.3.4", "012.003.004");

            Assert.That(ClientVersionKey.TryNormalize("", out string empty), Is.False);
            Assert.That(empty, Is.Null);
            Assert.That(ClientVersionKey.TryNormalize("not-a-version", out string garbage), Is.False);
            Assert.That(garbage, Is.Null);
        }

        private static void AssertNormalizes(string cliVer, string expected)
        {
            Assert.That(ClientVersionKey.TryNormalize(cliVer, out string normVer), Is.True, cliVer);
            Assert.That(normVer, Is.EqualTo(expected), cliVer);
        }
    }
}
