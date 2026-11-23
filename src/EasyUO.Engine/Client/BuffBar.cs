// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Text;
using EasyUO.Engine.ClientData;

namespace EasyUO.Engine.Client
{
    /// <summary>One buff of the buff bar, as <see cref="BuffBar.Scan"/> reports it.</summary>
    public struct BuffInfo
    {
        /// <summary>Icon (art gump) id: $7542 Bless, $7548 Curse, $7565 Hiding, ...</summary>
        public uint ID;

        /// <summary>Cliloc number of the title.</summary>
        public uint Cliloc;

        /// <summary>Title text, markup stripped.</summary>
        public string Name;

        /// <summary>Description text, arguments substituted, markup stripped.</summary>
        public string Desc;

        /// <summary>Whole seconds left as the tooltip shows them, -1 = no timer.</summary>
        public int Time;

        /// <summary>The client's timer id behind <see cref="Time"/>, -1 = none.</summary>
        public int TimerID;
    }

    /// <summary>
    /// Port of <c>uo/uocommands.pas</c>'s BUFF BAR section: reads the client's own buff bar. The
    /// "BuffIcons Gump" in the gump list keeps a <c>std::vector</c> of <c>Cst.BBUFFSIZE</c>-byte
    /// icon entries (begin/end pointers at <c>Cst.BBUFFVEC</c>). Entry layout, identical in every
    /// build examined (the 7.0.117.1 beta, 7.0.117.1 and a 2013 client):
    ///
    /// <code>
    ///   +$00 icon id        +$04 duration in s (&lt;0: no countdown)     +$08 timer id (-1: none)
    ///   +$0C title cliloc   +$10 title args (UTF-16, tab separated)
    ///   +$DC description cliloc   +$E0 description args (UTF-16, tab separated)
    /// </code>
    ///
    /// The time left sits in a <c>std::map&lt;int,...&gt;</c> keyed by the timer id (a double at
    /// node+$28); the texts come from the client's own cliloc table, a <c>std::map&lt;int,char*&gt;</c>.
    /// Everything is only read.
    ///
    /// A client without a verified layout (<c>Cst.BBUFFVEC</c> / <c>C_CLILOC</c> /
    /// <c>C_BUFFTIMERS</c> unresolved) is unsupported: <see cref="Scan"/> then finds nothing and the
    /// buff variables read N/A.
    /// </summary>
    public sealed class BuffBar
    {
        public const string GumpName = "BuffIcons Gump";
        private const int MaxCount = 64;
        private const uint EDuration = 0x04;
        private const uint ETimer = 0x08;
        private const uint ETitle = 0x0C;
        private const uint ETitleArgs = 0x10;
        private const uint EDesc = 0xDC;
        private const uint EDescArgs = 0xE0;
        private const uint EArgsEnd = 0x1A8;      // the description arguments end here
        private const uint TimerKey = 0x10;       // buff-timer map node: int key
        private const uint TimerLeft = 0x28;      //                      double: seconds left

        private readonly ClientMemory memory;

        public BuffBar(ClientMemory memory)
        {
            this.memory = memory;
        }

        /// <summary>The last snapshot.</summary>
        public List<BuffInfo> List { get; } = new List<BuffInfo>();

        /// <summary>How many buffs the last snapshot holds.</summary>
        public uint Count
        {
            get { return (uint)List.Count; }
        }

        /// <summary>The entry <see cref="Get"/> selected.</summary>
        public BuffInfo Res;

        /// <summary>Res holds a real entry.</summary>
        public bool Valid;

        /// <summary>The icon id the last scan was limited to, -1 = none.</summary>
        public long Filter = -1;

        /// <summary>A scan ran at least once.</summary>
        public bool Scanned;

        /// <summary>The selected position, 1-based (what <c>#BuffIndex</c> shows).</summary>
        public uint Pos;

        /// <summary>The selected buff has left the bar since it was selected.</summary>
        public bool Gone;

        /// <summary>Can this client's buff bar be read at all?</summary>
        public bool Supported
        {
            get
            {
                CstDb cst = memory.Cst;
                return memory.ClientAttached
                    && cst.CONTPOS != 0
                    && cst.BBUFFVEC != 0
                    && cst.BBUFFSIZE >= EArgsEnd
                    && cst.CLILOC != 0
                    && cst.BUFFTIMERS != 0
                    && cst.BCLILOCKEY != 0;
            }
        }

