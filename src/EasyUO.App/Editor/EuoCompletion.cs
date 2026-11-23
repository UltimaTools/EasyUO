// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using EasyUO.Common.Syntax;
using EasyUO.Common.Text;

namespace EasyUO.App.Editor
{
    /// <summary>
    /// The editor's completion vocabulary: every command and built-in <c>#</c> variable, every
    /// user-defined <c>%</c>/<c>*</c>/<c>!</c> variable found in the current text, and the
    /// sub-command words allowed at the caret (MENU, EVENT, PATH, SQL, ...).
    ///
    /// The sub-command table is the Pascal <c>eucomplete.pas</c> table, transcribed so Ctrl+Space
    /// after "menu font " offers ALIGN/BGCOLOR/... rather than the whole language. The user
    /// variable scan is deliberately fresh on every trigger: EasyUO's variables are flat and
    /// cheap to find, and a cache would only be a way to show a name that was since deleted.
    /// </summary>
    public static class EuoCompletion
    {
        private static readonly string[] SubCommands =
        {
            "DISPLAY=OK OKCANCEL YESNO YESNOCANCEL",
            "EVENT=CONTTOP DRAG EXMSG MACRO PATHFIND PROPERTY SKILLLOCK STATBAR SYSMESSAGE",
            "EVENT SKILLLOCK *=DOWN LOCKED UP",
            "EXEVENT=DRAG DROPC DROPG DROPPD EQUIP POPUP RENAMEPET SKILLLOCK STATLOCK",
            "EXEVENT SKILLLOCK *=DOWN LOCKED UP",
            "EXEVENT STATLOCK=DEX INT STR",
            "EXEVENT STATLOCK *=DOWN LOCKED UP",
            "IGNORECONT=RESET",
            "IGNOREITEM=RESET",
            "MENU=ACTIVATE BUTTON CHECK CLEAR COMBO DELETE EDIT FONT FORM GET GETDEF GETNUM " +
                "GETPROP HIDE HIDEEUO IMAGE LIST MEMO PANEL POPDEF PUSHDEF RADIO REFORGE SET " +
                "SETDEF SETPROP SHAPE SHOW TEXT WINDOW",
            "MENU COMBO=ADD CLEAR CREATE SELECT",
            "MENU FONT=ALIGN BGCOLOR COLOR NAME SIZE STYLE TRANSPARENT",
            "MENU FONT ALIGN=CENTER LEFT RIGHT",
            "MENU GETDEF=ALIGNMENT COLOR FONTCOLOR FONTNAME FONTSIZE FONTSTYLE PARENT",
            "MENU GETPROP *=ALIGNMENT CHECKED COLOR ENABLED FONTCOLOR FONTNAME FONTSIZE " +
                "FONTSTYLE HEIGHT LEFT PARENT TEXT TOOLTIP TOP VISIBLE WIDTH",
            "MENU IMAGE=CREATE ELLIPSE FILE FLOODFILL LINE PIX PIXLINE POS RECTANGLE",
            "MENU LIST=ADD CLEAR CREATE SELECT",
            "MENU REFORGE=INCLUDECALL MODE",
            "MENU SETDEF=ALIGNMENT COLOR FONTCOLOR FONTNAME FONTSIZE FONTSTYLE PARENT",
            "MENU SETPROP *=ALIGNMENT CHECKED COLOR ENABLED FONTCOLOR FONTNAME FONTSIZE " +
                "FONTSTYLE HEIGHT LEFT PARENT TEXT TOOLTIP TOP VISIBLE WIDTH",
            "MENU WINDOW=COLOR SIZE TITLE TRANSPARENT",
            "NAMESPACE=CLEAR COPY GLOBAL LOCAL POP PUSH",
            "NAMESPACE COPY *=FROM TO",
            "NAMESPACE COPY * FROM=GLOBAL LOCAL",
            "NAMESPACE COPY * TO=GLOBAL LOCAL",
            "PATH=AVOID BLOCK CAN CHECK CLEAR FIND FROM GET GO LINK SET STEP STOP UNBLOCK WALK",
            "PATH CLEAR=ALL AVOID BLOCKS LEARNED LINKS",
            "PATH SET=ACCURACY ACCURACYZ BLOCKTIME CHECK DIFS DOORCOST DOORS HEURISTIC LEAD LOG " +
                "MARGIN MAXNODES MOBILES MODE TIMEOUT TURNCOST",
            "PATH SET DIFS=OFF ON",
            "PATH SET DOORS=ALL OFF ON",
            "PATH SET LOG=OFF",
            "PATH SET MOBILES=BLOCK IGNORE",
            "PATH SET MODE=AUTO CLIENT STEPS",
            "SQL=CLOSE DELETE EXEC LOAD OPEN QUERY ROW SAVE",
            "STR=CONCAT COUNT DEL INS JOIN LEFT LEN LOWER MID PART POS REPLACE RIGHT TRIM UPPER",
            "TILE=CNT GET INIT",
            "TILE INIT=NOOVERRIDES",
            "UOXL=NEW SWAP",
        };

