// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using EasyUO.Common.Graphics;
using EasyUO.Common.Text;

namespace EasyUO.Parser.Text
{
    /// <summary>
    /// Port of parser/EuoConversion.pas: the literal-syntax and ASCII-26 conversions the
    /// interpreter uses everywhere values cross between script text and native types.
    ///
    /// Everything here is deliberately mundane and deliberately literal. <see cref="IsNumber"/>
    /// defines which spellings of a number a script may use, and every number a script reads or
    /// writes passes through it, so its length caps and its refusal of decimals are behaviour,
    /// not implementation details. The Sys26 helpers encode entity and container ids for
    /// <c>#EnemyID</c>-style output; <c>CardToSys26(0) = 'YC'</c> is confirmed by the
    /// interpreter's own special case for that value.
    /// </summary>
    public static class EuoConversion
    {
        /// <summary>
        /// Is the text an integer literal? Optional leading and trailing whitespace (the original
        /// "allows sloppy format"), then either plain decimal of at most 18 characters, a signed
        /// decimal of at most 19 characters total, or <c>$</c> plus at most 15 hex digits.
        ///
        /// Preserved: the caps count CHARACTERS, not value. Eighteen decimal digits always fit in
        /// an Int64, which is why the caller may parse without an overflow path.
        /// </summary>
        public static bool IsNumber(string text)
        {
            string value = ByteString.Trim(text);

            if (value.Length == 0)
            {
                return false;
            }

            char first = value[0];
            if (first == '+' || first == '-' || first == '$')
            {
                if (value.Length < 2)
                {
                    return false;
                }
            }

            if (first >= '0' && first <= '9')
            {
                if (value.Length > 18)
                {
                    return false;
                }

                return AllIn(value, 1, IsDecimalDigit);
            }

            if (first == '+' || first == '-')
            {
                if (value.Length > 19)
                {
                    return false;
                }

                return AllIn(value, 1, IsDecimalDigit);
            }

            if (first == '$')
            {
                if (value.Length > 16)
                {
                    return false;
                }

                return AllIn(value, 1, IsHexDigit);
            }

            return false;
        }

        /// <summary>
        /// Every occurrence of <paramref name="repWhat"/> replaced by <paramref name="repWith"/>,
        /// as the original's search-from-the-start loop.
        ///
        /// The loop shape is kept rather than delegated to <see cref="ByteString.ReplaceAll"/>:
        /// a replacement that contains its own search text makes the original spin forever, and
        /// that is a property of the code being ported, not something to quietly improve. No call
        /// site in the codebase can reach it -- they replace <c>'$'</c>, CRLF and LF.
        /// </summary>
        public static string ReplaceStr(string text, string repWhat, string repWith)
        {
            string result = text ?? string.Empty;
            while (true)
            {
                int position = ByteString.Pos(repWhat, result);
                if (position < 1)
                {
                    return result;
                }

                result = ByteString.Delete(result, position, repWhat.Length);
                result = ByteString.Insert(repWith ?? string.Empty, result, position);
            }
        }

        /// <summary><c>SToCDef</c>: a Cardinal with a fallback, for values that cannot be negative.</summary>
        public static uint SToCDef(string text, uint defaultValue)
        {
            return SToCDef(text, defaultValue, out _);
        }

        /// <summary>
        /// <c>SToCDef</c> with the conversion flag. A negative number is a failure, so the default
        /// comes back. Preserved quirk: a value above <c>$FFFFFFFF</c> is NOT a failure -- the
        /// Int64 is assigned to a Cardinal, which truncates to the low 32 bits, exactly as the
        /// Pascal build does with range checking off.
        /// </summary>
        public static uint SToCDef(string text, uint defaultValue, out bool converted)
        {
            string value = ByteString.Trim(text);

            converted = false;
            if (!IsNumber(value))
            {
                return defaultValue;
            }

            long parsed = NumberText.ParseInt64(value);
            if (parsed < 0)
            {
                return defaultValue;
            }

            converted = true;
            return unchecked((uint)(ulong)parsed);
        }

        /// <summary><c>SToI64Def</c>: a signed 64-bit value with a fallback.</summary>
        public static long SToI64Def(string text, long defaultValue)
        {
            return SToI64Def(text, defaultValue, out _);
        }

        public static long SToI64Def(string text, long defaultValue, out bool converted)
        {
            string value = ByteString.Trim(text);

            converted = false;
            if (!IsNumber(value))
            {
                return defaultValue;
            }

            converted = true;
            return NumberText.ParseInt64(value);
        }

