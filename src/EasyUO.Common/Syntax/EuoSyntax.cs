// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using EasyUO.Common.Text;

namespace EasyUO.Common.Syntax
{
    /// <summary>What one span of an EasyUO source line means to the highlighter.</summary>
    public enum EuoTokenKind
    {
        Default,
        Comment,
        String,
        Command,
        SystemVariable,
        UserVariable,
        PersistentVariable,
        Namespace,
        Number,
        Hex,
        Operator,
        Bracket,
    }

    /// <summary>One coloured span. <see cref="Start"/> is a character offset in the line.</summary>
    public readonly struct EuoToken
    {
        public EuoToken(int start, int length, EuoTokenKind kind)
        {
            Start = start;
            Length = length;
            Kind = kind;
        }

        public int Start { get; }

        public int Length { get; }

        public EuoTokenKind Kind { get; }
    }

    /// <summary>
    /// The EasyUO language's lexical surface for the editor: the vocabulary of
    /// <c>easyuo/eusyntax.pas</c> (itself transcribed from the original EUOSyn.hlr) and a
    /// line tokenizer that finds the spans that vocabulary colours.
    ///
    /// This is deliberately headless: no WinForms types, no control, no font. The editor only
    /// turns the spans into character formatting. That split is what lets the vocabulary be
    /// tested without a message loop and keeps the control's job small.
    /// </summary>
    public static class EuoSyntax
    {
        /// <summary>The command words, as EUOSyn.hlr lists them.</summary>
        private static readonly HashSet<string> Commands = Words(
            "BREAK", "CALL", "CHOOSESKILL", "CLICK", "CMPPIX", "CONTINUE", "CONTPOS",
            "DELETEJOURNAL", "DELETEVAR", "DISPLAY", "ELSE", "EVENT", "EXECUTE",
            "EXEVENT", "EXIT", "FINDITEM", "FINDJOURNAL", "FOR", "GETSHOPINFO", "GETUOTITLE",
            "GOSUB", "GOTO", "HALT", "HIDEITEM", "IF", "IGNORECONT", "IGNOREITEM",
            "KEY", "MENU", "MOVE", "MSG", "NAMESPACE", "NEXTCPOS", "ONHOTKEY",
            "PATH", "PAUSE", "REPEAT", "RETURN", "SAVEPIX", "SCANBUFFS", "SCANJOURNAL",
            "SEND", "SET", "SETSHOPITEM", "SETUOTITLE", "SHUTDOWN", "SLEEP", "SOUND",
            "SQL", "STOP", "STR", "SUB", "TARGET", "TERMINATE", "TILE", "UNTIL", "UOXL",
            "WAIT", "WAITFOR", "WHILE");

