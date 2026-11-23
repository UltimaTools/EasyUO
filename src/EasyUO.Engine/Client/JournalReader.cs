// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Text;

namespace EasyUO.Engine.Client
{
    /// <summary>One line of the journal, as the last scan read it.</summary>
    public struct JournalLine
    {
        public string Text;
        public uint Colour;
    }

    /// <summary>
    /// Port of <c>uo/uocommands.pas</c>'s journal section: <c>ScanJournal</c> walks the client's
    /// journal ring from the newest entry backwards and copies what is new since the previous scan;
    /// <c>GetJournal</c> hands one line to the script.
    ///
    /// The journal reference the script holds (<c>#Journal</c>'s anchor) is the newest node's
    /// pointer xored with <c>$D1EBEEF</c>, so a script cannot fabricate a valid one. The scan stops
    /// where the previous scan started, which is why the reference is part of the state rather than
    /// a returned value.
    ///
    /// The older layout keeps 32-byte records whose text pointer is at +0, the colour at +4, the
    /// kind at +8 and the next node at +28; a kind of <c>$12</c> means the text is UTF-16, and only
    /// its low bytes are kept -- the same byte handling the Pascal notes describe as inherited, so
    /// non-Latin-1 text is already lost before it reaches the script. The inline layout keeps the
    /// text at the node's own start with full 32-bit colour and kind and the chain at
    /// <c>B_JNEXTPTR</c>; <c>Cst.FJOURNALDIRECT</c> says which. The 7.0.98.1 inline layout stores
    /// its Unicode flag differently, which <c>Cst.JOURNALUNICODEISFLAG</c> announces.
    /// </summary>
    public sealed class JournalReader
    {
        /// <summary>How many bytes of a journal entry are read; the last two are forced to a terminator.</summary>
        private const int TextLength = 0x100;

        /// <summary>The record layout before 7.0.108.0: text pointer, colour, kind, ..., next.</summary>
        private const int RecordNext = 28;

        private readonly ClientMemory memory;
        private bool countReached;

        public JournalReader(ClientMemory memory)
        {
            this.memory = memory;
        }

        /// <summary>What the last scan read, newest first.</summary>
        public List<JournalLine> Lines { get; } = new List<JournalLine>();

        /// <summary>The journal reference, to be handed back to the next <see cref="Scan"/>.</summary>
        public uint Reference;

        /// <summary>How many lines were new at the last scan (or all of them when the reference was not found).</summary>
        public uint Count;

        /// <summary>The line <see cref="Get"/> selected, and its colour.</summary>
        public string Text = string.Empty;

        public uint Colour;

        /// <summary>
        /// Copies the entries newer than <paramref name="oldReference"/>; true when that reference
        /// was reached, so the caller knows it read only what is new. It always updates
        /// <see cref="Reference"/> and the line list.
        /// </summary>
        public bool Scan(uint oldReference)
        {
            oldReference ^= 0xD1EBEEF;
            Lines.Clear();
            countReached = false;

            if (memory.Cst.FJOURNALDIRECT == 1)
            {
                ScanDirect(oldReference);
            }
            else
            {
                ScanRecords(oldReference);
            }

            return countReached;
        }

        private void ScanDirect(uint oldReference)
        {
            uint node = memory.ReadU32(memory.Cst.JOURNALPTR);
            Reference = node ^ 0xD1EBEEF;
            countReached = false;

            byte[] raw = new byte[TextLength];
            int i = 0;

            while (node != 0)
            {
                if (node == oldReference)
                {
                    Count = (uint)i;
                    countReached = true;
                }

                uint colour = memory.ReadU32(node + memory.Cst.BJCOL);
                uint kind = memory.ReadU32(node + memory.Cst.BJKIND);
                memory.Read(node, raw, raw.Length);

                Lines.Add(new JournalLine
                {
                    Text = TextOf(raw, kind, memory.Cst.JOURNALUNICODEISFLAG),
                    Colour = colour,
                });
                node = memory.ReadU32(node + memory.Cst.BJNEXTPTR);
                i++;
            }

            if (!countReached)
            {
                Count = (uint)Lines.Count;
            }
        }

        private void ScanRecords(uint oldReference)
        {
            uint next = memory.ReadU32(memory.Cst.JOURNALPTR);
            Reference = next ^ 0xD1EBEEF;
            countReached = false;

            byte[] record = new byte[32];
            byte[] raw = new byte[TextLength];
            int i = 0;

            while (next != 0)
            {
                if (next == oldReference)
                {
                    Count = (uint)i;
                    countReached = true;
                }

                memory.Read(next, record, record.Length);
                uint position = BitConverter.ToUInt32(record, 0);
                uint colour = BitConverter.ToUInt32(record, 4);
                byte kind = record[8];

                memory.Read(position, raw, raw.Length);
                Lines.Add(new JournalLine { Text = TextOf(raw, kind, false), Colour = colour });
                next = BitConverter.ToUInt32(record, RecordNext);
                i++;
            }

            if (!countReached)
            {
                Count = (uint)Lines.Count;
            }
        }

        /// <summary>
        /// The NUL-terminated text of a raw entry: the last two bytes are forced to zero, and a
        /// kind of <c>$12</c> -- or <c>1</c> on the 7.0.98.1 layout, where the field is a plain
        /// Unicode flag -- means UTF-16, of which only the low byte of each character is kept.
        /// That is the original's inherited byte handling, preserved because the script saw those
        /// bytes.
        /// </summary>
        private static string TextOf(byte[] raw, uint kind, bool unicodeIsFlag)
        {
            raw[0xFE] = 0;
            raw[0xFF] = 0;

            if (unicodeIsFlag ? kind == 1 : kind == 0x12)
            {
                for (int j = 0; j < 0x80; j++)
                {
                    raw[j] = raw[j * 2];
                }
            }

            int end = 0;
            while (end < raw.Length && raw[end] != 0)
            {
                end++;
            }

            StringBuilder text = new StringBuilder(end);
            for (int i = 0; i < end; i++)
            {
                text.Append((char)raw[i]);
            }

            return text.ToString();
        }

        /// <summary>Hands line <paramref name="index"/> to the script; past the end both answers are cleared.</summary>
        public void Get(uint index)
        {
            Text = string.Empty;
            Colour = 0;
            if (index >= (uint)Lines.Count)
            {
                return;
            }

            JournalLine line = Lines[(int)index];
            Text = line.Text;
            Colour = line.Colour;
        }

        /// <summary>Line <paramref name="index"/> (0 = the newest), without touching the selected line.</summary>
        public string Line(uint index)
        {
            return index < (uint)Lines.Count ? Lines[(int)index].Text : string.Empty;
        }

        /// <summary>As <see cref="Line"/>, with its colour; false past the last line.</summary>
        public bool Entry(uint index, out string text, out uint colour)
        {
            text = string.Empty;
            colour = 0;
            if (index >= (uint)Lines.Count)
            {
                return false;
            }

            JournalLine line = Lines[(int)index];
            text = line.Text;
            colour = line.Colour;
            return true;
        }
    }
}
