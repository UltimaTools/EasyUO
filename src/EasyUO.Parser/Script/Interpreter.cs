using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using EasyUO.Common.Collections;
using EasyUO.Common.Interop;
using EasyUO.Common.Text;
using EasyUO.Common.Threading;
using EasyUO.Engine.Client;
using EasyUO.Parser.Menu;
using EasyUO.Parser.Net;
using EasyUO.Parser.Sql;
using EasyUO.Parser.Text;

namespace EasyUO.Parser.Script
{
    /// <summary>
    /// Port of <c>parser/EuoInterpreter.pas</c>, in slices. This file is the interpreter's state,
    /// its life cycle and its line engine: <see cref="Create"/>, <see cref="Clear"/>,
    /// <see cref="PlayLine"/>, the ParseLine/LineInfo bookkeeping and <see cref="Delay"/>.
    /// <see cref="GetVar"/> and <see cref="SetVar"/> live in the companion partial file, and the
    /// command handlers follow one family at a time.
    ///
    /// WHAT IS NOT HERE YET. The MENU window layer (EuoMenu/EuoMenu16) is not ported; the logic
    /// selection is, and <c>#MenuButton</c>/<c>#MenuRes</c> are real state, but no window opens.
    /// The MENU command is consequently not registered. Every other command family arrives in its
    /// own slice; an unregistered word is a silent no-op, exactly as an unknown word was in the
    /// original, so a script that uses a not-yet-ported command looks like the original's
    /// unknown-command case rather than raising.
    ///
    /// The line cursor model is the original's. EXIT at the outermost frame restarts from line 0;
    /// EOF is an implicit EXIT; only HALT/STOP stops. PlayLine's lock wraps ParseLine, LineInfo and
    /// Interpret, and the end-of-script check runs outside it.
    /// </summary>
    public sealed partial class Interpreter : IDisposable
    {
        public const int RES_OK = 0;
        public const int RES_STOP = 1;
        public const int RES_PAUSE = 2;
        public const int RES_CLOSE = 3;

        /// <summary>
        /// The "move cursor" UI setting (<c>access.pas</c>'s <c>MCDefault</c>), read by
        /// <c>#Opts</c>. It belongs to the app; the interpreter only reads it. The default is the
        /// Pascal global's initial value, False.
        /// </summary>
        public static bool MCDefault;

        /// <summary>The version <c>#ReforgedVer</c> reports until the app generates one.</summary>
        private const string ReforgedVersion = "0_00_00";

        private readonly ClientSelector selector;
        private readonly ClientVariables variables;
        private readonly ClientCommands commands;
        private readonly ClientEvents events;
        private readonly StdCommands stdCommands;
        private readonly VarStore vars;
        private readonly HttpPoster comm;
        private readonly SqlEngine sql;
        private readonly EuoLock interpreterLock;
        private readonly List<string> par = new List<string>();
        private readonly List<string> par2 = new List<string>();
        private readonly ParList parList = new ParList();
        private readonly List<string> nsStack = new List<string>();
        private readonly CommandRegistry registry = new CommandRegistry();

        private MenuLogic menuLogic = MenuLogic.Menu15;
        private bool menuForced;
        private bool menuChosen;
        private string menuNotice = string.Empty;
        private bool menuNoticed;

        private long sqlCnt;
        private long sqlChanges;
        private long sqlLastID;
        private string sqlRes = "N/A";

        private long pathCnt;
        private string pathState = "N/A";
        private long pathX;
        private long pathY;
        private long pathZ;
        private long pathDir = -1;

        private string waitRes = "N/A";
        private string jFound = "N/A";

        public Interpreter(uint wnd)
        {
            selector = new ClientSelector();
            variables = new ClientVariables(selector);
            interpreterLock = new EuoLock();
            commands = new ClientCommands(selector, variables, Delay);
            stdCommands = new StdCommands(Delay);
            events = new ClientEvents(selector, variables, Delay, null);
            vars = new VarStore();
            ScrList = new ScriptList();
            comm = new HttpPoster();
            sql = new SqlEngine(delegate { return Brk; });

            ParWnd = wnd;
            BuildVariableTable();

            StrRes = "N/A";
            Result = "N/A";
            LPC = 10;

            SCntBase = 0;
            SCnt2Base = 0;
            SysMsgCol = 0;
            TileCount = 0;
            SkillStr = string.Empty;
            SkillBool = false;
            FindInd = 0;
            FindModX = 0;
            FindModY = 0;
            JIndex = 1000;

            PathReset();
            RegisterCommands();
        }