        /// <summary>Is the buff bar window open? The client removes the gump when it is closed.</summary>
        public bool BarOpen
        {
            get { return Supported && memory.FindGumpByName(GumpName) != 0; }
        }

        /// <summary>A fresh snapshot, the first buff selected.</summary>
        public bool Scan(long filter = -1)
        {
            Filter = filter;
            Scanned = true;
            bool result = ReadBuffBar(filter);
            Gone = false;
            Pos = 1;
            Get(0);
            return result;
        }

        /// <summary>Selects position <paramref name="position"/> (1-based) of the snapshot -- what writing <c>#BuffIndex</c> does.</summary>
        public void Select(uint position)
        {
            Pos = position;
            Gone = false;
            Get(position - 1);
        }

        /// <summary>Selects entry <paramref name="index"/> (0-based) of the last snapshot into <see cref="Res"/>.</summary>
        public void Get(uint index)
        {
            Valid = index < Count;
            if (Valid)
            {
                Res = List[(int)index];
            }
            else
            {
                Res.ID = 0;
                Res.Cliloc = 0;
                Res.Name = string.Empty;
                Res.Desc = string.Empty;
                Res.Time = -1;
                Res.TimerID = -1;
            }
        }

        /// <summary>
        /// Keeps the snapshot in step with the client, for variables that are polled (the variable
        /// tree): when the bar's buffs changed it is read again and the selected buff is found again
        /// by its icon id. A selected buff that has left the bar (its timer ran out) makes
        /// <see cref="Gone"/> true: its variables read N/A until a new scan or a new
        /// <c>#BuffIndex</c>.
        /// </summary>
        public void Refresh()
        {
            if (!Scanned || !memory.ClientAttached)
            {
                return;
            }

            if (!Changed())
            {
                return;
            }

            bool wasValid = Valid && !Gone;
            uint selected = Res.ID;

            ReadBuffBar(Filter);

            if (Gone)
            {
                Get(uint.MaxValue);
            }
            else if (wasValid)
            {
                Gone = true;
                Get(uint.MaxValue);
                for (int i = 0; i < List.Count; i++)
                {
                    if (List[i].ID == selected)
                    {
                        Gone = false;
                        Pos = (uint)i + 1;
                        Get((uint)i);
                        break;
                    }
                }
            }
            else
            {
                Get(Pos - 1);
            }
        }

        /// <summary>
        /// Seconds left of the selected buff read from the client now (a tree polling
        /// <c>#BuffTime</c> sees it count down); the snapshot's value for a buff without a timer or
        /// when nothing is selected.
        /// </summary>
        public int TimeNow()
        {
            int result = Res.Time;
            if (Valid && Res.TimerID != -1 && Supported)
            {
                result = TimerLeftOf(Res.TimerID);
                Res.Time = result;
            }

            return result;
        }

        /// <summary>Cliloc number -> the client's own text ('' when it has none).</summary>
        public string ClilocText(uint id)
        {
            CstDb cst = memory.Cst;
            if (cst.CLILOC == 0 || cst.BCLILOCKEY == 0)
            {
                return string.Empty;
            }

            uint manager = memory.ReadU32(cst.CLILOC);
            if (manager == 0)
            {
                return string.Empty;
            }

            uint node = memory.StlFind(memory.ReadU32(manager + cst.BSTLHEAD), unchecked((int)id), cst.BCLILOCKEY);
            if (node == 0)
            {
                return string.Empty;
            }

            return memory.ReadText(memory.ReadU32(node + cst.BCLILOCKEY + 4), 4096);
        }

        /// <summary>
        /// Whole seconds left, truncated the way the tooltip does; 0 for an unknown timer id (also
        /// as the client does).
        /// </summary>
        public int TimerLeftOf(int timerId)
        {
            uint node = memory.StlFind(
                memory.ReadU32(memory.Cst.BUFFTIMERS + memory.Cst.BSTLHEAD), timerId, TimerKey);
            if (node == 0)
            {
                return 0;
            }

            double left = memory.ReadDouble(node + TimerLeft);
            if (left > 0 && left < 1.0E9)
            {
                return (int)left;
            }

            return 0;
        }

