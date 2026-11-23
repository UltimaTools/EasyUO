// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Globalization;
using EasyUO.Common;
using EasyUO.Common.Collections;
using EasyUO.Common.Text;
using EasyUO.Parser.Text;

namespace EasyUO.Parser.Script
{
    /// <summary>
    /// The interpreter's variable lookup, split from the line engine so the table and the two
    /// switches can be reviewed on their own.
    ///
    /// User variables (<c>%</c>, <c>!</c>, <c>*</c>) go straight to <see cref="VarStore"/>.
    /// <c>#</c> variables go through the sorted table the original built once in Create: the name
    /// is ASCII-upper-cased without the sigil and must be an exact entry, otherwise the answer is
    /// <c>N/A</c>. That is what makes an unknown <c>#name</c> quiet rather than an error.
    ///
    /// The read-only table is the original's <c>VarNamesR</c>, and the writable one its
    /// <c>VarNamesRW</c>. Their indices are script-visible only through <c>#SCnt</c>-style
    /// arithmetic, so they are kept verbatim. Variables whose client reads are not ported yet
    /// answer N/A; the cases that are here are the ones the first command slice can reach.
    /// </summary>
    public sealed partial class Interpreter
    {
        private static readonly string[] ReadOnlyNames =
        {
            "CliCnt", "CliNr", "Time", "Date", "SysTime", "Random", "OSVer", "CharPosX",
            "CharPosY", "CharPosZ", "CharID", "CharGhost", "CharStatus", "CharDir",
            "CharName", "Sex", "Str", "MaxWeight", "Dex", "Int", "Hits", "MaxHits",
            "Stamina", "MaxStam", "Mana", "MaxMana", "Gold", "Weight", "MaxStats",
            "AR", "Followers", "MaxFol", "FR", "CR", "PR", "ER", "Luck", "MaxDmg",
            "MinDmg", "TP", "Shard", "ContSize", "ContKind", "ContID", "ContType",
            "ContName", "CliLang", "CliVer", "CliLogged", "CursKind", "EnemyHits",
            "EnemyID", "LObjectType", "LLiftedID", "LLiftedType", "LLiftedKind",
            "SysMsg", "Skill", "SkillCap", "SkillLock", "CursorX", "CursorY", "FindID",
            "FindType", "FindX", "FindY", "FindZ", "FindKind", "FindStack", "FindBagID",
            "FindRep", "FindCol", "FindCnt", "FindDist", "PixCol", "Journal", "JColor",
            "DispRes", "ShopCurPos", "ShopCnt", "ShopItemType", "ShopItemID",
            "ShopItemMax", "ShopItemPrice", "ShopItemName", "TileCnt", "TileType",
            "TileZ", "TileName", "TileFlags", "JIndex", "NSName", "NSType", "True",
            "False", "SPC", "SMC", "DOT", "Property", "EUOVer", "Opts", "BackpackID",
            "CurPath", "ContSizeX", "ContSizeY", "CharType", "ContHP",
            "ReforgedVer",
            "BuffCnt", "BuffID", "BuffCliloc", "BuffName", "BuffDesc", "BuffTime", "BuffBarOpen",
            "SqlCnt", "SqlChanges", "SqlLastID", "SqlRes",
            "PathCnt", "PathState", "PathX", "PathY", "PathZ", "PathDir",
            "MountID", "MountType", "FindLayer",
            "WaitRes",
            "JFound",
            "NeoEzVer",
        };

        private static readonly string[] ReadWriteNames =
        {
            "SCnt", "SCnt2", "LShard", "ContPosX", "ContPosY", "NextCPosX", "NextCPosY",
            "TargCurs", "CliXRes", "CliYRes", "CliLeft", "CliTop", "LSpell", "LSkill",
            "LTargetKind", "LTargetTile", "LTargetX", "LTargetY", "LTargetZ", "LTargetID",
            "LHandID", "RHandID", "LObjectID", "FindIndex", "FindMod", "Result", "StrRes",
            "MenuButton", "MenuRes", "LPC", "SendHeader", "SysMsgCol", "CliTitle",
            "BuffIndex",
        };