        /// <summary>The built-in <c>#</c> variables, as EUOSyn.hlr lists them.</summary>
        private static readonly HashSet<string> SystemVariables = Words(
            "#AR", "#BACKPACKID", "#BUFFBAROPEN", "#BUFFCLILOC", "#BUFFCNT", "#BUFFDESC", "#BUFFID",
            "#BUFFINDEX", "#BUFFNAME", "#BUFFTIME", "#CHARDIR", "#CHARGHOST", "#CHARID", "#CHARNAME",
            "#CHARPOSX", "#CHARPOSY", "#CHARPOSZ", "#CHARSTATUS", "#CLICNT",
            "#CLILANG", "#CLILEFT", "#CLILOGGED", "#CLINR", "#CLITOP", "#CLIVER",
            "#CLIXRES", "#CLIYRES", "#CONTHP", "#CONTID", "#CONTKIND", "#CONTNAME",
            "#CONTPOSX", "#CONTPOSY", "#CONTSIZEX", "#CONTSIZEY", "#CONTTYPE",
            "#CR", "#CURPATH", "#CURSKIND", "#CURSORX", "#CURSORY", "#DATE",
            "#DEX", "#DISPRES", "#DOT", "#ENEMYHITS", "#ENEMYID", "#ER", "#EUOVER",
            "#FALSE", "#FINDBAGID", "#FINDCNT", "#FINDCOL", "#FINDDIST", "#FINDID",
            "#FINDINDEX", "#FINDKIND", "#FINDLAYER", "#FINDMOD", "#FINDREP", "#FINDSTACK",
            "#FINDTYPE", "#FINDX", "#FINDY", "#FINDZ", "#FOLLOWERS", "#FR",
            "#GOLD", "#HITS", "#INT", "#JCOLOR", "#JFOUND", "#JINDEX", "#JOURNAL", "#LHANDID",
            "#LLIFTEDID", "#LLIFTEDKIND", "#LLIFTEDTYPE", "#LOBJECTID",
            "#LOBJECTTYPE", "#LPC", "#LSHARD", "#LSKILL", "#LSPELL", "#LTARGETID",
            "#LTARGETKIND", "#LTARGETTILE", "#LTARGETX", "#LTARGETY", "#LTARGETZ",
            "#LUCK", "#MANA", "#MAXDMG", "#MAXFOL", "#MAXHITS", "#MAXMANA",
            "#MAXSTAM", "#MAXSTATS", "#MENUBUTTON", "#MENURES", "#MINDMG", "#MOUNTID", "#MOUNTTYPE",
            "#NEXTCPOSX", "#NEXTCPOSY", "#NSNAME", "#NSTYPE", "#OPTS", "#OSVER",
            "#PATHCNT", "#PATHDIR", "#PATHSTATE", "#PATHX", "#PATHY", "#PATHZ",
            "#PIXCOL", "#PR", "#PROPERTY", "#RANDOM", "#REFORGEDVER", "#RESULT",
            "#RHANDID", "#SCNT", "#SCNT2", "#SENDHEADER", "#SEX", "#SHARD", "#SHOPCNT",
            "#SHOPCURPOS", "#SHOPITEMID", "#SHOPITEMMAX", "#SHOPITEMNAME",
            "#SHOPITEMPRICE", "#SHOPITEMTYPE", "#SKILL", "#SKILLCAP", "#SKILLLOCK",
            "#SMC", "#SPC", "#SQLCHANGES", "#SQLCNT", "#SQLLASTID", "#SQLRES",
            "#STAMINA", "#STR", "#STRMAX", "#STRRES", "#SYSMSG",
            "#SYSMSGCOL", "#SYSTIME", "#TARGCURS", "#TILECNT", "#TILEFLAGS",
            "#TILENAME", "#TILETYPE", "#TILEZ", "#TIME", "#TP", "#TRUE", "#WAITRES", "#WEIGHT");

        /// <summary>The word-shaped operators, which are red rather than command-black.</summary>
        private static readonly HashSet<string> OperatorWords = Words("ABS", "IN", "NOTIN");

        /// <summary>The command vocabulary, for completion.</summary>
        public static IReadOnlyCollection<string> CommandWords
        {
            get { return Commands; }
        }

        /// <summary>The built-in <c>#</c> vocabulary, for completion.</summary>
        public static IReadOnlyCollection<string> SystemVariableWords
        {
            get { return SystemVariables; }
        }

        private static readonly HashSet<char> IdentifierChars = new HashSet<char>(
            "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_~");

