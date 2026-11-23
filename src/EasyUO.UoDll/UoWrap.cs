// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using EasyUO.Common.Text;
using EasyUO.Engine.Client;
using EasyUO.Engine.Pathfinding;

namespace EasyUO.UoDll
{
    /// <summary>
    /// Port of <c>uo/uowrap.pas</c>: the stack-based dispatch layer behind <c>uo.dll</c>. It
    /// maps a caller's names to the engine's variables and commands, with
    /// <see cref="Query"/> and <see cref="Execute"/> as the generic entry points and
    /// <see cref="UoTables.Functions"/> as the 171-row name table.
    ///
    /// The engine objects are the app's own: a <see cref="ClientSelector"/> finds the running
    /// clients, <see cref="ClientVariables"/> reads and writes the client's memory,
    /// <see cref="ClientCommands"/> is the command set and <see cref="ClientEvents"/> the event
    /// side. The external API therefore sees exactly what a script sees.
    /// </summary>
    public sealed class UoWrap : IDisposable
    {
        public const int ResOk = 0;
        public const int ErrNotFound = -1;
        public const int ErrWrongPar = -2;
        public const int ErrGeneric = -3;

        private static readonly string[] ErrStrings =
        {
            "ERR_GENERIC",
            "ERR_WRONGPAR",
            "ERR_NOTFOUND",
            "RES_OK",
        };

        private const string InitString =
            " local exec = ..."
            + " local function ge(...) return exec(\"Get\",...) end"
            + " local function se(...) return exec(\"Set\",...) end"
            + " local function ca(...) return exec(\"Call\",...) end"
            + " local function ty(...) return exec(\"Type\",...) end"
            + " local function he(...) return exec(\"Help\",...) end"
            + " local mt = {"
            + "   __index = function(t,k)"
            + "     if ty(k)==3 then"
            + "       return function(...) return ca(k,...) end"
            + "     end"
            + "     return ge(k)"
            + "   end,"
            + "   __newindex = function(t,k,v)"
            + "     se(k,v)"
            + "   end,"
            + "   __help = he,"
            + " }"
            + " UO = setmetatable({},mt)"
            + " return nil";

        /// <summary>The Pascal <c>DelayProc(Duration, Info)</c>: a one-byte Boolean return.</summary>
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        [return: MarshalAs(UnmanagedType.I1)]
        public delegate bool DelayProc(uint duration, IntPtr info);

        private readonly ClientSelector selector;
        private readonly ClientVariables variables;
        private readonly ClientCommands commands;
        private readonly ClientEvents events;
        private DelayProc delayProc;
        private IntPtr delayInfo;
        private bool disposed;

        public UoWrap()
        {
            Stack = new Stack();
            selector = new ClientSelector();
            variables = new ClientVariables(selector);
            commands = new ClientCommands(selector, variables, Delay);
            events = new ClientEvents(selector, variables, Delay, null);
        }

        /// <summary>The value stack, as the exports see it.</summary>
        public Stack Stack { get; private set; }

        /// <summary>A selector's client index has changed, for the tests.</summary>
        public ClientSelector Selector
        {
            get { return selector; }
        }

        public ClientVariables Variables
        {
            get { return variables; }
        }

        public ClientCommands Commands
        {
            get { return commands; }
        }

        public ClientEvents Events
        {
            get { return events; }
        }

        /// <summary><c>TUOWrap.MDelay</c>: the caller's delay callback, or a sleep.</summary>
        public bool Delay(uint duration)
        {
            if (delayProc == null)
            {
                Thread.Sleep((int)duration);
                return true;
            }

            // This is a way out of the DLL: the callback may call back in from another thread,
            // so it must not see (and clean) the stack of the call that is waiting.
            Stack save = Stack;
            Stack = new Stack();

            try
            {
                return delayProc(duration, delayInfo);
            }
            finally
            {
                Stack = save;
            }
        }