        private readonly List<string> speedNames = new List<string>();
        private readonly List<int> speedValues = new List<int>();
        private readonly Dictionary<string, int> readWriteIndices =
            new Dictionary<string, int>(StringComparer.Ordinal);

        private void BuildVariableTable()
        {
            for (int i = 0; i < ReadOnlyNames.Length; i++)
            {
                AddSpeedName(ReadOnlyNames[i], i);
            }

            for (int i = 0; i < ReadWriteNames.Length; i++)
            {
                AddSpeedName(ReadWriteNames[i], 500 + i);
                readWriteIndices[Latin1.AsciiUpper(ReadWriteNames[i])] = 500 + i;
            }
        }

        private void AddSpeedName(string name, int index)
        {
            string key = Latin1.AsciiUpper(name);

            SortedSearch.FindSortedPos(speedNames, key, out int at);
            speedNames.Insert(at, key);
            speedValues.Insert(at, index);
        }

        /// <summary>
        /// Reads a variable. The lock is the interpreter's recursive one; a client read may take
        /// it again by itself, which is why this is not a plain field access.
        /// </summary>
        public string GetVar(string name)
        {
            interpreterLock.BeginWrite();
            try
            {
                if (string.IsNullOrEmpty(name) || name[0] != '#')
                {
                    return vars.GetVar(name ?? string.Empty);
                }

                string key = Latin1.AsciiUpper(name.Substring(1));

                if (!SortedSearch.FindSortedPos(speedNames, key, out int at)
                    || speedNames[at] != key)
                {
                    return "N/A";
                }

                int index = speedValues[at];
                string result = "N/A";

                variables.VarRes = true;

                switch (index)
                {
                    case 000:
                        result = UIntToStr(UOSel.Cnt);
                        break;

                    case 001:
                        result = UIntToStr(UOSel.Nr);
                        break;

                    case 002:
                        result = DateTime.Now.ToString("HHmmss", CultureInfo.InvariantCulture);
                        break;

                    case 003:
                        result = DateTime.Now.ToString("yyMMdd", CultureInfo.InvariantCulture);
                        break;

                    case 004:
                        result = IntToStr(SysTimeValue());
                        break;

                    case 005:
                        result = IntToStr(Random.Shared.Next(1000));
                        break;

                    case 006:
                        result = OSVersionString().Replace(' ', '_');
                        break;

                    case 060:
                        result = IntToStr(UOVar.CursorX);
                        break;

                    case 061:
                        result = IntToStr(UOVar.CursorY);
                        break;

                    case 074:
                        result = UIntToStr(pixCol);
                        break;

                    case 077:
                        result = stdCommands.DispRes;
                        break;

                    case 091:
                        result = vars.NSName;
                        break;

                    case 092:
                        result = vars.NSType == NSType.Local ? "local" : "global";
                        break;

                    case 093:
                        result = "-1";
                        break;

                    case 094:
                        result = "0";
                        break;

                    case 095:
                        result = " ";
                        break;

                    case 096:
                        result = ";";
                        break;

                    case 097:
                        result = ".";
                        break;

                    case 099:
                        result = "1_50_00";
                        break;

                    case 100:
                        result = MCDefault ? "SYS_EXEC_SEND" : "SYS_DMC_EXEC_SEND";
                        break;

                    case 102:
                        result = CurrentPath();
                        break;

                    case 107:
                        result = ReforgedVersion.Value;
                        break;

                    case 115:
                        result = IntToStr(sqlCnt);
                        break;

                    case 116:
                        result = IntToStr(sqlChanges);
                        break;

                    case 117:
                        result = IntToStr(sqlLastID);
                        break;

                    case 118:
                        result = sqlRes;
                        break;

                    case 119:
                        result = IntToStr(pathCnt);
                        break;

                    case 120:
                        result = pathState;
                        break;

                    case 121:
                        result = IntToStr(pathX);
                        break;

                    case 122:
                        result = IntToStr(pathY);
                        break;

                    case 123:
                        result = IntToStr(pathZ);
                        break;

                    case 124:
                        result = IntToStr(pathDir);
                        break;

                    case 128:
                        result = waitRes;
                        break;

                    case 129:
                        result = jFound;
                        break;

                    case 130:
                        // ReforgedVer kept for old scripts; NeoEzVer is the new name.
                        result = ReforgedVersion.Value;
                        break;

                    case 500:
                        result = UIntToStr(unchecked((uint)Environment.TickCount / 1000u - SCntBase));
                        break;

                    case 501:
                        result = UIntToStr(unchecked((uint)Environment.TickCount / 100u - SCnt2Base));
                        break;

                    case 525:
                        result = Result;
                        break;

                    case 526:
                        result = StrRes;
                        break;

                    case 527:
                        result = MenuButton;
                        break;

                    case 528:
                        result = MenuRes;
                        break;

                    case 529:
                        result = UIntToStr(LPC);
                        break;

                    case 530:
                        result = comm.SendHeader;
                        break;

                    case 531:
                        result = UIntToStr(SysMsgCol);
                        break;

                    case 532:
                        result = UOVar.CliTitle;
                        break;

                    default:
                        // A client-backed name; the second switch below reads it when a client
                        // is selected, and the original's N/A is what remains otherwise.
                        break;
                }

                if (UOSel.Nr > 0)
                {
                    uint mountId;
                    uint mountType;

                    switch (index)
                    {
                        case 007:
                            result = IntToStr(UOVar.CharPosX);
                            break;

                        case 008:
                            result = IntToStr(UOVar.CharPosY);
                            break;

                        case 009:
                            result = IntToStr(UOVar.CharPosZ);
                            break;

                        case 010:
                            result = EuoConversion.CardToSys26(UOVar.CharID);
                            break;

                        case 011:
                            result = UOVar.CharGhost ? "yes" : "no";
                            break;

                        case 012:
                            result = UOVar.CharStatus;
                            break;

                        case 013:
                            result = UIntToStr(UOVar.CharDir);
                            break;

                        case 014:
                            result = UOVar.CharName;
                            break;

                        case 015:
                            result = IntToStr(UOVar.Sex);
                            break;

                        case 016:
                            result = IntToStr(UOVar.Str);
                            break;

                        case 017:
                            result = IntToStr(UOVar.MaxWeight);
                            break;

                        case 018:
                            result = IntToStr(UOVar.Dex);
                            break;

                        case 019:
                            result = IntToStr(UOVar.Int);
                            break;

                        case 020:
                            result = IntToStr(UOVar.Hits);
                            break;

                        case 021:
                            result = IntToStr(UOVar.MaxHits);
                            break;

                        case 022:
                            result = IntToStr(UOVar.Stamina);
                            break;

                        case 023:
                            result = IntToStr(UOVar.MaxStam);
                            break;

                        case 024:
                            result = IntToStr(UOVar.Mana);
                            break;

                        case 025:
                            result = IntToStr(UOVar.MaxMana);
                            break;

                        case 026:
                            result = IntToStr(UOVar.Gold);
                            break;

                        case 027:
                            result = IntToStr(UOVar.Weight);
                            break;

                        case 028:
                            result = IntToStr(UOVar.MaxStats);
                            break;

                        case 029:
                            result = IntToStr(UOVar.AR);
                            break;

                        case 030:
                            result = IntToStr(UOVar.Followers);
                            break;

                        case 031:
                            result = IntToStr(UOVar.MaxFol);
                            break;

                        case 032:
                            result = IntToStr(UOVar.FR);
                            break;

                        case 033:
                            result = IntToStr(UOVar.CR);
                            break;

                        case 034:
                            result = IntToStr(UOVar.PR);
                            break;

                        case 035:
                            result = IntToStr(UOVar.ER);
                            break;

                        case 036:
                            result = IntToStr(UOVar.Luck);
                            break;

                        case 037:
                            result = IntToStr(UOVar.MaxDmg);
                            break;

                        case 038:
                            result = IntToStr(UOVar.MinDmg);
                            break;

                        case 039:
                            result = IntToStr(UOVar.TP);
                            break;

                        case 040:
                            result = UOVar.Shard;
                            break;

                        case 041:
                            UOCmd.GetCont(0);
                            result = UIntToStr(UOVar.ContSizeX) + "_" + UIntToStr(UOVar.ContSizeY);
                            break;

                        case 042:
                            UOCmd.GetCont(0);
                            result = EuoConversion.CardToSys26(UOVar.ContKind);
                            break;

                        case 043:
                            UOCmd.GetCont(0);
                            result = EuoConversion.CardToSys26(UOVar.ContID);
                            break;

                        case 044:
                            UOCmd.GetCont(0);
                            result = EuoConversion.CardToSys26(UOVar.ContType);
                            break;

                        case 045:
                            UOCmd.GetCont(0);
                            result = UScore(UOVar.ContName);
                            break;

                        case 046:
                            result = UOVar.CliLang;
                            break;

                        case 047:
                            result = UOVar.CliVer;
                            break;

                        case 048:
                            result = UOVar.CliLogged ? "1" : "0";
                            break;

                        case 049:
                            result = UIntToStr(UOVar.CursKind);
                            break;

                        case 050:
                            result = UIntToStr(UOVar.EnemyHits);
                            break;

                        case 051:
                            result = EuoConversion.CardToSys26(UOVar.EnemyID);
                            if (result == "YC")
                            {
                                result = "N/A";
                            }

                            break;

                        case 052:
                            result = EuoConversion.CardToSys26(UOVar.LObjectType);
                            break;

                        case 053:
                            result = EuoConversion.CardToSys26(UOVar.LLiftedID);
                            break;

                        case 054:
                            result = EuoConversion.CardToSys26(UOVar.LLiftedType);
                            break;

                        case 055:
                            result = UIntToStr(UOVar.LLiftedKind);
                            break;

                        case 056:
                            result = UScore(UOVar.SysMsg);
                            break;

                        case 057:
                            UOCmd.GetSkill(SkillStr);
                            result = SkillBool
                                ? UIntToStr(UOCmd.SkillReal)
                                : UIntToStr(UOCmd.SkillNorm);
                            break;

                        case 058:
                            UOCmd.GetSkill(SkillStr);
                            result = UIntToStr(UOCmd.SkillCap);
                            break;

                        case 059:
                            UOCmd.GetSkill(SkillStr);
                            switch (UOCmd.SkillLock)
                            {
                                case 0:
                                    result = "up";
                                    break;

                                case 1:
                                    result = "down";
                                    break;

                                case 2:
                                    result = "locked";
                                    break;
                            }

                            break;

                        case 062:
                            result = EuoConversion.CardToSys26(UOCmd.ItemRes.ItemID);
                            break;

                        case 063:
                            result = EuoConversion.CardToSys26(UOCmd.ItemRes.ItemType);
                            break;

                        case 064:
                            result = IntToStr(UOCmd.ItemRes.ItemKind == 0
                                ? UOCmd.ItemRes.ItemX + FindModX
                                : UOCmd.ItemRes.ItemX);
                            break;

                        case 065:
                            result = IntToStr(UOCmd.ItemRes.ItemKind == 0
                                ? UOCmd.ItemRes.ItemY + FindModY
                                : UOCmd.ItemRes.ItemY);
                            break;

                        case 066:
                            result = IntToStr(UOCmd.ItemRes.ItemZ);
                            break;

                        case 067:
                            result = IntToStr(UOCmd.ItemRes.ItemKind);
                            break;

                        case 068:
                            result = UIntToStr(UOCmd.ItemRes.ItemStack);
                            break;

                        case 069:
                            UOCmd.GetCont(0);
                            result = EuoConversion.CardToSys26(UOCmd.ItemRes.ContID);
                            break;

                        case 070:
                            result = UIntToStr(UOCmd.ItemRes.ItemRep);
                            break;

                        case 071:
                            result = UIntToStr(UOCmd.ItemRes.ItemCol);
                            break;

                        case 072:
                            result = UIntToStr(UOCmd.ItemCnt);
                            break;

                        case 073:
                            result = FindDist(out uint distance) ? UIntToStr(distance) : "N/A";
                            break;

                        case 075:
                            result = UScore(UOCmd.JournalStr);
                            variables.VarRes = result.Length > 0;
                            break;

                        case 076:
                            result = UIntToStr(UOCmd.JournalCol);
                            break;

                        case 078:
                            result = UIntToStr(UOCmd.ShopInfo.Pos);
                            break;

                        case 079:
                            result = UIntToStr(UOCmd.ShopInfo.Count);
                            break;

                        case 080:
                            result = EuoConversion.CardToSys26(UOCmd.ShopInfo.Type);
                            break;

                        case 081:
                            result = EuoConversion.CardToSys26(UOCmd.ShopInfo.ID);
                            break;

                        case 082:
                            result = UIntToStr(UOCmd.ShopInfo.Max);
                            break;

                        case 083:
                            result = UIntToStr(UOCmd.ShopInfo.Price);
                            break;

                        case 084:
                            result = UScore(UOCmd.ShopInfo.Name);
                            break;

                        case 085:
                            result = UIntToStr(TileCount);
                            break;

                        case 086:
                            result = UIntToStr(UOCmd.TileType);
                            break;

                        case 087:
                            result = IntToStr(UOCmd.TileZ);
                            break;

                        case 088:
                            result = UScore(UOCmd.TileName);
                            break;

                        case 089:
                            result = UScore(GetTileFlags());
                            break;

                        case 090:
                            UpdateJournal();
                            result = UIntToStr(JIndex);
                            break;

                        case 098:
                            result = EventObj.PropStr1 + "$";
                            if (EventObj.PropStr2.Length > 0)
                            {
                                result += EventObj.PropStr2 + "$";
                            }

                            result = EuoConversion.ReplaceStr(result, "\r\n", "$");
                            break;

                        case 101:
                            result = EuoConversion.CardToSys26(UOVar.BackpackID);
                            break;

                        case 103:
                            UOCmd.GetCont(0);
                            result = UIntToStr(UOVar.ContSizeX);
                            break;

                        case 104:
                            UOCmd.GetCont(0);
                            result = UIntToStr(UOVar.ContSizeY);
                            break;

                        case 105:
                            result = EuoConversion.CardToSys26(UOVar.CharType);
                            break;

                        case 106:
                            UOCmd.GetCont(0);
                            result = UIntToStr(UOCmd.ContHP);
                            break;

                        case 108:
                            UOCmd.BuffRefresh();
                            result = UIntToStr(UOCmd.Buffs.Count);
                            break;

                        case 109:
                            UOCmd.BuffRefresh();
                            result = UIntToStr(UOCmd.Buffs.Res.ID);
                            variables.VarRes = UOCmd.Buffs.Valid;
                            break;

                        case 110:
                            UOCmd.BuffRefresh();
                            result = UIntToStr(UOCmd.Buffs.Res.Cliloc);
                            variables.VarRes = UOCmd.Buffs.Valid;
                            break;

                        case 111:
                            UOCmd.BuffRefresh();
                            result = UScore(UOCmd.Buffs.Res.Name);
                            variables.VarRes = UOCmd.Buffs.Valid && result.Length > 0;
                            break;

                        case 112:
                            UOCmd.BuffRefresh();
                            result = UScore(UOCmd.Buffs.Res.Desc);
                            variables.VarRes = UOCmd.Buffs.Valid && result.Length > 0;
                            break;

                        case 113:
                            UOCmd.BuffRefresh();
                            result = IntToStr(UOCmd.BuffTimeNow());
                            variables.VarRes = UOCmd.Buffs.Valid;
                            break;

                        case 114:
                            result = UOCmd.BuffBarOpen() ? "-1" : "0";
                            variables.VarRes = UOCmd.BuffAvailable();
                            break;

                        case 125:
                            if (UOCmd.CharMount(out mountId, out mountType))
                            {
                                result = EuoConversion.CardToSys26(mountId);
                            }
                            else
                            {
                                variables.VarRes = false;
                            }

                            break;

                        case 126:
                            if (UOCmd.CharMount(out mountId, out mountType))
                            {
                                result = EuoConversion.CardToSys26(mountType);
                            }
                            else
                            {
                                variables.VarRes = false;
                            }

                            break;

                        case 127:
                            if (UOCmd.ItemRes.ItemLayer > 0)
                            {
                                result = IntToStr(UOCmd.ItemRes.ItemLayer);
                            }
                            else
                            {
                                variables.VarRes = false;
                            }

                            break;

                        case 502:
                            result = UIntToStr(UOVar.LShard);
                            break;

                        case 503:
                            result = IntToStr(UOVar.ContPosX);
                            break;

                        case 504:
                            result = IntToStr(UOVar.ContPosY);
                            break;

                        case 505:
                            result = IntToStr(UOVar.NextCPosX);
                            break;

                        case 506:
                            result = IntToStr(UOVar.NextCPosY);
                            break;

                        case 507:
                            result = UOVar.TargCurs ? "1" : "0";
                            break;

                        case 508:
                            result = UIntToStr(UOVar.CliXRes);
                            break;

                        case 509:
                            result = UIntToStr(UOVar.CliYRes);
                            break;

                        case 510:
                            result = UIntToStr(UOVar.CliLeft);
                            break;

                        case 511:
                            result = UIntToStr(UOVar.CliTop);
                            break;

                        case 512:
                            result = UIntToStr(UOVar.LSpell);
                            break;

                        case 513:
                            result = UIntToStr(UOVar.LSkill);
                            break;

                        case 514:
                            result = UIntToStr(UOVar.LTargetKind);
                            break;

                        case 515:
                            result = UIntToStr(UOVar.LTargetTile);
                            break;

                        case 516:
                            result = IntToStr(UOVar.LTargetX);
                            break;

                        case 517:
                            result = IntToStr(UOVar.LTargetY);
                            break;

                        case 518:
                            result = IntToStr(UOVar.LTargetZ);
                            break;

                        case 519:
                            result = EuoConversion.CardToSys26(UOVar.LTargetID);
                            break;

                        case 520:
                            result = EuoConversion.CardToSys26(UOVar.LHandID);
                            break;

                        case 521:
                            result = EuoConversion.CardToSys26(UOVar.RHandID);
                            break;

                        case 522:
                            result = EuoConversion.CardToSys26(UOVar.LObjectID);
                            break;

                        case 523:
                            result = UIntToStr(FindInd);
                            break;

                        case 524:
                            result = IntToStr(FindModX) + "_" + IntToStr(FindModY);
                            break;

                        case 533:
                            UOCmd.BuffRefresh();
                            result = UIntToStr(UOCmd.Buffs.Pos);
                            variables.VarRes = !UOCmd.Buffs.Gone;
                            break;
                    }
                }

                return variables.VarRes ? result : "N/A";
            }
            finally
            {
                interpreterLock.EndWrite();
            }
        }