        /// <summary>
        /// Fills <paramref name="candidates"/> for the caret at the end of
        /// <paramref name="lineBeforeCaret"/> and answers the prefix being completed.
        /// </summary>
        public static string Build(
            string text, string lineBeforeCaret, List<string> candidates)
        {
            candidates.Clear();
            string prefix = PrefixOf(lineBeforeCaret);
            List<string> prior = PriorWords(lineBeforeCaret, prefix);

            if (TrySubCommands(prior, prefix, candidates))
            {
                return prefix;
            }

            HashSet<string> all = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string word in EuoSyntax.CommandWords)
            {
                all.Add(word);
            }

            foreach (string word in EuoSyntax.SystemVariableWords)
            {
                all.Add(word);
            }

            AddUserVariables(text, all);

            List<string> filtered = new List<string>();
            foreach (string word in all)
            {
                if (prefix.Length == 0
                    || word.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    filtered.Add(word);
                }
            }

            filtered.Sort(StringComparer.OrdinalIgnoreCase);
            candidates.AddRange(filtered);
            return prefix;
        }

        private static bool TrySubCommands(
            List<string> prior, string prefix, List<string> candidates)
        {
            if (prior.Count == 0)
            {
                return false;
            }

            for (int i = 0; i < SubCommands.Length; i++)
            {
                int equals = SubCommands[i].IndexOf('=');
                if (equals < 0)
                {
                    continue;
                }

                List<string> key = Split(SubCommands[i].Substring(0, equals), true);
                if (key.Count != prior.Count)
                {
                    continue;
                }

                bool matches = true;
                for (int j = 0; j < key.Count; j++)
                {
                    if (key[j] != "*"
                        && !string.Equals(key[j], prior[j], StringComparison.OrdinalIgnoreCase))
                    {
                        matches = false;
                        break;
                    }
                }

                if (!matches)
                {
                    continue;
                }

                List<string> values = Split(SubCommands[i].Substring(equals + 1), false);
                bool any = false;
                for (int j = 0; j < values.Count; j++)
                {
                    if (prefix.Length == 0
                        || values[j].StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        candidates.Add(values[j]);
                        any = true;
                    }
                }

                if (any)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The identifier/sigil run at the end of the line, or empty after a space.</summary>
        private static string PrefixOf(string lineBeforeCaret)
        {
            if (string.IsNullOrEmpty(lineBeforeCaret))
            {
                return string.Empty;
            }

            int end = lineBeforeCaret.Length;
            char last = lineBeforeCaret[end - 1];
            if (last == ' ' || last == '\t' || last == ';')
            {
                return string.Empty;
            }

            int start = end;
            while (start > 0 && IsCompletionChar(lineBeforeCaret[start - 1]))
            {
                start--;
            }

            return lineBeforeCaret.Substring(start, end - start);
        }

        private static List<string> PriorWords(string lineBeforeCaret, string prefix)
        {
            string text = prefix.Length == 0
                ? lineBeforeCaret
                : lineBeforeCaret.Substring(0, lineBeforeCaret.Length - prefix.Length);

            List<string> words = Split(text, true);
            return words;
        }

        private static List<string> Split(string text, bool upper)
        {
            List<string> words = new List<string>();
            int at = 0;

            while (at < text.Length)
            {
                while (at < text.Length && (text[at] == ' ' || text[at] == '\t'))
                {
                    at++;
                }

                int start = at;
                while (at < text.Length && text[at] != ' ' && text[at] != '\t')
                {
                    at++;
                }

                if (at > start)
                {
                    string word = text.Substring(start, at - start);
                    if (word[0] == ';')
                    {
                        break;
                    }

                    words.Add(upper ? Latin1.AsciiUpper(word) : word);
                }
            }

            return words;
        }

        private static void AddUserVariables(string text, HashSet<string> words)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            int at = 0;
            while (at < text.Length)
            {
                char c = text[at];
                if (c != '%' && c != '*' && c != '!')
                {
                    at++;
                    continue;
                }

                int end = at + 1;
                while (end < text.Length && IsCompletionChar(text[end]))
                {
                    end++;
                }

                if (end > at + 1)
                {
                    words.Add(text.Substring(at, end - at));
                }

                at = end;
            }
        }

        private static bool IsCompletionChar(char value)
        {
            return (value >= 'a' && value <= 'z')
                || (value >= 'A' && value <= 'Z')
                || (value >= '0' && value <= '9')
                || value == '_'
                || value == '~'
                || value == '#'
                || value == '%'
                || value == '!'
                || value == '*';
        }
    }
}
