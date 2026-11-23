// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;

namespace EasyUO.Common.Text
{
    /// <summary>
    /// Pascal string operations, with byte semantics and 1-based indices.
    ///
    /// WHY THIS EXISTS. The interpreter is a translation of Pascal and its string handling is
    /// part of its observable behaviour. <c>Copy</c>, <c>Pos</c>, <c>Delete</c> and
    /// <c>Insert</c> are 1-based, clamped, and count BYTES; <c>Trim</c> strips every character
    /// up to and including space, not just spaces. Writing <c>text.Substring(i - 1, n)</c> at
    /// each of the 64 call sites would mean re-deriving those rules 64 times, and the first
    /// off-by-one would silently change a script's output. Here the rules live once and are
    /// tested once.
    ///
    /// All arguments and results are byte strings (see <see cref="Latin1"/>): one char per
    /// byte, so <c>Length</c> is <c>text.Length</c> and an index is a byte offset.
    ///
    /// Out-of-range indices follow FPC's SysUtils. Those cases are documented per method but
    /// not exercised by tests, because the ported call sites never pass them; the behaviour
    /// that matters is the in-range behaviour, which is tested exactly.
    /// </summary>
    public static class ByteString
    {
        /// <summary>
        /// Pascal's <c>Trim</c>: strips every leading and trailing character with a value of
        /// <c>' '</c> (0x20) or below, so control characters and NUL go too. Deliberately not
        /// <c>string.Trim()</c>, which uses a far wider set of Unicode whitespace.
        /// </summary>
        public static string Trim(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return text ?? string.Empty;
            }

            int start = 0;
            int end = text.Length - 1;

            while (start <= end && text[start] <= ' ')
            {
                start++;
            }

            while (end >= start && text[end] <= ' ')
            {
                end--;
            }

            if (start == 0 && end == text.Length - 1)
            {
                return text;
            }

            return end < start ? string.Empty : text.Substring(start, end - start + 1);
        }

        public static string TrimLeft(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return text ?? string.Empty;
            }

            int start = 0;
            while (start < text.Length && text[start] <= ' ')
            {
                start++;
            }