        /// <summary>
        /// Writes a variable. For a <c>#</c> name only the original's read/write table is legal;
        /// the value is parsed as a number (or ASCII-26 id) exactly where the original parsed it,
        /// and a failed conversion leaves the previous value alone.
        /// </summary>
        public void SetVar(string name, string value)
        {
            interpreterLock.BeginWrite();
            try
            {
                if (string.IsNullOrEmpty(name) || name[0] != '#')
                {
                    vars.SetVar(name ?? string.Empty, value ?? string.Empty);
                    return;
                }

                string key = Latin1.AsciiUpper(name.Substring(1));
                if (!readWriteIndices.TryGetValue(key, out int index))
                {
                    return;
                }

                long number = 0;
                uint card = 0;

                if ((index >= 500 && index <= 518)
                    || index == 523 || index == 529 || index == 531 || index == 533)
                {
                    number = EuoConversion.SToI64Def(value, 0, out bool converted);
                    if (!converted)
                    {
                        return;
                    }
                }

                if (index >= 519 && index <= 522)
                {
                    card = EuoConversion.Sys26ToCard(value, out _);
                }

                switch (index)
                {
                    case 500:
                        SCntBase = unchecked((uint)Environment.TickCount / 1000u - unchecked((uint)number));
                        break;

                    case 501:
                        SCnt2Base = unchecked((uint)Environment.TickCount / 100u - unchecked((uint)number));
                        break;

                    case 502:
                        UOVar.LShard = unchecked((uint)number);
                        break;

                    case 503:
                        UOVar.ContPosX = (int)number;
                        break;

                    case 504:
                        UOVar.ContPosY = (int)number;
                        break;

                    case 505:
                        UOVar.NextCPosX = (int)number;
                        break;

                    case 506:
                        UOVar.NextCPosY = (int)number;
                        break;

                    case 507:
                        UOVar.TargCurs = number != 0;
                        break;

                    case 508:
                        UOVar.CliXRes = unchecked((uint)number);
                        break;

                    case 509:
                        UOVar.CliYRes = unchecked((uint)number);
                        break;

                    case 510:
                        UOVar.CliLeft = unchecked((uint)number);
                        break;

                    case 511:
                        UOVar.CliTop = unchecked((uint)number);
                        break;

                    case 512:
                        UOVar.LSpell = unchecked((uint)number);
                        break;

                    case 513:
                        UOVar.LSkill = unchecked((uint)number);
                        break;

                    case 514:
                        UOVar.LTargetKind = unchecked((uint)number);
                        break;

                    case 515:
                        UOVar.LTargetTile = unchecked((uint)number);
                        break;

                    case 516:
                        UOVar.LTargetX = (int)number;
                        break;

                    case 517:
                        UOVar.LTargetY = (int)number;
                        break;

                    case 518:
                        UOVar.LTargetZ = (int)number;
                        break;

                    case 519:
                        UOVar.LTargetID = card;
                        break;

                    case 520:
                        UOVar.LHandID = card;
                        break;

                    case 521:
                        UOVar.RHandID = card;
                        break;

                    case 522:
                        UOVar.LObjectID = card;
                        break;

                    case 523:
                        FindInd = unchecked((uint)number);
                        commands.GetItem(FindInd - 1);
                        break;

                    case 524:
                        SplitFindMod(value);
                        break;

                    case 525:
                        Result = value;
                        break;

                    case 526:
                        StrRes = value;
                        break;

                    case 527:
                        MenuButton = value;
                        break;

                    case 528:
                        MenuRes = value;
                        break;

                    case 529:
                        if (number > 0)
                        {
                            LPC = unchecked((uint)number);
                        }

                        break;

                    case 530:
                        comm.SendHeader = value;
                        break;

                    case 531:
                        SysMsgCol = unchecked((uint)number);
                        break;

                    case 532:
                        UOVar.CliTitle = value;
                        break;

                    case 533:
                        commands.BuffSelect(unchecked((uint)number));
                        break;
                }
            }
            finally
            {
                interpreterLock.EndWrite();
            }
        }