        public EuoLock CS
        {
            get { return interpreterLock; }
        }

        public ClientSelector UOSel
        {
            get { return selector; }
        }

        public ClientVariables UOVar
        {
            get { return variables; }
        }

        public ClientCommands UOCmd
        {
            get { return commands; }
        }

        public ClientEvents EventObj
        {
            get { return events; }
        }

        public StdCommands StdCmd
        {
            get { return stdCommands; }
        }

        public VarStore Vars
        {
            get { return vars; }
        }

        public ScriptList ScrList { get; private set; }

        public HttpPoster CommObj
        {
            get { return comm; }
        }

        public SqlEngine Sql
        {
            get { return sql; }
        }

        public CommandRegistry CmdRegistry
        {
            get { return registry; }
        }

        public uint ParWnd { get; private set; }

        public int CurLine;
        public int NextLine;
        public int ResInt;
        public uint LPC;
        public bool Brk;
        public bool Slp;
        public bool Paused;

        public string StrRes;
        public string Result;

        public uint SCntBase;
        public uint SCnt2Base;
        public uint SysMsgCol;
        public uint TileCount;

        public string SkillStr;
        public bool SkillBool;
        public uint FindInd;
        public int FindModX;
        public int FindModY;
        public uint JIndex;

        public string MenuButton = string.Empty;
        public string MenuRes = "N/A";

        public long SqlCnt
        {
            get { return sqlCnt; }
        }

        public long SqlChanges
        {
            get { return sqlChanges; }
        }

        public long SqlLastID
        {
            get { return sqlLastID; }
        }

        public string SqlRes
        {
            get { return sqlRes; }
        }

        public MenuLogic MenuLogic
        {
            get { return menuLogic; }
        }

        public bool MenuForced
        {
            get { return menuForced; }
        }

        public bool MenuChosen
        {
            get { return menuChosen; }
        }

        public void Dispose()
        {
            commands.Dispose();
            events.Dispose();
            selector.Dispose();
            vars.Dispose();
            sql.Dispose();
        }

        /// <summary>
        /// The interpreter's reset. Note what it does *not* reset: the tick bases, <c>SysMsgCol</c>
        /// and the tile/skill results are Create's defaults, exactly as in the original.
        /// </summary>
        public void Clear()
        {
            CurLine = 0;
            NextLine = 0;
            ResInt = RES_OK;
            LPC = 10;
            Brk = false;
            Slp = false;
            Paused = false;

            ScrList.Clear();
            vars.UserVars.Clear();
            vars.NSLocal.Clear();
            vars.NSName = "std";
            vars.NSType = NSType.Local;

            commands.IgnoreItemReset();
            MenuStart();
            nsStack.Clear();

            sql.Close();
            sqlCnt = 0;
            sqlChanges = 0;
            sqlLastID = 0;
            sqlRes = "N/A";
            PathReset();
            waitRes = "N/A";
            jFound = "N/A";

            variables.IgnoreCont(0xFFFFFFFF);
        }

        /// <summary>
        /// Runs one script line. The lock covers parsing, the block bookkeeping and the command;
        /// the end-of-script test and its implicit EXIT run outside it, as in the original.
        /// </summary>
        public void PlayLine()
        {
            CurLine = NextLine;

            interpreterLock.BeginWrite();
            try
            {
                ParseLine(parList);
                LineInfo(CurLine);
                Interpret();
            }
            finally
            {
                interpreterLock.EndWrite();
            }

            if (NextLine >= ScrList.Scr.Count)
            {
                ExitProc();
            }

            CurLine = NextLine;
        }

