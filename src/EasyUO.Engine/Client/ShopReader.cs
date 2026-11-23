// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using EasyUO.Engine.ClientData;

namespace EasyUO.Engine.Client
{
    /// <summary>What the client's shop gump holds, as <c>GetShopInfo</c> reads it.</summary>
    public struct ShopInfo
    {
        public uint Pos;
        public uint Count;
        public uint ID;
        public uint Type;
        public uint Max;
        public uint Price;
        public string Name;
    }

    /// <summary>
    /// Port of <c>uo/uocommands.pas</c>'s shop section: reads the client's shop gump for
    /// <c>shopinfo</c> and writes a quantity for <c>shopsell</c>/<c>shopbuy</c>.
    ///
    /// Both walk the client's gump list the same way: the list head is the pointer the client keeps
    /// at <c>CONTPOS</c>, and the walk starts one node-offset before it so that the first read lands
    /// on the head itself -- the original's trick, kept because it is what makes the first node the
    /// same as every later one. The item and quantity fields come from fixed offsets inside the
    /// shop node, so the reader copies the node first and parses the copy.
    ///
    /// A client whose gump list is cyclic would have hung the original; the walks stop after 1024
    /// nodes here instead (see PORTING.md §6), which no well-formed client can reach.
    /// </summary>
    public sealed class ShopReader
    {
        /// <summary>The most gump nodes either walk will follow.</summary>
        private const int MaxGumpNodes = 1024;

        /// <summary>The most shop lines the quantity lookup will follow.</summary>
        private const int MaxShopLines = 1024;

        private readonly ClientMemory memory;

        public ShopReader(ClientMemory memory)
        {
            this.memory = memory;
        }

        /// <summary>Reads the shop gump; false when it is not open. The fields are zeroed first.</summary>
        public bool GetShopInfo(out ShopInfo info)
        {
            info = default(ShopInfo);

            uint node;
            if (!FindGump("shop gump", out node))
            {
                return false;
            }

            CstDb cst = memory.Cst;

            uint line = memory.ReadU32(node + cst.BSHOPCURRENT);
            if (line == 0)
            {
                return false;
            }

            // The first pass counts the same lines through their other link, then the second counts
            // them through the shop link; the difference is the position of the current line.
            uint position = 0;
            uint cursor = line;
            do
            {
                cursor = memory.ReadU32(cursor + cst.BSHOPNEXT + 4);
                position++;
            }
            while (cursor != 0);

            uint count = position - 1;
            cursor = line;
            do
            {
                cursor = memory.ReadU32(cursor + cst.BSHOPNEXT);
                count++;
            }
            while (cursor != 0);

            // Port addition: was 256 bytes. The relocated builds put the id at +$118 and the price at
            // +$148, beyond that; the old builds' fields all sit well inside the larger buffer too.
            byte[] record = new byte[512];
            memory.Read(line, record, record.Length);

            info.Pos = position - 1;
            info.Count = count;
            info.Type = BitConverter.ToUInt16(record, (int)cst.BITEMTYPE);
            info.ID = BitConverter.ToUInt32(record, (int)cst.BITEMID);
            info.Max = BitConverter.ToUInt16(record, (int)cst.BITEMSTACK);
            info.Price = BitConverter.ToUInt32(record, (int)(cst.BITEMID + cst.BSHOPPRICE));

            uint namePointer = BitConverter.ToUInt32(record, (int)(cst.BITEMID + cst.BSHOPPRICE - 4));
            info.Name = memory.ReadFixedText(namePointer, 64);
            return true;
        }

        /// <summary>Writes the quantity of one line of the open bill gump; false when the gump or the line is not there.</summary>
        public bool SetQuantity(uint id, uint quantity)
        {
            uint node;
            if (!FindGump("bill gump", out node))
            {
                return false;
            }

            CstDb cst = memory.Cst;

            uint line = memory.ReadU32(node + cst.BBILLFIRST);
            if (line == 0)
            {
                return false;
            }

            for (int i = 0; i < MaxShopLines; i++)
            {
                if (memory.ReadU32(line + 0x04) == id)
                {
                    memory.WriteU16(line + 0x0A, (ushort)quantity);
                    return true;
                }

                line = memory.ReadU32(line + 0x0C);
                if (line == 0)
                {
                    return false;
                }
            }

            return false;
        }

        /// <summary>
        /// Walks the gump list for one named container, answering its node. The 9-byte compare is
        /// the original's: the name and its terminator, no longer.
        /// </summary>
        private bool FindGump(string name, out uint node)
        {
            node = 0;
            CstDb cst = memory.Cst;

            uint cursor = cst.CONTPOS - cst.BCONTNEXT;
            for (int i = 0; i < MaxGumpNodes; i++)
            {
                cursor = memory.ReadU32(cursor + cst.BCONTNEXT);
                if (cursor == 0)
                {
                    return false;
                }

                uint namePointer = memory.ReadU32(cursor + 0x08);
                if (memory.ReadFixedText(namePointer, 9) == name)
                {
                    node = cursor;
                    return true;
                }
            }

            return false;
        }
    }
}