        /// <summary>
        /// The variable-tree text: every built-in value, then the user, local-namespace and
        /// global-namespace stores. The Pascal built it from the same three <c>ListVars</c> calls.
        /// </summary>
        public string GetVarDump()
        {
            interpreterLock.BeginWrite();
            try
            {
                return BuildVarDump();
            }
            finally
            {
                interpreterLock.EndWrite();
            }
        }

        /// <summary>
        /// A variable dump only if the interpreter lock is free within the timeout. A script
        /// line holding the lock may itself be waiting for the UI thread (MENU marshals its
        /// commands there), so the UI thread must never block on this lock: it would wait for
        /// the script line that is waiting for it.
        /// </summary>
        public bool TryGetVarDump(int millisecondsTimeout, out string dump)
        {
            dump = null;
            if (!interpreterLock.TryBeginWrite(millisecondsTimeout))
            {
                return false;
            }

            try
            {
                dump = BuildVarDump();
                return true;
            }
            finally
            {
                interpreterLock.EndWrite();
            }
        }

        private string BuildVarDump()
        {
            System.Text.StringBuilder result = new System.Text.StringBuilder();

            for (int i = 0; i < speedNames.Count; i++)
            {
                result.Append('#').Append(speedNames[i]).Append(": ")
                    .Append(GetVar("#" + speedNames[i])).Append("\r\n");
            }

            AppendDump(result, vars.UserVars.ListVars(string.Empty), string.Empty, vars.UserVars);
            AppendDump(result, vars.NSLocal.ListVars("!"), "!L~", vars.NSLocal);
            AppendDump(result, vars.NSGlobal.ListVars("!"), "!G~", vars.NSGlobal);

            if (result.Length >= 2)
            {
                result.Length -= 2;
            }

            return result.ToString();
        }

