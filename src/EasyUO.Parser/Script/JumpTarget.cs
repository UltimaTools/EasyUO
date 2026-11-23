// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System.Collections.Generic;
using EasyUO.Common.Text;
using EasyUO.Parser.Menu;

namespace EasyUO.Parser.Script
{
    /// <summary>
    /// Port of <c>parser/EuoJumpTarget.pas</c> (a port addition): where a GOSUB or GOTO leads,
    /// for the editor's Ctrl+click on a sub or label name.
    ///
    /// It does not touch the interpreter; the rules are read off it, not shared with it, so the
    /// jump lands where the script would go:
    ///
    ///   - GoSub scans the script from the **last** line up; the first line whose command is
    ///     <c>SUB</c> and whose second word equals the name wins. With two subs of one name, the
    ///     last one is the target.
    ///   - GoTo upper-cases the name and appends ':' when it has none, then searches outward from
    ///     the GOTO line in both directions at once, the line **below** before the line above at
    ///     each distance.
    ///
    /// Both compare the name after the interpreter's own line processing, so a name that only
    /// exists at run time has no target here: a variable, a word glued to the next by '.' or ',',
    /// or a line continued by '+' lines.
    ///
    /// Words are split by the interpreter's rules, and each word keeps its position in the line,
    /// which is what lets a click be tested against the name's own columns.
    /// </summary>
    public static class JumpTarget
    {
        private struct Word
        {
            public string Text;

            /// <summary>1-based column of the first character.</summary>
            public int Start;
        }

        /// <summary>
        /// The 0-based line the GOSUB/GOTO name at (<paramref name="lineIndex"/>, <paramref name="column"/>)
        /// leads to, or -1 when there is no name there or it leads nowhere. The column is 1-based
        /// and must fall inside the name.
        /// </summary>
        public static int At(IReadOnlyList<string> lines, int lineIndex, int column)
        {
            if (lineIndex < 0 || lineIndex >= lines.Count)
            {
                return -1;
            }

            List<Word> words = LineWords(lines[lineIndex]);
            if (words.Count < 2)
            {
                return -1;
            }

            string command = Latin1.AsciiUpper(words[0].Text);
            if (command != "GOSUB" && command != "GOTO")
            {
                return -1;
            }

            Word name = words[1];
            if (column < name.Start || column >= name.Start + name.Text.Length)
            {
                return -1;
            }

            // Names the script only knows at run time -- see the class comment.
            if (ScriptWords.IsVar(name.Text))
            {
                return -1;
            }

            if (words.Count > 2 && (words[2].Text == "." || words[2].Text == ","))
            {
                return -1;
            }

            if (lineIndex + 1 < lines.Count
                && (lines[lineIndex + 1] ?? string.Empty).Trim().StartsWith("+", System.StringComparison.Ordinal))
            {
                return -1;
            }

            return command == "GOSUB"
                ? FindSub(lines, name.Text)
                : FindLabel(lines, lineIndex, name.Text);
        }

        /// <summary>GoSub's lookup: the line of the SUB that <c>gosub Name</c> runs, or -1.</summary>
        public static int FindSub(IReadOnlyList<string> lines, string name)
        {
            List<string> words = new List<string>();

            for (int i = lines.Count - 1; i >= 0; i--)
            {
                if (LineCommand.Of(lines[i]) != "SUB")
                {
                    continue;
                }

                MenuSelect.SplitScriptLine(lines[i], words);
                if (words.Count < 2)
                {
                    continue;
                }

                if (Latin1.AsciiUpper(words[1]) != Latin1.AsciiUpper(name))
                {
                    continue;
                }

                return i;
            }

            return -1;
        }

        /// <summary>GoTo's lookup: the line of the label <c>goto Name</c> on <paramref name="fromLine"/> jumps to, or -1.</summary>
        public static int FindLabel(IReadOnlyList<string> lines, int fromLine, string name)
        {
            string label = Latin1.AsciiUpper(name);
            if (!label.EndsWith(":", System.StringComparison.Ordinal))
            {
                label += ":";
            }

            int below = fromLine;
            int above = fromLine;

            while (true)
            {
                below++;
                above--;

                bool hasBelow = below < lines.Count;
                bool hasAbove = above >= 0;

                if (hasBelow && LineCommand.Of(lines[below]) == label)
                {
                    return below;
                }

                if (hasAbove && LineCommand.Of(lines[above]) == label)
                {
                    return above;
                }

                if (!hasBelow && !hasAbove)
                {
                    return -1;
                }
            }
        }

        /// <summary>The interpreter's word split, keeping where each word starts.</summary>
        private static List<Word> LineWords(string line)
        {
            List<Word> result = new List<Word>();
            string text = line ?? string.Empty;

            int i = 0;
            while (i < text.Length)
            {
                if (text[i] == '\t' || text[i] == ' ')
                {
                    i++;
                    continue;
                }

                int first = i;
                while (i < text.Length && text[i] != '\t' && text[i] != ' ')
                {
                    i++;
                }

                if (text[first] == ';')
                {
                    break;
                }

                Word word;
                word.Text = text.Substring(first, i - first);
                word.Start = first + 1;   // 1-based column
                result.Add(word);
            }

            return result;
        }
    }
}