        /// <summary>
        /// The original's blocking wait. It releases the interpreter lock while sleeping so the UI
        /// can still read variables, and treats a Pause flag as time that does not count. The
        /// 32-bit tick comparison is kept, including its wrap answer (<c>now &lt; start</c> means
        /// the wait is over).
        /// </summary>
        public bool Delay(uint ms)
        {
            bool result = true;

            uint start = unchecked((uint)Environment.TickCount);
            uint old = start;

            while (!Brk)
            {
                uint now = unchecked((uint)Environment.TickCount);

                if (Slp)
                {
                    start = unchecked(start + (now - old));
                }

                Paused = Slp;
                old = now;

                if (now >= unchecked(start + ms))
                {
                    return result;
                }

                if (now < start)
                {
                    return result;
                }

                interpreterLock.EndWrite();
                Thread.Sleep(1);
                interpreterLock.BeginWrite();
            }

            Brk = false;
            return false;
        }

        /// <summary>The interpreter's expression pass, shared by SET, IF and the other tests.</summary>
        private void Eval(int first)
        {
            Expression.Eval(parList, first);
        }

        private void Interpret()
        {
            ResInt = RES_OK;
            if (parList.Count == 0)
            {
                return;
            }

            registry.Dispatch(parList[0].StrU, selector.Nr > 0);
        }

        private void RegisterCommands()
        {
            // The families that are ported so far. The rest arrive in their own slices; an
            // unregistered word is the original's silent unknown-command no-op.
            registry.Register("Pause", PauseProc);
            registry.Register("Halt", HaltProc);
            registry.Register("Stop", HaltProc);   // the original's synonym
            registry.Register("Set", SetProc);
        }

        private void PauseProc()
        {
            ResInt = RES_PAUSE;
        }

        private void HaltProc()
        {
            ResInt = RES_STOP;
        }

        /// <summary>
        /// SET. The value is expression-evaluated from word 2, then the three shorthand forms
        /// (<c>-</c>, <c>+</c>, <c>ABS</c>) replace it. Word 1 is the variable being assigned and is
        /// deliberately not substituted by ParseLine.
        /// </summary>
        private void SetProc()
        {
            if (parList.Count < 2)
            {
                return;
            }

            if (!ScriptWords.IsVar(parList[1].StrU))
            {
                return;
            }

            Eval(2);

            string value = string.Empty;
            if (parList.Count > 2)
            {
                value = parList[2].Str;
            }

            if (parList.Count > 3 && parList[2].IntValid)
            {
                if (parList[3].StrU == "-")
                {
                    value = (parList[2].Int - 1).ToString(CultureInfo.InvariantCulture);
                }

                if (parList[3].StrU == "+")
                {
                    value = (parList[2].Int + 1).ToString(CultureInfo.InvariantCulture);
                }

                if (parList[3].StrU == "ABS")
                {
                    long number = parList[2].Int;
                    value = (number < 0 ? unchecked(-number) : number)
                        .ToString(CultureInfo.InvariantCulture);
                }
            }

            SetVar(parList[1].StrU, value);
        }

        /// <summary>
        /// EXIT and EOF: pop a CALL frame, or restart at line 0 at the outermost level. This does
        /// not stop the script; only HALT/STOP and TERMINATE do.
        /// </summary>
        private void ExitProc()
        {
            if (ScrList.CallLevel > 0)
            {
                NextLine = (int)ScrList.DelCall();
            }
            else
            {
                NextLine = 0;
            }
        }

        /// <summary>The command word of a line, for the block and jump scanners.</summary>
        private string GetCmd(int line)
        {
            string result = Latin1.AsciiUpper(ByteString.Trim(ScrList.Scr[line]));

            for (int i = 0; i < result.Length; i++)
            {
                if (result[i] == '\t' || result[i] == ' ' || result[i] == ';')
                {
                    return result.Substring(0, i);
                }
            }

            return result;
        }

        private string GetParStr(int number)
        {
            string result = string.Empty;

            for (int i = number; i < par.Count; i++)
            {
                result += par[i] + " ";
            }

            return ByteString.Trim(result);
        }

        /// <summary>The current line as written, with its '+' continuation lines joined.</summary>
        private string RawLineText()
        {
            string result = string.Empty;

            if (CurLine < 0 || CurLine >= ScrList.Scr.Count)
            {
                return result;
            }

            result = ByteString.Trim(ScrList.Scr[CurLine]);

            int line = CurLine;
            while (true)
            {
                line++;
                if (line >= ScrList.Scr.Count)
                {
                    break;
                }

                string next = ByteString.Trim(ScrList.Scr[line]);
                if (next.Length == 0 || next[0] != '+')
                {
                    break;
                }

                result += next.Substring(1);
            }

            return result;
        }

