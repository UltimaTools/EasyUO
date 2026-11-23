// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using EasyUO.Common;
using EasyUO.Engine.Client;
using NUnit.Framework;

namespace EasyUO.Engine.Tests
{
    /// <summary>
    /// Port of the Pascal <c>UoCommandsTests.pas</c>: <c>uo/uocommands.pas</c> against a real
    /// selector and variables object with no client selected.
    ///
    /// The reader gates on there being a selected client and zero-fills on a failed read, so every
    /// accessor is provably safe with no live client -- which is exactly what these tests assert:
    /// <c>#CharPosX</c> in a tab with no client must fail quietly, not crash. Also covers
    /// <c>ignoreitem</c>'s toggle, the item scan's local list management (which needs no client),
    /// and the cliloc text passes, which are pure.
    ///
    /// The fake-client harness (a process holding memory laid out like a client's) lives with the
    /// events step, which needs the same child process for its code caves; until then the buff bar
    /// is covered here by its "no client" and "nothing selected" answers only.
    /// </summary>
    [TestFixture]
    public class ClientCommandsTests
    {
        /// <summary>A tiny cliloc table, with the real texts of the English client, for the buff-bar text tests.</summary>
        private sealed class ClilocStub
        {
            public string Lookup(uint id)
            {
                switch (id)
                {
                    case 1075655:
                        return "Hidden/Stealthing";

                    case 1075656:
                        return "You are hidden.";

                    case 1075847:
                        return "Bless";

                    case 1075848:
                        return "+~1_STR~% Strength.<br>+~2_DEX~% Dexterity.<br>+~3_INT~% Intelligence.";

                    case 1075836:
                        return "-~1_STR~% Strength.<br>-~2_DEX~% Dexterity.<br>-~3_INT~% Intelligence." +
                            "<br>-~4_FR~ to max Fire Resistance.<br>-~5_CR~ to max Cold Resistance." +
                            "<br>-~6_PR~ to max Poison Resistance.<br>-~7_ER~ to max Energy Resistance.";

                    case 2000001:
                        return "See ~#1075847~ and ~1_X~.";

                    case 2000002:
                        return "loop ~#2000002~ end";

                    default:
                        return string.Empty;
                }
            }
        }

        private ClientSelector selector;
        private ClientVariables variables;
        private ClientCommands commands;

        private static bool NoWaitDelay(uint duration)
        {
            return true;   // never interrupted -- fine for these no-client tests
        }

        [SetUp]
        public void SetUp()
        {
            selector = new ClientSelector();
            variables = new ClientVariables(selector);
            commands = new ClientCommands(selector, variables, NoWaitDelay);
        }

        [TearDown]
        public void TearDown()
        {
            commands.Dispose();
            selector.Dispose();
        }

        [Test]
        public void Findjournal_entry_with_nothing_read_is_false()
        {
            string text = "stale";
            uint colour = 7;

            Assert.That(commands.JournalEntry(0, out text, out colour), Is.False, "nothing read yet");
            Assert.That(text, Is.Empty);
            Assert.That(colour, Is.Zero);
        }

        [Test]
        public void Scanbuffs_with_no_client_finds_nothing()
        {
            Assert.That(commands.ScanBuffs(), Is.False, "no client: nothing to read");
            Assert.That(commands.Buffs.Count, Is.Zero, "count");
            Assert.That(commands.Buffs.Valid, Is.False, "nothing selected");
            Assert.That(commands.Buffs.Res.Time, Is.EqualTo(-1), "time of the empty selection");
            Assert.That(commands.ScanBuffs(30018), Is.False, "filtered scan as well");
        }

        [Test]
        public void Getbuff_out_of_range_leaves_no_selection()
        {
            commands.GetBuff(0);
            Assert.That(commands.Buffs.Valid, Is.False);

            commands.GetBuff(uint.MaxValue);   // what #BuffIndex 0 turns into
            Assert.That(commands.Buffs.Valid, Is.False);
            Assert.That(commands.Buffs.Res.Name, Is.Empty);
            Assert.That(commands.Buffs.Res.Desc, Is.Empty);
            Assert.That(commands.Buffs.Res.ID, Is.Zero);
        }

        [Test]
        public void Cliloc_text_with_no_client_is_empty()
        {
            Assert.That(commands.ClilocText(1075847), Is.Empty);
        }

        [Test]
        public void Expand_fills_the_numbered_arguments()
        {
            ClilocStub stub = new ClilocStub();

            Assert.That(
                Cliloc.Expand(stub.Lookup(1075848), "11\t11\t11", stub.Lookup),
                Is.EqualTo("+11% Strength.<br>+11% Dexterity.<br>+11% Intelligence."));

            // arguments are 1-based and may be used out of order or twice
            Assert.That(Cliloc.Expand("~2_Y~ ~1_X~ ~2_Y~", "a\tb", stub.Lookup), Is.EqualTo("b a b"));
        }