        /// <summary>
        /// <c>CardToSys26</c>: the ASCII-26 spelling of a number, using the original's
        /// <c>(n xor 69) + 7</c> scrambling so the result is not a readable counter. Zero maps to
        /// <c>"YC"</c>; the digits come out least significant first.
        /// </summary>
        public static string CardToSys26(uint number)
        {
            return CardToSys26(number, out _);
        }

        public static string CardToSys26(uint number, out bool converted)
        {
            const uint Radix = 26;

            uint scrambled = unchecked((number ^ 69u) + 7u);

            // At most seven base-26 digits are needed for a 32-bit value; the original's array has
            // eight slots, which this cannot exceed.
            char[] digits = new char[8];
            int count = 0;

            while (true)
            {
                digits[count] = (char)(65 + (int)(scrambled % Radix));
                count++;

                if (scrambled < Radix)
                {
                    break;
                }

                scrambled /= Radix;
            }

            converted = true;
            return new string(digits, 0, count);
        }

        /// <summary><c>StrToSys26</c>: a decimal script value spelled in ASCII-26.</summary>
        public static string StrToSys26(string numberText)
        {
            return StrToSys26(numberText, out _);
        }

        public static string StrToSys26(string numberText, out bool converted)
        {
            long number = SToI64Def(numberText, 0, out converted);
            if (!converted)
            {
                return string.Empty;
            }

            converted = false;
            if (number < 0 || number > 0xFFFFFFFFL)
            {
                return string.Empty;
            }

            return CardToSys26((uint)number, out converted);
        }

        /// <summary>
        /// <c>Sys26ToCard</c>: the number an ASCII-26 string stands for. Case does not matter and
        /// surrounding whitespace is ignored, as in the original.
        ///
        /// Characters are folded through a byte subtraction, so anything outside <c>A..Z</c> after
        /// upper-casing is a conversion failure. The accumulator is a signed 64-bit value with
        /// overflow checking off, matching the original: an absurdly long string can wrap before
        /// the range test, and the port reproduces that instead of hardening it.
        /// </summary>
        public static uint Sys26ToCard(string text)
        {
            return Sys26ToCard(text, out _);
        }

        public static uint Sys26ToCard(string text, out bool converted)
        {
            converted = false;

            string value = Latin1.AsciiUpper(ByteString.Trim(text));
            if (value.Length == 0)
            {
                return 0;
            }

            unchecked
            {
                long number = 0;
                for (int i = value.Length - 1; i >= 0; i--)
                {
                    // Byte(Str26[Cnt]) - 65 with the result stored in a Byte: values below 'A'
                    // wrap into 224..255 and are rejected by the range test either way.
                    int digit = (byte)((value[i] - 65) & 0xFF);
                    if (digit < 0 || digit >= 26)
                    {
                        return 0;
                    }

                    number = number * 26;
                    number += digit;
                }

                number = (number - 7) ^ 69;
                if (number > 0xFFFFFFFFL)
                {
                    return 0;
                }

                converted = true;
                return (uint)number;
            }
        }

        /// <summary><c>Sys26ToStr</c>: the decimal spelling of an ASCII-26 string, empty when it does not decode.</summary>
        public static string Sys26ToStr(string text)
        {
            return Sys26ToStr(text, out _);
        }

        public static string Sys26ToStr(string text, out bool converted)
        {
            uint number = Sys26ToCard(text, out converted);
            return converted ? NumberText.IntToStr(number) : string.Empty;
        }

        /// <summary>
        /// <c>SToCol</c>: a colour argument, either a number (a plain VCL colour) or one of the
        /// names the original resolves by putting <c>'cl'</c> in front of it.
        /// </summary>
        public static int SToCol(string text)
        {
            return SToCol(text, out _);
        }

        public static int SToCol(string text, out bool converted)
        {
            string value = ByteString.Trim(text);

            int number = (int)SToI64Def(value, 0, out converted);
            if (converted)
            {
                return number;
            }

            if (VclColor.TryParseName(value, out int named))
            {
                converted = true;
                return named;
            }

            return 0;
        }

        private static bool AllIn(string value, int start, Func<char, bool> test)
        {
            for (int i = start; i < value.Length; i++)
            {
                if (!test(value[i]))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsDecimalDigit(char value)
        {
            return value >= '0' && value <= '9';
        }

        private static bool IsHexDigit(char value)
        {
            return (value >= '0' && value <= '9') ||
                   (value >= 'A' && value <= 'F') ||
                   (value >= 'a' && value <= 'f');
        }
    }
}
