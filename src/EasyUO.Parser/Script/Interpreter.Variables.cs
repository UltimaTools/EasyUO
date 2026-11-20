using System;
using System.Collections.Generic;
using System.Globalization;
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
                string result;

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
                        result = ReforgedVersion;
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

                    default:
                        // Not ported yet. The found name is real; its client-backed read is not.
                        variables.VarRes = false;
                        return "N/A";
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
