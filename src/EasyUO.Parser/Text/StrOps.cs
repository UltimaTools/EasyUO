// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System.Text;
using EasyUO.Common.Text;

namespace EasyUO.Parser.Text
{
    /// <summary>
    /// Port of <c>parser/EuoStrOps.pas</c> (a port addition): the text work of STR REPLACE, STR PART
    /// and STR TRIM, with no interpreter. The interpreter gives them their words and puts the result
    /// in <c>#StrRes</c>.
    ///
    /// All three match without regard to case, as STR POS, STR COUNT and the IN operator do, and
    /// return the original case of the text. The upper-casing is ASCII-only and keeps the length,
    /// so a position in the upper-cased copy is the same position in the text. A '_' does not match
    /// a real space, also as those do (<c>#Journal</c> reads spaces as '_', <c>#Property</c> holds
    /// real ones).
    /// </summary>
    public static class StrOps
    {
        /// <summary>What STR PART answers for a field that does not exist.</summary>
        public const string NoField = "N/A";

        /// <summary>
        /// STR TRIM's default character set: real spaces (<c>#Property</c>) or '_' for them
        /// (<c>#Journal</c>).
        /// </summary>
        public const string DefaultTrim = " _";

        /// <summary>
        /// Every occurrence of <paramref name="search"/>, left to right, not overlapping -- the
        /// scan STR COUNT does. The replacement is never scanned, so it may contain the search
        /// text. An empty search finds nothing, as Pos does for STR POS and STR COUNT.
        /// </summary>
        public static string ReplaceAll(string text, string search, string replacement)
        {
            if (string.IsNullOrEmpty(search))
            {
                return text;
            }

            string textUpper = Latin1.AsciiUpper(text);
            string searchUpper = Latin1.AsciiUpper(search);

            StringBuilder result = new StringBuilder(text.Length);
            int from = 0;

            while (true)
            {
                int at = textUpper.IndexOf(searchUpper, from, System.StringComparison.Ordinal);
                if (at < 0)
                {
                    break;
                }

                result.Append(text, from, at - from);
                result.Append(replacement);
                from = at + searchUpper.Length;
            }

            result.Append(text, from, text.Length - from);
            return result.ToString();
        }

        /// <summary>
        /// The <paramref name="number"/>-th field between separators, counting from 1, or
        /// <see cref="NoField"/> when there is no such field. A separator at either end or a
        /// doubled one makes an empty field, so a text always has STR COUNT + 1 fields. An empty
        /// separator finds nothing, so the text is its only field.
        /// </summary>
        public static string Field(string text, string separator, long number)
        {
            if (number < 1)
            {
                return NoField;
            }

            if (string.IsNullOrEmpty(separator))
            {
                return number == 1 ? text : NoField;
            }

            string textUpper = Latin1.AsciiUpper(text);
            string separatorUpper = Latin1.AsciiUpper(separator);

            int from = 0;
            long field = 1;

            while (true)
            {
                int at = textUpper.IndexOf(separatorUpper, from, System.StringComparison.Ordinal);

                if (field == number)
                {
                    return at < 0
                        ? text.Substring(from)
                        : text.Substring(from, at - from);
                }

                if (at < 0)
                {
                    return NoField;
                }

                from = at + separatorUpper.Length;
                field++;
            }
        }

        /// <summary>
        /// <paramref name="text"/> without any character of <paramref name="chars"/> at either end.
        /// An empty set strips nothing.
        /// </summary>
        public static string TrimChars(string text, string chars)
        {
            string textUpper = Latin1.AsciiUpper(text);
            string charsUpper = Latin1.AsciiUpper(chars);

            int first = 0;
            int last = text.Length - 1;

            while (first <= last && charsUpper.IndexOf(textUpper[first]) >= 0)
            {
                first++;
            }

            while (last >= first && charsUpper.IndexOf(textUpper[last]) >= 0)
            {
                last--;
            }

            return text.Substring(first, last - first + 1);
        }
    }
}
