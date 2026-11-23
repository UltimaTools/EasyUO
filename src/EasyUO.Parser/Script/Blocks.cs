// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System.Collections.Generic;
using System.Text;

namespace EasyUO.Parser.Script
{
    /// <summary>The kind of block a line opens.</summary>
    public enum BlockKind
    {
        None,
        Brace,
        SubBrace,
        Sub,
        Repeat,
    }

    /// <summary>What the next line is to its predecessor.</summary>
    public enum BodyPending
    {
        None,

        /// <summary>The one-line body of an IF/ELSE/FOR/WHILE/ONHOTKEY/CMPPIX.</summary>
        Header,

        /// <summary>The first line after SUB, where a <c>{</c> makes it a braced sub.</summary>
        Sub,
    }

    /// <summary>What one line does to the block state.</summary>
    public struct LineStep
    {
        /// <summary><see cref="LineCommand.Of"/> of the line.</summary>
        public string Cmd;

        /// <summary>A <c>+</c> line: nothing else applies.</summary>
        public bool IsContinuation;

        /// <summary>Innermost open blocks this line closes, before it opens one.</summary>
        public int Closes;

        /// <summary>The block this line opens (<see cref="BlockKind.None"/> = none).</summary>
        public BlockKind Opens;

        /// <summary>State for the next line.</summary>
        public BodyPending Pending;

        /// <summary>This line is the one-line body of a header.</summary>
        public bool IsBody;
    }

    /// <summary>
    /// Port of <c>parser/EuoBlocks.pas</c>: the block structure of a script as the interpreter
    /// actually runs it, shared by the editor's code folding and Edit &gt; Format Script so a fold
    /// and an indentation level can never disagree.
    ///
    /// Pure string-in, string-out; the interpreter is not touched, the rules are read off it:
    ///
    ///   - A line's command is its first token (<see cref="LineCommand.Of"/>); a brace counts only
    ///     when it is that token.
    ///   - IF/ELSE/FOR/WHILE/ONHOTKEY/CMPPIX own a brace block only when the opening brace is the
    ///     very next physical line; otherwise they govern exactly one physical line -- a blank or
    ///     comment line included, because the interpreter skips one line, not one statement.
    ///   - A line starting with '+' continues the line before it, so a header's own continuation
    ///     lines do not use up its body line.
    ///   - SUB is a brace block when an opening brace follows directly, else it runs to a RETURN at
    ///     the sub's own level; an early RETURN inside braces, or as a one-line body, does not end
    ///     it. A SUB line while another sub is open ends that sub -- subs do not nest.
    ///   - REPEAT ... UNTIL pair by counting, ignoring braces except that UNTIL does not look out
    ///     of a sub.
    ///
    /// Leading and trailing whitespace is never significant to the interpreter, which is what makes
    /// <see cref="FormatLines"/> safe: it changes nothing else on any line, and never the number of
    /// lines (so breakpoints, keyed by line number, stay put).
    /// </summary>
    public static class Blocks
    {
        /// <summary>
        /// Applies one line to the block state. <paramref name="stack"/> holds the open blocks,
        /// outermost first; <paramref name="pending"/> is the previous non-continuation line's
        /// step's pending state.
        /// </summary>
        public static LineStep Step(string line, BodyPending pending, BlockKind[] stack)
        {
            LineStep step;
            step.Cmd = LineCommand.Of(line);
            step.IsContinuation = (line ?? string.Empty).Trim().StartsWith("+", System.StringComparison.Ordinal);
            step.Closes = 0;
            step.Opens = BlockKind.None;
            step.Pending = pending;
            step.IsBody = false;

            if (step.IsContinuation)
            {
                return step;
            }

            step.IsBody = pending == BodyPending.Header;
            step.Pending = BodyPending.None;

            string cmd = step.Cmd;

            if (cmd == "{")
            {
                step.Opens = pending == BodyPending.Sub ? BlockKind.SubBrace : BlockKind.Brace;
            }
            else if (cmd == "}")
            {
                int depth = DepthOf(stack, new[] { BlockKind.Brace, BlockKind.SubBrace }, new BlockKind[0]);
                if (depth >= 0)
                {
                    step.Closes = depth + 1;

                    // a braced sub ends with its brace
                    int at = stack.Length - 1 - depth;
                    if (stack[at] == BlockKind.SubBrace && at > 0 && stack[at - 1] == BlockKind.Sub)
                    {
                        step.Closes++;
                    }
                }
            }
            else if (cmd == "SUB")
            {
                int depth = DepthOf(stack, new[] { BlockKind.Sub }, new BlockKind[0]);
                if (depth >= 0)
                {
                    step.Closes = depth + 1;
                }

                step.Opens = BlockKind.Sub;
                step.Pending = BodyPending.Sub;
            }
            else if (cmd == "RETURN")
            {
                if (pending != BodyPending.Header && stack.Length > 0
                    && stack[stack.Length - 1] == BlockKind.Sub)
                {
                    step.Closes = 1;
                }
            }
            else if (cmd == "REPEAT")
            {
                step.Opens = BlockKind.Repeat;
            }
            else if (cmd == "UNTIL")
            {
                int depth = DepthOf(
                    stack, new[] { BlockKind.Repeat }, new[] { BlockKind.Sub, BlockKind.SubBrace });
                if (depth >= 0)
                {
                    step.Closes = depth + 1;
                }
            }
            else if (cmd == "IF" || cmd == "ELSE" || cmd == "FOR" || cmd == "WHILE"
                || cmd == "ONHOTKEY" || cmd == "CMPPIX")
            {
                step.Pending = BodyPending.Header;
            }

            return step;
        }

