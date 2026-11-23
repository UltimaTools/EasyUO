// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Globalization;

namespace EasyUO.Common.Text
{
    /// <summary>
    /// Text to number and number to text, with the rules the Pascal RTL uses.
    ///
    /// Every conversion here is culture-invariant and integer-shaped, because that is what the
    /// scripting layer does: script values are int64s, and text that reaches a script must read
    /// the same on a machine with a comma decimal separator as on one with a period. .NET's
    /// default formatting is culture-sensitive and would not.
    ///
    /// Accepted input (FPC's <c>Val</c>, minus the prefixes nothing in the codebase produces):
    /// leading spaces, an optional sign, then decimal digits, or <c>$</c>/<c>0x</c> followed by
    /// hex digits. No trailing spaces, no underscores, no thousands separators. FPC also parses
    /// <c>%</c> (binary) and <c>&amp;</c> (octal); those are deliberately absent because no
    /// Pascal call site can hand them over -- <c>%</c> is EasyUO's own variable prefix.
    /// </summary>
    public static class NumberText
    {
        /// <summary><c>IntToStr</c> for a signed 32-bit value.</summary>
        public static string IntToStr(int value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary><c>IntToStr</c> for a signed 64-bit value.</summary>
        public static string IntToStr(long value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary><c>IntToStr</c> for a Cardinal: unsigned, so the high half prints as digits.</summary>
        public static string IntToStr(uint value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        public static string IntToStr(ulong value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// <c>StrToInt64</c>. Throws <see cref="FormatException"/> on text it cannot read; the
        /// Pascal call sites either validate first (<c>IsNumber</c>) or use the Def form.
        /// </summary>
        public static long ParseInt64(string text)
        {
            if (!TryParseInt64(text, out long value))
            {
                throw new FormatException("'" + (text ?? "null") + "' is not an integer.");
            }

            return value;
        }

        /// <summary><c>StrToInt64Def</c>: the default when the text cannot be read.</summary>
        public static long ParseInt64Def(string text, long defaultValue)
        {
            return TryParseInt64(text, out long value) ? value : defaultValue;
        }

        /// <summary>
        /// <c>StrToIntDef</c>. A value outside the 32-bit range is a conversion failure, so the
        /// default comes back -- FPC reports range errors through the same error code as
        /// unreadable text, and does not truncate.
        /// </summary>
        public static int ParseIntDef(string text, int defaultValue)
        {
            if (!TryParseInt64(text, out long value))
            {
                return defaultValue;
            }

            if (value < int.MinValue || value > int.MaxValue)
            {
                return defaultValue;
            }

            return (int)value;
        }

        /// <summary><c>TryStrToInt64</c>. Never throws; false means the text is not a number.</summary>
        public static bool TryParseInt64(string text, out long value)
        {
            value = 0;

            if (string.IsNullOrEmpty(text))
            {
                return false;
            }

            int index = 0;
            while (index < text.Length && text[index] == ' ')
            {
                index++;
            }

            if (index >= text.Length)
            {
                return false;
            }

            bool negative = false;
            char first = text[index];
            if (first == '+' || first == '-')
            {
                negative = first == '-';
                index++;

                if (index >= text.Length)
                {
                    return false;
                }
            }

            bool hex = false;
            if (text[index] == '$')
            {
                hex = true;
                index++;
            }
            else if (text[index] == '0' &&
                     index + 1 < text.Length &&
                     (text[index + 1] == 'x' || text[index + 1] == 'X'))
            {
                hex = true;
                index += 2;
            }

            if (index >= text.Length)
            {
                return false;
            }

            ulong magnitude = 0;
            int radix = hex ? 16 : 10;
            for (; index < text.Length; index++)
            {
                int digit = DigitValue(text[index]);
                if (digit < 0 || digit >= radix)
                {
                    return false;
                }

                if (magnitude > (ulong.MaxValue - (ulong)digit) / (ulong)radix)
                {
                    return false;
                }

                magnitude = (magnitude * (ulong)radix) + (ulong)digit;
            }

            if (negative)
            {
                // The most negative value has no positive counterpart, so it is handled alone.
                if (magnitude > 0x8000000000000000UL)
                {
                    return false;
                }

                value = magnitude == 0x8000000000000000UL
                    ? long.MinValue
                    : -(long)magnitude;
                return true;
            }

            if (magnitude > long.MaxValue)
            {
                return false;
            }

            value = (long)magnitude;
            return true;
        }

        private static int DigitValue(char value)
        {
            if (value >= '0' && value <= '9')
            {
                return value - '0';
            }

            if (value >= 'a' && value <= 'f')
            {
                return value - 'a' + 10;
            }

            if (value >= 'A' && value <= 'F')
            {
                return value - 'A' + 10;
            }

            return -1;
        }
    }
}
