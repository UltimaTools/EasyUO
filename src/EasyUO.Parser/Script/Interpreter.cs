using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using EasyUO.Common.Collections;
using EasyUO.Common.Interop;
using EasyUO.Common.Text;
using EasyUO.Common.Threading;
using EasyUO.Engine.Client;
using EasyUO.Parser.Journal;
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
        private readonly List<NameSpaceFrame> nsStack = new List<NameSpaceFrame>();
        private readonly CommandRegistry registry = new CommandRegistry();

        private struct NameSpaceFrame
        {
            public string Name;
            public bool Global;
        }

        private MenuLogic menuLogic = MenuLogic.Menu15;
        private readonly IMenuEngine menu15;
        private readonly IMenuEngine menu16;
        private string menuButtonFallback = string.Empty;
        private string menuResFallback = "N/A";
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

        public Interpreter(uint wnd) : this(wnd, null, null)
        {
        }

        public Interpreter(uint wnd, IMenuEngine menu15, IMenuEngine menu16)
        {
            this.menu15 = menu15;
            this.menu16 = menu16;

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
        /// <summary>Written by the worker and polled by the editor's Run handshake.</summary>
        public volatile bool Paused;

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
        private uint dJournal;
        private uint dJournalSave;

        private struct PixData
        {
            public uint Col;
            public uint X;
            public uint Y;
        }

        private readonly PixData[] pixData = new PixData[1001];
        private uint pixCol;

        /// <summary>The chosen MENU engine's button name, or the fallback when none is supplied.</summary>
        public string MenuButton
        {
            get
            {
                IMenuEngine engine = CurrentMenu;
                return engine != null ? engine.MenuButton : menuButtonFallback;
            }
            set
            {
                IMenuEngine engine = CurrentMenu;
                if (engine != null)
                {
                    engine.MenuButton = value;
                }
                else
                {
                    menuButtonFallback = value;
                }
            }
        }

        /// <summary>The chosen MENU engine's last result, or the fallback when none is supplied.</summary>
        public string MenuRes
        {
            get
            {
                IMenuEngine engine = CurrentMenu;
                return engine != null ? engine.MenuRes : menuResFallback;
            }
            set
            {
                IMenuEngine engine = CurrentMenu;
                if (engine != null)
                {
                    engine.MenuRes = value;
                }
                else
                {
                    menuResFallback = value;
                }
            }
        }

        private IMenuEngine CurrentMenu
        {
            get { return menuLogic == MenuLogic.Menu16 ? menu16 : menu15; }
        }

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
            registry.Register("If", IfProc);
            registry.Register("Else", ElseProc);
            registry.Register("For", ForProc);
            registry.Register("While", WhileProc);
            registry.Register("Until", UntilProc);
            registry.Register("GoTo", GoToProc);
            registry.Register("GoSub", GoSubProc);
            registry.Register("Sub", SubProc);
            registry.Register("Return", ReturnProc);
            registry.Register("Call", CallProc);
            registry.Register("Exit", ExitProc);
            registry.Register("NameSpace", NameSpaceProc);
            registry.Register("DeleteVar", DeleteVarProc);
            registry.Register("Str", StrProc);
            registry.Register("Wait", WaitProc);
            registry.Register("WaitFor", WaitForProc);
            registry.Register("Sleep", SleepProc);
            registry.Register("LinesPerCycle", LinesPerCycleProc);
            registry.Register("OnHotkey", OnHotkeyProc);
            registry.Register("Sound", SoundProc);
            registry.Register("Sql", SqlProc);
            registry.Register("GetUOTitle", GetUOTitleProc, true);
            registry.Register("SetUOTitle", SetUOTitleProc, true);
            registry.Register("Display", DisplayProc);
            registry.Register("Execute", ExecuteProc);
            registry.Register("Shutdown", ShutdownProc);
            registry.Register("Terminate", TerminateProc);
            registry.Register("UOXL", UOXLProc);
            registry.Register("Break", ContinueBreakProc);
            registry.Register("Continue", ContinueBreakProc);

            // The client-gated commands whose handlers are ported so far.
            registry.Register("Tile", TileProc, true);
            registry.Register("SetShopItem", SetShopItemProc, true);
            registry.Register("GetShopInfo", GetShopInfoProc, true);
            registry.Register("IgnoreItem", IgnoreItemProc, true);
            registry.Register("HideItem", HideItemProc, true);
            registry.Register("ScanBuffs", ScanBuffsProc, true);
            registry.Register("NextCPos", NextCPosProc, true);
            registry.Register("ChooseSkill", ChooseSkillProc, true);
            registry.Register("ContPos", ContPosProc, true);
            registry.Register("Target", TargetProc, true);
            registry.Register("CmpPix", CmpPixProc, true);
            registry.Register("SavePix", SavePixProc, true);
            registry.Register("Msg", MsgProc, true);
            registry.Register("Move", MoveProc, true);
            registry.Register("Click", ClickProc, true);
            registry.Register("Key", KeyProc, true);
            registry.Register("IgnoreCont", IgnoreContProc, true);
            registry.Register("FindItem", FindItemProc, true);
            registry.Register("ScanJournal", ScanJournalProc, true);
            registry.Register("FindJournal", FindJournalProc, true);
            registry.Register("DeleteJournal", DeleteJournalProc, true);
            registry.Register("Event", EventProc, true);
            registry.Register("ExEvent", ExEventProc, true);
            registry.Register("Send", SendProc);
            registry.Register("Path", PathProc);
            registry.Register("Menu", MenuProc);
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

        ////////////////////////////////////////////////////////////////////////////////
        // Text, waits and the other client-independent commands.
        ////////////////////////////////////////////////////////////////////////////////

        /// <summary>
        /// STR. Every operation is an independent if in the original; the count gates are what
        /// keep a missing parameter from reading the shared empty token. Positions are 1-based,
        /// matching Pascal's Pos/Copy/Delete over byte strings.
        /// </summary>
        private void StrProc()
        {
            StrRes = "N/A";
            if (parList.Count < 3)
            {
                return;
            }

            string operation = parList[1].StrU;
            string text = parList[2].Str;

            if (operation == "LEN")
            {
                StrRes = IntToStr(text.Length);
            }

            if (operation == "LOWER")
            {
                StrRes = Latin1.AsciiLower(text);
            }

            if (operation == "UPPER")
            {
                StrRes = Latin1.AsciiUpper(text);
            }

            if (operation == "TRIM")
            {
                string chars = parList.Count > 3 ? parList[3].Str : StrOps.DefaultTrim;
                StrRes = StrOps.TrimChars(text, chars);
            }

            if (operation == "CONCAT")
            {
                StrRes = string.Empty;
                for (int i = 2; i < parList.Count; i++)
                {
                    StrRes += parList[i].Str;
                }
            }

            if (parList.Count < 4)
            {
                return;
            }

            string search = parList[3].StrU;

            if (operation == "POS")
            {
                StrRes = IntToStr(ByteString.Pos(search, parList[2].StrU));
            }

            if (operation == "LEFT" && parList[3].CardValid)
            {
                StrRes = ByteString.Copy(text, 1, CountToInt(parList[3].Int));
            }

            if (operation == "RIGHT" && parList[3].CardValid)
            {
                StrRes = ByteString.Copy(
                    text, text.Length - CountToInt(parList[3].Int) + 1, int.MaxValue);
            }

            if (operation == "COUNT")
            {
                StrRes = IntToStr(CountMatches(parList[2].StrU, search));
            }

            if (operation == "REPLACE")
            {
                string replacement = parList.Count > 4 ? parList[4].Str : string.Empty;
                StrRes = StrOps.ReplaceAll(text, parList[3].Str, replacement);
            }

            if (operation == "JOIN")
            {
                StrRes = parList[3].Str;
                for (int i = 4; i < parList.Count; i++)
                {
                    StrRes += parList[2].Str + parList[i].Str;
                }
            }

            if (parList.Count < 5)
            {
                return;
            }

            if (operation == "PART" && parList[4].CardValid)
            {
                StrRes = StrOps.Field(text, parList[3].Str, parList[4].Int);
            }

            if (operation == "MID" && parList[3].CardValid && parList[4].CardValid)
            {
                StrRes = ByteString.Copy(
                    text, CountToInt(parList[3].Int), CountToInt(parList[4].Int));
            }

            if (operation == "INS" && parList[4].CardValid)
            {
                StrRes = ByteString.Insert(
                    parList[3].Str, text, CountToInt(parList[4].Int));
            }

            if (operation == "DEL" && parList[3].CardValid && parList[4].CardValid)
            {
                StrRes = ByteString.Delete(
                    text, CountToInt(parList[3].Int), CountToInt(parList[4].Int));
            }

            if (operation == "POS" && parList[4].CardValid && parList[4].Int < 1000)
            {
                int offset = 0;
                string remaining = parList[2].StrU;

                for (long i = 1; i <= parList[4].Int; i++)
                {
                    int at = ByteString.Pos(search, remaining) - 1;
                    if (at < 0)
                    {
                        offset = 0;
                    }

                    remaining = ByteString.Delete(remaining, 1, at + search.Length);
                    StrRes = IntToStr(offset + at + 1);
                    offset = offset + at + search.Length;
                }
            }
        }

        /// <summary>
        /// STR COUNT's non-overlapping scan. The original deletes up to and including each match,
        /// which is the same count as advancing past it; an empty search answers zero rather than
        /// the original's endless loop.
        /// </summary>
        private static int CountMatches(string text, string search)
        {
            if (search.Length == 0)
            {
                return 0;
            }

            int count = 0;
            int from = 0;

            while (true)
            {
                int at = text.IndexOf(search, from, StringComparison.Ordinal);
                if (at < 0)
                {
                    break;
                }

                count++;
                from = at + search.Length;
            }

            return count;
        }

        /// <summary>A Cardinal-ish count as an int, clamped so a huge value copies to the end.</summary>
        private static int CountToInt(long value)
        {
            return value > int.MaxValue ? int.MaxValue : (int)value;
        }

        /// <summary>
        /// The original's "S_ suffix means seconds, else ticks" spelling. A stray suffix after the
        /// S degrades to zero, as the verbatim Pos/Delete/SToCDef sequence did.
        /// </summary>
        private static uint ParseTicksOrSeconds(Par value, uint defaultTicks)
        {
            if (value.CardValid)
            {
                return unchecked((uint)value.Int);
            }

            uint result = defaultTicks;
            int at = ByteString.Pos("S_", value.StrU + "_");

            if (at > 0)
            {
                result = unchecked(EuoConversion.SToCDef(ByteString.Delete(value.Str, at, 1), 0) * 20);
            }

            return result;
        }

        private void WaitProc()
        {
            if (parList.Count < 2)
            {
                return;
            }

            uint duration = ParseTicksOrSeconds(parList[1], 0);
            uint random = 0;

            if (parList.Count >= 3)
            {
                random = ParseTicksOrSeconds(parList[2], 0);
            }

            stdCommands.Wait(unchecked(duration * 50), unchecked(random * 50));
        }

        /// <summary>WAITFOR {condition} [timeout]: poll IF's condition without consuming its line.</summary>
        private void WaitForProc()
        {
            if (parList.Count < 2)
            {
                return;
            }

            Eval(1);

            uint ticks = 40;
            if (parList.Count > 2)
            {
                ticks = ParseTicksOrSeconds(parList[2], 40);
            }

            long start = Environment.TickCount64;
            long paused = 0;

            while (true)
            {
                if (parList[1].Int == -1)
                {
                    waitRes = "-1";
                    return;
                }

                if (Environment.TickCount64 - start - paused >= (long)ticks * 50)
                {
                    waitRes = "0";
                    return;
                }

                long before = Environment.TickCount64;
                if (!Delay(50))
                {
                    return;
                }

                long elapsed = Environment.TickCount64 - before;
                if (elapsed > 50 + 250)
                {
                    paused += elapsed - 50;
                }

                int line = NextLine;
                NextLine = CurLine;
                ParseLine(parList);
                NextLine = line;
                Eval(1);
            }
        }

        /// <summary>SLEEP is milliseconds, not ticks -- the one wait that is.</summary>
        private void SleepProc()
        {
            if (parList.Count > 1 && parList[1].CardValid)
            {
                stdCommands.Wait(unchecked((uint)parList[1].Int), 0);
            }
        }

        private void LinesPerCycleProc()
        {
            if (parList.Count > 1)
            {
                SetVar("#LPC", parList[1].StrU);
            }
        }

        private void OnHotkeyProc()
        {
            if (parList.Count < 2)
            {
                return;
            }

            bool ctrl = false;
            bool alt = false;
            bool shift = false;

            for (int i = 2; i < parList.Count; i++)
            {
                if (parList[i].StrU == "CTRL")
                {
                    ctrl = true;
                }

                if (parList[i].StrU == "ALT")
                {
                    alt = true;
                }

                if (parList[i].StrU == "SHIFT")
                {
                    shift = true;
                }
            }

            if (stdCommands.OnHotkey(parList[1].StrU, ctrl, alt, shift))
            {
                return;
            }

            int skip = (int)ScanForBlock();
            if (skip < 2 && parList.Count > 2 && parList[parList.Count - 1].IntValid)
            {
                skip = (int)parList[parList.Count - 1].Int;
            }

            NextLine += skip;
        }

        private void SoundProc()
        {
            stdCommands.SoundProc(GetParStr(1));
        }

        /// <summary>
        /// SEND HTTPPOST[port] &lt;server&gt; &lt;path&gt; &lt;data&gt;. The Pascal request ran on a
        /// helper thread and the interpreter polled its Stat; the port's poster is synchronous,
        /// so the script is blocked for the same time and then reads the same bytes.
        ///
        /// A non-empty response body becomes a CALL frame named "send", so the script can read
        /// the server's answer as script lines.
        /// </summary>
        private void SendProc()
        {
            if (parList.Count < 4)
            {
                return;
            }

            int at = ByteString.Pos("HTTPPOST", parList[1].StrU);
            if (at < 1)
            {
                return;
            }

            uint port = EuoConversion.SToCDef(ByteString.Copy(parList[1].Str, at + 8, 9), 80);

            comm.Post(parList[2].Str, parList[3].Str, GetParStr(4), unchecked((ushort)port));

            if (parList[1].StrU.Substring(0, at - 1) == "DEBUG")
            {
                MessageBox(comm.SentHeader, "Send - Outgoing Packet");
                MessageBox(comm.StrRes, "Send - Incoming Packet");
            }

            comm.CropHeader();
            if (comm.StrRes.Length == 0)
            {
                return;
            }

            ScrList.AddCall((uint)NextLine, "send");
            ScrList.Scr.Clear();

            foreach (string line in comm.StrRes.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
            {
                ScrList.Scr.Add(line);
            }

            NextLine = 0;
        }

        private static void MessageBox(string text, string caption)
        {
            byte[] bytes = Latin1.ToBytes(text ?? string.Empty);
            IntPtr buffer = Marshal.AllocHGlobal(bytes.Length + 1);

            try
            {
                Marshal.Copy(bytes, 0, buffer, bytes.Length);
                Marshal.WriteByte(buffer, bytes.Length, 0);
                NativeMethods.MessageBox(IntPtr.Zero, buffer, caption, 0);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private void EventProc()
        {
            if (parList.Count < 3)
            {
                return;
            }

            if (parList[1].StrU == "PROPERTY")
            {
                EventObj.EvProperty(EuoConversion.Sys26ToCard(parList[2].Str));
            }

            if (parList[1].StrU == "DRAG")
            {
                EventObj.Drag(EuoConversion.Sys26ToCard(parList[2].Str));
            }

            if (parList[1].StrU == "SYSMESSAGE")
            {
                EventObj.SysMessage(GetParStr(2), SysMsgCol);
            }

            if (parList[1].StrU == "MACRO" && parList[2].CardValid)
            {
                uint parameter2 = 0;
                if (parList.Count > 3 && parList[3].CardValid)
                {
                    parameter2 = unchecked((uint)parList[3].Int);
                }

                EventObj.Macro(
                    unchecked((uint)parList[2].Int), parameter2, Latin1.ToBytes(GetParStr(4)));
            }

            if (parList[1].StrU == "CONTTOP")
            {
                EventObj.ContTop((int)parList[2].Int);
            }

            if (parList[1].StrU == "STATBAR")
            {
                EventObj.StatBar(EuoConversion.Sys26ToCard(parList[2].Str));
            }

            if (parList.Count < 4)
            {
                return;
            }

            if (parList[1].StrU == "SKILLLOCK")
            {
                int state = -1;
                if (parList[3].StrU == "UP")
                {
                    state = 0;
                }

                if (parList[3].StrU == "DOWN")
                {
                    state = 1;
                }

                if (parList[3].StrU == "LOCKED")
                {
                    state = 2;
                }

                if (state < 0)
                {
                    return;
                }

                EventObj.ExEv_SkillLock(parList[2].Str, unchecked((uint)state));
            }

            if (parList[1].StrU == "PATHFIND" && parList[2].CardValid && parList[3].CardValid)
            {
                int z = parList.Count > 4 ? (int)parList[4].Int : UOVar.CharPosZ;
                EventObj.Pathfind(
                    unchecked((uint)parList[2].Int), unchecked((uint)parList[3].Int), z);
            }

            if (parList.Count < 6)
            {
                return;
            }

            if (parList[1].StrU == "EXMSG" && parList[3].CardValid && parList[4].CardValid)
            {
                EventObj.ExMsg(
                    EuoConversion.Sys26ToCard(parList[2].Str),
                    unchecked((uint)parList[3].Int),
                    unchecked((uint)parList[4].Int),
                    EuoConversion.ReplaceStr(GetParStr(5), "$", "\r\n"));
            }
        }

        private void ExEventProc()
        {
            if (parList[1].StrU == "DROPPD")
            {
                EventObj.ExEv_DropPD();
            }

            if (parList[1].StrU == "DRAG")
            {
                int amount = (int)parList[3].Int;
                if (amount < 1)
                {
                    amount = 1;
                }

                EventObj.ExEv_Drag(
                    EuoConversion.Sys26ToCard(parList[2].Str), unchecked((uint)amount));
            }

            if (parList[1].StrU == "DROPC")
            {
                int x = (int)parList[3].Int;
                int y = (int)parList[4].Int;
                if (x < 0)
                {
                    x = -1;
                }

                if (y < 0)
                {
                    y = -1;
                }

                EventObj.ExEv_DropC(EuoConversion.Sys26ToCard(parList[2].Str), x, y);
            }

            if (parList[1].StrU == "POPUP")
            {
                EventObj.ExEv_PopUp(EuoConversion.Sys26ToCard(parList[2].Str), 0, 0);
            }

            if (parList[1].StrU == "DROPG" && parList[2].CardValid && parList[3].CardValid)
            {
                int z = -1000;
                if (parList[4].IntValid)
                {
                    z = (int)parList[4].Int;
                }

                EventObj.ExEv_DropG(
                    unchecked((uint)parList[2].Int), unchecked((uint)parList[3].Int), z);
            }

            if (parList[1].StrU == "SKILLLOCK")
            {
                int state = LockState(parList[3].StrU);
                if (state < 0)
                {
                    return;
                }

                EventObj.ExEv_SkillLock(parList[2].Str, unchecked((uint)state));
            }

            if (parList[1].StrU == "STATLOCK")
            {
                int state = LockState(parList[3].StrU);
                if (state < 0)
                {
                    return;
                }

                EventObj.ExEv_StatLock(parList[2].Str, unchecked((uint)state));
            }

            if (parList[1].StrU == "RENAMEPET")
            {
                EventObj.ExEv_RenamePet(
                    EuoConversion.Sys26ToCard(parList[2].Str), parList[3].Str);
            }

            if (parList[1].StrU == "EQUIP")
            {
                string items = string.Empty;

                for (int i = 2; i < parList.Count; i++)
                {
                    uint id = EuoConversion.Sys26ToCard(parList[i].StrU, out bool converted);
                    if (converted)
                    {
                        items += NumStr(id, 4, false);
                    }
                }

                if (items.Length > 0)
                {
                    string packet = ((char)236) + NumStr((uint)(items.Length + 4), 2, true)
                        + NumStr((uint)(items.Length / 4), 1, true) + items;

                    EventObj.ExEv_Custom(Latin1.ToBytes(packet));
                }
            }
        }

        private static int LockState(string value)
        {
            if (value == "UP")
            {
                return 0;
            }

            if (value == "DOWN")
            {
                return 1;
            }

            if (value == "LOCKED")
            {
                return 2;
            }

            return -1;
        }

        /// <summary>The original's <c>NumStr</c>: Num packed into Len raw bytes.</summary>
        private static string NumStr(uint number, int length, bool bigEndian)
        {
            char[] result = new char[length];

            for (int i = 0; i < length; i++)
            {
                int shift = (bigEndian ? length - 1 - i : i) * 8;
                result[i] = (char)((number >> shift) & 0xFF);
            }

            return new string(result);
        }

        private void TileProc()
        {
            if (parList.Count < 2)
            {
                return;
            }

            if (parList[1].StrU == "INIT")
            {
                if (parList.Count < 3)
                {
                    UOCmd.TileInit();
                }
                else
                {
                    UOCmd.TileInit(parList[2].StrU == "NOOVERRIDES");
                }
            }

            if (parList.Count < 4)
            {
                return;
            }

            if (parList[1].StrU == "CNT"
                && parList[2].CardValid
                && parList[3].CardValid)
            {
                int facet = -1;
                if (parList.Count > 4 && parList[4].CardValid)
                {
                    facet = (int)parList[4].Int;
                }

                TileCount = UOCmd.TileCnt(
                    unchecked((uint)parList[2].Int), unchecked((uint)parList[3].Int), facet);
            }

            if (parList.Count < 5)
            {
                return;
            }

            if (parList[1].StrU == "GET"
                && parList[2].CardValid
                && parList[3].CardValid
                && parList[4].CardValid)
            {
                int facet = -1;
                if (parList.Count > 5 && parList[5].CardValid)
                {
                    facet = (int)parList[5].Int;
                }

                UOCmd.TileGet(
                    unchecked((uint)parList[2].Int),
                    unchecked((uint)parList[3].Int),
                    unchecked((uint)parList[4].Int),
                    facet);
            }
        }

        private void SetShopItemProc()
        {
            if (parList.Count < 3 || !parList[2].CardValid)
            {
                return;
            }

            UOCmd.SetShopItem(
                EuoConversion.Sys26ToCard(parList[1].StrU),
                unchecked((uint)parList[2].Int));
        }

        private void GetShopInfoProc()
        {
            UOCmd.GetShopInfo();
        }

        private void IgnoreItemProc()
        {
            if (parList.Count < 2)
            {
                return;
            }

            string list = parList.Count > 2 ? parList[2].StrU : string.Empty;

            if (parList[1].StrU != "RESET")
            {
                string remaining = parList[1].StrU;

                while (true)
                {
                    int at = remaining.IndexOf('_', StringComparison.Ordinal);
                    string item = at < 0 ? remaining : remaining.Substring(0, at);

                    UOCmd.IgnoreItem(EuoConversion.Sys26ToCard(item), list);

                    if (at < 0)
                    {
                        break;
                    }

                    remaining = remaining.Substring(at + 1);
                }
            }
            else
            {
                UOCmd.IgnoreItemReset(list);
            }
        }

        private void HideItemProc()
        {
            if (parList.Count < 2)
            {
                return;
            }

            uint id = EuoConversion.Sys26ToCard(parList[1].StrU, out bool converted);
            if (converted)
            {
                UOCmd.HideItem(id);
            }
        }

        private void ScanBuffsProc()
        {
            long filter = -1;

            if (parList.Count > 1 && parList[1].IntValid && parList[1].Int >= 0)
            {
                filter = parList[1].Int;
            }

            UOCmd.ScanBuffs(filter);
        }

        private void NextCPosProc()
        {
            if (parList.Count < 3 || !parList[1].IntValid || !parList[2].IntValid)
            {
                return;
            }

            UOVar.NextCPosX = (int)parList[1].Int;
            UOVar.NextCPosY = (int)parList[2].Int;
        }

        private void ChooseSkillProc()
        {
            if (parList.Count < 2)
            {
                return;
            }

            SkillBool = false;
            if (parList.Count > 2)
            {
                SkillBool = parList[2].StrU.StartsWith("R", StringComparison.Ordinal);
            }

            SkillStr = parList[1].StrU;
        }

        private void ContPosProc()
        {
            if (parList.Count < 3 || !parList[1].IntValid || !parList[2].IntValid)
            {
                return;
            }

            UOVar.ContPosX = (int)parList[1].Int;
            UOVar.ContPosY = (int)parList[2].Int;
        }

        private void TargetProc()
        {
            uint targetTime = 40;

            if (parList.Count > 1)
            {
                targetTime = ParseTicksOrSeconds(parList[1], 2);
            }

            uint started = unchecked((uint)Environment.TickCount);

            while (true)
            {
                if (UOVar.TargCurs)
                {
                    return;
                }

                if (!Delay(50))
                {
                    return;
                }

                if (unchecked((uint)Environment.TickCount) >= unchecked(started + targetTime * 50))
                {
                    return;
                }
            }
        }

        private void MsgProc()
        {
            UOCmd.Msg(EuoConversion.ReplaceStr(GetParStr(1), "$", "\r"));
            stdCommands.Wait(50, 0);
        }

        private void MoveProc()
        {
            if (parList.Count < 3 || !parList[1].CardValid || !parList[2].CardValid)
            {
                return;
            }

            uint accuracy = 2;
            uint timeout = 0;

            if (parList.Count > 3)
            {
                if (parList[3].CardValid)
                {
                    accuracy = unchecked((uint)parList[3].Int);
                }
                else if (parList[3].StrU == "A")
                {
                    accuracy = 0;
                }
            }

            if (parList.Count > 4)
            {
                timeout = ParseTicksOrSeconds(parList[4], 0);
            }

            UOCmd.Move(
                unchecked((uint)parList[1].Int),
                unchecked((uint)parList[2].Int),
                accuracy,
                unchecked(timeout * 50));
        }

        private void ClickProc()
        {
            if (parList.Count < 3 || !parList[1].CardValid || !parList[2].CardValid)
            {
                return;
            }

            int count = 1;
            bool left = true;
            bool down = true;
            bool up = true;
            bool fast = false;
            bool moveCursor = MCDefault;

            for (int i = 3; i < parList.Count; i++)
            {
                if (parList[i].StrU == "D")
                {
                    count *= 2;
                }

                if (parList[i].StrU == "X"
                    && i + 1 < parList.Count
                    && parList[i + 1].CardValid)
                {
                    count *= (int)parList[i + 1].Int;
                }

                if (parList[i].StrU == "R")
                {
                    left = false;
                }

                if (parList[i].StrU == "F")
                {
                    fast = true;
                }

                if (parList[i].StrU == "DMC")
                {
                    moveCursor = false;
                }

                if (parList[i].StrU == "MC")
                {
                    moveCursor = true;
                }

                if (parList[i].StrU == "G")
                {
                    up = false;
                }

                if (parList[i].StrU == "P")
                {
                    down = false;
                }

                if (parList[i].StrU == "N")
                {
                    up = false;
                    down = false;
                }
            }

            UOCmd.Click(
                unchecked((uint)parList[1].Int),
                unchecked((uint)parList[2].Int),
                unchecked((uint)count),
                left,
                down,
                up,
                fast,
                moveCursor);
        }

        private void KeyProc()
        {
            if (par.Count < 2)
            {
                return;
            }

            string modifiers = Latin1.AsciiUpper(GetParStr(2));
            bool ctrl = ByteString.Pos("CTRL", modifiers) > 0;
            bool alt = ByteString.Pos("ALT", modifiers) > 0;
            bool shift = ByteString.Pos("SHIFT", modifiers) > 0;

            UOCmd.Key(par[1], ctrl, alt, shift);
            stdCommands.Wait(5 * 50, 0);
        }

        private void IgnoreContProc()
        {
            if (parList.Count < 2)
            {
                return;
            }

            string value = parList[1].StrU;

            if (value == "RESET")
            {
                UOVar.IgnoreCont(0);
                return;
            }

            uint kind = EuoConversion.Sys26ToCard(value, out bool converted);
            if (converted && kind < 0x10000)
            {
                if (kind > 0)
                {
                    UOVar.IgnoreCont(kind);
                }
            }
            else
            {
                UOVar.IgnoreCont(value);
            }
        }

        private void CmpPixProc()
        {
            if (parList.Count < 2
                || parList[1].Int < 0
                || parList[1].Int >= pixData.Length)
            {
                return;
            }

            bool truth = parList.Count <= 2 || parList[2].StrU != "F";
            PixData pixel = pixData[(int)parList[1].Int];

            bool equal = stdCommands.GetPix(UOSel.HWnd, pixel.X, pixel.Y) == pixel.Col;
            if (equal != truth)
            {
                if (parList.Count > 3 && parList[3].IntValid)
                {
                    NextLine += (int)parList[3].Int;
                    return;
                }

                NextLine += (int)ScanForBlock();
            }
        }

        private void SavePixProc()
        {
            if (parList.Count < 4
                || !parList[1].CardValid
                || !parList[2].CardValid
                || parList[3].Int < 0
                || parList[3].Int >= pixData.Length)
            {
                return;
            }

            int index = (int)parList[3].Int;
            pixData[index].X = unchecked((uint)parList[1].Int);
            pixData[index].Y = unchecked((uint)parList[2].Int);

            if (parList.Count > 4 && parList[4].CardValid)
            {
                pixData[index].Col = unchecked((uint)parList[4].Int);
                return;
            }

            pixData[index].Col = UOCmd.GetPix(pixData[index].X, pixData[index].Y);
            pixCol = pixData[index].Col;
        }

        private void FindItemProc()
        {
            if (parList.Count < 2)
            {
                return;
            }

            uint value = 0;
            string flags = string.Empty;
            string suffix = string.Empty;

            FindInd = 1;

            if (parList.Count > 2)
            {
                if (parList[2].CardValid)
                {
                    FindInd = unchecked((uint)parList[2].Int);
                }

                flags = parList[parList.Count - 1].StrU;

                int at = flags.IndexOf('_');
                if (at >= 0)
                {
                    suffix = flags.Substring(at + 1);
                    flags = flags.Substring(0, at);
                }

                value = EuoConversion.SToCDef(suffix, 0, out bool converted);
                if (!converted)
                {
                    value = EuoConversion.Sys26ToCard(suffix);
                }
            }

            UOCmd.ScanItems(ByteString.Pos("A", flags) == 0);

            if (ByteString.Pos("C", flags) > 0)
            {
                if (suffix.Length == 0)
                {
                    UOCmd.FilterItems(ItemScanner.FilterContainer);
                }
                else
                {
                    UOCmd.FilterItems(ItemScanner.FilterContainer, value);
                }
            }

            if (ByteString.Pos("G", flags) > 0)
            {
                if (suffix.Length == 0)
                {
                    UOCmd.FilterItems(ItemScanner.FilterGround);
                }
                else
                {
                    UOCmd.FilterItems(ItemScanner.FilterGround, value);
                }
            }

            string types = parList[1].StrU;

            if (types.IndexOf('*') < 0)
            {
                string remaining = types;

                while (true)
                {
                    int at = remaining.IndexOf('_');
                    string one = at < 0 ? remaining : remaining.Substring(0, at);

                    value = EuoConversion.Sys26ToCard(one);
                    UOCmd.FilterItems(ItemScanner.FilterItemType, value);
                    UOCmd.FilterItems(ItemScanner.FilterItemId, value);

                    if (at < 0)
                    {
                        break;
                    }

                    remaining = remaining.Substring(at + 1);
                }
            }

            UOCmd.GetItem(FindInd - 1);

            if (UOCmd.Items.Result.ItemKind == -1)
            {
                UOCmd.Items.Result.ItemID = 85;
                UOCmd.Items.Result.ItemType = 85;
            }

            if (UOCmd.Items.Result.ContID == 0)
            {
                UOCmd.Items.Result.ContID = 85;
            }
        }

        private void ScanJournalProc()
        {
            UOCmd.Journal.Text = string.Empty;
            UpdateJournal();

            uint line = 1;
            if (parList.Count > 1 && parList[1].Int > 0)
            {
                line = unchecked((uint)parList[1].Int);
            }

            if (line > 500)
            {
                line = unchecked(JIndex - line);
            }
            else
            {
                line--;
            }

            if (line > 99)
            {
                return;
            }

            uint hidden = unchecked(JIndex - line);
            if (dJournal >= hidden)
            {
                return;
            }

            dJournalSave = hidden;
            UOCmd.GetJournal(line);
        }

        private void DeleteJournalProc()
        {
            dJournal = dJournalSave;
        }

        /// <summary>
        /// FINDJOURNAL: the oldest line since the bookmark with that colour and any of the texts,
        /// polled every tick. A match counts as the line last read, so DELETEJOURNAL hides it.
        /// </summary>
        private void FindJournalProc()
        {
            uint found = 0;

            if (parList.Count > 4)
            {
                long since = parList[1].IntValid ? parList[1].Int : 0;
                bool colorAny = parList[2].Str == JournalSearch.Any;
                long color = parList[2].IntValid ? parList[2].Int : -1;
                uint ticks = ParseTicksOrSeconds(parList[3], 40);

                string[] texts = new string[parList.Count - 4];
                for (int i = 0; i < texts.Length; i++)
                {
                    texts[i] = parList[i + 4].Str;
                }

                long start = Environment.TickCount64;
                long paused = 0;

                while (true)
                {
                    UpdateJournal();

                    found = JournalSearch.Search(
                        since, JIndex, dJournal, UOCmd.JournalEntry, colorAny, color, texts);

                    if (found > 0)
                    {
                        break;
                    }

                    if (Environment.TickCount64 - start - paused >= (long)ticks * 50)
                    {
                        break;
                    }

                    long before = Environment.TickCount64;
                    if (!Delay(50))
                    {
                        return;
                    }

                    long elapsed = Environment.TickCount64 - before;
                    if (elapsed > 50 + 250)
                    {
                        paused += elapsed - 50;
                    }
                }
            }

            jFound = UIntToStr(found);

            if (found > 0)
            {
                dJournalSave = found;
                UOCmd.GetJournal(JIndex - found);
            }
            else
            {
                UOCmd.GetJournal(uint.MaxValue);
            }
        }

        private void GetUOTitleProc()
        {
            StrRes = stdCommands.GetCliTitle(UOSel.HWnd);
        }

        private void SetUOTitleProc()
        {
            if (parList.Count > 1)
            {
                stdCommands.SetCliTitle(UOSel.HWnd, GetParStr(1));
            }
        }

        /// <summary>DISPLAY blocks on a modal box, so the interpreter lock is released while it does.</summary>
        private void DisplayProc()
        {
            if (parList.Count < 2)
            {
                return;
            }

            int first = 1;
            string type = "OK";

            if (parList.Count > 2)
            {
                if (parList[1].StrU == "OK")
                {
                    first = 2;
                }

                if (parList[1].StrU == "OKCANCEL")
                {
                    first = 2;
                }

                if (parList[1].StrU == "YESNO")
                {
                    first = 2;
                }

                if (parList[1].StrU == "YESNOCANCEL")
                {
                    first = 2;
                }
            }

            if (first == 2)
            {
                type = parList[1].StrU;
            }

            interpreterLock.EndWrite();
            try
            {
                stdCommands.Display(UOSel.HWnd, GetParStr(first), type);
            }
            finally
            {
                interpreterLock.BeginWrite();
            }
        }

        private void ExecuteProc()
        {
            if (parList.Count < 2)
            {
                return;
            }

            stdCommands.Execute(parList[1].Str, GetParStr(2), true);
            stdCommands.Wait(40 * 50, 0);
        }

        private void ShutdownProc()
        {
            bool force = parList.Count > 1 && parList[1].StrU == "FORCE";
            stdCommands.Shutdown(force);
            stdCommands.Wait(40 * 50, 0);
        }

        private void TerminateProc()
        {
            if (parList.Count < 2)
            {
                return;
            }

            if (parList[1].StrU == "EUO")
            {
                ResInt = RES_CLOSE;
            }

            if (parList[1].StrU == "UO")
            {
                UOCmd.CloseClient();
                stdCommands.Wait(20 * 50, 0);
            }
        }

        private void UOXLProc()
        {
            if (parList.Count < 2)
            {
                return;
            }

            if (parList[1].StrU == "NEW")
            {
                UOCmd.OpenClient(true);
            }

            if (parList[1].StrU == "SWAP")
            {
                UOSel.SelectClient(UOSel.Nr % UOSel.Cnt + 1);
            }
        }

        /// <summary>
        /// BREAK/CONTINUE: walk forward to the end of the innermost loop. A brace closes the
        /// innermost block, REPEAT/UNTIL form a loop pair, and a FOR/WHILE/ELSE line is recognised
        /// by its record in the frame's info list.
        /// </summary>
        private void ContinueBreakProc()
        {
            int depth = 1;
            int line = NextLine;

            while (true)
            {
                if (line >= ScrList.Scr.Count)
                {
                    return;
                }

                string command = GetCmd(line);

                if (command.Length == 1 || command.Length == 5 || command.Length == 6)
                {
                    if (command == "}")
                    {
                        depth--;
                    }
                    else if (command == "{")
                    {
                        depth++;
                    }
                    else if (command == "UNTIL")
                    {
                        depth--;
                    }
                    else if (command == "REPEAT")
                    {
                        depth++;
                    }
                }

                if (depth < 1)
                {
                    depth++;

                    if (command == "UNTIL")
                    {
                        break;
                    }

                    SortedSearch.FindSortedPos(
                        ScrList.Info.Keys, IntToStr(line) + " ", out int at);

                    if (at < ScrList.Info.Count && ScrList.Info.ObjectAt(at) == (uint)line)
                    {
                        break;
                    }
                }

                line++;
            }

            if (parList[0].StrU == "BREAK")
            {
                line++;
            }

            NextLine = line;
        }

        /// <summary>
        /// SQL OPEN|CLOSE|EXEC|QUERY|ROW|SAVE|LOAD|DELETE. The engine is EuoSql; this method only
        /// parses the line and moves values in and out of script variables.
        ///
        /// EXEC and QUERY take the statement verbatim from the raw source line -- no variable
        /// substitution, comma/dot gluing or space collapsing -- because the variables in it are
        /// bound by the engine. SAVE/LOAD/DELETE take their variable names from the raw words for
        /// the same reason. The lock is released while SQLite works so the UI never waits on a
        /// query or a lock wait; GetVar/SetVar take it again by themselves.
        /// </summary>
        private void SqlProc()
        {
            string sub = parList.Count > 1 ? parList[1].StrU : string.Empty;

            if (sub == "ROW")
            {
                if (parList[2].IntValid
                    && parList[2].Int >= 1
                    && parList[2].Int <= sql.RowCount)
                {
                    SqlLoadRow((int)parList[2].Int - 1);
                    sqlRes = "OK";
                }
                else
                {
                    sqlRes = "row " + GetParStr(2) + " out of range (1.."
                        + IntToStr(sql.RowCount) + ")";
                }

                return;
            }

            string argument = string.Empty;
            string error = string.Empty;
            bool ok = false;
            int count = 0;
            List<string> names = new List<string>();
            List<string> values = new List<string>();

            if (sub == "EXEC" || sub == "QUERY")
            {
                argument = SqlStatementText(RawLineText());
            }
            else if (sub == "OPEN")
            {
                argument = GetParStr(2);

                if (argument.Length > 0 && Latin1.AsciiLower(argument) != ":memory:")
                {
                    if (!IsAbsolutePath(argument) && !IsDrivePath(argument))
                    {
                        argument = GetVar("#curpath") + argument;
                    }
                }
            }
            else if (sub == "SAVE" || sub == "LOAD" || sub == "DELETE")
            {
                Parameterize(RawLineText(), names);

                for (int i = 1; i <= 2; i++)
                {
                    if (names.Count > 0)
                    {
                        names.RemoveAt(0);
                    }
                }

                if (names.Count == 0)
                {
                    error = "no variables given";
                }

                for (int i = 0; i < names.Count; i++)
                {
                    if (!ScriptWords.IsVar(names[i])
                        || (names[i][0] != '%' && names[i][0] != '!'))
                    {
                        error = "not a % or ! variable: " + names[i];
                        break;
                    }
                }
            }
            else if (sub != "CLOSE")
            {
                error = "unknown SQL command: " + GetParStr(1);
            }

            if (error.Length == 0)
            {
                interpreterLock.EndWrite();
                try
                {
                    try
                    {
                        if (sub == "OPEN")
                        {
                            ok = sql.Open(argument);
                        }
                        else if (sub == "CLOSE")
                        {
                            sql.Close();
                            ok = true;
                        }
                        else if (sub == "EXEC")
                        {
                            ok = sql.Run(argument, false, SqlGetVar);
                        }
                        else if (sub == "QUERY")
                        {
                            ok = sql.Run(argument, true, SqlGetVar);
                        }
                        else if (sub == "SAVE")
                        {
                            ok = sql.KvSave(names, SqlGetVar, out count);
                        }
                        else if (sub == "LOAD")
                        {
                            ok = sql.KvLoad(names, values, out count);
                        }
                        else if (sub == "DELETE")
                        {
                            ok = sql.KvDelete(names, out count);
                        }

                        if (!ok)
                        {
                            error = sql.LastError;
                        }
                    }
                    catch (Exception exception)
                    {
                        ok = false;
                        error = exception.Message;
                    }
                }
                finally
                {
                    interpreterLock.BeginWrite();
                }
            }

            sqlRes = ok ? "OK" : error;

            if (sub == "OPEN" || sub == "CLOSE" || sub == "QUERY")
            {
                sqlCnt = sql.RowCount;
            }

            if (sub == "EXEC" || sub == "QUERY")
            {
                sqlChanges = 0;

                if (ok)
                {
                    sqlChanges = sql.Changes;
                    sqlLastID = sql.LastID;
                }
            }

            if (sub == "SAVE" || sub == "LOAD" || sub == "DELETE")
            {
                sqlChanges = count;
            }

            if (sub == "QUERY" && sqlCnt > 0)
            {
                SqlLoadRow(0);
            }

            if (sub == "LOAD")
            {
                for (int i = 0; i < values.Count; i++)
                {
                    int at = values[i].IndexOf('=');
                    if (at >= 0)
                    {
                        SetVar(values[i].Substring(0, at), values[i].Substring(at + 1));
                    }
                }
            }
        }

        /// <summary>The SQL statement after the command and sub-command, verbatim.</summary>
        private static string SqlStatementText(string line)
        {
            int at = 1;
            int words = 0;

            while (at <= line.Length && words < 2)
            {
                while (at <= line.Length && (line[at - 1] == '\t' || line[at - 1] == ' '))
                {
                    at++;
                }

                while (at <= line.Length && line[at - 1] != '\t' && line[at - 1] != ' ')
                {
                    at++;
                }

                words++;
            }

            return ByteString.Trim(ByteString.Copy(line, at, int.MaxValue));
        }

        /// <summary>The original's extra "C:/" spelling; "C:\" is already absolute.</summary>
        private static bool IsDrivePath(string path)
        {
            return path.Length >= 3 && path[1] == ':' && path[2] == '/';
        }

        private void SqlLoadRow(int row)
        {
            for (int column = 0; column < sql.ColCount; column++)
            {
                SetVar("%" + sql.ColName(column), sql.Cell(row, column));
            }
        }

        private string SqlGetVar(string name)
        {
            return GetVar(name);
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Control flow: IF/ELSE, FOR, WHILE/UNTIL, GOTO, GOSUB/SUB/RETURN and CALL.
        ////////////////////////////////////////////////////////////////////////////////

        /// <summary>
        /// IF. The condition is evaluated from word 1; the body is a brace block or the count in
        /// word 2. A false condition skips it. The original's extended ELSE lookahead then records
        /// the branch state for the ELSE line, tolerating blank lines but no other line.
        /// </summary>
        private void IfProc()
        {
            if (parList.Count < 2)
            {
                return;
            }

            int bodyStart = NextLine;

            Eval(1);
            int skip = (int)ScanForBlock();

            if (skip < 2 && parList.Count > 2 && parList[2].IntValid)
            {
                skip = (int)parList[2].Int;
            }

            ElseFlag = true;
            if (parList[1].Int != -1)
            {
                ElseFlag = false;
                NextLine += skip;
            }

            int elseLine = bodyStart + skip - 1;

            while (true)
            {
                elseLine++;
                if (elseLine >= ScrList.Scr.Count)
                {
                    return;
                }

                string command = GetCmd(elseLine);
                if (command == "ELSE")
                {
                    break;
                }

                if (command.Length != 0)
                {
                    return;
                }
            }

            SortedSearch.FindSortedPos(
                ScrList.Info.Keys, IntToStr(elseLine) + " ", out int at);

            if (at < ScrList.Info.Count && ScrList.Info.ObjectAt(at) == (uint)elseLine)
            {
                ScrList.Info.Delete(at);
            }

            ScrList.Info.InsertObject(
                at,
                IntToStr(elseLine) + " ELSE " + (ElseFlag ? "TRUE" : "FALSE"),
                (uint)elseLine);
        }

        /// <summary>ELSE skips its body when the matching IF chose the true branch.</summary>
        private void ElseProc()
        {
            if (!ElseFlag)
            {
                return;
            }

            int skip = (int)ScanForBlock();
            if (skip < 2 && parList.Count > 1 && parList[1].IntValid)
            {
                skip = (int)parList[1].Int;
            }

            NextLine += skip;
        }

        /// <summary>
        /// FOR stores the loop record on the closing line: the variable is advanced there and the
        /// line jumps back to the saved body start. A descending loop is the same with '-'.
        /// </summary>
        private void ForProc()
        {
            if (parList.Count < 4)
            {
                return;
            }

            if (!ScriptWords.IsVar(parList[1].Str))
            {
                return;
            }

            if (!parList[2].IntValid || !parList[3].IntValid)
            {
                return;
            }

            int closing = NextLine - 1 + (int)ScanForBlock();
            SetVar(parList[1].Str, parList[2].Str);

            string direction = parList[2].Int > parList[3].Int ? "-" : "+";

            SortedSearch.FindSortedPos(
                ScrList.Info.Keys, IntToStr(closing) + " ", out int at);

            if (at < ScrList.Info.Count && ScrList.Info.ObjectAt(at) == (uint)closing)
            {
                ScrList.Info.Delete(at);
            }

            ScrList.Info.InsertObject(
                at,
                IntToStr(closing) + " FOR " + parList[1].Str + " " + parList[3].Str + " "
                    + direction + " " + IntToStr(NextLine),
                (uint)closing);
        }

        /// <summary>
        /// WHILE: a false condition jumps past the block; a true one records the condition line on
        /// the closing line, where LineInfo sends execution back for the next test.
        /// </summary>
        private void WhileProc()
        {
            if (parList.Count < 2)
            {
                return;
            }

            int closing = NextLine - 1 + (int)ScanForBlock();

            Eval(1);
            if (parList[1].Int != -1)
            {
                NextLine = closing + 1;
                return;
            }

            SortedSearch.FindSortedPos(
                ScrList.Info.Keys, IntToStr(closing) + " ", out int at);

            if (at < ScrList.Info.Count && ScrList.Info.ObjectAt(at) == (uint)closing)
            {
                ScrList.Info.Delete(at);
            }

            ScrList.Info.InsertObject(
                at,
                IntToStr(closing) + " WHILE " + IntToStr(NextLine - 1),
                (uint)closing);
        }

        /// <summary>
        /// UNTIL: false scans backward to the matching REPEAT and jumps to the line after it; true
        /// falls through. The backward scan counts nested REPEAT/UNTIL pairs so an inner loop does
        /// not capture the outer one.
        /// </summary>
        private void UntilProc()
        {
            if (parList.Count < 2)
            {
                return;
            }

            Eval(1);
            if (parList[1].Int == -1)
            {
                return;
            }

            int depth = 1;
            int line = NextLine - 2;

            while (line >= 0)
            {
                string command = GetCmd(line);

                if (command == "UNTIL")
                {
                    depth++;
                }

                if (command == "REPEAT")
                {
                    depth--;
                }

                if (depth < 1)
                {
                    break;
                }

                line--;
            }

            if (line >= 0)
            {
                NextLine = line + 1;
            }
        }

        /// <summary>
        /// GOTO searches outward from the current line in both directions, testing the forward
        /// line before the backward one at each equal distance. A label keeps its colon.
        /// </summary>
        private void GoToProc()
        {
            if (parList.Count < 2)
            {
                return;
            }

            string label = parList[1].StrU;
            if (label.Length == 0 || label[label.Length - 1] != ':')
            {
                label += ":";
            }

            int forward = NextLine - 1;
            int backward = forward;

            while (true)
            {
                forward++;
                backward--;

                bool hasForward = forward < ScrList.Scr.Count;
                bool hasBackward = backward >= 0;

                if (hasForward && GetCmd(forward) == label)
                {
                    NextLine = forward + 1;
                    return;
                }

                if (hasBackward && GetCmd(backward) == label)
                {
                    NextLine = backward + 1;
                    return;
                }

                if (!hasForward && !hasBackward)
                {
                    return;
                }
            }
        }

        /// <summary>
        /// GOSUB resolves a SUB name backward from the end, so a duplicate name means the last
        /// definition. The return line and arguments are recorded before the jump.
        /// </summary>
        private void GoSubProc()
        {
            if (parList.Count < 2)
            {
                return;
            }

            for (int line = ScrList.Scr.Count - 1; line >= 0; line--)
            {
                if (GetCmd(line) != "SUB")
                {
                    continue;
                }

                Parameterize(ScrList.Scr[line], par2);
                if (par2.Count < 2)
                {
                    continue;
                }

                if (Latin1.AsciiUpper(par2[1]) != parList[1].StrU)
                {
                    continue;
                }

                ScrList.AddSub((uint)NextLine, par2[1]);
                NextLine = line + 1;

                SetVar("%0", IntToStr(parList.Count - 2));
                for (int i = 1; i <= parList.Count - 2; i++)
                {
                    SetVar("%" + IntToStr(i), parList[i + 1].Str);
                }

                return;
            }
        }

        /// <summary>SUB skips its body; with no brace block, it finds the next RETURN.</summary>
        private void SubProc()
        {
            int skip = (int)ScanForBlock();
            if (skip > 1)
            {
                NextLine += skip;
                return;
            }

            for (int line = NextLine; line < ScrList.Scr.Count; line++)
            {
                if (GetCmd(line) == "RETURN")
                {
                    NextLine = line + 1;
                    break;
                }
            }
        }

        /// <summary>RETURN pops a GOSUB frame and can return one expression through #Result.</summary>
        private void ReturnProc()
        {
            if (ScrList.SubLevel < 1)
            {
                return;
            }

            NextLine = (int)ScrList.DelSub();

            Result = "N/A";
            if (parList.Count < 2)
            {
                return;
            }

            Eval(1);
            Result = parList[1].Str;
        }

        /// <summary>
        /// CALL loads another script file into a new frame. The name resolves like GOSUB/PATH
        /// names: relative to #CurPath, then with .txt and .euo.
        /// </summary>
        private void CallProc()
        {
            if (parList.Count < 2)
            {
                return;
            }

            string path = ResolveCallFile(parList[1].Str);
            if (path.Length == 0)
            {
                return;
            }

            ScrList.AddCall((uint)NextLine, path);
            ScrList.Scr.Clear();

            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                ScrList.Scr.Add(Latin1.FromUtf8Text(line));
            }

            NextLine = 0;

            SetVar("%0", IntToStr(parList.Count - 2));
            for (int i = 1; i <= parList.Count - 2; i++)
            {
                SetVar("%" + IntToStr(i), parList[i + 1].Str);
            }
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Variables: namespaces and DELETEVAR.
        ////////////////////////////////////////////////////////////////////////////////

        private void NameSpaceProc()
        {
            if (parList.Count < 2)
            {
                return;
            }

            if (parList[1].StrU == "PUSH")
            {
                NameSpaceFrame frame = new NameSpaceFrame();
                frame.Name = vars.NSName;
                frame.Global = vars.NSType == NSType.Global;
                nsStack.Add(frame);
            }

            if (parList[1].StrU == "POP" && nsStack.Count > 0)
            {
                NameSpaceFrame frame = nsStack[nsStack.Count - 1];
                vars.NSName = frame.Name;
                vars.NSType = frame.Global ? NSType.Global : NSType.Local;
                nsStack.RemoveAt(nsStack.Count - 1);
            }

            if (parList[1].StrU == "CLEAR")
            {
                if (vars.NSType == NSType.Global)
                {
                    vars.NSGlobal.DelVars("!" + vars.NSName + "~", false);
                }
                else
                {
                    vars.NSLocal.DelVars("!" + vars.NSName + "~", false);
                }
            }

            if (parList.Count < 3)
            {
                return;
            }

            if (parList[1].StrU == "LOCAL" && ScriptWords.IsVar("%" + parList[2].StrU))
            {
                vars.NSName = parList[2].StrU;
                vars.NSType = NSType.Local;
            }

            if (parList[1].StrU == "GLOBAL" && ScriptWords.IsVar("%" + parList[2].StrU))
            {
                vars.NSName = parList[2].StrU;
                vars.NSType = NSType.Global;
            }
        }

        private void DeleteVarProc()
        {
            if (parList.Count < 2)
            {
                return;
            }

            vars.UserVars.DelVars("%" + parList[1].StrU, true);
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
                if (menuLogic == MenuLogic.Menu15)
                {
                    menu15?.Stop();
                }
                else
                {
                    menu16?.Stop();
                }
            }

            menuForced = forced;
            menuLogic = newLogic;

            if (newLogic == MenuLogic.Menu15)
            {
                menu15?.Start();
            }
            else
            {
                menu16?.Start();
            }

            menuButtonFallback = string.Empty;
            menuResFallback = "N/A";
        }

        /// <summary>
        /// The MENU command: 1.6 delegates the whole line to its own Run; 1.5 runs the
        /// interpreter-side parser in Menu15. A 1.6-only word under a 1.5 logic leaves the
        /// once-per-run notice, exactly as the Pascal did.
        /// </summary>
        private void MenuProc()
        {
            if (parList.Count < 2 || parList[1].StrU == "REFORGE")
            {
                return;
            }

            if (menuLogic == MenuLogic.Menu16)
            {
                menu16?.Run(parList);
                return;
            }

            if (MenuSelect.IsMenu16Only(parList[1].StrU))
            {
                NoteMenu16Needed(parList[1].StrU);
            }

            menu15?.Run(parList);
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
            pathFromSet = false;
            pathGoalSet = false;
            pathLogFile = string.Empty;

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