        /// <summary>
        /// Splits one line into the spans the highlighter colours. The returned list is cleared
        /// first and the spans never overlap. Text that is not a span stays the editor's default
        /// colour and font, exactly as the original's root attributes left it.
        /// </summary>
        public static void Tokenize(string line, List<EuoToken> tokens)
        {
            tokens.Clear();
            if (string.IsNullOrEmpty(line))
            {
                return;
            }

            int at = 0;
            while (at < line.Length)
            {
                char c = line[at];

                if (c == ';')
                {
                    tokens.Add(new EuoToken(at, line.Length - at, EuoTokenKind.Comment));
                    return;
                }

                if (c == '"')
                {
                    int end = line.IndexOf('"', at + 1);
                    if (end < 0)
                    {
                        end = line.Length;
                    }
                    else
                    {
                        end++;
                    }

                    tokens.Add(new EuoToken(at, end - at, EuoTokenKind.String));
                    at = end;
                    continue;
                }

                if (c == '$')
                {
                    int end = at + 1;
                    while (end < line.Length && IsHex(line[end]))
                    {
                        end++;
                    }

                    tokens.Add(new EuoToken(
                        at,
                        end - at,
                        end > at + 1 ? EuoTokenKind.Hex : EuoTokenKind.Operator));
                    at = end;
                    continue;
                }

                if (c >= '0' && c <= '9')
                {
                    int end = at + 1;
                    while (end < line.Length && line[end] >= '0' && line[end] <= '9')
                    {
                        end++;
                    }

                    tokens.Add(new EuoToken(at, end - at, EuoTokenKind.Number));
                    at = end;
                    continue;
                }

                if (c == '%')
                {
                    if (at + 1 < line.Length && IsIdentifier(line[at + 1]))
                    {
                        int end = ScanIdentifier(line, at + 1);
                        tokens.Add(new EuoToken(at, end - at, EuoTokenKind.UserVariable));
                        at = end;
                    }
                    else
                    {
                        tokens.Add(new EuoToken(at, 1, EuoTokenKind.Operator));
                        at++;
                    }

                    continue;
                }

                if (c == '*')
                {
                    if (at + 1 < line.Length && IsIdentifierStart(line[at + 1]))
                    {
                        int end = ScanIdentifier(line, at + 1);
                        tokens.Add(new EuoToken(at, end - at, EuoTokenKind.PersistentVariable));
                        at = end;
                    }
                    else
                    {
                        tokens.Add(new EuoToken(at, 1, EuoTokenKind.Operator));
                        at++;
                    }

                    continue;
                }

                if (c == '!')
                {
                    if (at + 1 < line.Length && IsIdentifier(line[at + 1]))
                    {
                        int end = ScanIdentifier(line, at + 1);
                        tokens.Add(new EuoToken(at, end - at, EuoTokenKind.Namespace));
                        at = end;
                    }
                    else
                    {
                        tokens.Add(new EuoToken(at, 1, EuoTokenKind.Operator));
                        at++;
                    }

                    continue;
                }

                if (c == '#')
                {
                    if (at + 1 < line.Length && IsIdentifierStart(line[at + 1]))
                    {
                        int end = ScanIdentifier(line, at + 1);
                        string name = Latin1.AsciiUpper(line.Substring(at, end - at));
                        if (SystemVariables.Contains(name))
                        {
                            tokens.Add(new EuoToken(at, end - at, EuoTokenKind.SystemVariable));
                        }

                        at = end;
                    }
                    else
                    {
                        at++;
                    }

                    continue;
                }

                if (IsBracket(c))
                {
                    tokens.Add(new EuoToken(at, 1, EuoTokenKind.Bracket));
                    at++;
                    continue;
                }

                if (IsOperatorChar(c))
                {
                    int length = 1;
                    if (at + 1 < line.Length)
                    {
                        char next = line[at + 1];
                        if ((c == '<' && (next == '=' || next == '>'))
                            || (c == '>' && next == '=')
                            || (c == '=' && (next == '<' || next == '>'))
                            || ((c == '&' || c == '|') && next == c))
                        {
                            length = 2;
                        }
                    }

                    tokens.Add(new EuoToken(at, length, EuoTokenKind.Operator));
                    at += length;
                    continue;
                }

                if (IsIdentifierStart(c))
                {
                    int end = ScanIdentifier(line, at);
                    string word = Latin1.AsciiUpper(line.Substring(at, end - at));

                    if (OperatorWords.Contains(word))
                    {
                        tokens.Add(new EuoToken(at, end - at, EuoTokenKind.Operator));
                    }
                    else if (Commands.Contains(word))
                    {
                        tokens.Add(new EuoToken(at, end - at, EuoTokenKind.Command));
                    }

                    at = end;
                    continue;
                }

                at++;
            }
        }

        private static int ScanIdentifier(string line, int at)
        {
            while (at < line.Length && IsIdentifier(line[at]))
            {
                at++;
            }

            return at;
        }

        private static bool IsIdentifierStart(char c)
        {
            return (c >= 'a' && c <= 'z')
                || (c >= 'A' && c <= 'Z')
                || c == '_'
                || c == '~';
        }

        private static bool IsIdentifier(char c)
        {
            return IsIdentifierStart(c) || (c >= '0' && c <= '9');
        }

        private static bool IsHex(char c)
        {
            return (c >= '0' && c <= '9')
                || (c >= 'a' && c <= 'f')
                || (c >= 'A' && c <= 'F');
        }

        private static bool IsBracket(char c)
        {
            return c == '{' || c == '}' || c == '(' || c == ')' || c == '[' || c == ']';
        }

        private static bool IsOperatorChar(char c)
        {
            return c == '+' || c == '-' || c == '*' || c == '/' || c == '='
                || c == '<' || c == '>' || c == '&' || c == '|' || c == '.'
                || c == ',' || c == '%';
        }

        private static HashSet<string> Words(params string[] words)
        {
            return new HashSet<string>(words, StringComparer.Ordinal);
        }
    }
}
