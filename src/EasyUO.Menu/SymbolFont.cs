// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Text;
using EasyUO.Common.Text;

namespace EasyUO.Menu
{
    /// <summary>
    /// Port of <c>EuoMenuCommon.pas</c>'s Symbol-charset handling. A script written for Delphi
    /// EasyUO supplies a raw byte in the <c>$20..$FF</c> range expecting GDI's ANSI text path to
    /// map it straight to a Wingdings/Webdings/Symbol/Marlett glyph. Modern WinForms draws text
    /// through the Unicode APIs, where those glyphs live at the Private Use Area codepoints
    /// <c>$F020..$F0FF</c>. This maps the one to the other, and identifies the font families that
    /// need it.
    /// </summary>
    public static class SymbolFont
    {
        private static readonly string[] Names =
        {
            "WINGDING", "WEBDING", "SYMBOL", "MARLETT",
        };

        public static bool IsSymbolFontName(string fontName)
        {
            string upper = Latin1.AsciiUpper(ByteString.Trim(fontName));

            for (int i = 0; i < Names.Length; i++)
            {
                if (upper.IndexOf(Names[i], StringComparison.Ordinal) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Remaps each <c>$20..$FF</c> codepoint to <c>$F000 | codepoint</c>. A text that is valid
        /// UTF-8 is decoded first, because an editor may have saved the original raw byte as a
        /// two-byte sequence; otherwise every byte is its own Latin-1 codepoint, as the Pascal
        /// fallback did. A non-symbol font returns the text unchanged.
        /// </summary>
        public static string RemapForSymbolFont(string text, string fontName)
        {
            if (string.IsNullOrEmpty(text) || !IsSymbolFontName(fontName))
            {
                return text;
            }

            string decoded;

            try
            {
                decoded = new UTF8Encoding(false, true).GetString(Latin1.ToBytes(text));
            }
            catch (Exception)
            {
                // Not valid UTF-8: the byte string's own codepoints are the answer.
                decoded = text;
            }

            char[] characters = decoded.ToCharArray();

            for (int i = 0; i < characters.Length; i++)
            {
                int codepoint = characters[i];

                if (codepoint >= 0x20 && codepoint <= 0xFF)
                {
                    characters[i] = (char)(codepoint | 0xF000);
                }
            }

            return new string(characters);
        }
    }
}