        /// <summary><c>TUOWrap.Query</c>: the generic introspection call.</summary>
        public int Query()
        {
            Stack.Mark();

            try
            {
                int code = UoLookup.Check(
                    Stack.GetStringText(1), Stack, 2, UoTables.Commands, true, UoKind.Query);

                switch (code)
                {
                    case 1:
                        SetDelay(Stack.GetPointer(2), Stack.GetPointer(3));
                        return ResOk;

                    case 3:
                        for (int i = 0; i < UoTables.Commands.Length; i++)
                        {
                            if (UoTables.Commands[i].Kind == UoKind.Command)
                            {
                                Stack.PushStrVal(UoTables.Commands[i].Name);
                            }
                        }

                        return ResOk;

                    case 4:
                        int error = Stack.GetInteger(2);
                        Stack.PushStrVal(
                            error < -3 || error > 0 ? "ERR_UNKNOWNERR" : ErrStrings[error + 3]);
                        return ResOk;

                    case 5:
                        Stack.PushStrVal("CEIKD");
                        return ResOk;

                    case 6:
                        Stack.PushStrVal(InitString);
                        return ResOk;

                    case 7:
                        for (int i = 0; i < UoTables.Functions.Length; i++)
                        {
                            if (i == 0
                                || string.CompareOrdinal(
                                    UoTables.Functions[i].Name,
                                    UoTables.Functions[i - 1].Name) != 0)
                            {
                                Stack.PushStrVal(UoTables.Functions[i].Name);
                            }
                        }

                        return ResOk;

                    default:
                        return code;
                }
            }
            finally
            {
                Stack.Clean();
            }
        }

        /// <summary><c>TUOWrap.Execute</c>: Get, Set, Call, Type or Help for the name on the stack.</summary>
        public int Execute()
        {
            Stack.Mark();

            try
            {
                string name = Stack.GetStringText(2);

                int code = UoLookup.Check(
                    Stack.GetStringText(1), Stack, 2, UoTables.Commands, true, UoKind.Command);

                switch (code)
                {
                    case 1:
                        return Get(name);

                    case 2:
                        return Set(name);

                    case 3:
                        return Call(name);

                    case 4:
                        return Type(name);

                    case 5:
                        return ResOk;

                    default:
                        return code;
                }
            }
            finally
            {
                Stack.Clean();
            }
        }

        private void SetDelay(IntPtr procedure, IntPtr info)
        {
            delayProc = procedure == IntPtr.Zero
                ? null
                : Marshal.GetDelegateForFunctionPointer<DelayProc>(procedure);
            delayInfo = info;
        }

