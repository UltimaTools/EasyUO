// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;

namespace EasyUO.Common.Text
{
    /// <summary>
    /// The scripting layer's string representation: a .NET string in which every
    /// char is one byte, 0x00..0xFF.
    ///
    /// WHY. EasyUO's strings are ANSI byte strings. Length, indexing, Copy, Pos and
    /// every STR sub-command count and address BYTES, and the interpreter relies on
    /// that throughout (Sys26, journal text, container names, item properties). A
    /// UTF-16 string with non-ASCII content has different indices, so those
    /// operations would silently disagree with the Pascal build. Keeping one char
    /// per byte makes <c>text.Length</c> the byte count and <c>text[i]</c> a byte,
    /// exactly as in Pascal, for ASCII and non-ASCII alike, at no cost.
    ///
    /// RULES.
    /// - Every string that crosses into the interpreter, the engine's text results,
    ///   or a script variable must satisfy <see cref="IsRepresentable"/>.
    /// - Copy bytes with <see cref="FromBytes"/> / <see cref="ToBytes"/>; never use
    ///   Encoding.UTF8 or Encoding.Default on a byte string.
    /// - <see cref="ToDisplayText"/> is the single exit to the UI, and
    ///   <see cref="FromUtf8Text"/> the single entry from disk. Those two names are
    ///   the only permitted encodings in the codebase.
    ///
    /// ENCODING AT THE BOUNDARIES. Script files are UTF-8 on disk (the Pascal port
    /// loads them that way), so display text is produced by decoding the bytes as
    /// UTF-8 with replacement for invalid sequences -- the same thing LCL does when
    /// handed a raw byte string as a Caption. Journal text is built by the client
    /// reader from the low byte of each UTF-16 char, so it is Latin-1-shaped and can
    /// contain bytes that are not valid UTF-8; such bytes display as U+FFFD here
    /// exactly as they did in the Pascal build. That inherited gap is recorded in
    /// PORTING.md.
    /// </summary>
    public static class Latin1
    {
        /// <summary>The largest char a byte string may contain.</summary>
        public const int MaxValue = 0xFF;

        /// <summary>Every byte as its own char. Never fails.</summary>
        public static string FromBytes(ReadOnlySpan<byte> bytes)
        {
            if (bytes.Length == 0)
            {
                return string.Empty;
            }

            char[] chars = new char[bytes.Length];
            for (int i = 0; i < bytes.Length; i++)
            {
                chars[i] = (char)bytes[i];
            }

            return new string(chars);
        }

        public static string FromBytes(byte[] bytes, int offset, int count)
        {
            if (bytes == null)
            {
                throw new ArgumentNullException(nameof(bytes));
            }

            return FromBytes(new ReadOnlySpan<byte>(bytes, offset, count));
        }

        /// <summary>
        /// A byte buffer read as a C string: up to the first NUL. This is how the
        /// client's fixed-size name and text fields are read.
        /// </summary>
        public static string FromZString(ReadOnlySpan<byte> bytes)
        {
            int length = bytes.IndexOf((byte)0);
            return FromBytes(length < 0 ? bytes : bytes.Slice(0, length));
        }

        /// <summary>Each char as one byte. Throws if the string is not a byte string.</summary>
        public static byte[] ToBytes(string text)
        {
            if (text == null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            byte[] bytes = new byte[text.Length];
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c > MaxValue)
                {
                    throw new ArgumentException(
                        "Not a byte string: char U+" + ((int)c).ToString("X4") +
                        " at index " + i + ". Decode at the boundary with FromUtf8Text.",
                        nameof(text));
                }

                bytes[i] = (byte)c;
            }

            return bytes;
        }

        /// <summary>
        /// Writes each char as one byte without allocating. Returns the count written
        /// (always <c>text.Length</c>). Throws if the destination is too small or the
        /// string is not a byte string.
        /// </summary>
        public static int ToBytes(string text, Span<byte> destination)
        {
            if (text == null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            if (destination.Length < text.Length)
            {
                throw new ArgumentException("Destination is shorter than the text.", nameof(destination));
            }

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c > MaxValue)
                {
                    throw new ArgumentException(
                        "Not a byte string: char U+" + ((int)c).ToString("X4") + " at index " + i + ".",
                        nameof(text));
                }

                destination[i] = (byte)c;
            }

