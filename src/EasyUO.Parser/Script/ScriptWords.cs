// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System.Collections.Generic;
using EasyUO.Common.Text;
using EasyUO.Parser.Text;

namespace EasyUO.Parser.Script
{
    /// <summary>
    /// Port of <c>parser/EuoScriptWords.pas</c> (a port addition): how one script line becomes
    /// words, moved out of the interpreter so that the MENU designer reads a line exactly as the
    /// interpreter does, from the same code rather than a copy.
    ///
    /// Splitting a line into words stays in the interpreter's <c>Parameterize</c> and its twin
    /// <c>SplitScriptLine</c>; these are the steps between the split and the token list:
    ///
    ///   - <see cref="JoinContinuation"/>: a line with the <c>+</c> continuation lines that follow
    ///     it, each trimmed and appended without its <c>+</c> (and without a space).
    ///   - <see cref="GlueWords"/>: the two operator passes. The <c>.</c> glue runs right to left in
    ///     the same loop as variable substitution, and the two cannot be separated: "%list . %i"
    ///     substitutes %i, glues it onto "%list", and only then substitutes the glued "%list3". So
    ///     substitution is a hook, called for each word <see cref="IsVar"/> accepts at the moment
    ///     the interpreter substituted it; a null hook substitutes nothing. Keeping the first
    ///     argument leaves word 1 alone, as SET and FOR need for the variable they assign. The
    ///     <c>,</c> glue runs afterwards, on the substituted words.
    ///   - <see cref="WordsToParList"/>: appends the words to a <see cref="ParList"/> as the
    ///     interpreter fills it, with the numeric conversions the command handlers read.
    /// </summary>
    public static class ScriptWords
    {
        /// <summary>Substitutes one variable word, as the interpreter's own lookup does.</summary>
        public delegate string Subst(string word);

        /// <summary>
        /// Is this word a variable reference: one of <c>! % * #</c> followed by letters, digits or
        /// underscores? A lone sigil is not, and neither is a sigil anywhere but first.
        /// </summary>
        public static bool IsVar(string word)
        {
            if (word == null || word.Length < 2)
            {
                return false;
            }

            char first = word[0];
            if (first != '!' && first != '%' && first != '*' && first != '#')
            {
                return false;
            }

            for (int i = 1; i < word.Length; i++)
            {
                char c = word[i];
                bool allowed = (c >= '0' && c <= '9')
                    || (c >= 'A' && c <= 'Z')
                    || (c >= 'a' && c <= 'z')
                    || c == '_';

                if (!allowed)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// The line at <paramref name="index"/> with its continuation lines, trimmed and joined.
        /// <paramref name="index"/> is the line on entry and the first line not joined on exit (the
        /// interpreter's <c>NextLine</c>).
        /// </summary>
        public static string JoinContinuation(IReadOnlyList<string> lines, ref int index)
        {
            string result = (lines[index] ?? string.Empty).Trim();

            while (true)
            {
                index++;
                if (index >= lines.Count)
                {
                    break;
                }

                string next = (lines[index] ?? string.Empty).Trim();
                if (next.Length == 0 || next[0] != '+')
                {
                    break;
                }

                result += next.Substring(1);
            }

            return result;
        }

        /// <summary>
        /// The interpreter's two operator passes over the words of one line: <c>.</c> (right to
        /// left, with substitution) then <c>,</c> (on the substituted words).
        /// </summary>
        public static void GlueWords(List<string> words, Subst subst, bool keepFirstArg)
        {
            for (int i = words.Count - 1; i >= 0; i--)
            {
                if (words[i] == ".")
                {
                    if (i < words.Count - 1 && i > 0)
                    {
                        words[i - 1] = words[i - 1] + words[i + 1];
                        words.RemoveAt(i);
                        words.RemoveAt(i);
                        continue;
                    }
                }

                if (IsVar(words[i]))
                {
                    // Word 1 is the first argument, which SET and FOR assign to rather than read.
                    if (i == 1 && keepFirstArg)
                    {
                        continue;
                    }

                    if (subst != null)
                    {
                        words[i] = subst(words[i]);
                    }
                }
            }

            for (int i = words.Count - 2; i >= 1; i--)
            {
                if (words[i] == ",")
                {
                    words[i - 1] = words[i - 1] + words[i + 1];
                    words.RemoveAt(i);
                    words.RemoveAt(i);
                }
            }
        }

        /// <summary>
        /// Appends the words to <paramref name="tokens"/> as the interpreter's ParseLine fills it:
        /// the text, its upper-cased form, and both numeric conversions.
        /// </summary>
        public static void WordsToParList(IReadOnlyList<string> words, ParList tokens)
        {
            for (int i = 0; i < words.Count; i++)
            {
                tokens.AddNew();

                Par token = tokens.Last;
                token.Str = words[i];
                token.StrU = Latin1.AsciiUpper(words[i]);
                token.Int = EuoConversion.SToI64Def(words[i], 0, out bool converted);
                token.IntValid = converted;
                token.CardValid = converted && token.Int >= 0;
            }
        }
    }
}
