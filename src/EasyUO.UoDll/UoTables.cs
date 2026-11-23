// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.
// Converted from uo/uowrap.pas in the Pascal build: the external API's name -> code,
// kind and parameter-mask tables, in the order the original binary search needs.
// No C# generator is kept for this file; edit it directly and keep it in sync with
// the Pascal source.

namespace EasyUO.UoDll
{
    /// <summary>How a row may be used (tables.pas's RO/RW/ME/EV/CM/QY/PA).</summary>
    public enum UoKind
    {
        ReadOnly = 1,
        ReadWrite = 2,
        Method = 3,
        Event = 4,
        Command = 5,
        Query = 6,
        Parameter = 31,
    }

    /// <summary>One row of the external API's tables.</summary>
    public sealed class UoRow
    {
        public UoRow(string name, UoKind kind, int code, string parameters)
        {
            Name = name;
            Kind = kind;
            Code = code;
            Parameters = parameters;
        }

        public string Name { get; }

        public UoKind Kind { get; }

        public int Code { get; }

        /// <summary>What follows the name: n number, b boolean, s string, p pointer, * or ?.</summary>
        public string Parameters { get; }
    }

    public static class UoTables
    {
        /// <summary>The 171 scripting functions and variables.</summary>
        public static readonly UoRow[] Functions =
        {
            new UoRow("AR", UoKind.ReadOnly, 206, "n"),
            new UoRow("BackpackID", UoKind.ReadOnly, 224, "n"),
            new UoRow("BlockInfo", UoKind.Method, 41, "nnnnn"),
            new UoRow("BuffBarOpen", UoKind.ReadOnly, 255, "b"),
            new UoRow("CR", UoKind.ReadOnly, 212, "n"),
            new UoRow("CharDir", UoKind.ReadOnly, 207, "n"),
            new UoRow("CharID", UoKind.ReadOnly, 204, "n"),
            new UoRow("CharName", UoKind.ReadOnly, 240, "s"),
            new UoRow("CharPosX", UoKind.ReadOnly, 246, "n"),
            new UoRow("CharPosY", UoKind.ReadOnly, 232, "n"),
            new UoRow("CharPosZ", UoKind.ReadOnly, 223, "n"),
            new UoRow("CharStatus", UoKind.ReadOnly, 237, "s"),
            new UoRow("CharType", UoKind.ReadOnly, 201, "n"),
            new UoRow("CliCnt", UoKind.ReadOnly, 247, "n"),
            new UoRow("CliDrag", UoKind.Method, 12, "n"),
            new UoRow("CliLang", UoKind.ReadOnly, 214, "s"),
            new UoRow("CliLeft", UoKind.ReadWrite, 199, "n"),
            new UoRow("CliLogged", UoKind.ReadOnly, 211, "b"),
            new UoRow("CliNr", UoKind.ReadWrite, 198, "n"),
            new UoRow("CliTitle", UoKind.ReadWrite, 177, "s"),
            new UoRow("CliTop", UoKind.ReadWrite, 197, "n"),
            new UoRow("CliVer", UoKind.ReadOnly, 205, "s"),
            new UoRow("CliXRes", UoKind.ReadWrite, 196, "n"),
            new UoRow("CliYRes", UoKind.ReadWrite, 195, "n"),
            new UoRow("Click", UoKind.Method, 3, "nnnbbbbb"),
            new UoRow("Click", UoKind.Method, 45, "nn"),
            new UoRow("Click", UoKind.Method, 46, "nnn"),
            new UoRow("Click", UoKind.Method, 47, "nnnb"),
            new UoRow("Click", UoKind.Method, 48, "nnnbbb"),
            new UoRow("Click", UoKind.Method, 49, "nnbbbb"),
            new UoRow("CloseClient", UoKind.Method, 51, ""),
            new UoRow("ContID", UoKind.ReadOnly, 229, "n"),
            new UoRow("ContKind", UoKind.ReadOnly, 238, "n"),
            new UoRow("ContName", UoKind.ReadOnly, 220, "s"),
            new UoRow("ContPosX", UoKind.ReadWrite, 194, "n"),
            new UoRow("ContPosY", UoKind.ReadWrite, 193, "n"),
            new UoRow("ContSizeX", UoKind.ReadOnly, 213, "n"),
            new UoRow("ContSizeY", UoKind.ReadOnly, 216, "n"),
            new UoRow("ContTop", UoKind.Method, 33, "n"),
            new UoRow("ContType", UoKind.ReadOnly, 236, "n"),
            new UoRow("CursKind", UoKind.ReadOnly, 251, "n"),
            new UoRow("CursorX", UoKind.ReadOnly, 253, "n"),
            new UoRow("CursorY", UoKind.ReadOnly, 254, "n"),
            new UoRow("Custom", UoKind.Method, 38, "s"),
            new UoRow("Dex", UoKind.ReadOnly, 202, "n"),
            new UoRow("Drag", UoKind.Method, 15, "nn"),
            new UoRow("Drag", UoKind.Method, 15, "n"),
            new UoRow("DropC", UoKind.Method, 16, "nnn"),
            new UoRow("DropC", UoKind.Method, 16, "n"),
            new UoRow("DropG", UoKind.Method, 17, "nnn"),
            new UoRow("DropG", UoKind.Method, 17, "nn"),
            new UoRow("DropPD", UoKind.Method, 28, ""),
            new UoRow("ER", UoKind.ReadOnly, 221, "n"),
            new UoRow("EnemyHits", UoKind.ReadOnly, 249, "n"),
            new UoRow("EnemyID", UoKind.ReadOnly, 241, "n"),
            new UoRow("Equip", UoKind.Method, 37, "*"),
            new UoRow("ExMsg", UoKind.Method, 9, "nnns"),
            new UoRow("ExMsg", UoKind.Method, 39, "ns"),
            new UoRow("FR", UoKind.ReadOnly, 225, "n"),
            new UoRow("FilterItems", UoKind.Method, 42, "nn"),
            new UoRow("FilterItems", UoKind.Method, 43, "n"),
            new UoRow("Followers", UoKind.ReadOnly, 203, "n"),
            new UoRow("GetBuff", UoKind.Method, 56, "n"),
            new UoRow("GetCont", UoKind.Method, 32, "n"),
            new UoRow("GetItem", UoKind.Method, 24, "n"),
            new UoRow("GetJournal", UoKind.Method, 27, "n"),
            new UoRow("GetPath", UoKind.Method, 57, "nnnnnnn"),
            new UoRow("GetPath", UoKind.Method, 57, "nnn"),
            new UoRow("GetPath", UoKind.Method, 57, "nn"),
            new UoRow("GetPix", UoKind.Method, 8, "nn"),
            new UoRow("GetShop", UoKind.Method, 34, ""),
            new UoRow("GetSkill", UoKind.Method, 7, "s"),
            new UoRow("Gold", UoKind.ReadOnly, 242, "n"),
            new UoRow("HideItem", UoKind.Method, 25, "n"),
            new UoRow("Hits", UoKind.ReadOnly, 208, "n"),
            new UoRow("IgnoreCont", UoKind.Method, 52, "s"),
            new UoRow("IgnoreCont", UoKind.Method, 53, "n"),
            new UoRow("Int", UoKind.ReadOnly, 234, "n"),
            new UoRow("Key", UoKind.Method, 4, "sbbb"),
            new UoRow("Key", UoKind.Method, 4, "s"),
            new UoRow("LHandID", UoKind.ReadWrite, 192, "n"),
            new UoRow("LLiftedID", UoKind.ReadOnly, 217, "n"),
            new UoRow("LLiftedKind", UoKind.ReadOnly, 230, "n"),
            new UoRow("LLiftedType", UoKind.ReadOnly, 200, "n"),
            new UoRow("LObjectID", UoKind.ReadWrite, 191, "n"),
            new UoRow("LObjectType", UoKind.ReadOnly, 252, "n"),
            new UoRow("LShard", UoKind.ReadWrite, 190, "n"),
            new UoRow("LSkill", UoKind.ReadWrite, 189, "n"),
            new UoRow("LSpell", UoKind.ReadWrite, 188, "n"),
            new UoRow("LTargetID", UoKind.ReadWrite, 187, "n"),
            new UoRow("LTargetKind", UoKind.ReadWrite, 186, "n"),
            new UoRow("LTargetTile", UoKind.ReadWrite, 185, "n"),
            new UoRow("LTargetX", UoKind.ReadWrite, 184, "n"),
            new UoRow("LTargetY", UoKind.ReadWrite, 183, "n"),
            new UoRow("LTargetZ", UoKind.ReadWrite, 182, "n"),
            new UoRow("Luck", UoKind.ReadOnly, 231, "n"),
            new UoRow("Macro", UoKind.Method, 14, "nns"),
            new UoRow("Macro", UoKind.Method, 14, "nn"),
            new UoRow("Mana", UoKind.ReadOnly, 215, "n"),
            new UoRow("MaxDmg", UoKind.ReadOnly, 226, "n"),
            new UoRow("MaxFol", UoKind.ReadOnly, 209, "n"),
            new UoRow("MaxHits", UoKind.ReadOnly, 222, "n"),
            new UoRow("MaxMana", UoKind.ReadOnly, 233, "n"),
            new UoRow("MaxStam", UoKind.ReadOnly, 210, "n"),
            new UoRow("MaxStats", UoKind.ReadOnly, 235, "n"),
            new UoRow("MaxWeight", UoKind.ReadOnly, 239, "n"),
            new UoRow("MinDmg", UoKind.ReadOnly, 244, "n"),
            new UoRow("MountID", UoKind.ReadOnly, 256, "n"),
            new UoRow("MountType", UoKind.ReadOnly, 257, "n"),
            new UoRow("Move", UoKind.Method, 5, "nnnn"),
            new UoRow("Move", UoKind.Method, 5, "nnn"),
            new UoRow("Move", UoKind.Method, 5, "nn"),
            new UoRow("Msg", UoKind.Method, 6, "s"),
            new UoRow("NextCPosX", UoKind.ReadWrite, 181, "n"),
            new UoRow("NextCPosY", UoKind.ReadWrite, 180, "n"),
            new UoRow("OpenClient", UoKind.Method, 50, "b"),
            new UoRow("PR", UoKind.ReadOnly, 248, "n"),
            new UoRow("PathAvoid", UoKind.Method, 64, "nnnnnn"),
            new UoRow("PathAvoid", UoKind.Method, 64, "nnnnn"),
            new UoRow("PathBlock", UoKind.Method, 62, "nnnnn"),
            new UoRow("PathBlock", UoKind.Method, 62, "nnnn"),
            new UoRow("PathBlock", UoKind.Method, 62, "nnn"),
            new UoRow("PathBlock", UoKind.Method, 62, "nn"),
            new UoRow("PathCan", UoKind.Method, 58, "nnn"),
            new UoRow("PathCan", UoKind.Method, 58, "nn"),
            new UoRow("PathCheck", UoKind.Method, 59, "nnnn"),
            new UoRow("PathCheck", UoKind.Method, 59, "nnn"),
            new UoRow("PathCheck", UoKind.Method, 59, "nn"),
            new UoRow("PathClear", UoKind.Method, 66, "s"),
            new UoRow("PathClear", UoKind.Method, 66, ""),
            new UoRow("PathLink", UoKind.Method, 65, "nnnnnnnn"),
            new UoRow("PathLink", UoKind.Method, 65, "nnnnnnn"),
            new UoRow("PathLink", UoKind.Method, 65, "nnnnnn"),
            new UoRow("PathSet", UoKind.Method, 60, "sn"),
            new UoRow("PathSet", UoKind.Method, 61, "ss"),
            new UoRow("PathUnblock", UoKind.Method, 63, "nnnnn"),
            new UoRow("PathUnblock", UoKind.Method, 63, "nnnn"),
            new UoRow("PathUnblock", UoKind.Method, 63, "nnn"),
            new UoRow("PathUnblock", UoKind.Method, 63, "nn"),
            new UoRow("Pathfind", UoKind.Method, 11, "nnn"),
            new UoRow("Pathfind", UoKind.Method, 11, "nn"),
            new UoRow("Popup", UoKind.Method, 36, "nnn"),
            new UoRow("Popup", UoKind.Method, 36, "n"),
            new UoRow("Property", UoKind.Method, 10, "n"),
            new UoRow("RHandID", UoKind.ReadWrite, 179, "n"),
            new UoRow("RenamePet", UoKind.Method, 20, "ns"),
            new UoRow("ScanBuffs", UoKind.Method, 54, "n"),
            new UoRow("ScanBuffs", UoKind.Method, 55, ""),
            new UoRow("ScanItems", UoKind.Method, 23, "b"),
            new UoRow("ScanItems", UoKind.Method, 44, ""),
            new UoRow("ScanJournal", UoKind.Method, 26, "n"),
            new UoRow("SetShop", UoKind.Method, 35, "nn"),
            new UoRow("Sex", UoKind.ReadOnly, 243, "n"),
            new UoRow("Shard", UoKind.ReadOnly, 218, "s"),
            new UoRow("SkillLock", UoKind.Method, 18, "sn"),
            new UoRow("Stamina", UoKind.ReadOnly, 245, "n"),
            new UoRow("StatBar", UoKind.Method, 40, "n"),
            new UoRow("StatLock", UoKind.Method, 19, "sn"),
            new UoRow("Str", UoKind.ReadOnly, 227, "n"),
            new UoRow("SysMessage", UoKind.Method, 13, "sn"),
            new UoRow("SysMessage", UoKind.Method, 13, "s"),
            new UoRow("SysMsg", UoKind.ReadOnly, 219, "s"),
            new UoRow("TP", UoKind.ReadOnly, 250, "n"),
            new UoRow("TargCurs", UoKind.ReadWrite, 178, "b"),
            new UoRow("TileCnt", UoKind.Method, 30, "nnn"),
            new UoRow("TileCnt", UoKind.Method, 30, "nn"),
            new UoRow("TileGet", UoKind.Method, 31, "nnnn"),
            new UoRow("TileGet", UoKind.Method, 31, "nnn"),
            new UoRow("TileInit", UoKind.Method, 29, "b"),
            new UoRow("TileInit", UoKind.Method, 29, ""),
            new UoRow("Weight", UoKind.ReadOnly, 228, "n"),
        };

        /// <summary>The eleven generic commands Query/Execute dispatch.</summary>
        public static readonly UoRow[] Commands =
        {
            new UoRow("Call", UoKind.Command, 3, "s*"),
            new UoRow("Get", UoKind.Command, 1, "s"),
            new UoRow("GetCommands", UoKind.Query, 3, ""),
            new UoRow("GetError", UoKind.Query, 4, "n"),
            new UoRow("GetFeatures", UoKind.Query, 5, ""),
            new UoRow("GetInit", UoKind.Query, 6, ""),
            new UoRow("GetKeywords", UoKind.Query, 7, ""),
            new UoRow("Help", UoKind.Command, 5, "s"),
            new UoRow("Set", UoKind.Command, 2, "s?"),
            new UoRow("SetDelay", UoKind.Query, 1, "pp"),
            new UoRow("Type", UoKind.Command, 4, "s"),
        };
    }
}