        /// <summary><c>TUOWrap.MType</c>: a name's kind, then one parameter mask per signature.</summary>
        private int Type(string name)
        {
            int first = UoLookup.FindFirst(UoTables.Functions, name);

            if (first < 0)
            {
                return ErrNotFound;
            }

            Stack.PushInteger((int)UoTables.Functions[first].Kind);

            for (int at = first; at >= 0; at = UoLookup.FindNext(UoTables.Functions, first, at))
            {
                Stack.PushStrVal(UoTables.Functions[at].Parameters);
            }

            return ResOk;
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Get

        private int Get(string name)
        {
            // The mask on a variable row is its result type, not a parameter list.
            int code = UoLookup.Check(
                name, Stack, 3, UoTables.Functions, false, UoKind.ReadOnly, UoKind.ReadWrite);

            switch (code)
            {
                case 177: Stack.PushStrVal(variables.CliTitle); break;
                case 178: Stack.PushBoolean(variables.TargCurs); break;
                case 179: Stack.PushInteger((int)variables.RHandID); break;
                case 180: Stack.PushInteger(variables.NextCPosY); break;
                case 181: Stack.PushInteger(variables.NextCPosX); break;
                case 182: Stack.PushInteger(variables.LTargetZ); break;
                case 183: Stack.PushInteger(variables.LTargetY); break;
                case 184: Stack.PushInteger(variables.LTargetX); break;
                case 185: Stack.PushInteger((int)variables.LTargetTile); break;
                case 186: Stack.PushInteger((int)variables.LTargetKind); break;
                case 187: Stack.PushInteger((int)variables.LTargetID); break;
                case 188: Stack.PushInteger((int)variables.LSpell); break;
                case 189: Stack.PushInteger((int)variables.LSkill); break;
                case 190: Stack.PushInteger((int)variables.LShard); break;
                case 191: Stack.PushInteger((int)variables.LObjectID); break;
                case 192: Stack.PushInteger((int)variables.LHandID); break;
                case 193: Stack.PushInteger(variables.ContPosY); break;
                case 194: Stack.PushInteger(variables.ContPosX); break;
                case 195: Stack.PushInteger((int)variables.CliYRes); break;
                case 196: Stack.PushInteger((int)variables.CliXRes); break;
                case 197: Stack.PushInteger((int)variables.CliTop); break;
                case 198: Stack.PushInteger((int)selector.Nr); break;
                case 199: Stack.PushInteger((int)variables.CliLeft); break;
                case 200: Stack.PushInteger((int)variables.LLiftedType); break;
                case 201: Stack.PushInteger((int)variables.CharType); break;
                case 202: Stack.PushInteger(variables.Dex); break;
                case 203: Stack.PushInteger(variables.Followers); break;
                case 204: Stack.PushInteger((int)variables.CharID); break;
                case 205: Stack.PushStrVal(variables.CliVer); break;
                case 206: Stack.PushInteger(variables.AR); break;
                case 207: Stack.PushInteger((int)variables.CharDir); break;
                case 208: Stack.PushInteger(variables.Hits); break;
                case 209: Stack.PushInteger(variables.MaxFol); break;
                case 210: Stack.PushInteger(variables.MaxStam); break;
                case 211: Stack.PushBoolean(variables.CliLogged); break;
                case 212: Stack.PushInteger(variables.CR); break;
                case 213: Stack.PushInteger((int)variables.ContSizeX); break;
                case 214: Stack.PushStrVal(variables.CliLang); break;
                case 215: Stack.PushInteger(variables.Mana); break;
                case 216: Stack.PushInteger((int)variables.ContSizeY); break;
                case 217: Stack.PushInteger((int)variables.LLiftedID); break;
                case 218: Stack.PushStrVal(variables.Shard); break;
                case 219: Stack.PushStrVal(variables.SysMsg); break;
                case 220: Stack.PushStrVal(variables.ContName); break;
                case 221: Stack.PushInteger(variables.ER); break;
                case 222: Stack.PushInteger(variables.MaxHits); break;
                case 223: Stack.PushInteger(variables.CharPosZ); break;
                case 224: Stack.PushInteger((int)variables.BackpackID); break;
                case 225: Stack.PushInteger(variables.FR); break;
                case 226: Stack.PushInteger(variables.MaxDmg); break;
                case 227: Stack.PushInteger(variables.Str); break;
                case 228: Stack.PushInteger(variables.Weight); break;
                case 229: Stack.PushInteger((int)variables.ContID); break;
                case 230: Stack.PushInteger((int)variables.LLiftedKind); break;
                case 231: Stack.PushInteger(variables.Luck); break;
                case 232: Stack.PushInteger(variables.CharPosY); break;
                case 233: Stack.PushInteger(variables.MaxMana); break;
                case 234: Stack.PushInteger(variables.Int); break;
                case 235: Stack.PushInteger(variables.MaxStats); break;
                case 236: Stack.PushInteger((int)variables.ContType); break;
                case 237: Stack.PushStrVal(variables.CharStatus); break;
                case 238: Stack.PushInteger((int)variables.ContKind); break;
                case 239: Stack.PushInteger(variables.MaxWeight); break;
                case 240: Stack.PushStrVal(variables.CharName); break;
                case 241: Stack.PushInteger((int)variables.EnemyID); break;
                case 242: Stack.PushInteger(variables.Gold); break;
                case 243: Stack.PushInteger(variables.Sex); break;
                case 244: Stack.PushInteger(variables.MinDmg); break;
                case 245: Stack.PushInteger(variables.Stamina); break;
                case 246: Stack.PushInteger(variables.CharPosX); break;
                case 247: Stack.PushInteger((int)selector.Cnt); break;
                case 248: Stack.PushInteger(variables.PR); break;
                case 249: Stack.PushInteger((int)variables.EnemyHits); break;
                case 250: Stack.PushInteger(variables.TP); break;
                case 251: Stack.PushInteger((int)variables.CursKind); break;
                case 252: Stack.PushInteger((int)variables.LObjectType); break;
                case 253: Stack.PushInteger(variables.CursorX); break;
                case 254: Stack.PushInteger(variables.CursorY); break;
                case 255: Stack.PushBoolean(commands.BuffBarOpen()); break;
                case 256: Stack.PushInteger((int)commands.MountID()); break;
                case 257: Stack.PushInteger((int)commands.MountType()); break;
                default: return code;
            }

            return ResOk;
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Set

        private int Set(string name)
        {
            int code = UoLookup.Check(
                name, Stack, 3, UoTables.Functions, true, UoKind.ReadWrite);

            switch (code)
            {
                case 177: variables.CliTitle = Stack.GetStringText(3); break;
                case 178: variables.TargCurs = Stack.GetBoolean(3); break;
                case 179: variables.RHandID = (uint)Stack.GetInteger(3); break;
                case 180: variables.NextCPosY = Stack.GetInteger(3); break;
                case 181: variables.NextCPosX = Stack.GetInteger(3); break;
                case 182: variables.LTargetZ = Stack.GetInteger(3); break;
                case 183: variables.LTargetY = Stack.GetInteger(3); break;
                case 184: variables.LTargetX = Stack.GetInteger(3); break;
                case 185: variables.LTargetTile = (uint)Stack.GetInteger(3); break;
                case 186: variables.LTargetKind = (uint)Stack.GetInteger(3); break;
                case 187: variables.LTargetID = (uint)Stack.GetInteger(3); break;
                case 188: variables.LSpell = (uint)Stack.GetInteger(3); break;
                case 189: variables.LSkill = (uint)Stack.GetInteger(3); break;
                case 190: variables.LShard = (uint)Stack.GetInteger(3); break;
                case 191: variables.LObjectID = (uint)Stack.GetInteger(3); break;
                case 192: variables.LHandID = (uint)Stack.GetInteger(3); break;
                case 193: variables.ContPosY = Stack.GetInteger(3); break;
                case 194: variables.ContPosX = Stack.GetInteger(3); break;
                case 195: variables.CliYRes = (uint)Stack.GetInteger(3); break;
                case 196: variables.CliXRes = (uint)Stack.GetInteger(3); break;
                case 197: variables.CliTop = (uint)Stack.GetInteger(3); break;
                case 198: selector.SelectClient((uint)Stack.GetInteger(3)); break;
                case 199: variables.CliLeft = (uint)Stack.GetInteger(3); break;
                default: return code;
            }

            return ResOk;
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Call

        private int Call(string name)
        {
            int code = UoLookup.Check(
                name, Stack, 3, UoTables.Functions, true, UoKind.Method);

            switch (code)
            {
                case 3:
                    commands.Click(
                        (uint)Stack.GetInteger(3), (uint)Stack.GetInteger(4),
                        (uint)Stack.GetInteger(5),
                        Stack.GetBoolean(6), Stack.GetBoolean(7), Stack.GetBoolean(8),
                        Stack.GetBoolean(9), Stack.GetBoolean(10));
                    break;

                case 4:
                    commands.Key(
                        Stack.GetStringText(3), Stack.GetBoolean(4), Stack.GetBoolean(5),
                        Stack.GetBoolean(6));
                    break;

                case 5:
                    Stack.PushBoolean(commands.Move(
                        (uint)Stack.GetInteger(3), (uint)Stack.GetInteger(4),
                        (uint)Stack.GetInteger(5), (uint)Stack.GetInteger(6)));
                    break;

                case 6:
                    commands.Msg(Stack.GetStringText(3));
                    break;

                case 7:
                    commands.GetSkill(Stack.GetStringText(3));
                    Stack.PushInteger((int)commands.SkillNorm);
                    Stack.PushInteger((int)commands.SkillReal);
                    Stack.PushInteger((int)commands.SkillCap);
                    Stack.PushInteger((int)commands.SkillLock);
                    break;

                case 8:
                    Stack.PushInteger((int)commands.GetPix(
                        (uint)Stack.GetInteger(3), (uint)Stack.GetInteger(4)));
                    break;

                case 9:
                    events.ExMsg(
                        (uint)Stack.GetInteger(3), (uint)Stack.GetInteger(4),
                        (uint)Stack.GetInteger(5), Stack.GetStringText(6));
                    break;

                case 10:
                    events.EvProperty((uint)Stack.GetInteger(3));
                    Stack.PushStrVal(events.PropStr1);
                    Stack.PushStrVal(events.PropStr2);
                    break;

                case 11:
                    events.Pathfind(
                        (uint)Stack.GetInteger(3), (uint)Stack.GetInteger(4),
                        Stack.GetTop() == 3
                            ? variables.CharPosZ
                            : Stack.GetInteger(5));
                    break;

                case 12:
                    events.Drag((uint)Stack.GetInteger(3));
                    break;

                case 13:
                    events.SysMessage(Stack.GetStringText(3), (uint)Stack.GetInteger(4));
                    break;

                case 14:
                    events.Macro(
                        (uint)Stack.GetInteger(3), (uint)Stack.GetInteger(4),
                        Latin1.ToBytes(Stack.GetStringText(5)));
                    break;

                case 15:
                    if (Stack.GetTop() == 4)
                    {
                        events.ExEv_Drag(
                            (uint)Stack.GetInteger(3), (uint)Stack.GetInteger(4));
                    }
                    else
                    {
                        events.ExEv_Drag((uint)Stack.GetInteger(3));
                    }

                    break;

                case 16:
                    if (Stack.GetTop() == 5)
                    {
                        events.ExEv_DropC(
                            (uint)Stack.GetInteger(3), Stack.GetInteger(4),
                            Stack.GetInteger(5));
                    }
                    else
                    {
                        events.ExEv_DropC((uint)Stack.GetInteger(3));
                    }

                    break;

                case 17:
                    if (Stack.GetTop() == 5)
                    {
                        events.ExEv_DropG(
                            (uint)Stack.GetInteger(3), (uint)Stack.GetInteger(4),
                            Stack.GetInteger(5));
                    }
                    else
                    {
                        events.ExEv_DropG(
                            (uint)Stack.GetInteger(3), (uint)Stack.GetInteger(4));
                    }

                    break;

                case 18:
                    events.ExEv_SkillLock(
                        Stack.GetStringText(3), (uint)Stack.GetInteger(4));
                    break;

                case 19:
                    events.ExEv_StatLock(
                        Stack.GetStringText(3), (uint)Stack.GetInteger(4));
                    break;

                case 20:
                    events.ExEv_RenamePet(
                        (uint)Stack.GetInteger(3), Stack.GetStringText(4));
                    break;

                case 23:
                    commands.ScanItems(Stack.GetBoolean(3));
                    Stack.PushInteger((int)commands.ItemCnt);
                    break;

                case 24:
                    commands.GetItem((uint)Stack.GetInteger(3));
                    Stack.PushInteger((int)commands.ItemRes.ItemID);
                    Stack.PushInteger((int)commands.ItemRes.ItemType);
                    Stack.PushInteger(commands.ItemRes.ItemKind);
                    Stack.PushInteger((int)commands.ItemRes.ContID);
                    Stack.PushInteger(commands.ItemRes.ItemX);
                    Stack.PushInteger(commands.ItemRes.ItemY);
                    Stack.PushInteger(commands.ItemRes.ItemZ);
                    Stack.PushInteger((int)commands.ItemRes.ItemStack);
                    Stack.PushInteger((int)commands.ItemRes.ItemRep);
                    Stack.PushInteger((int)commands.ItemRes.ItemCol);
                    Stack.PushInteger(
                        commands.ItemRes.ItemLayer > 0 ? commands.ItemRes.ItemLayer : 0);
                    break;

                case 25:
                    commands.HideItem((uint)Stack.GetInteger(3));
                    break;

                case 26:
                    commands.ScanJournal((uint)Stack.GetInteger(3));
                    Stack.PushInteger((int)commands.JournalRef);
                    Stack.PushInteger((int)commands.JournalCnt);
                    break;

                case 27:
                    commands.GetJournal((uint)Stack.GetInteger(3));
                    Stack.PushStrVal(commands.JournalStr);
                    Stack.PushInteger((int)commands.JournalCol);
                    break;

                case 28:
                    events.ExEv_DropPD();
                    break;

                case 29:
                    Stack.PushBoolean(commands.TileInit(Stack.GetBoolean(3)));
                    break;

                case 30:
                    Stack.PushInteger((int)(Stack.GetTop() == 5
                        ? commands.TileCnt(
                            (uint)Stack.GetInteger(3), (uint)Stack.GetInteger(4),
                            Stack.GetInteger(5))
                        : commands.TileCnt(
                            (uint)Stack.GetInteger(3), (uint)Stack.GetInteger(4))));
                    break;

                case 31:
                    if (Stack.GetTop() == 6)
                    {
                        commands.TileGet(
                            (uint)Stack.GetInteger(3), (uint)Stack.GetInteger(4),
                            (uint)Stack.GetInteger(5), Stack.GetInteger(6));
                    }
                    else
                    {
                        commands.TileGet(
                            (uint)Stack.GetInteger(3), (uint)Stack.GetInteger(4),
                            (uint)Stack.GetInteger(5));
                    }

                    Stack.PushInteger((int)commands.TileType);
                    Stack.PushInteger(commands.TileZ);
                    Stack.PushStrVal(commands.TileName);
                    Stack.PushInteger((int)commands.TileFlags);
                    break;

                case 32:
                    if (commands.GetCont((uint)Stack.GetInteger(3)))
                    {
                        Stack.PushStrVal(commands.ContName);
                        Stack.PushInteger(commands.ContX);
                        Stack.PushInteger(commands.ContY);
                        Stack.PushInteger((int)commands.ContSX);
                        Stack.PushInteger((int)commands.ContSY);
                        Stack.PushInteger((int)commands.ContKind);
                        Stack.PushInteger((int)commands.ContID);
                        Stack.PushInteger((int)commands.ContType);
                        Stack.PushInteger((int)commands.ContHP);
                    }
                    else
                    {
                        Stack.PushNil();
                    }

                    break;

                case 33:
                    events.ContTop(Stack.GetInteger(3));
                    break;

                case 34:
                    if (commands.GetShopInfo())
                    {
                        Stack.PushBoolean(true);
                        Stack.PushInteger((int)commands.ShopInfo.Pos);
                        Stack.PushInteger((int)commands.ShopInfo.Count);
                        Stack.PushInteger((int)commands.ShopInfo.ID);
                        Stack.PushInteger((int)commands.ShopInfo.Type);
                        Stack.PushInteger((int)commands.ShopInfo.Max);
                        Stack.PushInteger((int)commands.ShopInfo.Price);
                        Stack.PushStrVal(commands.ShopInfo.Name);
                    }
                    else
                    {
                        Stack.PushBoolean(false);
                    }

                    break;

                case 35:
                    Stack.PushBoolean(commands.SetShopItem(
                        (uint)Stack.GetInteger(3), (uint)Stack.GetInteger(4)));
                    break;

                case 36:
                    events.ExEv_PopUp(
                        (uint)Stack.GetInteger(3), Stack.GetInteger(4), Stack.GetInteger(5));
                    break;

                case 37:
                    Equip();
                    break;

                case 38:
                    events.ExEv_Custom(LStringBytes(3));
                    break;

                case 39:
                    events.ExMsg((uint)Stack.GetInteger(3), 3, 0, Stack.GetStringText(4));
                    break;

                case 40:
                    events.StatBar((uint)Stack.GetInteger(3));
                    break;

                case 41:
                    events.BlockInfo(
                        Stack.GetInteger(3), Stack.GetInteger(4), Stack.GetInteger(5),
                        Stack.GetInteger(6), Stack.GetInteger(7));
                    Stack.PushStrVal(Latin1.FromBytes(events.BlockStr));
                    break;

                case 42:
                    commands.FilterItems(
                        (uint)Stack.GetInteger(3), (uint)Stack.GetInteger(4));
                    Stack.PushInteger((int)commands.ItemCnt);
                    break;

                case 43:
                    commands.FilterItems((uint)Stack.GetInteger(3));
                    Stack.PushInteger((int)commands.ItemCnt);
                    break;

                case 44:
                    commands.ScanItems();
                    Stack.PushInteger((int)commands.ItemCnt);
                    break;

                case 45:
                    commands.Click(
                        (uint)Stack.GetInteger(3), (uint)Stack.GetInteger(4));
                    break;

                case 46:
                    commands.Click(
                        (uint)Stack.GetInteger(3), (uint)Stack.GetInteger(4),
                        (uint)Stack.GetInteger(5));
                    break;

                case 47:
                    commands.Click(
                        (uint)Stack.GetInteger(3), (uint)Stack.GetInteger(4),
                        (uint)Stack.GetInteger(5), Stack.GetBoolean(6));
                    break;

                case 48:
                    commands.Click(
                        (uint)Stack.GetInteger(3), (uint)Stack.GetInteger(4),
                        (uint)Stack.GetInteger(5), Stack.GetBoolean(6), Stack.GetBoolean(7),
                        Stack.GetBoolean(8));
                    break;

                case 49:
                    commands.Click(
                        (uint)Stack.GetInteger(3), (uint)Stack.GetInteger(4), 1,
                        Stack.GetBoolean(5), Stack.GetBoolean(6), Stack.GetBoolean(7),
                        true, Stack.GetBoolean(8));
                    break;

                case 50:
                    Stack.PushBoolean(commands.OpenClient(Stack.GetBoolean(3)));
                    break;

                case 51:
                    commands.CloseClient();
                    break;

                case 52:
                    variables.IgnoreCont(Stack.GetStringText(3));
                    break;

                case 53:
                    variables.IgnoreCont((uint)Stack.GetInteger(3));
                    break;

                case 54:
                    commands.ScanBuffs(Stack.GetInteger(3));
                    Stack.PushInteger((int)commands.Buffs.Count);
                    break;

                case 55:
                    commands.ScanBuffs();
                    Stack.PushInteger((int)commands.Buffs.Count);
                    break;

                case 56:
                    commands.GetBuff((uint)Stack.GetInteger(3));

                    if (commands.Buffs.Valid)
                    {
                        Stack.PushInteger((int)commands.Buffs.Res.ID);
                        Stack.PushInteger((int)commands.Buffs.Res.Cliloc);
                        Stack.PushStrVal(commands.Buffs.Res.Name);
                        Stack.PushStrVal(commands.Buffs.Res.Desc);
                        Stack.PushInteger(commands.BuffTimeNow());
                    }
                    else
                    {
                        Stack.PushNil();
                    }

                    break;

                case 57: PathGet(); break;
                case 58: PathCan(); break;
                case 59: PathCheck(); break;
                case 60:
                    Stack.PushStrVal(commands.PathSetOption(
                        Stack.GetStringText(3),
                        Stack.GetInteger(4).ToString(System.Globalization.CultureInfo.InvariantCulture)));
                    break;

                case 61:
                    Stack.PushStrVal(commands.PathSetOption(
                        Stack.GetStringText(3), Stack.GetStringText(4)));
                    break;

                case 62: PathArea(true); break;
                case 63: PathArea(false); break;

                case 64:
                    commands.PathPlanner.AddAvoid(
                        RuleFacet(8), Stack.GetInteger(3), Stack.GetInteger(4),
                        Stack.GetInteger(5), Stack.GetInteger(6), Stack.GetInteger(7));
                    Stack.PushStrVal("ok");
                    break;

                case 65:
                    commands.PathPlanner.AddLink(
                        RuleFacet(10), Stack.GetInteger(3), Stack.GetInteger(4),
                        Stack.GetInteger(5), Stack.GetInteger(6), Stack.GetInteger(7),
                        Stack.GetInteger(8), Stack.GetTop() >= 9
                            ? Stack.GetInteger(9)
                            : PathPlanner.STEP_COST);
                    Stack.PushStrVal("ok");
                    break;

                case 66: PathClear(); break;

                default:
                    return code;
            }

            return ResOk;
        }

        /// <summary>The pathfinder's facet: the call's, else the character's, else 0.</summary>
        private int RuleFacet(int index)
        {
            if (Stack.GetTop() >= index)
            {
                return Stack.GetInteger(index);
            }

            return selector.Nr > 0 ? (int)variables.CursKind : 0;
        }

        /// <summary>PathBlock / PathUnblock: x y [x2 y2] [facet].</summary>
        private void PathArea(bool block)
        {
            int x2 = Stack.GetInteger(3);
            int y2 = Stack.GetInteger(4);
            int facet = RuleFacet(99);

            switch (Stack.GetTop())
            {
                case 5:
                    facet = Stack.GetInteger(5);
                    break;

                case 6:
                case 7:
                    x2 = Stack.GetInteger(5);
                    y2 = Stack.GetInteger(6);
                    facet = RuleFacet(7);
                    break;
            }

            if (block)
            {
                commands.PathPlanner.AddBlock(
                    facet, Stack.GetInteger(3), Stack.GetInteger(4), x2, y2);
            }
            else
            {
                commands.PathPlanner.RemoveBlocks(
                    facet, Stack.GetInteger(3), Stack.GetInteger(4), x2, y2);
            }

            Stack.PushStrVal("ok");
        }

        /// <summary>GetPath x y [z] | x y z fromx fromy fromz facet.</summary>
        private void PathGet()
        {
            string state;

            if (Stack.GetTop() == 9)
            {
                commands.PathFindFrom(
                    Stack.GetInteger(9), Stack.GetInteger(6), Stack.GetInteger(7),
                    Stack.GetInteger(8), Stack.GetInteger(3), Stack.GetInteger(4),
                    Stack.GetInteger(5), true, out state);
            }
            else
            {
                commands.PathFindFrom(
                    RuleFacet(99), variables.CharPosX, variables.CharPosY, variables.CharPosZ,
                    Stack.GetInteger(3), Stack.GetInteger(4), Stack.GetInteger(5),
                    Stack.GetTop() == 5, out state);
            }

            Stack.PushStrVal(state);
            Stack.PushInteger(commands.PathPlanner.StepCount);

            byte[] packed = commands.PathPacked();
            Stack.PushLStrVal(Latin1.FromBytes(packed), packed.Length);
        }

        /// <summary>PathCan x y [z]: the state, then the height (0 when it cannot stand).</summary>
        private void PathCan()
        {
            int z = variables.CharPosZ;

            if (Stack.GetTop() == 5)
            {
                z = Stack.GetInteger(5);
            }

            if (!commands.PathCanAt(
                RuleFacet(99), Stack.GetInteger(3), Stack.GetInteger(4), ref z, out string state))
            {
                z = 0;
            }

            Stack.PushStrVal(state);
            Stack.PushInteger(z);
        }

        /// <summary>PathCheck x y [z] [dir]: the state, then the height it lands at.</summary>
        private void PathCheck()
        {
            StepCheck[] checks = { new StepCheck() };
            checks[0].X = Stack.GetInteger(3);
            checks[0].Y = Stack.GetInteger(4);
            checks[0].Z = Stack.GetTop() >= 5 ? Stack.GetInteger(5) : variables.CharPosZ;
            checks[0].Dir = Stack.GetTop() >= 6 ? Stack.GetInteger(6) & 7 : 0;

            string state;

            if (selector.Nr == 0)
            {
                state = "noclient";
            }
            else if (!events.StepInfo(checks))
            {
                state = "nocheck";
            }
            else if (checks[0].NewZ == -128)
            {
                state = "blocked";
            }
            else
            {
                state = "ok";
            }

            Stack.PushStrVal(state);
            Stack.PushInteger(state == "ok" ? checks[0].NewZ : 0);
        }

        /// <summary>PathClear [blocks|avoid|links|learned|all].</summary>
        private void PathClear()
        {
            string what = Latin1.AsciiUpper(Stack.GetStringText(3));

            if (what.Length == 0 || what == "ALL")
            {
                commands.PathPlanner.ClearRules(true, true, true);
                commands.PathLive.ClearLearned();
            }
            else if (what == "BLOCKS" || what == "BLOCK")
            {
                commands.PathPlanner.ClearRules(true, false, false);
            }
            else if (what == "AVOIDS" || what == "AVOID")
            {
                commands.PathPlanner.ClearRules(false, true, false);
            }
            else if (what == "LINKS" || what == "LINK")
            {
                commands.PathPlanner.ClearRules(false, false, true);
            }
            else if (what == "LEARNED")
            {
                commands.PathLive.ClearLearned();
            }
            else
            {
                Stack.PushStrVal("error: PathClear [blocks|avoid|links|learned|all]");
                return;
            }

            Stack.PushStrVal("ok");
        }

        /// <summary>Equip: the numbers become a $EC custom packet, four bytes each, big-endian.</summary>
        private void Equip()
        {
            List<byte> body = new List<byte>();

            for (int i = 3; i <= Stack.GetTop(); i++)
            {
                if (Stack.GetType(i) == Stack.T_NUMBER)
                {
                    uint value = (uint)Stack.GetInteger(i);
                    body.Add((byte)(value >> 24));
                    body.Add((byte)(value >> 16));
                    body.Add((byte)(value >> 8));
                    body.Add((byte)value);
                }
            }

            if (body.Count == 0)
            {
                return;
            }

            List<byte> packet = new List<byte> { 0xEC };

            int length = body.Count + 4;
            packet.Add((byte)length);
            packet.Add((byte)(length >> 8));
            packet.Add((byte)(body.Count / 4));
            packet.AddRange(body);

            events.ExEv_Custom(packet.ToArray());
        }

        private byte[] LStringBytes(int index)
        {
            IntPtr pointer = Stack.GetLString(index, out int length);

            if (pointer == IntPtr.Zero || length <= 0)
            {
                return new byte[0];
            }

            byte[] bytes = new byte[length];
            Marshal.Copy(pointer, bytes, 0, length);
            return bytes;
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            events.Dispose();
            selector.Dispose();
        }
    }
}