        /// <summary>Exactly what the live client showed for Curse (seven arguments), after the plain-text pass.</summary>
        [Test]
        public void Buff_descriptions_render_like_the_tooltip()
        {
            ClilocStub stub = new ClilocStub();

            Assert.That(
                Cliloc.ToPlain(Cliloc.Expand(
                    stub.Lookup(1075836), "8\t8\t8\t10\t10\t10\t10", stub.Lookup)),
                Is.EqualTo(
                    "-8% Strength. -8% Dexterity. -8% Intelligence. -10 to max Fire Resistance. " +
                    "-10 to max Cold Resistance. -10 to max Poison Resistance. " +
                    "-10 to max Energy Resistance."));

            Assert.That(Cliloc.ToPlain(Cliloc.Expand(stub.Lookup(1075847), string.Empty, stub.Lookup)), Is.EqualTo("Bless"));
        }

        [Test]
        public void A_missing_argument_becomes_empty()
        {
            ClilocStub stub = new ClilocStub();

            Assert.That(Cliloc.Expand("[~1_X~]", string.Empty, stub.Lookup), Is.EqualTo("[]"));
            Assert.That(Cliloc.Expand("[~1_X~][~2_Y~]", "a", stub.Lookup), Is.EqualTo("[a][]"));
            Assert.That(Cliloc.Expand("[~0_X~]", "a", stub.Lookup), Is.EqualTo("[]"));
            Assert.That(Cliloc.Expand("[~_X~]", "a", stub.Lookup), Is.EqualTo("[]"));
        }

        /// <summary>An argument that is itself "#&lt;cliloc number&gt;" is looked up (the client does this for item names).</summary>
        [Test]
        public void An_argument_that_is_a_cliloc_reference_is_expanded()
        {
            ClilocStub stub = new ClilocStub();

            Assert.That(Cliloc.Expand("~1_NAME~ ok", "#1075655", stub.Lookup), Is.EqualTo("Hidden/Stealthing ok"));
            Assert.That(Cliloc.Expand("~1_NAME~ ok", "#12x", stub.Lookup), Is.EqualTo("#12x ok"), "not a number: literal");
        }

        [Test]
        public void An_embedded_cliloc_reference_is_expanded()
        {
            ClilocStub stub = new ClilocStub();
            Assert.That(Cliloc.Expand(stub.Lookup(2000001), "7", stub.Lookup), Is.EqualTo("See Bless and 7."));
        }

        [Test]
        public void An_unterminated_tilde_stays_text()
        {
            ClilocStub stub = new ClilocStub();
            Assert.That(Cliloc.Expand("about ~ 5", string.Empty, stub.Lookup), Is.EqualTo("about ~ 5"));
        }

        /// <summary>A cliloc that refers to itself must not recurse forever.</summary>
        [Test]
        public void A_self_referencing_cliloc_terminates()
        {
            ClilocStub stub = new ClilocStub();
            Assert.That(
                Cliloc.Expand(stub.Lookup(2000002), string.Empty, stub.Lookup),
                Is.EqualTo("loop loop loop loop loop  end end end end end"));
        }

        [Test]
        public void Plain_text_turns_breaks_into_spaces_and_drops_tags()
        {
            Assert.That(Cliloc.ToPlain("a<br>b"), Is.EqualTo("a b"));
            Assert.That(Cliloc.ToPlain("a <BR/> b"), Is.EqualTo("a b"));
            Assert.That(Cliloc.ToPlain("a<br />b"), Is.EqualTo("a b"));
            Assert.That(Cliloc.ToPlain("<basefont color=#FFFFFF>Bless</basefont>"), Is.EqualTo("Bless"));
            Assert.That(Cliloc.ToPlain("<center>x</center><br><i>y</i>"), Is.EqualTo("x y"));
            Assert.That(Cliloc.ToPlain(string.Empty), Is.Empty);
        }

        [Test]
        public void A_lone_less_than_is_text()
        {
            Assert.That(Cliloc.ToPlain("5 < 7"), Is.EqualTo("5 < 7"));
        }

        [Test]
        public void Plain_text_collapses_white_space()
        {
            Assert.That(Cliloc.ToPlain("  a  \tb\r\nc  "), Is.EqualTo("a b c"));
        }

        [Test]
        public void Getpix_with_no_client_does_not_raise()
        {
            // GetDC(0) yields the screen DC, so this exercises a real (if degenerate) call path.
            commands.GetPix(0, 0);
        }

        [Test]
        public void An_unknown_skill_name_leaves_the_values_at_zero()
        {
            commands.GetSkill("ZZZZ");

            Assert.That(commands.SkillReal, Is.Zero);
            Assert.That(commands.SkillNorm, Is.Zero);
            Assert.That(commands.SkillCap, Is.Zero);
            Assert.That(commands.SkillLock, Is.Zero);
        }

        [Test]
        public void A_known_skill_name_still_reads_zero_with_no_client()
        {
            // "ALCH" is a real entry: the name resolves to a code, and the read gate zero-fills.
            commands.GetSkill("ALCHEMY");
            Assert.That(commands.SkillReal, Is.Zero);
        }

