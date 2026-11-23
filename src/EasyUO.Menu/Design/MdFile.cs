// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using EasyUO.Common.Text;

namespace EasyUO.Menu.Design
{
    /// <summary>A line of a loaded file that saving over it would delete.</summary>
    public sealed class MdForeignLine
    {
        public MdForeignLine(int lineNo, string text)
        {
            LineNo = lineNo;
            Text = text;
        }

        /// <summary>1-based.</summary>
        public int LineNo { get; }

        /// <summary>The line as the file has it, trimmed.</summary>
        public string Text { get; }

        /// <summary><c>line n: text</c>, the messages list's wording.</summary>
        public override string ToString()
        {
            return "line " + LineNo + ": " + Text;
        }
    }

    /// <summary>
    /// The MENU Designer's files (a port of the Pascal <c>mdfile.pas</c>; docs/menu-designer.md,
    /// section 4). There is one format, a plain .euo script, read and written as EasyUO
    /// Reforged's editor does so that a designer file opens there unchanged:
    ///
    /// - reading: valid UTF-8 as it is, anything else read as CP1252;
    /// - writing: UTF-8 without a BOM, CRLF after every line including the last, no trailing
    ///   spaces.
    ///
    /// Saving over a file the designer did not write would lose what the designer does not read:
    /// its other commands and the MENU lines the importer left out. <see cref="ForeignLines"/>
    /// names them before the overwrite.
    /// </summary>
    public static class MdFile
    {
        private static readonly char[] Cp1252High =
        {
            '\u20AC', '\u0081', '\u201A', '\u0192', '\u201E', '\u2026', '\u2020', '\u2021',
            '\u02C6', '\u2030', '\u0160', '\u2039', '\u0152', '\u008D', '\u017D', '\u008F',
            '\u0090', '\u2018', '\u2019', '\u201C', '\u201D', '\u2022', '\u2013', '\u2014',
            '\u02DC', '\u2122', '\u0161', '\u203A', '\u0153', '\u009D', '\u017E', '\u0178',
        };

        /// <summary>Reads a script file as the editor does, one string per line.</summary>
        public static void LoadScript(string fileName, List<string> lines)
        {
            string text = ReadScriptText(fileName);
            SplitLines(text, lines);
        }

        /// <summary>The file's text: valid UTF-8, else CP1252, both as Unicode.</summary>
        public static string ReadScriptText(string fileName)
        {
            byte[] bytes = File.ReadAllBytes(fileName);

            try
            {
                return new UTF8Encoding(false, true).GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                return DecodeCp1252(bytes);
            }
        }

        /// <summary>
        /// Writes lines as the editor does: UTF-8 without a BOM, CRLF after every line, no
        /// trailing spaces.
        /// </summary>
        public static void SaveScript(string fileName, IReadOnlyList<string> lines)
        {
            StringBuilder text = new StringBuilder();

            for (int i = 0; i < lines.Count; i++)
            {
                text.Append(RightTrim(lines[i])).Append("\r\n");
            }

            File.WriteAllBytes(fileName, new UTF8Encoding(false).GetBytes(text.ToString()));
        }

        /// <summary>
        /// The loaded text's lines that are neither MENU lines, nor blank or comments, nor the
        /// designer's own layout (header, sub, return) for the forms <paramref name="document"/>
        /// holds: what saving over the file would delete.
        /// </summary>
        public static List<MdForeignLine> ForeignLines(
            IReadOnlyList<string> lines, MdDocument document)
        {
            List<string> header = new List<string>();
            MdGenerator.HeaderLines(document, header);

            for (int i = 0; i < document.FormCount; i++)
            {
                header.Add("sub " + MdGenerator.SubName(document.Form(i)));
                header.Add("return");
            }

            HashSet<string> layout = new HashSet<string>(StringComparer.Ordinal);
            MdLineReader headerReader = new MdLineReader(header);

            while (headerReader.Next())
            {
                if (headerReader.Words.Count > 0 && !headerReader.IsMenu)
                {
                    layout.Add(Normal(headerReader.Words));
                }
            }

            List<MdForeignLine> result = new List<MdForeignLine>();
            MdLineReader reader = new MdLineReader(lines);

            while (reader.Next())
            {
                if (reader.Words.Count == 0 || reader.IsMenu)
                {
                    continue;
                }

                if (layout.Contains(Normal(reader.Words)))
                {
                    continue;
                }

                result.Add(new MdForeignLine(
                    reader.LineNo, lines[reader.LineNo - 1].Trim()));
            }

            return result;
        }

        private static string Normal(List<string> words)
        {
            StringBuilder result = new StringBuilder();

            for (int i = 0; i < words.Count; i++)
            {
                result.Append(Latin1.AsciiLower(words[i])).Append(' ');
            }

            return result.ToString().Trim();
        }

        private static void SplitLines(string text, List<string> lines)
        {
            lines.Clear();

            string[] parts = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            int count = parts.Length;

            if (count > 0 && parts[count - 1].Length == 0)
            {
                count--;   // a final line break does not make an empty line
            }

            for (int i = 0; i < count; i++)
            {
                lines.Add(parts[i]);
            }
        }

        private static string DecodeCp1252(byte[] bytes)
        {
            StringBuilder result = new StringBuilder(bytes.Length);

            for (int i = 0; i < bytes.Length; i++)
            {
                int value = bytes[i];

                if (value >= 0x80 && value <= 0x9F)
                {
                    result.Append(Cp1252High[value - 0x80]);
                }
                else
                {
                    result.Append((char)value);
                }
            }

            return result.ToString();
        }

        private static string RightTrim(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            int end = text.Length;

            while (end > 0 && text[end - 1] <= ' ')
            {
                end--;
            }

            return end == text.Length ? text : text.Substring(0, end);
        }
    }
}
