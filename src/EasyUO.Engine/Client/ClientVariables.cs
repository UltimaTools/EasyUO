// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using EasyUO.Common.Collections;
using EasyUO.Common.Interop;
using EasyUO.Common.Text;
using EasyUO.Engine.ClientData;

namespace EasyUO.Engine.Client
{
    /// <summary>
    /// Port of <c>uo/uovariables.pas</c>'s <c>TUOVar</c>: reads and writes the attached client's own
    /// state -- character position and stats, containers, targets, hands, journal and system
    /// messages -- at the offsets <see cref="CstDb"/> resolved for that exact client version.
    ///
    /// Every accessor goes through a named offset from the client data table and never a literal,
    /// which is what makes one binary work against a decade of client builds. The accessors also
    /// share one rule, and it is the reason almost all of them can be called with no client
    /// attached: <see cref="RWV"/> gates on there being a selected client and zero-fills on a failed
    /// read, so "no client" answers 0, false or the empty string rather than throwing. The
    /// interpreter depends on that -- <c>#CHARPOSX</c> in a script with no client must fail
    /// quietly, not crash the tab.
    ///
    /// The code cave <see cref="WriteTargCurs"/> installs is raw x86-32 machine code held as byte
    /// data, not as instructions this file executes. It runs in the always-32-bit client, so it
    /// crosses the 64-bit host boundary untouched -- the same rule the event layer follows.
    /// </summary>
    public sealed class ClientVariables
    {
        /// <summary>The Pascal unit's <c>Read</c>/<c>Write</c> selectors for <see cref="RWV"/>.</summary>
        private const int Read = 0;
        private const int Write = 1;

        /// <summary><c>IgnoreCont($FFFFFFFF)</c>: restore the built-in list.</summary>
        private const uint ResetIgnoredContainers = 0xFFFFFFFF;

        /// <summary>
        /// The handler <see cref="WriteTargCurs"/> installs when the last-target cursor is armed.
        ///
        /// It runs in the client, so it is machine code as data. The four <c>0xAA</c>/<c>0xBB</c>/
        /// <c>0xCC</c> placeholders are immediates patched with client addresses before the block is
        /// written. What it does: if the click landed on an object that reports itself clickable,
        /// copy that object's serial into the last-target id, clear the cursor, and set the
        /// last-target kind to 1 (an object, not a tile) -- then the client's own click path
        /// uninstalls the handler.
        /// </summary>
        private static readonly byte[] TargetHandler =
        {
            0x56,                               // push esi
            0x8B, 0x74, 0x24, 0x08,             // mov esi, [esp+8]          the clicked object
            0x85, 0xF6,                         // test esi, esi
            0x74, 0x21,                         // je done                   not an object
            0x8B, 0x06,                         // mov eax, [esi]
            0xFF, 0x50, 0x2C,                   // call [eax+2C]             getClickable()
            0x85, 0xC0,                         // test eax, eax
            0x74, 0x18,                         // je done                   not clickable
            0x8B, 0x86, 0x80, 0x00, 0x00, 0x00, // mov eax, [esi+80]
            0xA3, 0xAA, 0xAA, 0xAA, 0xAA,       // mov [LTargetID], eax
            0x31, 0xC0,                         // xor eax, eax
            0xA3, 0xBB, 0xBB, 0xBB, 0xBB,       // mov [TargCurs], eax
            0x40,                               // inc eax
            0xA3, 0xCC, 0xCC, 0xCC, 0xCC,       // mov [LTargetKind], eax
            0x5E,                               // pop esi
            0xC3,                               // ret
        };

        /// <summary>Offsets inside <see cref="TargetHandler"/> of the four patched immediates.</summary>
        private const int TargetHandlerObjectOffsetPatch = 0x14;
        private const int TargetHandlerTargetIdPatch = 0x19;
        private const int TargetHandlerCursorPatch = 0x20;
        private const int TargetHandlerTargetKindPatch = 0x26;

        /// <summary>Byte offset of the URL string inside a container's name block.</summary>
        private const uint ContainerNamePointerOffset = 0x08;

        /// <summary>Longest container title read; the original allocated 64 and read 64.</summary>
        private const int ContainerNameLength = 64;

        /// <summary>The gumps the client draws as containers but a script must not treat as one.</summary>
        private static readonly string[] DefaultIgnoredContainers =
        {
            "BARK_GUMP",
            "DAMAGENUMBERS_GUMP",
            "DUMB_GUMP",
            "GAMEAREAEDGEGUMP",
            "MAP_GUMP",
            "MENUBAR",
            "MISSILE_GUMP",
            "NEW_ITEM_PROP_GUMP",
            "RETICLE_GUMP",
            "TARGET_GUMP",
            "UNICODE_BARK_GUMP",
        };

        private readonly ClientSelector selector;
        private readonly CstDb clientData;

        /// <summary>
        /// Ignored container names and kinds, kept in ordinal order and searched by binary search
        /// (<see cref="SortedSearch.FindSortedPos"/>) -- the original's manually sorted list, which
        /// FPC's own sorted mode could not provide because it also inserts at a found position.
        /// </summary>
        private readonly List<string> ignoredContainers = new List<string>();

