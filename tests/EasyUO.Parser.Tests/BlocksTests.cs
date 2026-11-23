// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System.Collections.Generic;
using EasyUO.Parser.Script;
using EasyUO.TestSupport;
using NUnit.Framework;

namespace EasyUO.Parser.Tests
{
    /// <summary>
    /// Port of the Pascal <c>EuoBlocksTests.pas</c>: the block rules shared by editor folding and
    /// Format Script, pure string-in/string-out.
    ///
    /// Two of the Pascal cases format the package's own scripts and check that only whitespace
    /// changed and that a second pass changes nothing. They need those scripts as fixtures, which
    /// are not copied here yet; they are recorded as deferred in PORTING.md rather than weakened.
    /// </summary>
    [TestFixture]
    public class BlocksTests
    {
        private static void CheckFormat(string[] source, string[] expected, int indentWidth = 2)
        {
            List<string> result = new List<string>();
            Blocks.FormatLines(source, indentWidth, result);

            Assert.That(result.Count, Is.EqualTo(expected.Length), "line count");
            for (int i = 0; i < expected.Length; i++)
            {
                Assert.That(result[i], Is.EqualTo(expected[i]), "line " + (i + 1));
            }
        }

        /// <summary>
        /// One token per line: <c>&lt;closes&gt;&lt;opens&gt;</c>, opens as - none, B brace,
        /// b sub brace, S sub, R repeat -- applied to a stack the way the editor applies them to
        /// its fold blocks.
        /// </summary>
        private static string Trace(params string[] source)
        {
            char[] kindChar = { '-', 'B', 'b', 'S', 'R' };
            List<BlockKind> stack = new List<BlockKind>();
            BodyPending pending = BodyPending.None;
            string result = string.Empty;

            foreach (string line in source)
            {
                LineStep step = Blocks.Step(line, pending, stack.ToArray());

                stack.RemoveRange(stack.Count - step.Closes, step.Closes);
                if (step.Opens != BlockKind.None)
                {
                    stack.Add(step.Opens);
                }

                pending = step.Pending;
                if (result.Length != 0)
                {
                    result += " ";
                }

                result += step.Closes + kindChar[(int)step.Opens].ToString();
            }

            return result;
        }

        [Test]
        public void The_line_command_matches_the_interpreters()
        {
            Assert.That(LineCommand.Of("  if %a = 1"), Is.EqualTo("IF"));
            Assert.That(LineCommand.Of("\tsub\tfoo"), Is.EqualTo("SUB"));
            Assert.That(LineCommand.Of("{;comment"), Is.EqualTo("{"));
            Assert.That(LineCommand.Of("} ; end"), Is.EqualTo("}"));
            Assert.That(LineCommand.Of("}else"), Is.EqualTo("}ELSE"));
            Assert.That(LineCommand.Of("; comment"), Is.Empty);
            Assert.That(LineCommand.Of("   "), Is.Empty);
            Assert.That(LineCommand.Of("Return #true"), Is.EqualTo("RETURN"));
            Assert.That(LineCommand.Of("mainloop:"), Is.EqualTo("MAINLOOP:"));
            Assert.That(LineCommand.Of("+ && %b"), Is.EqualTo("+"));
        }

        [Test]
        public void A_braced_if_else_indents_its_body()
        {
            CheckFormat(
                new[]
                {
                    "if #charghost = YES", "{", "gosub res", "wait 5", "}", "else", "{", "gosub heal", "}",
                },
                new[]
                {
                    "if #charghost = YES", "{", "  gosub res", "  wait 5", "}", "else", "{", "  gosub heal", "}",
                });
        }

        [Test]
        public void A_one_line_if_body_gets_one_level()
        {
            CheckFormat(
                new[] { "if %a = 1", "set %b 2", "set %c 3", "else", "set %c 4" },
                new[] { "if %a = 1", "  set %b 2", "set %c 3", "else", "  set %c 4" });

            // ONHOTKEY and CMPPIX skip their next line (or brace block) like IF does
            CheckFormat(
                new[] { "onhotkey F9", "set %hk 1", "cmppix 1 f", "{", "set %p 1", "}", "set %z 1" },
                new[] { "onhotkey F9", "  set %hk 1", "cmppix 1 f", "{", "  set %p 1", "}", "set %z 1" });

            // a one-line body that is itself a header: its own body goes one deeper
            CheckFormat(
                new[] { "for %i 1 3", "if %i = 2", "set %x 1", "set %y 2" },
                new[] { "for %i 1 3", "  if %i = 2", "    set %x 1", "set %y 2" });
        }

