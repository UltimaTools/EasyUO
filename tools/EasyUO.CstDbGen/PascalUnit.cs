// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace EasyUO.CstDbGen
{
    /// <summary>
    /// Just enough reading of a Pascal unit to lift its data tables out.
    ///
    /// The unit's data section is rigidly shaped, which is the point: every table is
    /// <c>Name : array[0..High] of TRecord = ( rows );</c> with one row per line, so the tables
    /// can be sliced out by their declaration and the rows read by the field names they were
    /// written with. That is deliberately not a Pascal parser -- it understands exactly the
    /// grammar of four table kinds and throws when the source stops looking like them, which is
    /// what makes a silent mis-read impossible.
    /// </summary>
    internal static class PascalUnit
    {
        /// <summary>Reads a unit, normalising line endings so slicing works on any checkout.</summary>
        public static string Read(string path)
        {
            if (!File.Exists(path))
            {
                throw new FileNotFoundException("Pascal source not found: " + path, path);
            }

            return File.ReadAllText(path, Encoding.Latin1).Replace("\r\n", "\n").Replace('\r', '\n');
        }

        /// <summary>
        /// The rows of <c>name : array[0..high] of recordType = ( ... );</c>, and the declared
        /// high bound so the caller can check that every row was found.
        /// </summary>
        public static string TableBody(string unitText, string name, string recordType, out int declaredHigh)
        {
            string pattern =
                @"\b" + Regex.Escape(name) + @"\s*:\s*array\s*\[\s*0\s*\.\.\s*(\d+)\s*\]\s*of\s+" +
                Regex.Escape(recordType) + @"\s*=\s*\(([\s\S]*?)\n\s*\);";

            Match match = Regex.Match(unitText, pattern);
            if (!match.Success)
            {
                throw new InvalidDataException(
                    "no table '" + name + " : array[0..n] of " + recordType + "' in the source");
            }

            declaredHigh = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            return match.Groups[2].Value;
        }

        /// <summary>The body of <c>typeName = ( ... );</c>, for the constant-name enumeration.</summary>
        public static string TypeBody(string unitText, string typeName)
        {
            Match match = Regex.Match(
                unitText,
                @"\b" + Regex.Escape(typeName) + @"\s*=\s*\(([\s\S]*?)\n\s*\);");

            if (!match.Success)
            {
                throw new InvalidDataException("no type '" + typeName + " = ( ... );' in the source");
            }

            return match.Groups[1].Value;
        }

        /// <summary>
        /// Every <c>prefixNN : array[0..high] of recordType = ( ... );</c> in the source, in the
        /// order it appears. The milestone deltas are named that way (SysVarMS0..SysVarMS140).
        /// </summary>
        public static List<NumberedTable> NumberedTables(string unitText, string prefix, string recordType)
        {
            MatchCollection matches = Regex.Matches(
                unitText,
                @"\b" + Regex.Escape(prefix) + @"(\d+)\s*:\s*array\s*\[\s*0\s*\.\.\s*(\d+)\s*\]\s*of\s+" +
                Regex.Escape(recordType) + @"\s*=\s*\(([\s\S]*?)\n\s*\);");

            List<NumberedTable> tables = new List<NumberedTable>();
            foreach (Match match in matches)
            {
                tables.Add(new NumberedTable(
                    prefix + match.Groups[1].Value,
                    int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture),
                    match.Groups[3].Value));
            }

            return tables;
        }

        /// <summary>
        /// The substring of <paramref name="text"/> that follows the first
        /// <paramref name="marker"/>, or null when the marker is absent.
        /// </summary>
        public static string After(string text, string marker)
        {
            int at = text.IndexOf(marker, StringComparison.Ordinal);
            return at < 0 ? null : text.Substring(at + marker.Length);
        }

        /// <summary>The contents of every Pascal string literal in <paramref name="text"/>, joined.</summary>
        public static string ConcatenatedLiterals(string text)
        {
            StringBuilder joined = new StringBuilder();
            foreach (Match literal in Regex.Matches(text, "'([^']*)'"))
            {
                joined.Append(literal.Groups[1].Value);
            }

            return joined.ToString();
        }

        /// <summary>A Pascal cardinal literal: <c>$005A74B0</c> hex or plain decimal.</summary>
        public static uint Cardinal(string token)
        {
            token = token.Trim();
            if (token.StartsWith("$", StringComparison.Ordinal))
            {
                return uint.Parse(token.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            }

            return uint.Parse(token, NumberStyles.Integer, CultureInfo.InvariantCulture);
        }

        /// <summary>A Pascal integer literal, which the scanner offsets are (they go negative).</summary>
        public static int Integer(string token)
        {
            token = token.Trim();
            if (token.StartsWith("$", StringComparison.Ordinal))
            {
                return unchecked((int)uint.Parse(token.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
            }

            return int.Parse(token, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        }

        /// <summary>The value of <c>FieldName: value</c> inside one record row, or null.</summary>
        public static string Field(string row, string fieldName)
        {
            Match match = Regex.Match(
                row,
                @"\b" + Regex.Escape(fieldName) + @"\s*:\s*([^;)]+)");

            return match.Success ? match.Groups[1].Value.Trim() : null;
        }

        /// <summary>
        /// Requires <paramref name="fieldName"/> to be present, and fails loudly with the table
        /// and row it was missing from so a source change is obvious instead of silent.
        /// </summary>
        public static string RequiredField(string row, string fieldName, string tableName)
        {
            string value = Field(row, fieldName);
            if (value == null)
            {
                throw new InvalidDataException(
                    "table " + tableName + ": row has no '" + fieldName + "' field: " + row.Trim());
            }

            return value;
        }
    }

    /// <summary>One <c>SysVarXXX : array[0..high] of TRecord</c> table.</summary>
    internal sealed class NumberedTable
    {
        public NumberedTable(string name, int declaredHigh, string body)
        {
            Name = name;
            DeclaredHigh = declaredHigh;
            Body = body;
        }

        public string Name { get; }

        public int DeclaredHigh { get; }

        public string Body { get; }
    }
}