        /// <summary>
        /// Where the icon entries are and how many: false when the bar cannot be read (unsupported
        /// client, no client, buff window closed, a vector that is not whole entries).
        /// </summary>
        private bool ReadBarHeader(out uint begin, out int count)
        {
            begin = 0;
            count = 0;
            if (!Supported)
            {
                return false;
            }

            uint gump = memory.FindGumpByName(GumpName);
            if (gump == 0)
            {
                return false;
            }

            begin = memory.ReadU32(gump + memory.Cst.BBUFFVEC);
            uint end = memory.ReadU32(gump + memory.Cst.BBUFFVEC + 4);
            uint size = memory.Cst.BBUFFSIZE;

            if (begin == 0 || end < begin || (end - begin) % size != 0)
            {
                return false;
            }

            count = (int)((end - begin) / size);
            if (count > MaxCount)
            {
                return false;
            }

            return true;
        }

        /// <summary>Fills <see cref="List"/> from the bar (selection untouched). Filter &gt;= 0 keeps only icons with that id.</summary>
        private bool ReadBuffBar(long filter)
        {
            List.Clear();

            uint begin;
            int count;
            if (!ReadBarHeader(out begin, out count))
            {
                return false;
            }

            uint size = memory.Cst.BBUFFSIZE;
            byte[] raw = new byte[size];

            for (int i = 0; i < count; i++)
            {
                memory.Read(begin + (uint)i * size, raw, raw.Length);

                BuffInfo info;
                info.ID = BitConverter.ToUInt32(raw, 0);
                if (filter >= 0 && (long)info.ID != filter)
                {
                    continue;
                }

                int duration = BitConverter.ToInt32(raw, (int)EDuration);
                int timerId = BitConverter.ToInt32(raw, (int)ETimer);
                if (duration >= 0 && timerId != -1)
                {
                    info.TimerID = timerId;
                    info.Time = TimerLeftOf(timerId);
                }
                else
                {
                    info.TimerID = -1;
                    info.Time = -1;
                }

                info.Cliloc = BitConverter.ToUInt32(raw, (int)ETitle);
                info.Name = Cliloc.ToPlain(Cliloc.Expand(
                    ClilocText(info.Cliloc),
                    WideFromRaw(raw, (int)ETitleArgs, (int)(EDesc - ETitleArgs) / 2),
                    ClilocText));

                info.Desc = Cliloc.ToPlain(Cliloc.Expand(
                    ClilocText(BitConverter.ToUInt32(raw, (int)EDesc)),
                    WideFromRaw(raw, (int)EDescArgs, (int)(EArgsEnd - EDescArgs) / 2),
                    ClilocText));

                List.Add(info);
            }

            return true;
        }

        /// <summary>
        /// Does the bar now hold different buffs (or timers) than the snapshot? Reads only each
        /// entry's id and timer id, so it is cheap enough to ask on every variable read.
        /// </summary>
        private bool Changed()
        {
            uint begin;
            int count;
            if (!ReadBarHeader(out begin, out count))
            {
                count = 0;
            }

            byte[] head = new byte[12];
            int k = 0;

            for (int i = 0; i < count; i++)
            {
                memory.Read(begin + (uint)i * memory.Cst.BBUFFSIZE, head, head.Length);

                uint id = BitConverter.ToUInt32(head, 0);
                if (Filter >= 0 && (long)id != Filter)
                {
                    continue;
                }

                int timer = -1;
                if (BitConverter.ToInt32(head, (int)EDuration) >= 0)
                {
                    timer = BitConverter.ToInt32(head, (int)ETimer);
                }

                if (k >= List.Count || List[k].ID != id || List[k].TimerID != timer)
                {
                    return true;
                }

                k++;
            }

            return k != List.Count;
        }

        /// <summary>
        /// NUL-terminated UTF-16 text inside a raw entry copy. The original encoded the result to
        /// UTF-8 because its strings were 8-bit; here the characters are the string already.
        /// </summary>
        private static string WideFromRaw(byte[] raw, int offset, int maxChars)
        {
            StringBuilder wide = new StringBuilder(maxChars);

            for (int i = 0; i < maxChars; i++)
            {
                if (offset + i * 2 + 2 > raw.Length)
                {
                    break;
                }

                char c = (char)BitConverter.ToUInt16(raw, offset + i * 2);
                if (c == 0)
                {
                    break;
                }

                wide.Append(c);
            }

            return wide.ToString();
        }
    }
}