        /// <summary>
        /// The interpreter skips exactly one physical line, so a comment or a blank line right under
        /// a header IS its body and the statement after it always runs.
        /// </summary>
        [Test]
        public void A_comment_or_blank_line_is_the_body()
        {
            CheckFormat(
                new[] { "if %a = 1", "; set %b 2", "set %c 3" },
                new[] { "if %a = 1", "  ; set %b 2", "set %c 3" });

            CheckFormat(
                new[] { "if %a = 1", "   ", "set %c 3" },
                new[] { "if %a = 1", string.Empty, "set %c 3" });
        }

        [Test]
        public void A_header_continuation_keeps_the_body_pending()
        {
            CheckFormat(
                new[] { "if %a = 1", "+ && %b = 2", "set %c 3", "set %d 4" },
                new[] { "if %a = 1", "  + && %b = 2", "  set %c 3", "set %d 4" });

            CheckFormat(
                new[] { "while %a < 3", "+ && %b = 2", "{", "set %a %a + 1", "}" },
                new[] { "while %a < 3", "  + && %b = 2", "{", "  set %a %a + 1", "}" });
        }

        [Test]
        public void Continuation_lines_are_one_deeper()
        {
            CheckFormat(
                new[] { "sub s", "set %q select", "+ * from t", "+ where 1", "return" },
                new[] { "sub s", "  set %q select", "    + * from t", "    + where 1", "return" });
        }

        [Test]
        public void Nested_blocks_accumulate_their_levels()
        {
            CheckFormat(
                new[]
                {
                    "for %i 1 10", "{", "while %j < 3", "{", "if %j = 2", "{", "break", "}",
                    "set %j %j + 1", "}", "}",
                },
                new[]
                {
                    "for %i 1 10", "{", "  while %j < 3", "  {", "    if %j = 2", "    {",
                    "      break", "    }", "    set %j %j + 1", "  }", "}",
                });
        }

        [Test]
        public void A_brace_under_a_one_line_body_header_lines_up_with_the_header()
        {
            CheckFormat(
                new[] { "if %a = 1", "if %b = 1", "{", "set %c 1", "}", "set %d 1" },
                new[] { "if %a = 1", "  if %b = 1", "  {", "    set %c 1", "  }", "set %d 1" });
        }

        [Test]
        public void An_early_return_does_not_end_the_sub()
        {
            CheckFormat(
                new[]
                {
                    "sub check", "if %1 = 0", "return #false", "set %x %1", "return #true", "",
                    "sub next", "return",
                },
                new[]
                {
                    "sub check", "  if %1 = 0", "    return #false", "  set %x %1", "return #true", "",
                    "sub next", "return",
                });
        }

        [Test]
        public void A_return_inside_braces_does_not_end_the_sub()
        {
            CheckFormat(
                new[] { "sub check", "if %1 = 0", "{", "set %r 1", "return", "}", "set %r 2", "return" },
                new[] { "sub check", "  if %1 = 0", "  {", "    set %r 1", "    return", "  }", "  set %r 2", "return" });
        }

        [Test]
        public void A_braced_sub_ends_with_its_brace()
        {
            CheckFormat(
                new[] { "sub braced", "{", "set %a 1", "if %a = 1", "{", "return", "}", "}", "set %after 1" },
                new[] { "sub braced", "{", "  set %a 1", "  if %a = 1", "  {", "    return", "  }", "}", "set %after 1" });
        }

        /// <summary>
        /// The interpreter looks at the very next line only: with a blank line in between the braces
        /// are an ordinary block inside the sub, and the sub runs on to RETURN.
        /// </summary>
        [Test]
        public void A_sub_brace_must_be_the_very_next_line()
        {
            CheckFormat(
                new[] { "sub s", "", "{", "set %a 1", "}", "return" },
                new[] { "sub s", "", "  {", "    set %a 1", "  }", "return" });
        }

        [Test]
        public void The_next_sub_ends_an_unclosed_sub()
        {
            CheckFormat(
                new[] { "sub main", "repeat", "gosub work", "until #false", "sub work", "wait 1", "return" },
                new[] { "sub main", "  repeat", "    gosub work", "  until #false", "sub work", "  wait 1", "return" });
        }

        [Test]
        public void Repeat_and_until_pair_by_counting()
        {
            CheckFormat(
                new[] { "repeat", "set %i %i + 1", "repeat", "wait 1", "until #true", "until %i >= 3" },
                new[] { "repeat", "  set %i %i + 1", "  repeat", "    wait 1", "  until #true", "until %i >= 3" });
        }

        [Test]
        public void Labels_and_comments_keep_the_current_level()
        {
            CheckFormat(
                new[] { "; header", "sub loop", "again:", "; step", "gosub step", "goto again", "return", "; after" },
                new[] { "; header", "sub loop", "  again:", "  ; step", "  gosub step", "  goto again", "return", "; after" });
        }