        /// <summary>
        /// Distance from the innermost block (0 = innermost) of the nearest block of one of
        /// <paramref name="kinds"/>, searching outwards but not past a <paramref name="barrier"/>;
        /// -1 if none.
        /// </summary>
        private static int DepthOf(BlockKind[] stack, BlockKind[] kinds, BlockKind[] barrier)
        {
            for (int i = stack.Length - 1; i >= 0; i--)
            {
                if (Contains(kinds, stack[i]))
                {
                    return stack.Length - 1 - i;
                }

                if (Contains(barrier, stack[i]))
                {
                    return -1;
                }
            }

            return -1;
        }

        private static bool Contains(BlockKind[] kinds, BlockKind kind)
        {
            for (int i = 0; i < kinds.Length; i++)
            {
                if (kinds[i] == kind)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Re-indents a whole script into <paramref name="destination"/> (which may be the same list
        /// as <paramref name="source"/>): <paramref name="indentWidth"/> spaces per level, blank
        /// lines emptied, trailing whitespace dropped, nothing else on a line changed, same number
        /// of lines.
        ///
        /// Levels: a line inside a block is one deeper than the line that opened it; a line that
        /// closes blocks (<c>}</c>, RETURN, UNTIL) sits at the level of the opener of the outermost
        /// block it closes; a one-line body is one deeper than its header, and a <c>{</c> right
        /// under a header lines up with it; the <c>{</c> of a braced sub lines up with SUB; a
        /// <c>+</c> continuation is one deeper than the line it continues.
        /// </summary>
        public static void FormatLines(
            IReadOnlyList<string> source, int indentWidth, List<string> destination)
        {
            List<string> result = new List<string>(source.Count);
            List<BlockKind> kinds = new List<BlockKind>();
            List<int> openLevels = new List<int>();

            BodyPending pending = BodyPending.None;
            int lastLevel = 0;

            for (int i = 0; i < source.Count; i++)
            {
                string line = (source[i] ?? string.Empty).Trim();
                LineStep step = Step(line, pending, kinds.ToArray());

                if (step.IsContinuation)
                {
                    int continuationLevel = lastLevel + 1;
                    result.Add(line.Length == 0
                        ? string.Empty
                        : new string(' ', continuationLevel * indentWidth) + line);
                    continue;
                }

                int level;
                int baseLevel;

                if (step.Closes > 0)
                {
                    baseLevel = openLevels[kinds.Count - step.Closes];
                    kinds.RemoveRange(kinds.Count - step.Closes, step.Closes);
                    openLevels.RemoveRange(openLevels.Count - step.Closes, step.Closes);
                }
                else if (kinds.Count > 0)
                {
                    baseLevel = openLevels[openLevels.Count - 1] + 1;
                }
                else
                {
                    baseLevel = 0;
                }

                if (step.Closes > 0 && step.Opens == BlockKind.None)
                {
                    level = baseLevel;                                  // }, RETURN, UNTIL
                }
                else if (step.Closes > 0)
                {
                    // SUB ending an open sub
                    level = kinds.Count > 0 ? openLevels[openLevels.Count - 1] + 1 : 0;
                }
                else if (step.Opens == BlockKind.SubBrace)
                {
                    level = openLevels[openLevels.Count - 1];           // its SUB line
                }
                else if (step.IsBody && step.Cmd == "{")
                {
                    level = lastLevel;
                }
                else if (step.IsBody && step.Cmd != "}")
                {
                    level = lastLevel + 1;
                }
                else
                {
                    level = baseLevel;
                }

                if (step.Opens != BlockKind.None)
                {
                    kinds.Add(step.Opens);
                    openLevels.Add(level);
                }

                lastLevel = level;
                pending = step.Pending;

                result.Add(line.Length == 0
                    ? string.Empty
                    : new string(' ', level * indentWidth) + line);
            }

            destination.Clear();
            destination.AddRange(result);
        }
    }
}