        /// <summary>
        /// The skill table's own invariant: sorted by name, which the binary search depends on, and
        /// every code present once. A mistyped row shows up here rather than as a script reading
        /// another skill's numbers.
        /// </summary>
        [Test]
        public void The_skill_table_is_sorted_and_complete()
        {
            Assert.That(Skills.List.Length, Is.EqualTo(58));

            for (int i = 1; i < Skills.List.Length; i++)
            {
                Assert.That(
                    string.CompareOrdinal(Skills.List[i - 1].Name, Skills.List[i].Name),
                    Is.LessThan(0),
                    Skills.List[i].Name);
            }

            Assert.That(Skills.Find(0, Skills.List.Length - 1, "ALCH", Skills.List), Is.EqualTo(0));
            Assert.That(Skills.List[Skills.Find(0, Skills.List.Length - 1, "MAGE", Skills.List)].Code, Is.EqualTo(25));
            Assert.That(Skills.List[Skills.Find(0, Skills.List.Length - 1, "WRES", Skills.List)].Code, Is.EqualTo(43));
            Assert.That(Skills.Find(0, Skills.List.Length - 1, "ZZZZ", Skills.List), Is.EqualTo(-1));
        }

        [Test]
        public void Scanning_items_with_no_client_then_getting_one_out_of_range_is_not_found()
        {
            commands.ScanItems();   // the read gate means CHARPTR reads back 0 -> the loop never runs
            commands.GetItem(0);

            Assert.That(commands.ItemRes.ItemKind, Is.EqualTo(-1));
            Assert.That(commands.ItemCnt, Is.Zero);
        }

        [Test]
        public void Ignoring_an_item_toggles_it()
        {
            Assert.That(commands.IgnoreItem(1001, "MYLIST"), Is.True, "first add must report true (newly added)");
            Assert.That(
                commands.IgnoreItem(1001, "MYLIST"),
                Is.False,
                "adding the same id again must report false (already present, now removed)");
            Assert.That(commands.IgnoreItem(1001, "MYLIST"), Is.True, "re-adding after the toggle-remove must report true again");
        }

        /// <summary>
        /// The ignore ids stay in ordinal order: the binary search the reader uses depends on it, and
        /// the Pascal suite could not state this because the list had no getter.
        /// </summary>
        [Test]
        public void The_ignore_list_stays_sorted()
        {
            commands.IgnoreItem(2002, "B");
            commands.IgnoreItem(1001, "A");
            commands.IgnoreItem(3003, "B");

            Assert.That(commands.Items.IgnoreIds.Count, Is.EqualTo(3));
            Assert.That(commands.Items.IgnoreIds[0], Is.EqualTo("1001"));
            Assert.That(commands.Items.IgnoreIds[1], Is.EqualTo("2002"));
            Assert.That(commands.Items.IgnoreIds[2], Is.EqualTo("3003"));
        }

        [Test]
        public void Resetting_an_unknown_ignore_list_fails()
        {
            Assert.That(commands.IgnoreItemReset("NO_SUCH_LIST"), Is.False);
        }

        [Test]
        public void Resetting_with_no_list_clears_everything()
        {
            commands.IgnoreItem(2002, "ALIST");

            Assert.That(commands.IgnoreItemReset(string.Empty), Is.True);
            Assert.That(
                commands.IgnoreItem(2002, "ALIST"),
                Is.True,
                "after a full reset, the same id must be freely addable again as new");
        }

        [Test]
        public void Tilecnt_with_no_tile_init_is_zero()
        {
            Assert.That(commands.TileCnt(100, 100), Is.Zero);
        }

        [Test]
        public void Getcont_with_no_client_fails()
        {
            Assert.That(commands.GetCont(0), Is.False);
            Assert.That(commands.ContKind, Is.Zero);
        }

        [Test]
        public void Move_to_where_the_character_already_is_succeeds_at_once()
        {
            // CharPosX/Y are 0 with no client, so a move to (0,0) with a loose accuracy is "there".
            Assert.That(commands.Move(0, 0, 5, 500), Is.True);
        }

        [Test]
        public void A_path_option_needs_a_number()
        {
            Assert.That(commands.PathSetOption("maxnodes", "1000"), Is.EqualTo("ok"));
            Assert.That(commands.PathPlanner.MaxNodes, Is.EqualTo(1000));
            Assert.That(commands.PathSetOption("maxnodes", "-1"), Is.EqualTo("error: maxnodes needs a number of 0 or more"));
            Assert.That(commands.PathSetOption("difs", "on"), Is.EqualTo("ok"));
            Assert.That(commands.PathDifs, Is.True);
            Assert.That(commands.PathSetOption("mode", "steps"), Does.StartWith("error: mode is a walking option"));
            Assert.That(commands.PathSetOption("nonsense", "1"), Does.StartWith("error: unknown path option"));
        }
    }
}
