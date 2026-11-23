// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using EasyUO.Common.Text;

namespace EasyUO.Parser.Journal
{
    /// <summary>
    /// Port of <c>parser/EuoJournalSearch.pas</c> (a port addition, <c>FINDJOURNAL</c>): which
    /// journal lines a search looks at and whether one matches, with no client and no interpreter,
    /// so all of it runs in the test suite. The interpreter brings the lines from the commands
    /// layer and does the waiting.
    ///
    /// Lines are numbered as SCANJOURNAL numbers them: index 0 is the newest line, and the line at
    /// index <c>i</c> has the running number <c>jIndex - i</c>, the value <c>#JFound</c> reports.
    /// </summary>
    public static class JournalSearch
    {
        /// <summary>The most lines SCANJOURNAL can reach.</summary>
        public const int MaxLines = 100;

        /// <summary>A search text of exactly this matches any line.</summary>
        public const string Any = "*";

        /// <summary>
        /// A line of what the last scan read; false past the last line held, so that <c>*</c>
        /// can't match a line that doesn't exist.
        /// </summary>
        public delegate bool EntryFunc(uint index, out string text, out uint colour);

        /// <summary>
        /// How many of the newest lines to look at. Since above 500 is a <c>#JIndex</c> value (the
        /// lines after it), 1 to 500 counts back from the newest line, SCANJOURNAL's own boundary.
        /// Since above <paramref name="jIndex"/> means the numbering restarted (which happens only
        /// when the line it counted from has left the client's list), so every line still held is
        /// newer than Since. Lines DELETEJOURNAL hid (<paramref name="hidden"/>, SCANJOURNAL's
        /// "DJournal&gt;=d" test) never count. At most the 100 lines SCANJOURNAL can reach.
        /// </summary>
        public static uint Window(long since, uint jIndex, uint hidden)
        {
            if (since <= 0 || hidden >= jIndex)
            {
                return 0;
            }

            long lines;
            if (since <= 500)
            {
                lines = since;
            }
            else if (since > jIndex)
            {
                lines = MaxLines;
            }
            else
            {
                lines = jIndex - since;
            }

            if (lines > MaxLines)
            {
                lines = MaxLines;
            }

            if (lines > (long)jIndex - hidden)
            {
                lines = (long)jIndex - hidden;
            }

            return (uint)lines;
        }

        /// <summary>
        /// The oldest line in the window whose colour matches and which contains any of
        /// <paramref name="texts"/>, as its running number, or 0.
        ///
        /// Containing is the IN operator's test on what <c>#Journal</c> would read: spaces read as
        /// underscores and both sides are uppercased. A text of exactly <c>*</c> matches any line.
        /// </summary>
        public static uint Search(
            long since, uint jIndex, uint hidden, EntryFunc entry,
            bool colorAny, long color, params string[] texts)
        {
            uint count = Window(since, jIndex, hidden);

            while (count > 0)
            {
                count--;

                string line;
                uint lineColour;
                if (entry(count, out line, out lineColour)
                    && (colorAny || color == lineColour)
                    && HasAnyText(line, texts))
                {
                    return jIndex - count;
                }
            }

            return 0;
        }

        private static bool HasAnyText(string line, string[] texts)
        {
            for (int i = 0; i < texts.Length; i++)
            {
                if (texts[i] == Any)
                {
                    return true;
                }
            }

            string upper = Latin1.AsciiUpper(line.Replace(' ', '_'));

            for (int i = 0; i < texts.Length; i++)
            {
                string needle = Latin1.AsciiUpper(texts[i]);

                // Pascal's Pos('' , s) answers 0, so an empty text matches nothing -- whereas
                // C#'s IndexOf("") answers 0, which would match every line.
                if (needle.Length == 0)
                {
                    continue;
                }

                if (upper.IndexOf(needle, System.StringComparison.Ordinal) >= 0)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
