// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using EasyUO.Common.Text;
using EasyUO.Parser.Menu;
using EasyUO.Parser.Script;

namespace EasyUO.Menu.Design
{
    /// <summary>
    /// How the MENU Designer reads script lines and runs MENU lines (a port of the Pascal
    /// <c>mdscript.pas</c>; docs/menu-designer.md, sections 3.2 and 6). A line becomes words
    /// exactly as the interpreter makes them, with the interpreter's own code: the <c>+</c>
    /// continuation join and the <c>.</c>/<c>,</c> glue, the split, and the token list.
    ///
    /// Variables cannot be known before a script runs, with five exceptions whose value never
    /// changes: <c>#true</c> (-1), <c>#false</c> (0), <c>#spc</c> (a space), <c>#smc</c> (;) and
    /// <c>#dot</c> (.). Those are substituted where the interpreter substitutes; any other
    /// variable is reported and the line is not used.
    /// </summary>
    public sealed class MdLineReader
    {
        private readonly IReadOnlyList<string> lines;
        private int index;
        private string variable = string.Empty;

        public MdLineReader(IReadOnlyList<string> lines)
        {
            this.lines = lines;
        }

        /// <summary>1-based number of the line just read (its first line).</summary>
        public int LineNo { get; private set; }

        /// <summary>Its words, glued, constants substituted.</summary>
        public List<string> Words { get; } = new List<string>();

        /// <summary>The first other variable on it, empty if none.</summary>
        public string Variable { get; private set; } = string.Empty;

        /// <summary>The next line, with its continuation lines; false at the end of the text.</summary>
        public bool Next()
        {
            if (index >= lines.Count)
            {
                return false;
            }

            LineNo = index + 1;
            int at = index;
            string line = ScriptWords.JoinContinuation(lines, ref at);
            index = at;

            Words.Clear();
            MenuSelect.SplitScriptLine(line, Words);
            variable = string.Empty;

            if (Words.Count > 0)
            {
                string command = Latin1.AsciiUpper(Words[0]);
                ScriptWords.GlueWords(
                    Words, Substitute, command == "SET" || command == "FOR");
            }

            Variable = variable;
            return true;
        }

        public bool IsMenu
        {
            get { return Words.Count > 0 && Latin1.AsciiLower(Words[0]) == "menu"; }
        }

        /// <summary>The MENU sub-command, upper-case.</summary>
        public string Sub
        {
            get { return Latin1.AsciiUpper(Word(1)); }
        }

        public string Word(int at)
        {
            return at >= 0 && at < Words.Count ? Words[at] : string.Empty;
        }

        public void ToParList(ParList tokens)
        {
            tokens.Clear();
            ScriptWords.WordsToParList(Words, tokens);
        }

        private string Substitute(string word)
        {
            if (TryConstantValue(word, out string value))
            {
                return value;
            }

            if (variable.Length == 0)
            {
                variable = word;
            }

            return word;
        }

        /// <summary>The five values a script cannot change: is <paramref name="name"/> one?</summary>
        public static bool TryConstantValue(string name, out string value)
        {
            switch (Latin1.AsciiUpper(name))
            {
                case "#TRUE":
                    value = "-1";
                    return true;
                case "#FALSE":
                    value = "0";
                    return true;
                case "#SPC":
                    value = " ";
                    return true;
                case "#SMC":
                    value = ";";
                    return true;
                case "#DOT":
                    value = ".";
                    return true;
                default:
                    value = string.Empty;
                    return false;
            }
        }
    }

    /// <summary>Runs MENU lines through a <see cref="Menu16"/>, in file order.</summary>
    public static class MdScript
    {
        public static void RunWords(Menu16 menu, List<string> words)
        {
            ParList tokens = new ParList();
            ScriptWords.WordsToParList(words, tokens);
            menu.Run(tokens);
        }

        /// <summary>Every MENU line without an unknown variable, in file order.</summary>
        public static void RunMenuLines(Menu16 menu, IReadOnlyList<string> lines)
        {
            MdLineReader reader = new MdLineReader(lines);

            while (reader.Next())
            {
                if (reader.IsMenu && reader.Variable.Length == 0)
                {
                    RunWords(menu, reader.Words);
                }
            }
        }

        public static void RunMenuLine(Menu16 menu, string line)
        {
            RunMenuLines(menu, new[] { line });
        }
    }
}