        [Test]
        public void Stray_closers_are_harmless()
        {
            CheckFormat(
                new[] { "}", "return", "until #true", "set %a 1" },
                new[] { "}", "return", "until #true", "set %a 1" });

            CheckFormat(
                new[] { "{", "set %a 1", "}", "}", "set %b 1" },
                new[] { "{", "  set %a 1", "}", "}", "set %b 1" });
        }

        [Test]
        public void Only_leading_and_trailing_whitespace_changes()
        {
            CheckFormat(
                new[] { "    if %a = 1   ", "\t\t{", "\tset\t%b   \"x  y\"  \t", "        }" },
                new[] { "if %a = 1", "{", "  set\t%b   \"x  y\"", "}" });
        }

        [Test]
        public void The_indent_width_is_configurable()
        {
            CheckFormat(
                new[] { "sub s", "if %a", "set %b 1", "return" },
                new[] { "sub s", "    if %a", "        set %b 1", "return" },
                4);
        }

        [Test]
        public void The_destination_may_be_the_source()
        {
            List<string> lines = new List<string> { "sub s", "set %a 1", "return" };

            Blocks.FormatLines(lines, 2, lines);

            Assert.That(lines.Count, Is.EqualTo(3));
            Assert.That(lines[1], Is.EqualTo("  set %a 1"));
        }

        [Test]
        public void The_step_trace_for_subs()
        {
            // plain sub: closes on its own RETURN, not on the early one
            Assert.That(Trace("sub s", "if %a", "return 1", "set %b", "return"), Is.EqualTo("0S 0- 0- 0- 1-"));

            // braced sub: the closing brace ends both
            Assert.That(Trace("sub s", "{", "set %a 1", "}"), Is.EqualTo("0S 0b 0- 2-"));

            // next SUB ends an open sub (and anything still open inside it)
            Assert.That(Trace("sub a", "{", "sub b", "return"), Is.EqualTo("0S 0b 2S 1-"));

            // a RETURN that is the line right after SUB ends that sub
            Assert.That(Trace("sub empty", "return"), Is.EqualTo("0S 1-"));
        }

        [Test]
        public void The_step_trace_for_braces_and_repeat()
        {
            Assert.That(Trace("if %a", "{", "set %b 1", "}"), Is.EqualTo("0- 0B 0- 1-"));

            // a closing brace also closes a REPEAT left open inside it
            Assert.That(Trace("{", "repeat", "wait 1", "}"), Is.EqualTo("0B 0R 0- 2-"));

            // UNTIL looks through braces, but not out of a sub
            Assert.That(Trace("repeat", "{", "until #true"), Is.EqualTo("0R 0B 2-"));
            Assert.That(Trace("repeat", "sub s", "until #true"), Is.EqualTo("0R 0S 0-"));

            // continuation lines change nothing
            Assert.That(Trace("if %a", "+ && %b", "{", "}"), Is.EqualTo("0- 0- 0B 1-"));
        }

        /// <summary>
        /// Format must never change anything but leading/trailing whitespace (which the interpreter
        /// trims away on every read) nor the line count, and must be idempotent.
        /// </summary>
        [Test]
        public void Real_scripts_only_change_in_whitespace()
        {
            foreach (string name in new[] { "all-commands-test.euo", "EUOSelfTest.euo" })
            {
                string path = RepoPaths.ExistingFixture("scripts", name);
                List<string> source = new List<string>(System.IO.File.ReadAllLines(path));
                List<string> formatted = new List<string>();
                List<string> again = new List<string>();

                Blocks.FormatLines(source, 2, formatted);
                Assert.That(formatted.Count, Is.EqualTo(source.Count), name + " line count");

                for (int i = 0; i < source.Count; i++)
                {
                    Assert.That(formatted[i].Trim(), Is.EqualTo(source[i].Trim()), name + " line " + (i + 1));
                }

                Blocks.FormatLines(formatted, 2, again);
                Assert.That(again.Count, Is.EqualTo(formatted.Count), name + " idempotent line count");
                for (int i = 0; i < formatted.Count; i++)
                {
                    Assert.That(again[i], Is.EqualTo(formatted[i]), name + " idempotent line " + (i + 1));
                }
            }
        }

        /// <summary>EUOSelfTest.euo is written in the house style the formatter implements.</summary>
        [Test]
        public void The_self_test_is_already_in_house_style()
        {
            string path = RepoPaths.ExistingFixture("scripts", "EUOSelfTest.euo");
            List<string> source = new List<string>(System.IO.File.ReadAllLines(path));
            List<string> formatted = new List<string>();

            Blocks.FormatLines(source, 2, formatted);

            for (int i = 0; i < source.Count; i++)
            {
                Assert.That(formatted[i], Is.EqualTo(source[i].TrimEnd()), "line " + (i + 1));
            }
        }
    }
}