        /// <summary>
        /// The brace block starting at <see cref="NextLine"/>, or 1 when there is none. The answer
        /// is the number of lines to skip, as the original's ScanForBlock returned it.
        /// </summary>
        private uint ScanForBlock()
        {
            uint result = 1;

            if (NextLine >= ScrList.Scr.Count)
            {
                return result;
            }

            if (GetCmd(NextLine) != "{")
            {
                return result;
            }

            int blocks = 1;
            int line = NextLine + 1;

            while (line < ScrList.Scr.Count)
            {
                string command = GetCmd(line);

                if (command == "{")
                {
                    blocks++;
                }

                if (command == "}")
                {
                    blocks--;
                }

                if (blocks < 1)
                {
                    break;
                }

                line++;
            }

            return blocks > 0 ? 1 : (uint)(line - NextLine + 1);
        }

        /// <summary>
        /// Splits the next line into <see cref="ParList"/>, after the continuation join and the
        /// variable substitution/glue pass. SET and FOR leave word 1 alone so they can assign to it.
        /// </summary>
        private void ParseLine(ParList tokens)
        {
            par.Clear();
            tokens.Clear();

            if (NextLine >= ScrList.Scr.Count || NextLine < 0)
            {
                return;
            }

            string text = ScriptWords.JoinContinuation(ScrList.Scr, ref NextLine);
            Parameterize(text, par);
            if (par.Count == 0)
            {
                return;
            }

            string command = Latin1.AsciiUpper(par[0]);
            ScriptWords.GlueWords(par, GetVar, command == "SET" || command == "FOR");
            ScriptWords.WordsToParList(par, tokens);
        }

