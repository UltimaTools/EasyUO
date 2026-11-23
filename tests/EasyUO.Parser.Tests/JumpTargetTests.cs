// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System.Collections.Generic;
using EasyUO.Parser.Script;
using NUnit.Framework;

namespace EasyUO.Parser.Tests
{
    /// <summary>
    /// Port of the Pascal <c>EuoJumpTargetTests.pas</c>: where Ctrl+click on a GOSUB/GOTO name
    /// leads. Each lookup must land where the interpreter would go -- GoSub: the last SUB of that
    /// name; GoTo: the nearest label, the one below first at each distance.
    /// </summary>
    [TestFixture]
    public class JumpTargetTests
    {
        /// <summary>
        /// The target on <paramref name="source"/> with the caret at the '|' in it, which is
        /// removed. The search is run on the line and column the marker leaves behind.
        /// </summary>
        private static int TargetAt(params string[] source)
        {
            List<string> lines = new List<string>();
            int line = -1;
            int column = 0;

            for (int i = 0; i < source.Length; i++)
            {
                string text = source[i];
                int marker = text.IndexOf('|');
                if (marker >= 0)
                {
                    line = i;
                    column = marker + 1;   // 1-based, and the marker itself is removed first
                    text = text.Remove(marker, 1);
                    column = marker + 1;
                }

                lines.Add(text);
            }

            Assert.That(line, Is.GreaterThanOrEqualTo(0), "the test source marks the caret with |");
            return JumpTarget.At(lines, line, column);
        }

        [Test]
        public void A_gosub_finds_its_sub()
        {
            Assert.That(TargetAt("gosub fi|rst", "halt", "sub other", "sub first", "return"), Is.EqualTo(3));

            // the first and the last character of the name both count
            Assert.That(TargetAt("gosub |first", "halt", "sub first", "return"), Is.EqualTo(2));
            Assert.That(TargetAt("gosub firs|t", "halt", "sub first", "return"), Is.EqualTo(2));
        }

        [Test]
        public void The_name_lookup_ignores_case()
        {
            Assert.That(TargetAt("GoSub My|Sub", "halt", "SUB mysub", "return"), Is.EqualTo(2));
        }

        /// <summary>GoSub scans from the end: with two subs of one name the last one runs.</summary>
        [Test]
        public void The_last_sub_of_a_name_wins()
        {
            Assert.That(TargetAt("gosub |a", "halt", "sub a", "return", "sub a", "return"), Is.EqualTo(4));
            Assert.That(TargetAt("sub a", "return", "sub a", "return", "gosub |a"), Is.EqualTo(2));
        }

        [Test]
        public void A_sub_line_may_carry_a_comment()
        {
            Assert.That(TargetAt("gosub |a", "halt", "sub a ; the a sub", "return"), Is.EqualTo(2));
            Assert.That(TargetAt("gosub |a", "halt", "; sub a", "return"), Is.EqualTo(-1));
        }

        [Test]
        public void A_gosub_may_carry_arguments()
        {
            Assert.That(TargetAt("gosub mo|ve 10 %x", "halt", "sub move", "return"), Is.EqualTo(2));
        }

        [Test]
        public void A_goto_finds_its_label()
        {
            Assert.That(TargetAt("goto sk|ip", "halt", "skip:", "halt"), Is.EqualTo(2));
            Assert.That(TargetAt("top:", "wait 1", "goto |top"), Is.EqualTo(0));
            Assert.That(TargetAt("goto |Skip", "halt", "SKIP: ; comment", "halt"), Is.EqualTo(2));
        }

        [Test]
        public void A_goto_name_may_carry_its_colon()
        {
            Assert.That(TargetAt("goto sk|ip:", "halt", "skip:", "halt"), Is.EqualTo(2));
        }

        [Test]
        public void The_nearest_label_wins()
        {
            // above at distance 1 beats below at distance 2
            Assert.That(TargetAt("a:", "goto |a", "halt", "a:"), Is.EqualTo(0));

            // below at distance 1 beats above at distance 2
            Assert.That(TargetAt("a:", "halt", "goto |a", "a:"), Is.EqualTo(3));
        }

        /// <summary>GoTo tests the line below before the line above at each distance.</summary>
        [Test]
        public void The_line_below_wins_a_tie()
        {
            Assert.That(TargetAt("a:", "goto |a", "a:"), Is.EqualTo(2));
        }

        [Test]
        public void Tabs_and_indentation_do_not_matter()
        {
            Assert.That(TargetAt("  if #true", "\tgosub\t\ta|b", "  sub ab", "return"), Is.EqualTo(2));
            Assert.That(TargetAt("    goto lb|l", "x", "    lbl:"), Is.EqualTo(2));
            Assert.That(TargetAt("goto l|bl", "x", "\tlbl:"), Is.EqualTo(2));
        }

        [Test]
        public void The_column_must_fall_on_the_name()
        {
            Assert.That(TargetAt("gos|ub a", "halt", "sub a", "return"), Is.EqualTo(-1));
            Assert.That(TargetAt("gosub a |", "halt", "sub a", "return"), Is.EqualTo(-1));
            Assert.That(TargetAt("gosub a 1 |2", "halt", "sub a", "return"), Is.EqualTo(-1));
            Assert.That(TargetAt("gosub a ; |a", "halt", "sub a", "return"), Is.EqualTo(-1));
            Assert.That(TargetAt("gosub a| 1", "halt", "sub a", "return"), Is.EqualTo(-1), "just past the name is not on it");
        }

        [Test]
        public void An_undefined_name_leads_nowhere()
        {
            Assert.That(TargetAt("gosub |nope", "halt", "sub a", "return"), Is.EqualTo(-1));
            Assert.That(TargetAt("goto |nope", "halt", "a:"), Is.EqualTo(-1));

            // a SUB line without a name; a sub is not a label and a label is not a sub
            Assert.That(TargetAt("gosub |a", "sub", "a:"), Is.EqualTo(-1));
            Assert.That(TargetAt("goto |a", "sub a", "return"), Is.EqualTo(-1));
        }

        /// <summary>The interpreter compares the name after its line processing, so these only resolve at run time.</summary>
        [Test]
        public void Run_time_names_are_not_links()
        {
            Assert.That(TargetAt("gosub %na|me", "halt", "sub %name", "return"), Is.EqualTo(-1));
            Assert.That(TargetAt("gosub !na|me", "halt", "sub !name", "return"), Is.EqualTo(-1));
            Assert.That(TargetAt("gosub a|b . %n", "halt", "sub ab", "return"), Is.EqualTo(-1));
            Assert.That(TargetAt("gosub a|b , c", "halt", "sub ab", "return"), Is.EqualTo(-1));
            Assert.That(TargetAt("gosub a|b", "  +c", "halt", "sub ab", "return"), Is.EqualTo(-1));

            // not a variable by the IsVar test, so the interpreter takes it as written
            Assert.That(TargetAt("gosub a%|b", "halt", "sub a%b", "return"), Is.EqualTo(2));
        }

        [Test]
        public void Other_commands_are_not_links()
        {
            Assert.That(TargetAt("call |a", "halt", "sub a", "return"), Is.EqualTo(-1));
            Assert.That(TargetAt("; gosub |a", "halt", "sub a", "return"), Is.EqualTo(-1));
            Assert.That(TargetAt("sub |a", "return"), Is.EqualTo(-1));
            Assert.That(TargetAt("set %a |a", "a:"), Is.EqualTo(-1));
        }
    }
}
