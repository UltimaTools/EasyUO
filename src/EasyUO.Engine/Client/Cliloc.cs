// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Globalization;
using System.Text;

namespace EasyUO.Engine.Client
{
    /// <summary>
    /// Port of <c>uo/uocommands.pas</c>'s cliloc text helpers: the client's cliloc strings carry
    /// placeholders (<c>~1_STR~</c>) and markup (<c>&lt;br&gt;</c>), and the buff bar's tooltips are
    /// built from them. Both passes are pure text, so they live on their own and are tested on
    /// their own.
    /// </summary>
    public static class Cliloc
    {
        /// <summary>A cliloc number's text, as the client's own table has it; the empty string when it has none.</summary>
        public delegate string Lookup(uint id);

        /// <summary>
        /// Fills a cliloc template's placeholders from the tab-separated arguments:
        /// <c>~2_DEX~</c> is the second argument (1-based, any name after the number), and an
        /// argument that is itself <c>#&lt;number&gt;</c> is another cliloc, looked up and expanded.
        /// A <c>~#1075000~</c> in the template is a cliloc reference too. An unterminated
        /// <c>~</c> is left as text; a placeholder with no matching argument becomes nothing at all;
        /// and a reference stops after <see cref="MaxDepth"/> nestings, which is how a cliloc that
        /// refers to itself terminates.
        /// </summary>
        public static string Expand(string template, string args, Lookup lookup, int depth = 0)
        {
            string[] arguments = SplitArguments(args);
            StringBuilder result = new StringBuilder(template.Length);

            int i = 0;
            while (i < template.Length)
            {
                if (template[i] != '~')
                {
                    result.Append(template[i]);
                    i++;
                    continue;
                }

                int end = i + 1;
                while (end < template.Length && template[end] != '~')
                {
                    end++;
                }

                if (end >= template.Length)
                {
                    result.Append(template.Substring(i));   // unterminated: leave it as text
                    break;
                }

                string token = template.Substring(i + 1, end - i - 1);
                i = end + 1;

                // ~#1075000~ : another cliloc;  ~2_DEX~ : the 2nd argument (1-based), itself maybe '#number'
                string piece = string.Empty;
                string reference = string.Empty;

                if (IsClilocReference(token))
                {
                    reference = token;
                }
                else
                {
                    int number = 0;
                    int k = 0;
                    while (k < token.Length && k < 6 && token[k] >= '0' && token[k] <= '9')
                    {
                        number = number * 10 + (token[k] - '0');
                        k++;
                    }

                    if (k > 0 && number >= 1 && number <= arguments.Length)
                    {
                        piece = arguments[number - 1];
                        if (IsClilocReference(piece))
                        {
                            reference = piece;
                            piece = string.Empty;
                        }
                    }
                }

                if (reference.Length != 0 && depth < MaxDepth && lookup != null)
                {
                    piece = Expand(
                        lookup(ParseReference(reference)), string.Empty, lookup, depth + 1);
                }

                result.Append(piece);
            }

            return result.ToString();
        }

        /// <summary>
        /// Cliloc markup to plain text: <c>&lt;br&gt;</c> becomes a space, any other tag is dropped,
        /// runs of white space collapse to one space, and the ends are trimmed. A lone <c>&lt;</c>
        /// with no <c>&gt;</c> after it is text.
        /// </summary>
        public static string ToPlain(string text)
        {
            StringBuilder stripped = new StringBuilder(text.Length);

            int i = 0;
            while (i < text.Length)
            {
                if (text[i] != '<')
                {
                    stripped.Append(text[i]);
                    i++;
                    continue;
                }

                int end = i + 1;
                while (end < text.Length && text[end] != '>')
                {
                    end++;
                }

                if (end >= text.Length)
                {
                    stripped.Append(text.Substring(i));   // a lone '<' is just text
                    break;
                }

                string tag = text.Substring(i + 1, end - i - 1).Trim().ToLowerInvariant();
                if (tag.StartsWith("br", StringComparison.Ordinal)
                    && (tag.Length == 2 || tag[2] == ' ' || tag[2] == '/'))
                {
                    stripped.Append(' ');
                }

                i = end + 1;
            }

            StringBuilder result = new StringBuilder(stripped.Length);
            foreach (char c in stripped.ToString())
            {
                if (c == '\t' || c == '\n' || c == '\r' || c == ' ')
                {
                    if (result.Length > 0 && result[result.Length - 1] != ' ')
                    {
                        result.Append(' ');
                    }
                }
                else
                {
                    result.Append(c);
                }
            }

            return result.ToString().Trim();
        }

        /// <summary>How many nested cliloc references are followed; the fifth level is text.</summary>
        private const int MaxDepth = 4;

        /// <summary>The tab-separated arguments of a cliloc's argument block.</summary>
        private static string[] SplitArguments(string args)
        {
            if (string.IsNullOrEmpty(args))
            {
                return Array.Empty<string>();
            }

            // The original appends the tail after the loop over the separators, whatever it holds.
            string[] parts = args.Split('\t');
            return parts;
        }

        /// <summary>True for <c>#</c> followed by at least one digit and nothing else.</summary>
        private static bool IsClilocReference(string text)
        {
            if (text.Length <= 1 || text[0] != '#')
            {
                return false;
            }

            for (int i = 1; i < text.Length; i++)
            {
                if (text[i] < '0' || text[i] > '9')
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// <c>Cardinal(StrToInt64Def(Copy(Ref,2,MaxInt),0))</c>: anything unreadable is 0, and the
        /// value wraps to 32 bits.
        /// </summary>
        private static uint ParseReference(string reference)
        {
            long value;
            if (!long.TryParse(
                reference.Substring(1),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out value))
            {
                value = 0;
            }

            return unchecked((uint)value);
        }
    }
}