        /// <summary>The original's tokenizer: spaces and tabs, and a word starting with ';' ends the line.</summary>
        private static void Parameterize(string text, List<string> words)
        {
            text = ByteString.Trim(text) + " ";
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

        /// <summary>
        /// The block bookkeeping recorded for the current line: FOR advances its variable and
        /// aims NextLine at the loop body, WHILE aims back at its condition, ELSE records whether
        /// its branch is the one that runs.
        /// </summary>
        private void LineInfo(int line)
        {
            SortedSearch.FindSortedPos(
                ScrList.Info.Keys,
                line.ToString(CultureInfo.InvariantCulture) + " ",
                out int at);

            if (at >= ScrList.Info.Count)
            {
                return;
            }

            if (ScrList.Info.ObjectAt(at) != (uint)line)
            {
                return;
            }

            Parameterize(ScrList.Info[at], par2);

            if (par2.Count == 6 && par2[1] == "FOR")
            {
                string value = GetVar(par2[2]);
                if (!EuoConversion.IsNumber(value))
                {
                    return;
                }

                long number = EuoConversion.SToI64Def(value, 0);

                if (par2[4] == "-")
                {
                    number--;
                    SetVar(par2[2], number.ToString(CultureInfo.InvariantCulture));
                    if (number < EuoConversion.SToI64Def(par2[3], 0))
                    {
                        return;
                    }
                }
                else
                {
                    number++;
                    SetVar(par2[2], number.ToString(CultureInfo.InvariantCulture));
                    if (number > EuoConversion.SToI64Def(par2[3], 0))
                    {
                        return;
                    }
                }

                NextLine = (int)EuoConversion.SToI64Def(par2[5], 0);
            }

            if (par2.Count == 3 && par2[1] == "WHILE")
            {
                NextLine = (int)EuoConversion.SToI64Def(par2[2], 0);
            }

            if (par2.Count == 3 && par2[1] == "ELSE")
            {
                ElseFlag = par2[2] == "TRUE";
            }
        }

        /// <summary>ELSE's pending state, read by the IF/ELSE pair when those handlers arrive.</summary>
        private bool ElseFlag;

        /// <summary>
        /// Chooses the MENU logic for this run. The window layer is not ported, so this keeps the
        /// selection and the two script-visible results; when EuoMenu/EuoMenu16 arrive, their
        /// Clear/ScriptStart calls slot in here.
        /// </summary>
        private void MenuStart()
        {
            MenuLogic newLogic = MenuSelect.Choose(
                ScrList.Scrs(0), ResolveCallFile, out bool forced);

            menuChosen = ScrList.Scrs(0).Count > 0;
            menuNoticed = false;
            menuNotice = string.Empty;

            if (newLogic != menuLogic)
            {
                MenuButton = string.Empty;
                MenuRes = "N/A";
            }

            menuForced = forced;
            menuLogic = newLogic;
            MenuButton = string.Empty;
            MenuRes = "N/A";
        }

        /// <summary>The file a CALL line naming <paramref name="name"/> would load, or empty.</summary>
        private string ResolveCallFile(string name)
        {
            string path = name;

            if (!IsAbsolutePath(path))
            {
                path = GetVar("#curpath") + path;
            }

            if (File.Exists(path))
            {
                return path;
            }

            if (File.Exists(path + ".txt"))
            {
                return path + ".txt";
            }

            if (File.Exists(path + ".euo"))
            {
                return path + ".euo";
            }

            return string.Empty;
        }

        private static bool IsAbsolutePath(string path)
        {
            return (path.Length >= 3 && path[1] == ':' && path[2] == '\\')
                || (path.Length >= 1 && path[0] == '\\');
        }

        /// <summary>For the GUI: take the one-per-run 1.6 notice, if there is one.</summary>
        public string TakeMenuNotice()
        {
            interpreterLock.BeginWrite();
            try
            {
                string result = menuNotice;
                menuNotice = string.Empty;
                return result;
            }
            finally
            {
                interpreterLock.EndWrite();
            }
        }

        /// <summary>Records that a 1.6-only MENU line ran under an automatic 1.5 choice.</summary>
        private void NoteMenu16Needed(string subCommand)
        {
            if (menuForced || menuNoticed)
            {
                return;
            }

            menuNoticed = true;

            if (ScrList.CallLevel > 0)
            {
                menuNotice =
                    "MENU " + subCommand + " needs the EasyUO 1.6 MENU logic, but this script runs "
                    + "the 1.5 one. The line is in the called file " + ScrList.ScrName
                    + ": add \"menu reforge includecall #true\" (or \"menu reforge mode 1.6\") "
                    + "to the main script.";
            }
            else
            {
                menuNotice =
                    "MENU " + subCommand + " needs the EasyUO 1.6 MENU logic, but this script runs "
                    + "the 1.5 one. Add \"menu reforge mode 1.6\" to the script.";
            }
        }

        /// <summary>
        /// PATH's reset: the planner's options, rules and last route, the walker's options and
        /// route, the live overlay's options and learned objects. The goal and the from-point are
        /// cleared too; the goal's coordinates are left, as the original left them.
        /// </summary>
        private void PathReset()
        {
            pathCnt = 0;
            pathState = "N/A";
            pathX = 0;
            pathY = 0;
            pathZ = 0;
            pathDir = -1;

            commands.PathPlanner.ResetOptions();
            commands.PathPlanner.ClearRules(true, true, true);
            commands.PathPlanner.StepCount = 0;
            commands.PathDifs = false;

            commands.PathWalker.Reset();
            commands.PathWalker.ResetOptions();
            commands.PathLive.ResetOptions();
            commands.PathLive.ClearLearned();
            commands.PathLive.ClearObjects();
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Helpers shared with the variable partial.
        ////////////////////////////////////////////////////////////////////////////////

        private static string IntToStr(long value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        private static string UIntToStr(uint value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        private static string CurrentPath()
        {
            return AppContext.BaseDirectory;
        }

        private static string OSVersionString()
        {
            Version version = Environment.OSVersion.Version;
            return "2 " + version.Major.ToString(CultureInfo.InvariantCulture) + " "
                + version.Minor.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>Milliseconds since 1980-01-01 UTC, the original's #SysTime epoch.</summary>
        private static long SysTimeValue()
        {
            DateTime epoch = new DateTime(1980, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            return (DateTime.UtcNow - epoch).Ticks / TimeSpan.TicksPerMillisecond;
        }
    }
}