        private uint backpackID;

        /// <summary>The character whose backpack <see cref="backpackID"/> belongs to.</summary>
        private uint backpackCharID = 0x00FFFFFF;

        public ClientVariables(ClientSelector selector)
        {
            this.selector = selector;
            clientData = selector.CstDb;

            ignoredContainers.AddRange(DefaultIgnoredContainers);
        }

        /// <summary>
        /// Whether the last accessor actually read the client. Several accessors answer a default
        /// value both when generation failed and when there is no client, and the interpreter uses
        /// this flag to tell those apart. It is a field rather than a return value because the
        /// original's callers read it after the fact.
        /// </summary>
        public bool VarRes;

        /// <summary>
        /// The ignore list, for the tests. The Pascal suite could only assert that the calls did
        /// not raise, because <c>ContList</c> had no getter; the list's order is the invariant its
        /// binary search depends on, so it is worth being able to state it.
        /// </summary>
        internal IReadOnlyList<string> IgnoredContainers
        {
            get { return ignoredContainers; }
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Reading and writing client memory
        ////////////////////////////////////////////////////////////////////////////////

        /// <summary>
        /// The one gate every accessor goes through. A read clears its buffer first, so a failed
        /// read answers zero instead of whatever the buffer held; a write is dropped entirely when
        /// there is no client, which is what makes the setters harmless no-ops.
        /// </summary>
        private void RWV(int rw, uint memPos, byte[] buffer, int offset, int count)
        {
            if (rw == Read)
            {
                Array.Clear(buffer, offset, count);
                if (selector.Nr > 0)
                {
                    ProcessMemory.ReadMem(selector.HProc, memPos, buffer, offset, count);
                }

                return;
            }

            if (selector.Nr > 0)
            {
                ProcessMemory.WriteMem(selector.HProc, memPos, buffer, offset, count);
            }
        }

        /// <summary>A dword, or 0.</summary>
        private uint ReadDword(uint address)
        {
            byte[] buffer = new byte[4];
            RWV(Read, address, buffer, 0, 4);
            return BitConverter.ToUInt32(buffer, 0);
        }

        /// <summary>A word, zero-extended, or 0.</summary>
        private uint ReadWord(uint address)
        {
            byte[] buffer = new byte[2];
            RWV(Read, address, buffer, 0, 2);
            return BitConverter.ToUInt16(buffer, 0);
        }

        /// <summary>A byte, or 0.</summary>
        private uint ReadByte(uint address)
        {
            byte[] buffer = new byte[1];
            RWV(Read, address, buffer, 0, 1);
            return buffer[0];
        }

        /// <summary>
        /// Up to <paramref name="length"/> bytes as the declaration's string, stopping at the first
        /// NUL -- the original's <c>PChar(@Buf)</c>.
        /// </summary>
        private string ReadString(uint address, int length)
        {
            byte[] buffer = new byte[length];
            RWV(Read, address, buffer, 0, length);
            return Latin1.FromZString(buffer);
        }

        private void WriteDword(uint address, uint value)
        {
            byte[] buffer = BitConverter.GetBytes(value);
            RWV(Write, address, buffer, 0, 4);
        }

        private void WriteWord(uint address, uint value)
        {
            byte[] buffer = BitConverter.GetBytes((ushort)value);
            RWV(Write, address, buffer, 0, 2);
        }

        private void WriteByte(uint address, uint value)
        {
            byte[] buffer = new byte[] { (byte)value };
            RWV(Write, address, buffer, 0, 1);
        }

        /// <summary>
        /// The character's stat block: the character object, then its stat object. True when there
        /// is no character to ask, which is what every stat accessor reports as "no value".
        ///
        /// Some clients (the 7.0.119 beta among them) no longer link the status gump from that
        /// character field; the gump itself is still in the client's gump list under "status
        /// gump", with the same stat layout. Falling back to it keeps #CharName, #Hits and the
        /// rest working there without changing the normal path.
        /// </summary>
        private bool GetStat(out uint address)
        {
            address = ReadDword(clientData.CHARPTR);
            address = ReadDword(unchecked(address + clientData.BITEMID + 0x10));

            if (address == 0)
            {
                address = FindStatusGump();
            }

            return address == 0;
        }

        /// <summary>The "status gump" node in the client's gump list, or 0.</summary>
        private uint FindStatusGump()
        {
            uint cursor = unchecked(clientData.CONTPOS - clientData.BCONTNEXT);

            for (int i = 0; i < 1024; i++)
            {
                cursor = ReadDword(unchecked(cursor + clientData.BCONTNEXT));

                if (cursor == 0)
                {
                    return 0;
                }

                uint namePointer = ReadDword(unchecked(cursor + 0x08));
                if (ReadString(namePointer, 32) == "status gump")
                {
                    return cursor;
                }
            }

            return 0;
        }

        /// <summary>
        /// The address of the container at <paramref name="index"/> (0 = the top one), skipping the
        /// gumps in the ignore list. False when there is no such container.
        ///
        /// Each container is skipped by its kind (a word at its start) or by its title, which is
        /// what the ignore list holds: <c>IgnoredConts</c> names gumps, while a script's
        /// <c>ignorecont</c> command adds a kind.
        /// </summary>
        public bool GetContAddr(out uint address, int index = 0)
        {
            address = unchecked(clientData.CONTPOS - clientData.BCONTNEXT);

            do
            {
                address = ReadDword(unchecked(address + clientData.BCONTNEXT));
                if (address == 0)
                {
                    return false;
                }

                uint kind = ReadWord(address);
                if (kind == 0)
                {
                    return false;
                }

                int position;
                if (SortedSearch.FindSortedPos(ignoredContainers, NumberText.IntToStr(kind), out position))
                {
                    continue;
                }

                string title = PrepareStr(ReadString(ReadDword(unchecked(address + ContainerNamePointerOffset)), ContainerNameLength));
                if (title.Length != 0 && SortedSearch.FindSortedPos(ignoredContainers, title, out position))
                {
                    continue;
                }

                index--;
            }
            while (index >= 0);

            return true;
        }

        /// <summary>Adds a container title to the ignore list.</summary>
        public void IgnoreCont(string name)
        {
            string prepared = PrepareStr(name);
            if (!SortedSearch.FindSortedPos(ignoredContainers, prepared, out int position))
            {
                ignoredContainers.Insert(position, prepared);
            }
        }

        /// <summary>
        /// Adds a container kind to the ignore list; <c>0</c> clears the list and
        /// <c>$FFFFFFFF</c> restores the built-in gumps, which is how the interpreter's
        /// <c>ignorecont</c> command spells "reset".
        /// </summary>
        public void IgnoreCont(uint kind)
        {
            switch (kind)
            {
                case 0:
                    ignoredContainers.Clear();
                    break;

                case ResetIgnoredContainers:
                    ignoredContainers.Clear();
                    ignoredContainers.AddRange(DefaultIgnoredContainers);
                    break;

                default:
                    IgnoreCont(NumberText.IntToStr(kind));
                    break;
            }
        }

        /// <summary>The original's <c>PrepareStr</c>: upper case, then spaces become underscores.</summary>
        private static string PrepareStr(string text)
        {
            string upper = Latin1.AsciiUpper(text);
            char[] characters = upper.ToCharArray();
            for (int i = 0; i < characters.Length; i++)
            {
                if (characters[i] == ' ')
                {
                    characters[i] = '_';
                }
            }

            return new string(characters);
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Character
        ////////////////////////////////////////////////////////////////////////////////

        public int CharPosX
        {
            get
            {
                uint character = ReadDword(clientData.CHARPTR);
                return (short)ReadWord(unchecked(character + clientData.BPOS));
            }
        }

        public int CharPosY
        {
            get
            {
                uint character = ReadDword(clientData.CHARPTR);
                return (short)ReadWord(unchecked(character + clientData.BPOS + 2));
            }
        }

        public int CharPosZ
        {
            get
            {
                uint character = ReadDword(clientData.CHARPTR);
                return (short)ReadWord(unchecked(character + clientData.BPOS + 4));
            }
        }

        public uint CharID
        {
            get
            {
                uint character = ReadDword(clientData.CHARPTR);
                uint id = ReadDword(unchecked(character + clientData.BITEMID));

                // The 7.0.119 beta's character object carries the serial eight bytes after the
                // item-header offset the older layout shares with the other objects.
                return id != 0 ? id : ReadDword(unchecked(character + clientData.BITEMID + 8));
            }
        }

        public bool CharGhost
        {
            get
            {
                uint character = ReadDword(clientData.CHARPTR);
                uint type = ReadWord(unchecked(character + clientData.BITEMTYPE));

                return type == 0x192 || type == 0x193 || type == 607 || type == 608;
            }
        }

        public uint CharType
        {
            get
            {
                uint character = ReadDword(clientData.CHARPTR);
                return ReadWord(unchecked(character + clientData.BITEMTYPE));
            }
        }

        /// <summary>
        /// The character's status flags as letters, highest bit first: <c>A</c> is bit 0.
        ///
        /// <c>F_EXCHARSTATC</c> is the extra byte some builds keep the "in war mode" bit in; when
        /// it is set, bit 2 is read from there instead of the flag word.
        /// </summary>
        public string CharStatus
        {
            get
            {
                uint character = ReadDword(clientData.CHARPTR);
                uint statusBase = unchecked(character + clientData.BITEMID + clientData.BCHARSTATUS);
                uint status = ReadWord(statusBase);

                if (clientData.FEXCHARSTATC > 0)
                {
                    if (ReadByte(unchecked(statusBase + clientData.FEXCHARSTATC)) == 1)
                    {
                        status |= 4;
                    }
                }

                string result = "";
                for (int bit = 0; bit <= 15; bit++)
                {
                    if ((status & (1u << bit)) != 0)
                    {
                        result = (char)(65 + bit) + result;
                    }
                }

                return result;
            }
        }

        public uint CharDir
        {
            get { return ReadByte(clientData.CHARDIR); }
        }

        public string CharName
        {
            get
            {
                VarRes = false;
                uint address;
                if (GetStat(out address))
                {
                    return "";
                }

                string name = ReadString(unchecked(address + clientData.BSTATNAME), 33);
                VarRes = true;
                return name;
            }
        }

        /// <summary>
        /// The status gump has two layouts. The pre-7.0.30 block keeps the six health words far
        /// apart (MaxHits at +$2E, Stamina at +$30, ...). The 7.0.30-and-later block is compact
        /// (MaxHits at +$28, Stamina at +$2A, ...) and is the one <c>B_STAT1</c> announces: that
        /// field is only written from milestone 20 (7.0.30.1) on.
        ///
        /// The name, sex, strength, dexterity, intelligence and current hits did not move; the
        /// maximums and the extended section did. That is why this is a layout switch and not one
        /// base offset: a single shift six bytes either way breaks half of the fields.
        /// </summary>
        private bool CompactStatBlock
        {
            get { return clientData.BSTAT1 != 0; }
        }

        /// <summary>A stat word at <c>B_STATNAME + $1E + offset</c>, or "no value".</summary>
        private bool TryGetStatWord(uint offset, out int value)
        {
            return TryGetRawStatWord(unchecked(0x1E + offset), 2, out value);
        }

        /// <summary>A word at an offset already measured from <c>B_STATNAME</c>.</summary>
        private bool TryGetRawStatWord(uint offset, int width, out int value)
        {
            VarRes = false;
            value = 0;

            uint address;
            if (GetStat(out address))
            {
                return false;
            }

            uint position = unchecked(address + clientData.BSTATNAME + offset);
            value = width == 1 ? (sbyte)ReadByte(position) : (short)ReadWord(position);
            VarRes = true;
            return true;
        }

        /// <summary>
        /// A field of the extended stat gump, in whichever layout this client has. The legacy
        /// offsets carry <c>B_STATML</c>; the compact layout is fixed and already includes it.
        /// </summary>
        private bool TryGetExtendedStatWord(uint legacyOffset, uint compactOffset, int width, out int value)
        {
            if (clientData.FEXTSTAT != 1)
            {
                VarRes = false;
                value = 0;
                return false;
            }

            return TryGetRawStatWord(
                CompactStatBlock ? compactOffset : unchecked(legacyOffset + clientData.BSTATML),
                width,
                out value);
        }

        public int Sex
        {
            get
            {
                uint address;
                VarRes = false;
                if (GetStat(out address))
                {
                    return -1;
                }

                int value = (short)ReadWord(unchecked(address + clientData.BSTATNAME + 0x1E));
                VarRes = true;
                return value;
            }
        }

        public int Str
        {
            get
            {
                int value;
                return TryGetStatWord(0x02, out value) ? value : 0;
            }
        }

        public int Dex
        {
            get
            {
                int value;
                return TryGetStatWord(0x04, out value) ? value : 0;
            }
        }

        public int Int
        {
            get
            {
                int value;
                return TryGetStatWord(0x06, out value) ? value : 0;
            }
        }

        public int Hits
        {
            get
            {
                int value;
                return TryGetStatWord(0x08, out value) ? value : 0;
            }
        }

        public int MaxHits
        {
            get
            {
                int value;
                return TryGetExtendedStatWord(0x1E + 0x10, 0x28, 2, out value) ? value : 0;
            }
        }

        public int Stamina
        {
            get
            {
                int value;
                return TryGetExtendedStatWord(0x1E + 0x12, 0x2A, 2, out value) ? value : 0;
            }
        }

        public int MaxStam
        {
            get
            {
                int value;
                return TryGetExtendedStatWord(0x1E + 0x14, 0x2C, 2, out value) ? value : 0;
            }
        }

        public int Mana
        {
            get
            {
                int value;
                return TryGetExtendedStatWord(0x1E + 0x16, 0x2E, 2, out value) ? value : 0;
            }
        }

        public int MaxMana
        {
            get
            {
                int value;
                return TryGetExtendedStatWord(0x1E + 0x18, 0x30, 2, out value) ? value : 0;
            }
        }

        /// <summary>Strength read a third time, to derive the client's own weight allowance.</summary>
        public int MaxWeight
        {
            get
            {
                int strength;
                if (!TryGetStatWord(0x02, out strength))
                {
                    return 0;
                }

                return ((7 * strength) / 2) + 40;
            }
        }

        /// <summary>Gold carats, read as a dword rather than a word.</summary>
        public int Gold
        {
            get
            {
                VarRes = false;
                uint address;
                if (GetStat(out address))
                {
                    return 0;
                }

                // The original reads BSTATNAME + $1E + 22, where 22 is decimal: +$34. It does
                // not move with the compact stat block.
                int value = unchecked((int)ReadDword(
                    unchecked(address + clientData.BSTATNAME + 0x34u)));
                VarRes = true;
                return value;
            }
        }

        public int Weight
        {
            get
            {
                int value;
                if (!TryGetRawStatWord(clientData.BSTATWEIGHT, 2, out value))
                {
                    return 0;
                }

                return value;
            }
        }

        public int AR
        {
            get
            {
                int value;
                if (!TryGetRawStatWord(unchecked(clientData.BSTATAR + clientData.BSTATML), 2, out value))
                {
                    return 0;
                }

                return value;
            }
        }

        public int MaxStats
        {
            get
            {
                int value;
                return TryGetExtendedStatWord(0x1E + 0x30, 0x40, 2, out value) ? value : 0;
            }
        }

        public int Followers
        {
            get
            {
                int value;
                return TryGetExtendedStatWord(0x1E + 0x32, 0x42, 1, out value) ? value : 0;
            }
        }

        public int MaxFol
        {
            get
            {
                int value;
                return TryGetExtendedStatWord(0x1E + 0x33, 0x43, 1, out value) ? value : 0;
            }
        }

        public int FR
        {
            get
            {
                int value;
                return TryGetExtendedStatWord(0x1E + 0x34, 0x44, 2, out value) ? value : 0;
            }
        }

        public int CR
        {
            get
            {
                int value;
                return TryGetExtendedStatWord(0x1E + 0x36, 0x46, 2, out value) ? value : 0;
            }
        }

        public int PR
        {
            get
            {
                int value;
                return TryGetExtendedStatWord(0x1E + 0x38, 0x48, 2, out value) ? value : 0;
            }
        }

        public int ER
        {
            get
            {
                int value;
                return TryGetExtendedStatWord(0x1E + 0x40, 0x4A, 2, out value) ? value : 0;
            }
        }

        /// <summary>The three below add <c>B_STAT1</c> in the legacy layout.</summary>
        public int Luck
        {
            get
            {
                int value;
                return TryGetExtendedStatWord(unchecked(0x1E + 0x42 + clientData.BSTAT1), 0x68, 2, out value) ? value : 0;
            }
        }

        public int MaxDmg
        {
            get
            {
                int value;
                return TryGetExtendedStatWord(unchecked(0x1E + 0x44 + clientData.BSTAT1), 0x6A, 2, out value) ? value : 0;
            }
        }

        public int MinDmg
        {
            get
            {
                int value;
                return TryGetExtendedStatWord(unchecked(0x1E + 0x46 + clientData.BSTAT1), 0x6C, 2, out value) ? value : 0;
            }
        }

        /// <summary>Tithing points, in the compact stat block or the next-container block.</summary>
        public int TP
        {
            get
            {
                VarRes = false;
                if (clientData.FEXTSTAT != 1)
                {
                    return 0;
                }

                uint address;
                if (CompactStatBlock)
                {
                    if (GetStat(out address))
                    {
                        return 0;
                    }

                    address = unchecked(address + clientData.BSTATNAME + 0x70);
                }
                else
                {
                    address = unchecked(clientData.NEXTCPOS + clientData.BTITHE);
                }

                int value = unchecked((int)ReadDword(address));
                VarRes = true;
                return value;
            }
        }

        public string Shard
        {
            get { return ReadString(clientData.SHARDPOS, 33); }
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Containers
        ////////////////////////////////////////////////////////////////////////////////

        public uint ContSizeX
        {
            get
            {
                uint container;
                return GetContAddr(out container) ? ReadDword(unchecked(container + clientData.BCONTSIZEX)) : 0;
            }
        }

        public uint ContSizeY
        {
            get
            {
                uint container;
                return GetContAddr(out container) ? ReadDword(unchecked(container + clientData.BCONTSIZEX + 4)) : 0;
            }
        }

        public uint ContKind
        {
            get
            {
                uint container;
                return GetContAddr(out container) ? ReadWord(container) : 0;
            }
        }

        public uint ContID
        {
            get
            {
                VarRes = false;
                uint container;
                if (!GetContAddr(out container))
                {
                    return 0;
                }

                uint item = ReadDword(unchecked(container + clientData.BCONTITEM));
                if (item == 0)
                {
                    return 0;
                }

                uint result = ReadDword(unchecked(item + clientData.BITEMID));
                VarRes = true;
                return result;
            }
        }

        public uint ContType
        {
            get
            {
                VarRes = false;
                uint container;
                if (!GetContAddr(out container))
                {
                    return 0;
                }

                uint item = ReadDword(unchecked(container + clientData.BCONTITEM));
                if (item == 0)
                {
                    return 0;
                }

                uint result = ReadWord(unchecked(item + clientData.BITEMTYPE));
                VarRes = true;
                return result;
            }
        }

        public string ContName
        {
            get
            {
                uint container;
                if (!GetContAddr(out container))
                {
                    return "";
                }

                uint namePointer = ReadDword(unchecked(container + ContainerNamePointerOffset));
                return ReadString(namePointer, ContainerNameLength);
            }
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Client state
        ////////////////////////////////////////////////////////////////////////////////

        /// <summary>
        /// The client's language as four characters, or empty. The third check is the original's:
        /// a four-character language code has a NUL where the fifth character would be, so anything
        /// longer is not a language.
        /// </summary>
        public string CliLang
        {
            get
            {
                byte[] buffer = new byte[4];
                RWV(Read, unchecked(clientData.LHANDID - clientData.BLANG), buffer, 0, 4);

                return buffer[3] == 0 ? Latin1.FromZString(buffer) : "";
            }
        }

        public string CliVer
        {
            get { return selector.Ver; }
        }

        public bool CliLogged
        {
            get
            {
                uint logged = ReadDword(clientData.CLILOGGED);

                // On the relocated builds the flag is a byte with other flags packed behind it
                // (the dword reads $01010001 while logged in), so only the byte counts there.
                if (clientData.ISMODERN)
                {
                    logged &= 0xFF;
                }

                return logged == 1;
            }
        }

        public uint CursKind
        {
            get { return ReadByte(clientData.CURSORKIND); }
        }

        /// <summary>
        /// The enemy health bar as a percentage.
        ///
        /// The pointer is only accepted when the block behind it still carries the client's
        /// <c>$FEEDBEEF</c> signature: a stale pointer would otherwise read arbitrary memory. The
        /// old builds store the bar length (<c>0..25</c>), the relocated ones the percentage itself,
        /// which is the one difference <see cref="CstDb.ISMODERN"/> exists for here.
        /// </summary>
        public uint EnemyHits
        {
            get
            {
                VarRes = false;

                uint bar = ReadDword(clientData.ENEMYHITS);
                if (bar == 0)
                {
                    return 0;
                }

                if (ReadDword(unchecked(bar + 4)) != 0xFEEDBEEF)
                {
                    return 0;
                }

                uint value = ReadWord(unchecked(bar + clientData.BENEMYHPVAL));
                VarRes = true;
                return clientData.ISMODERN ? value : value * 4;
            }
        }

        public uint EnemyID
        {
            get { return ReadDword(clientData.ENEMYID); }
        }

        /// <summary>
        /// The type of the last object used.
        ///
        /// The relocated builds keep only its serial, so it is looked up by walking the item chain
        /// from the character, the same walk <c>FindItem</c> does. A miss answers 0, which the
        /// older builds' direct read never needed to consider.
        /// </summary>
        public uint LObjectType
        {
            get
            {
                if (!clientData.ISMODERN)
                {
                    return ReadWord(unchecked(clientData.LHANDID + 0x08));
                }

                uint id = ReadDword(unchecked(clientData.LHANDID + 0x0C));
                if (id == 0)
                {
                    return 0;
                }

                uint item = ReadDword(clientData.CHARPTR);
                for (int hop = 1; hop <= 20000; hop++)
                {
                    if (item == 0)
                    {
                        return 0;
                    }

                    if (ReadDword(unchecked(item + clientData.BITEMID)) == id)
                    {
                        return ReadWord(unchecked(item + clientData.BITEMTYPE));
                    }

                    item = ReadDword(unchecked(item + clientData.BITEMID + 0x0C));
                }

                return 0;
            }
        }

        public uint LLiftedID
        {
            get { return ReadDword(clientData.LLIFTEDID); }
        }

        /// <summary>Note the minus: the lifted type sits <em>before</em> the lifted id on this build family.</summary>
        public uint LLiftedType
        {
            get { return ReadWord(unchecked(clientData.LLIFTEDID - clientData.BLLIFTEDTYPE)); }
        }

        public uint LLiftedKind
        {
            get { return ReadDword(unchecked(clientData.LLIFTEDID + clientData.BLLIFTEDKIND)); }
        }

        /// <summary>
        /// The last system message, or empty.
        ///
        /// <c>F_SYSMSGDIRECT</c> says whether the message object embeds its text or points at it --
        /// the older layout's extra indirection is skipped on the builds that embed. The text is
        /// UTF-16 on the builds that store it that way, which is detected by its second byte being
        /// NUL and reduced to one char per byte, exactly as the original did.
        /// </summary>
        public string SysMsg
        {
            get
            {
                VarRes = false;

                uint message = ReadDword(clientData.SYSMSG);
                if (message == 0)
                {
                    return "";
                }

                message = clientData.FSYSMSGDIRECT == 0
                    ? ReadDword(unchecked(message + clientData.BSYSMSGSTR))
                    : unchecked(message + clientData.BSYSMSGSTR);

                byte[] buffer = new byte[256];
                RWV(Read, message, buffer, 0, 256);

                if (buffer[1] == 0)
                {
                    byte[] narrow = new byte[buffer.Length / 2];
                    for (int i = 0; i < narrow.Length; i++)
                    {
                        narrow[i] = buffer[i * 2];
                    }

                    buffer = narrow;
                }

                VarRes = true;
                return Latin1.FromZString(buffer);
            }
        }

        /// <summary>
        /// The backpack's id, found once per character and then remembered.
        ///
        /// The walk is the character's own item chain: an item whose parent link is the character
        /// and whose type is a container and whose slot is 21 (<c>0x15</c>, the backpack layer).
        /// The cached answer is only used for the character it was found for, so logging a second
        /// character on the same client does not inherit the first one's backpack.
        /// </summary>
        public uint BackpackID
        {
            get
            {
                VarRes = true;

                uint character = ReadDword(clientData.CHARPTR);
                uint characterID = ReadDword(unchecked(character + clientData.BITEMID));

                uint result = backpackID;
                if (characterID == backpackCharID)
                {
                    return result;
                }

                result = 0;

                uint item = character;
                while (true)
                {
                    item = ReadDword(unchecked(item + clientData.BITEMID + 0x0C));
                    if (item == 0)
                    {
                        break;
                    }

                    if (ReadDword(unchecked(item + clientData.BITEMID + 4)) != character)
                    {
                        continue;
                    }

                    uint type = ReadWord(unchecked(item + clientData.BITEMTYPE));
                    if (type != 3701 && type != 2482)
                    {
                        continue;
                    }

                    if (ReadByte(unchecked(item + clientData.BITEMID + clientData.BITEMSLOT)) != 21)
                    {
                        continue;
                    }

                    backpackID = ReadDword(unchecked(item + clientData.BITEMID));
                    backpackCharID = characterID;
                    return backpackID;
                }

                VarRes = false;
                return result;
            }
        }

        /// <summary>The cursor's position in client coordinates, or -1 when it is not over the client.</summary>
        public int CursorX
        {
            get
            {
                NativeMethods.Point point;
                NativeMethods.GetCursorPos(out point);
                NativeMethods.ScreenToClient(NativeMethods.ToHandle(selector.HWnd), ref point);

                return point.X > 20000 ? -1 : point.X;
            }
        }

        public int CursorY
        {
            get
            {
                NativeMethods.Point point;
                NativeMethods.GetCursorPos(out point);
                NativeMethods.ScreenToClient(NativeMethods.ToHandle(selector.HWnd), ref point);

                return point.Y > 20000 ? -1 : point.Y;
            }
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Read/write state
        ////////////////////////////////////////////////////////////////////////////////

        public uint LShard
        {
            get { return ReadDword(clientData.LSHARD); }
            set { WriteDword(clientData.LSHARD, value); }
        }

        public int ContPosX
        {
            get
            {
                uint container;
                return GetContAddr(out container) ? unchecked((int)ReadDword(unchecked(container + clientData.BCONTX))) : 0;
            }
            set
            {
                uint container;
                if (GetContAddr(out container))
                {
                    WriteDword(unchecked(container + clientData.BCONTX), unchecked((uint)value));
                }
            }
        }

        public int ContPosY
        {
            get
            {
                uint container;
                return GetContAddr(out container) ? unchecked((int)ReadDword(unchecked(container + clientData.BCONTX + 4))) : 0;
            }
            set
            {
                uint container;
                if (GetContAddr(out container))
                {
                    WriteDword(unchecked(container + clientData.BCONTX + 4), unchecked((uint)value));
                }
            }
        }

        /// <summary>
        /// The next container's position. The client keeps it as an offset from the screen edge,
        /// and scripts see it with the 16-pixel margin added, which the setters take back off.
        /// </summary>
        public int NextCPosX
        {
            get { return unchecked((int)ReadDword(unchecked(clientData.NEXTCPOS + clientData.BNEXTCX))) + 16; }
            set { WriteDword(unchecked(clientData.NEXTCPOS + clientData.BNEXTCX), unchecked((uint)(value - 16))); }
        }

        public int NextCPosY
        {
            get { return unchecked((int)ReadDword(clientData.NEXTCPOS)) + 16; }
            set { WriteDword(clientData.NEXTCPOS, unchecked((uint)(value - 16))); }
        }

        /// <summary>
        /// Whether the client is waiting for a target cursor. Writing <c>true</c> arms it by
        /// installing <see cref="TargetHandler"/>; writing <c>false</c> clears it.
        ///
        /// The handler is written to an otherwise unused page just below the client's own image
        /// <c>($400600 - $100)</c>, and the cursor block's action pointer is aimed at it. Writing is
        /// only attempted when the cursor block exists at all -- on a build whose offsets could not
        /// be resolved there is nothing to hook, and the original returned rather than write to
        /// address 0.
        /// </summary>
        public bool TargCurs
        {
            get { return ReadByte(clientData.TARGETCURS) == 1; }
            set
            {
                byte[] handler = new byte[TargetHandler.Length];
                Array.Copy(TargetHandler, handler, TargetHandler.Length);

                Patch(handler, TargetHandlerObjectOffsetPatch, clientData.BITEMID);
                Patch(handler, TargetHandlerTargetIdPatch, unchecked(clientData.LHANDID + clientData.BLTARGID));
                Patch(handler, TargetHandlerCursorPatch, clientData.TARGETCURS);
                Patch(handler, TargetHandlerTargetKindPatch, unchecked(clientData.LHANDID + clientData.BLTARGKIND));

                if (clientData.TARGETCURS == 0)
                {
                    // A build with no cursor offsets: nothing to hook.
                    return;
                }

                uint cave = unchecked(clientData.IMAGEBASE + 0x600 - 0x100);

                NativeMethods.VirtualProtectEx(
                    NativeMethods.ToHandle(selector.HProc),
                    NativeMethods.ToAddress(clientData.IMAGEBASE),
                    (UIntPtr)0x1000,
                    NativeMethods.PAGE_EXECUTE_READWRITE,
                    out uint previousProtection);

                RWV(Write, cave, handler, 0, handler.Length);
                WriteDword(unchecked(clientData.TARGETCURS + clientData.BTARGPROC), cave);
                WriteByte(clientData.TARGETCURS, value ? 1u : 0u);
            }
        }

        public uint CliXRes
        {
            get { return ReadDword(clientData.CLIXRES); }
            set { WriteDword(clientData.CLIXRES, value); }
        }

        public uint CliYRes
        {
            get { return ReadDword(unchecked(clientData.CLIXRES + 4)); }
            set { WriteDword(unchecked(clientData.CLIXRES + 4), value); }
        }

        public uint CliLeft
        {
            get { return ReadDword(clientData.CLILEFT); }
            set { WriteDword(clientData.CLILEFT, value); }
        }

        public uint CliTop
        {
            get { return ReadDword(unchecked(clientData.CLILEFT + clientData.BCLITOP)); }
            set { WriteDword(unchecked(clientData.CLILEFT + clientData.BCLITOP), value); }
        }

        public uint LSpell
        {
            get { return ReadByte(unchecked(clientData.LHANDID + clientData.BLSPELL)); }
            set { WriteByte(unchecked(clientData.LHANDID + clientData.BLSPELL), value); }
        }

        public uint LSkill
        {
            get { return ReadByte(unchecked(clientData.LHANDID + clientData.BLSKILL)); }
            set { WriteByte(unchecked(clientData.LHANDID + clientData.BLSKILL), value); }
        }

        public uint LTargetKind
        {
            get { return ReadByte(unchecked(clientData.LHANDID + clientData.BLTARGKIND)); }
            set { WriteByte(unchecked(clientData.LHANDID + clientData.BLTARGKIND), value); }
        }

        public uint LTargetTile
        {
            get { return ReadWord(unchecked(clientData.LHANDID + clientData.BLTARGTILE)); }
            set { WriteWord(unchecked(clientData.LHANDID + clientData.BLTARGTILE), value); }
        }

        public int LTargetX
        {
            get { return (short)ReadWord(unchecked(clientData.LHANDID + clientData.BLTARGX)); }
            set { WriteWord(unchecked(clientData.LHANDID + clientData.BLTARGX), unchecked((uint)value)); }
        }

        public int LTargetY
        {
            get { return (short)ReadWord(unchecked(clientData.LHANDID + clientData.BLTARGX + 2)); }
            set { WriteWord(unchecked(clientData.LHANDID + clientData.BLTARGX + 2), unchecked((uint)value)); }
        }

        public int LTargetZ
        {
            get { return (short)ReadWord(unchecked(clientData.LHANDID + clientData.BLTARGX + 4)); }
            set { WriteWord(unchecked(clientData.LHANDID + clientData.BLTARGX + 4), unchecked((uint)value)); }
        }

        public uint LTargetID
        {
            get { return ReadDword(unchecked(clientData.LHANDID + clientData.BLTARGID)); }
            set { WriteDword(unchecked(clientData.LHANDID + clientData.BLTARGID), value); }
        }

        public uint LHandID
        {
            get { return ReadDword(unchecked(clientData.LHANDID + clientData.BLHAND)); }
            set { WriteDword(unchecked(clientData.LHANDID + clientData.BLHAND), value); }
        }

        public uint RHandID
        {
            get { return ReadDword(unchecked(clientData.LHANDID + clientData.BRHAND)); }
            set { WriteDword(unchecked(clientData.LHANDID + clientData.BRHAND), value); }
        }

        public uint LObjectID
        {
            get { return ReadDword(unchecked(clientData.LHANDID + 0x0C)); }
            set { WriteDword(unchecked(clientData.LHANDID + 0x0C), value); }
        }

        /// <summary>
        /// The client window's title.
        ///
        /// The original read into an uninitialised 64 KB stack array and returned it as a string,
        /// so a failed <c>GetWindowText</c> returned whatever the stack held. Here the buffer starts
        /// zeroed, so a failure answers the empty string -- the only sane value, and unreachable in
        /// practice because a client is always selected when a script reads <c>#CLITITLE</c>.
        /// </summary>
        public string CliTitle
        {
            get
            {
                return NativeMethods.GetWindowTextString(
                    NativeMethods.ToHandle(selector.HWnd), 65536);
            }
            set
            {
                NativeMethods.SetWindowTextString(
                    NativeMethods.ToHandle(selector.HWnd), value);
            }
        }

        /// <summary>Writes a dword into a code-cave template.</summary>
        private static void Patch(byte[] code, int offset, uint value)
        {
            code[offset] = (byte)value;
            code[offset + 1] = (byte)(value >> 8);
            code[offset + 2] = (byte)(value >> 16);
            code[offset + 3] = (byte)(value >> 24);
        }
    }
}