        private void AppendDump(
            System.Text.StringBuilder result, string names, string prefix, VarList list)
        {
            foreach (string name in names.Split(new[] { "\r\n" }, StringSplitOptions.None))
            {
                if (name.Length == 0)
                {
                    continue;
                }

                string lookup = prefix.StartsWith("!L", StringComparison.Ordinal) ? "!" + name : name;
                result.Append(prefix).Append(name).Append(": ")
                    .Append(list.GetVar(lookup)).Append("\r\n");
            }
        }

        /// <summary>The original's <c>UScore</c>: spaces become underscores for these variables.</summary>
        private static string UScore(string text)
        {
            return (text ?? string.Empty).Replace(' ', '_');
        }

        /// <summary>The original's <c>GetTileFlags</c>: the set bits' names, space-separated.</summary>
        private string GetTileFlags()
        {
            string[] names =
            {
                "Background", "Weapon", "Transparent", "Translucent", "Wall", "Damaging",
                "Impassable", "Wet", "Unknown", "Surface", "Bridge", "GenericStackable",
                "Window", "NoShoot", "PrefixA", "PrefixAn", "Internal", "Foliage", "PartialHue",
                "Unknown1", "Map", "Container", "Wearable", "LightSource", "Animated",
                "NoDiagonal", "Unknown2", "Armor", "Roof", "Door", "StairBack", "StairRight",
            };

            string result = string.Empty;

            for (int i = 0; i < 32; i++)
            {
                if ((UOCmd.TileFlags & (1u << i)) != 0)
                {
                    result += names[i] + " ";
                }
            }

            return result.Length > 0 ? result.Substring(0, result.Length - 1) : string.Empty;
        }