            return start == 0 ? text : text.Substring(start);
        }

        public static string TrimRight(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return text ?? string.Empty;
            }

            int end = text.Length - 1;
            while (end >= 0 && text[end] <= ' ')
            {
                end--;
            }

            return end == text.Length - 1 ? text : text.Substring(0, end + 1);
        }

        /// <summary>
        /// Pascal's <c>Pos</c>: the 1-based position of <paramref name="sub"/> in
        /// <paramref name="text"/>, or 0 when it does not occur. <c>sub</c> must not be null.
        ///
        /// An empty <c>sub</c> returns 1, as Delphi's documentation describes ("a match at the
        /// start"). No ported call site passes one; the case is defined here only so this
        /// method cannot disagree with itself at two different call sites.
        /// </summary>
        public static int Pos(string sub, string text)
        {
            if (sub == null)
            {
                throw new ArgumentNullException(nameof(sub));
            }

            if (string.IsNullOrEmpty(text))
            {
                return sub.Length == 0 ? 1 : 0;
            }

            int index = text.IndexOf(sub, StringComparison.Ordinal);
            return index < 0 ? 0 : index + 1;
        }

        /// <summary>The 1-based position of the LAST occurrence, or 0 (Pascal's <c>LastDelimiter</c> style search).</summary>
        public static int LastPos(string sub, string text)
        {
            if (sub == null)
            {
                throw new ArgumentNullException(nameof(sub));
            }

            if (string.IsNullOrEmpty(text))
            {
                return sub.Length == 0 ? 1 : 0;
            }

            int index = text.LastIndexOf(sub, StringComparison.Ordinal);
            return index < 0 ? 0 : index + 1;
        }

        /// <summary>
        /// Pascal's <c>Copy</c>: <paramref name="count"/> characters starting at the 1-based
        /// <paramref name="index"/>, clamped to the end of the string.
        ///
        /// Preserved quirk: an <paramref name="index"/> below 1 shifts the count instead of
        /// being clamped to 1, exactly as FPC does -- <c>Copy('abc', 0, 2)</c> is
        /// <c>'a'</c>, not <c>'ab'</c>. Ported code relies on the same expression shape, so
        /// the quirk has to come along.
        /// </summary>
        public static string Copy(string text, int index, int count)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            if (index < 1)
            {
                count = count + index - 1;
                index = 1;
            }

            if (count <= 0 || index > text.Length)
            {
                return string.Empty;
            }

            if (count > text.Length - index + 1)
            {
                count = text.Length - index + 1;
            }

            return text.Substring(index - 1, count);
        }

        /// <summary>
        /// Pascal's <c>Delete</c>: returns the string with <paramref name="count"/> characters
        /// removed from the 1-based <paramref name="index"/>. An index outside the string, or a
        /// count of zero or less, leaves it unchanged.
        /// </summary>
        public static string Delete(string text, int index, int count)
        {
            if (string.IsNullOrEmpty(text) || index < 1 || index > text.Length || count <= 0)
            {
                return text ?? string.Empty;
            }

            if (count > text.Length - index + 1)
            {
                count = text.Length - index + 1;
            }

            return text.Remove(index - 1, count);
        }

        /// <summary>
        /// Pascal's <c>Insert</c>: <paramref name="value"/> placed into
        /// <paramref name="text"/> before the 1-based <paramref name="index"/>; an index past
        /// the end appends, an index below 1 inserts at the start.
        /// </summary>
        public static string Insert(string value, string text, int index)
        {
            if (string.IsNullOrEmpty(value))
            {
                return text ?? string.Empty;
            }

            if (string.IsNullOrEmpty(text))
            {
                return value;
            }

            if (index < 1)
            {
                index = 1;
            }

            if (index > text.Length)
            {
                return text + value;
            }

            return text.Insert(index - 1, value);
        }

        /// <summary>
        /// Every occurrence of <paramref name="what"/> replaced by <paramref name="with"/>,
        /// left to right, without rescanning the inserted text.
        ///
        /// This is the operation the Pascal <c>ReplaceStr</c> performs for every call site in
        /// the codebase (memo newlines to and from <c>'$'</c>, and the ASCII-26 escapes). The
        /// portable <c>EuoConversion.ReplaceStr</c> is still translated as the original's
        /// search-from-the-start loop, so the one case this helper deliberately does not
        /// reproduce -- a replacement containing its own search text, which the Pascal loop
        /// never finishes -- stays visible in the port instead of being quietly fixed.
        /// </summary>
        public static string ReplaceAll(string text, string what, string with)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(what))
            {
                return text ?? string.Empty;
            }

            return text.Replace(what, with ?? string.Empty, StringComparison.Ordinal);
        }

        /// <summary>
        /// Pascal's <c>StringOfChar</c>. Used for the blank padding that fixed-width fields and
        /// the editor's column alignment depend on.
        /// </summary>
        public static string StringOfChar(char value, int count)
        {
            return count <= 0 ? string.Empty : new string(value, count);
        }

        /// <summary>Pascal's <c>UpperCase</c>: ASCII only, length preserving.</summary>
        public static string UpperCase(string text)
        {
            return Latin1.AsciiUpper(text);
        }

        /// <summary>Pascal's <c>LowerCase</c>: ASCII only, length preserving.</summary>
        public static string LowerCase(string text)
        {
            return Latin1.AsciiLower(text);
        }

        /// <summary>Pascal's <c>SameText</c>: ASCII case folding, ordinal, length-sensitive.</summary>
        public static bool SameText(string left, string right)
        {
            return Latin1.AsciiEqualsIgnoreCase(left, right);
        }

        /// <summary>
        /// Pascal's <c>CompareText</c>: ASCII case-insensitive ordinal comparison, returning the
        /// sign of the difference as <c>CompareStr</c> would.
        /// </summary>
        public static int CompareText(string left, string right)
        {
            if (ReferenceEquals(left, right))
            {
                return 0;
            }

            if (left == null)
            {
                return -1;
            }

            if (right == null)
            {
                return 1;
            }

            int shared = Math.Min(left.Length, right.Length);
            for (int i = 0; i < shared; i++)
            {
                char a = LowerAscii(left[i]);
                char b = LowerAscii(right[i]);
                if (a != b)
                {
                    return a < b ? -1 : 1;
                }
            }

            return left.Length.CompareTo(right.Length);
        }

        /// <summary>Pascal's <c>StartsText</c>: case-insensitive prefix test.</summary>
        public static bool StartsText(string prefix, string text)
        {
            if (prefix == null)
            {
                throw new ArgumentNullException(nameof(prefix));
            }

            if (text == null || text.Length < prefix.Length)
            {
                return false;
            }

            return Latin1.AsciiEqualsIgnoreCase(text.Substring(0, prefix.Length), prefix);
        }

        /// <summary>
        /// Pascal's <c>QuotedStr</c> with a single quote: the text surrounded by quotes with
        /// every internal quote doubled. Used when the editor writes values back into scripts.
        /// </summary>
        public static string QuotedStr(string text)
        {
            if (text == null)
            {
                return "''";
            }

            return "'" + text.Replace("'", "''", StringComparison.Ordinal) + "'";
        }

        private static char LowerAscii(char value)
        {
            return value >= 'A' && value <= 'Z' ? (char)(value + ('a' - 'A')) : value;
        }
    }
}
