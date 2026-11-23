// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Text;

namespace EasyUO.Parser.Sql
{
    /// <summary>
    /// Port of the variable-rewriting half of <c>parser/EuoSql.pas</c>: every EasyUO variable
    /// that starts a word becomes a numbered SQLite parameter, and the names are returned in
    /// parameter order so the caller can bind them.
    ///
    /// The scan is deliberately textual rather than a SQL parser. It copies quoted runs
    /// (<c>'...'</c>, <c>"..."</c>, <c>`...`</c>, <c>[...]</c>), <c>--</c> line comments and
    /// <c>/* */</c> block comments unchanged, so <c>LIKE '%dog%'</c> stays a literal pattern and a
    /// commented-out variable is not bound. A sigil only starts a variable when it is at the
    /// start of a word: <c>a%b</c> is arithmetic, <c>-%z</c> is a variable.
    ///
    /// The same variable used twice is two parameters, because the two occurrences are two
    /// places in the statement. That is the original's rule, not a sharing optimisation.
    /// </summary>
    public static class SqlRewriteVars
    {
        /// <summary>
        /// Rewrites <paramref name="statement"/>, adding each variable's original spelling to
        /// <paramref name="names"/> in the order its <c>?N</c> appears.
        /// </summary>
        public static string Rewrite(string statement, IList<string> names)
        {
            names.Clear();

            string text = statement ?? string.Empty;
            StringBuilder result = new StringBuilder(text.Length);

            int length = text.Length;
            int start = 0;
            int i = 0;

            while (i < length)
            {
                char current = text[i];

                if (current == '\'' || current == '"' || current == '`' || current == '[')
                {
                    i = SkipQuoted(text, i);
                    continue;
                }

                if (current == '-')
                {
                    if (i + 1 < length && text[i + 1] == '-')
                    {
                        while (i < length && text[i] != '\n' && text[i] != '\r')
                        {
                            i++;
                        }
                    }
                    else
                    {
                        i++;
                    }

                    continue;
                }

                if (current == '/')
                {
                    if (i + 1 < length && text[i + 1] == '*')
                    {
                        int end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                        i = end < 0 ? length : end + 2;
                    }
                    else
                    {
                        i++;
                    }

                    continue;
                }

                if (current == '%' || current == '!' || current == '#' || current == '*')
                {
                    bool startsWord = i == 0 || !IsNameChar(text[i - 1]);
                    if (startsWord && i + 1 < length && IsNameChar(text[i + 1]))
                    {
                        int end = i + 1;
                        while (end < length && IsNameChar(text[end]))
                        {
                            end++;
                        }

                        names.Add(text.Substring(i, end - i));

                        result.Append(text, start, i - start);
                        result.Append('?');
                        result.Append(names.Count);

                        i = end;
                        start = end;
                        continue;
                    }
                }

                i++;
            }

            result.Append(text, start, length - start);
            return result.ToString();
        }

        /// <summary>
        /// The index just past a quoted run starting at <paramref name="start"/>. A doubled
        /// closing quote is an escaped one (SQL's <c>''</c> convention), except inside
        /// <c>[...]</c>, which has no escape. An unterminated run ends at the end of the text.
        /// </summary>
        private static int SkipQuoted(string text, int start)
        {
            char close = text[start] == '[' ? ']' : text[start];
            int i = start + 1;

            while (i < text.Length)
            {
                if (text[i] != close)
                {
                    i++;
                    continue;
                }

                if (close != ']' && i + 1 < text.Length && text[i + 1] == close)
                {
                    i += 2;
                    continue;
                }

                return i + 1;
            }

            return text.Length;
        }

        private static bool IsNameChar(char value)
        {
            return (value >= '0' && value <= '9')
                || (value >= 'A' && value <= 'Z')
                || (value >= 'a' && value <= 'z')
                || value == '_';
        }
    }
}