        /// <summary>#FindDist's Chebyshev distance to the selected item, when it is on the ground.</summary>
        private bool FindDist(out uint distance)
        {
            distance = 0;

            if (UOCmd.ItemRes.ItemKind != 1)
            {
                return false;
            }

            uint x = (uint)Math.Abs(UOVar.CharPosX - UOCmd.ItemRes.ItemX);
            distance = (uint)Math.Abs(UOVar.CharPosY - UOCmd.ItemRes.ItemY);

            if (distance < x)
            {
                distance = x;
            }

            return true;
        }

        /// <summary>Advances #JIndex from the journal scan, or resets it to the original's 1000.</summary>
        internal void UpdateJournal()
        {
            if (UOCmd.ScanJournal(UOCmd.JournalRef))
            {
                JIndex += UOCmd.JournalCnt;
            }
            else
            {
                JIndex = 1000;
            }
        }

        /// <summary>
        /// <c>#FindMod</c> is <c>x_y</c>. A missing underscore gives x=0 and y=the whole value,
        /// because the original's <c>Copy</c> with a zero position produces exactly that.
        /// </summary>
        private void SplitFindMod(string value)
        {
            int at = value.IndexOf('_');

            string x = at < 0 ? string.Empty : value.Substring(0, at);
            string y = at < 0 ? value : value.Substring(at + 1);

            FindModX = (int)EuoConversion.SToI64Def(x, 0);
            FindModY = (int)EuoConversion.SToI64Def(y, 0);
        }
    }
}
