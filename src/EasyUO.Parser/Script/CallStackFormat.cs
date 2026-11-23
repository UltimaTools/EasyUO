// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System.Collections.Generic;
using System.Globalization;

namespace EasyUO.Parser.Script
{
    /// <summary>One line of the formatted call stack: the text, and the line it refers to.</summary>
    public sealed class CallStackEntry
    {
        public string Text;

        /// <summary>The 1-based line number in that entry's own script, for navigation.</summary>
        public uint Line;
    }

    /// <summary>
    /// Port of <c>parser/EuoCallStackFormat.pas</c>: turns a <see cref="ScriptList"/>'s live state
    /// into the innermost-first listing a call-stack panel shows.
    ///
    /// It deliberately includes GOSUB frames, not only CALL frames: real EasyUO scripts nest via
    /// GoSub far more often than they CALL a second file, so a view that dropped the GOSUB nesting
    /// would be useless for its purpose. Each entry carries its line number separately from the
    /// formatted text, because the panel navigates by the number rather than by parsing the line.
    ///
    /// The numbers only make sense against that entry's own script (<c>Scrs[level]</c>): a caller
    /// must not assume every line number refers to whatever is open in an editor tab. That is why
    /// the panel restricts navigation to the innermost level's entries.
    ///
    /// Takes a <see cref="ScriptList"/> and the current line, not an interpreter: the caller
    /// resolves the line exactly as its breakpoint logic does (the breakpoint's line when paused
    /// on one, else the current line), which keeps this testable with no interpreter involved.
    /// </summary>
    public static class CallStackFormat
    {
        /// <summary>
        /// The live call stack, innermost first (index 0 is where execution is now), with
        /// <paramref name="curLine"/> the 1-based line executing in the innermost frame.
        /// </summary>
        public static List<CallStackEntry> Format(ScriptList scripts, uint curLine)
        {
            List<CallStackEntry> result = new List<CallStackEntry>();

            uint line = curLine;
            int index = 0;

            for (int level = (int)scripts.CallLevel; level >= 0; level--)
            {
                for (int sub = scripts.SubCount(level) - 1; sub >= 0; sub--)
                {
                    result.Add(Entry(index, scripts.SubName(level, sub), line));
                    line = scripts.SubLine(level, sub);   // unwind: this GoSub's caller resumes here
                    index++;
                }

                result.Add(Entry(index, scripts.ScrNames(level), line));
                index++;

                if (level > 0)
                {
                    line = scripts.CallLines(level);       // unwind: this frame's caller resumes here
                }
            }

            return result;
        }

        private static CallStackEntry Entry(int index, string name, uint line)
        {
            CallStackEntry entry = new CallStackEntry();
            entry.Text = string.Format(
                CultureInfo.InvariantCulture, "#{0}  {1}  (line {2})", index, name, line);
            entry.Line = line;
            return entry;
        }
    }
}
