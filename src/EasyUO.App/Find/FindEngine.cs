// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace EasyUO.App.Find
{
    /// <summary>Where a find searches.</summary>
    public enum FindScope
    {
        Script,
        Selection,
        AllScripts,
    }

    /// <summary>The Find/Replace window's current options.</summary>
    public sealed class FindSettings
    {
        public string FindText = string.Empty;
        public string ReplaceText = string.Empty;
        public bool MatchCase;
        public bool WholeWord;
        public bool RegularExpression;
        public bool WrapAround = true;
        public bool Backwards;
        public FindScope Scope;
    }

    /// <summary>One match. <see cref="RegexMatch"/> carries the groups for a regex replacement.</summary>
    public sealed class FindMatch
    {
        public int Start;
        public int Length;
        public Match RegexMatch;
    }

    /// <summary>
    /// The searching behind the Find/Replace window, kept away from the form so it can be
    /// tested without a message loop. A literal search is a regex with <see cref="Regex.Escape"/>,
    /// which gives one path for case, whole-word and backward search; a regex search uses the
    /// user's groups for replacement.
    ///
    /// An empty match (regex <c>^</c>, <c>x*</c>) is never returned: a Find Next that stopped on
    /// one would stop on it for ever, the same reason the Pascal <c>TEuoHighlightAll</c> steps
    /// over them.
    /// </summary>
    public static class FindEngine
    {
        public const int MaxHistory = 20;

        /// <summary>Compiles the pattern and returns false with the message on a bad regex.</summary>
        public static bool Validate(FindSettings settings, out string error)
        {
            error = string.Empty;
            if (settings == null || string.IsNullOrEmpty(settings.FindText))
            {
                return true;
            }

            try
            {
                Compile(settings);
                return true;
            }
            catch (ArgumentException exception)
            {
                error = exception.Message;
                return false;
            }
        }

        /// <summary>The first match in [from, to), or the last when <paramref name="backwards"/>.</summary>
        public static bool TryFind(
            string text, int from, int to, FindSettings settings, bool backwards, out FindMatch match)
        {
            match = null;
            if (text == null || settings == null || string.IsNullOrEmpty(settings.FindText))
            {
                return false;
            }

            from = Math.Max(0, Math.Min(from, text.Length));
            to = Math.Max(0, Math.Min(to, text.Length));
            if (from > to)
            {
                return false;
            }

            Regex regex = Compile(settings);
            FindMatch last = null;
            int searchAt = from;

            // Advance one character at a time, not one match length: "aa" in "aaa" has a match
            // at both 0 and 1, and the second one must still be reachable by Find Next.
            while (searchAt <= to)
            {
                Match candidate = regex.Match(text, searchAt);
                if (!candidate.Success || candidate.Index > to)
                {
                    break;
                }

                if (candidate.Length > 0 && candidate.Index + candidate.Length <= to)
                {
                    FindMatch found = new FindMatch
                    {
                        Start = candidate.Index,
                        Length = candidate.Length,
                        RegexMatch = candidate,
                    };

                    if (!backwards)
                    {
                        match = found;
                        return true;
                    }

                    last = found;
                }

                searchAt = candidate.Index + 1;
            }

            match = last;
            return last != null;
        }

        /// <summary>How many matches [from, to) holds.</summary>
        public static int Count(string text, int from, int to, FindSettings settings)
        {
            if (text == null || settings == null || string.IsNullOrEmpty(settings.FindText))
            {
                return 0;
            }

            from = Math.Max(0, Math.Min(from, text.Length));
            to = Math.Max(0, Math.Min(to, text.Length));
            if (from > to)
            {
                return 0;
            }

            int count = 0;
            foreach (Match candidate in Compile(settings).Matches(text))
            {
                if (candidate.Length == 0)
                {
                    continue;
                }

                if (candidate.Index >= from && candidate.Index + candidate.Length <= to)
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>The text a current match becomes, expanding regex groups in regex mode.</summary>
        public static string ReplacementFor(FindSettings settings, FindMatch match)
        {
            if (settings == null)
            {
                return string.Empty;
            }

            if (settings.RegularExpression && match != null && match.RegexMatch != null)
            {
                try
                {
                    return match.RegexMatch.Result(settings.ReplaceText);
                }
                catch (ArgumentException)
                {
                    return settings.ReplaceText;
                }
            }

            return settings.ReplaceText;
        }

        /// <summary>Replaces every match in [from, to) and returns the new text.</summary>
        public static string ReplaceAll(
            string text, int from, int to, FindSettings settings, out int replaced)
        {
            replaced = 0;
            if (text == null || settings == null || string.IsNullOrEmpty(settings.FindText))
            {
                return text;
            }

            from = Math.Max(0, Math.Min(from, text.Length));
            to = Math.Max(0, Math.Min(to, text.Length));
            if (from > to)
            {
                return text;
            }

            Regex regex = Compile(settings);
            int count = 0;
            string result = regex.Replace(text, delegate(Match match)
            {
                if (match.Length == 0
                    || match.Index < from
                    || match.Index + match.Length > to)
                {
                    return match.Value;
                }

                count++;
                if (settings.RegularExpression)
                {
                    try
                    {
                        return match.Result(settings.ReplaceText);
                    }
                    catch (ArgumentException)
                    {
                        return settings.ReplaceText;
                    }
                }

                return settings.ReplaceText;
            });

            replaced = count;
            return result;
        }

        /// <summary>Adds a history entry, newest first, without duplicates and capped.</summary>
        public static void Remember(List<string> history, string value)
        {
            if (history == null || string.IsNullOrEmpty(value))
            {
                return;
            }

            int at = history.FindIndex(delegate(string item)
            {
                return string.Equals(item, value, StringComparison.Ordinal);
            });

            if (at >= 0)
            {
                history.RemoveAt(at);
            }

            history.Insert(0, value);
            if (history.Count > MaxHistory)
            {
                history.RemoveRange(MaxHistory, history.Count - MaxHistory);
            }
        }

        private static Regex Compile(FindSettings settings)
        {
            string pattern = settings.FindText;
            if (!settings.RegularExpression)
            {
                pattern = Regex.Escape(pattern);
            }

            if (settings.WholeWord)
            {
                pattern = @"\b(?:" + pattern + @")\b";
            }

            RegexOptions options = RegexOptions.Multiline | RegexOptions.CultureInvariant;
            if (!settings.MatchCase)
            {
                options |= RegexOptions.IgnoreCase;
            }

            return new Regex(pattern, options);
        }
    }
}
