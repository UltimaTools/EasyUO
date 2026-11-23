// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.IO;

namespace EasyUO.Parser.Menu
{
    /// <summary>Which MENU logic a script runs under.</summary>
    public enum MenuLogic
    {
        /// <summary>EasyUO 1.5's MENU implementation.</summary>
        Menu15,

        /// <summary>EasyUO 1.6's, with the extra sub-commands.</summary>
        Menu16,
    }

    /// <summary>
    /// The file a CALL line would load, or the empty string when there is none -- supplied by the
    /// interpreter, which knows how CALL resolves a name.
    /// </summary>
    public delegate string MenuCallResolver(string name);

    /// <summary>What the script's own "menu reforge" lines asked for.</summary>
    public struct MenuSettings
    {
        /// <summary>A "menu reforge mode" line with a valid value was found.</summary>
        public bool ModeSet;

        public MenuLogic Mode;

        /// <summary>"menu reforge includecall" with a true value; default false.</summary>
        public bool IncludeCall;
    }

    /// <summary>
    /// Port of <c>parser/EuoMenuSelect.pas</c> (a port addition): which MENU logic a script runs
    /// under. The choice is made once, from the script's text, before the run starts:
    ///
    ///   1. "menu reforge mode 1.5" or "menu reforge mode 1.6" in the main script decides.
    ///   2. Otherwise a line "menu &lt;sub&gt;" with one of the nine sub-commands only 1.6 has
    ///      selects 1.6. Only the main script is read, unless it contains "menu reforge includecall
    ///      #true"; then the files it CALLs by a literal name are read too, and the files they
    ///      call, each once.
    ///   3. Otherwise 1.5.
    ///
    /// Lines are split exactly as the interpreter splits them: on spaces and tabs, and a word that
    /// starts with ';' ends the line. Nothing here touches a variable or runs anything, so a value
    /// or a CALL name that only a variable can supply is not seen -- that is by design, and it is
    /// why a 1.6 line under an automatically chosen 1.5 gets a notice at run time rather than a
    /// silent failure.
    /// </summary>
    public static class MenuSelect
    {
        /// <summary>A runaway include chain stops here; real scripts call a handful of files.</summary>
        public const int MaxCallFiles = 256;

        /// <summary>The text shown for each logic, as the reforge line names them.</summary>
        public static readonly string[] LogicName = { "1.5", "1.6" };

        /// <summary>The sub-commands only 1.6 has.</summary>
        private static readonly string[] Menu16Only =
        {
            "FORM", "PANEL", "RADIO", "GETPROP", "SETPROP", "GETDEF", "SETDEF", "PUSHDEF", "POPDEF",
        };

        /// <summary>
        /// The interpreter's Parameterize rules, kept identical so the scan sees the same words the
        /// interpreter will run: split on spaces and tabs, and a word starting with ';' ends the
        /// line. A ';' inside a word is just a character.
        /// </summary>
        public static void SplitScriptLine(string line, List<string> words)
        {
            string text = (line ?? string.Empty).Trim() + " ";
            text = text.Replace('\t', ' ');

            words.Clear();
            while (true)
            {
                int at = text.IndexOf(' ');
                if (at < 0)
                {
                    break;
                }

                string word = text.Substring(0, at);
                text = text.Substring(at + 1);

                if (word.Length == 0)
                {
                    continue;
                }

                if (word[0] == ';')
                {
                    break;
                }

                words.Add(word);
            }
        }