            return text.Length;
        }

        /// <summary><c>Char(byte)</c>: the one-char string for a byte value.</summary>
        public static string FromByte(byte value)
        {
            return ((char)value).ToString();
        }

        /// <summary><c>Ord(s[i])</c> widened for C# indexing.</summary>
        public static byte ByteAt(string text, int index)
        {
            char c = text[index];
            if (c > MaxValue)
            {
                throw new ArgumentException(
                    "Not a byte string: char U+" + ((int)c).ToString("X4") + " at index " + index + ".",
                    nameof(text));
            }

            return (byte)c;
        }

        public static bool IsRepresentable(string text)
        {
            if (text == null)
            {
                return true;
            }

            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] > MaxValue)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Pascal's <c>UpperCase</c> for AnsiString: ASCII a-z only, length preserved.
        /// .NET's culture-aware casing must not be used on byte strings -- it can
        /// change length and it maps non-ASCII letters the Pascal code never touched.
        /// </summary>
        public static string AsciiUpper(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return text ?? string.Empty;
            }

            char[] chars = null;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c >= 'a' && c <= 'z')
                {
                    chars ??= text.ToCharArray();
                    chars[i] = (char)(c - ('a' - 'A'));
                }
            }

            return chars == null ? text : new string(chars);
        }

        public static string AsciiLower(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return text ?? string.Empty;
            }

            char[] chars = null;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c >= 'A' && c <= 'Z')
                {
                    chars ??= text.ToCharArray();
                    chars[i] = (char)(c + ('a' - 'A'));
                }
            }

            return chars == null ? text : new string(chars);
        }

        /// <summary>
        /// The counterpart of FPC's <c>SameText</c> on byte strings: ASCII case folding,
        /// ordinal comparison, length-sensitive.
        /// </summary>
        public static bool AsciiEqualsIgnoreCase(string left, string right)
        {
            if (ReferenceEquals(left, right))
            {
                return true;
            }

            if (left == null || right == null || left.Length != right.Length)
            {
                return false;
            }

            for (int i = 0; i < left.Length; i++)
            {
                char a = left[i];
                char b = right[i];
                if (a >= 'A' && a <= 'Z')
                {
                    a = (char)(a + ('a' - 'A'));
                }

                if (b >= 'A' && b <= 'Z')
                {
                    b = (char)(b + ('a' - 'A'));
                }

                if (a != b)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Ordinal comparison of two strings as byte sequences (<c>CompareStr</c>).</summary>
        public static int CompareOrdinal(string left, string right)
        {
            return string.CompareOrdinal(left, right);
        }

        /// <summary>
        /// Entry boundary: UTF-8 text as read from a script file, or typed into the
        /// editor, becomes a byte string holding those UTF-8 bytes.
        /// </summary>
        public static string FromUtf8Text(string text)
        {
            if (text == null)
            {
                return string.Empty;
            }

            return FromBytes(System.Text.Encoding.UTF8.GetBytes(text));
        }

        /// <summary>
        /// Exit boundary: a byte string becomes text a WinForms control can show.
        /// Decodes as UTF-8, replacing invalid sequences (see the class remarks).
        /// </summary>
        public static string ToDisplayText(string text)
        {
            if (text == null)
            {
                return string.Empty;
            }

            return System.Text.Encoding.UTF8.GetString(ToBytes(text));
        }

        /// <summary>Debug-only guard for a value that must already be a byte string.</summary>
        [System.Diagnostics.Conditional("DEBUG")]
        public static void AssertRepresentable(string text, string what)
        {
            if (!IsRepresentable(text))
            {
                throw new InvalidOperationException(
                    "Not a byte string" + (what == null ? "" : " (" + what + ")") +
                    ": a char above U+00FF reached the scripting layer.");
            }
        }
    }
}