        /// <summary>Is this (already upper-cased) sub-command one that only 1.6 has?</summary>
        public static bool IsMenu16Only(string subCommand)
        {
            for (int i = 0; i < Menu16Only.Length; i++)
            {
                if (subCommand == Menu16Only[i])
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Reads the script's "menu reforge" settings. For each setting the first line with a valid
        /// value wins; a value written as a variable cannot be read before the run and counts as
        /// invalid.
        /// </summary>
        public static void ReadMenuSettings(IReadOnlyList<string> lines, out MenuSettings settings)
        {
            settings.ModeSet = false;
            settings.Mode = MenuLogic.Menu15;
            settings.IncludeCall = false;

            bool callSet = false;
            List<string> words = new List<string>();

            for (int i = 0; i < lines.Count; i++)
            {
                SplitScriptLine(lines[i], words);
                if (words.Count < 4)
                {
                    continue;
                }

                if (AsciiUpper(words[0]) != "MENU" || AsciiUpper(words[1]) != "REFORGE")
                {
                    continue;
                }

                string key = AsciiUpper(words[2]);
                string value = AsciiUpper(words[3]);

                if (key == "MODE" && !settings.ModeSet)
                {
                    if (value == "1.5")
                    {
                        settings.ModeSet = true;
                        settings.Mode = MenuLogic.Menu15;
                    }
                    else if (value == "1.6")
                    {
                        settings.ModeSet = true;
                        settings.Mode = MenuLogic.Menu16;
                    }
                }
                else if (key == "INCLUDECALL" && !callSet)
                {
                    if (value == "#TRUE" || value == "TRUE" || value == "1" || value == "-1")
                    {
                        callSet = true;
                        settings.IncludeCall = true;
                    }
                    else if (value == "#FALSE" || value == "FALSE" || value == "0")
                    {
                        callSet = true;
                    }
                }
            }
        }

        /// <summary>Does this text use one of the sub-commands only 1.6 has, in real code?</summary>
        public static bool UsesMenu16(IReadOnlyList<string> lines)
        {
            List<string> words = new List<string>();

            for (int i = 0; i < lines.Count; i++)
            {
                SplitScriptLine(lines[i], words);
                if (words.Count < 2)
                {
                    continue;
                }

                if (AsciiUpper(words[0]) != "MENU")
                {
                    continue;
                }

                if (IsMenu16Only(AsciiUpper(words[1])))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The file names CALL lines give literally. A name taken from a variable, or glued together
        /// with the ',' or '.' operators, is only known at run time and is skipped.
        /// </summary>
        private static void AddCallNames(IReadOnlyList<string> lines, List<string> names)
        {
            List<string> words = new List<string>();

            for (int i = 0; i < lines.Count; i++)
            {
                SplitScriptLine(lines[i], words);
                if (words.Count < 2)
                {
                    continue;
                }

                if (AsciiUpper(words[0]) != "CALL")
                {
                    continue;
                }

                char first = words[1][0];
                if (first == '%' || first == '!' || first == '#' || first == '*')
                {
                    continue;
                }

                if (words.Count > 2 && (words[2] == "," || words[2] == "."))
                {
                    continue;
                }

                names.Add(words[1]);
            }
        }

        /// <summary>
        /// Files reached by CALL, breadth first, each read once (a call cycle cannot loop). An
        /// unreadable file is skipped: CALL itself will deal with it at run time.
        /// </summary>
        private static bool CalledFilesUseMenu16(
            IReadOnlyList<string> main, MenuCallResolver resolve)
        {
            List<string> pending = new List<string>();
            List<string> seen = new List<string>();

            AddCallNames(main, pending);

            while (pending.Count > 0 && seen.Count < MaxCallFiles)
            {
                string path = resolve(pending[0]);
                pending.RemoveAt(0);

                if (string.IsNullOrEmpty(path))
                {
                    continue;
                }

                string key = AsciiUpper(path);
                if (seen.Contains(key))
                {
                    continue;
                }

                seen.Add(key);

                string[] lines;
                try
                {
                    lines = File.ReadAllLines(path);
                }
                catch (Exception)
                {
                    continue;
                }

                if (UsesMenu16(lines))
                {
                    return true;
                }

                AddCallNames(lines, pending);
            }

            return false;
        }

        /// <summary>
        /// The logic the script runs under. <paramref name="forced"/> says whether a "menu reforge
        /// mode" line chose it, rather than the scan.
        /// </summary>
        public static MenuLogic Choose(
            IReadOnlyList<string> main, MenuCallResolver resolve, out bool forced)
        {
            MenuSettings settings;
            ReadMenuSettings(main, out settings);

            forced = settings.ModeSet;
            if (forced)
            {
                return settings.Mode;
            }

            if (UsesMenu16(main))
            {
                return MenuLogic.Menu16;
            }

            if (settings.IncludeCall && resolve != null && CalledFilesUseMenu16(main, resolve))
            {
                return MenuLogic.Menu16;
            }

            return MenuLogic.Menu15;
        }

        /// <summary>
        /// ASCII upper-casing, as the interpreter compares commands: only a-z change, so a Latin-1
        /// character in a word keeps its identity.
        /// </summary>
        private static string AsciiUpper(string text)
        {
            char[] characters = text.ToCharArray();
            for (int i = 0; i < characters.Length; i++)
            {
                if (characters[i] >= 'a' && characters[i] <= 'z')
                {
                    characters[i] = (char)(characters[i] - 32);
                }
            }

            return new string(characters);
        }
    }
}
