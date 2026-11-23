// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using EasyUO.Common.Interop;
using EasyUO.Common.Text;
using EasyUO.Engine.ClientData;

namespace EasyUO.Engine.Client
{
    /// <summary>
    /// The entrance hall to the attached client's bytes: the one place that reads and writes the
    /// client's memory, and the two small walkers the units above use to find things in it (a gump
    /// by name, a key in an MSVC <c>std::map</c>).
    ///
    /// This is the Pascal <c>TUOCmd.RWV</c> with the pieces around it, lifted out of the command
    /// class so that the buff bar, journal and item scanner each read through the same door
    /// instead of repeating the gate. The gate is the important part and is preserved exactly: a
    /// read zero-fills the buffer and reads only when a client is selected, so "no client" answers
    /// 0, false or the empty string rather than throwing; a write is simply dropped without one.
    /// The interpreter depends on that -- a script that reads a variable with no client attached
    /// must fail quietly, not crash the tab.
    ///
    /// <see cref="ReadProcess"/> and <see cref="WriteProcess"/> are virtual so a test can stand in
    /// for the client process, which is how the buff bar's layout can be exercised without a game.
    /// </summary>
    public class ClientMemory
    {
        /// <summary>The selector whose CstDb says where everything is.</summary>
        protected readonly ClientSelector Selector;

        /// <summary>
        /// <paramref name="clientData"/>, when given, overrides the selector's own table: the seam
        /// a test uses to read through a table it resolved itself, as the Pascal suite did with a
        /// fake client's process.
        /// </summary>
        public ClientMemory(ClientSelector selector, CstDb clientData = null)
        {
            if (selector == null)
            {
                throw new ArgumentNullException(nameof(selector));
            }

            Selector = selector;
            Cst = clientData ?? selector.CstDb;
        }

        /// <summary>The client data table of the selected client.</summary>
        public CstDb Cst { get; private set; }

        /// <summary>Is a client selected? Every reader below is safe either way.</summary>
        public virtual bool ClientAttached
        {
            get { return Selector.Nr > 0; }
        }

        /// <summary>The window of the selected client, 0 when none.</summary>
        public uint Hwnd
        {
            get { return Selector.HWnd; }
        }

        /// <summary>The process handle of the selected client, 0 when none.</summary>
        public uint HProcess
        {
            get { return Selector.HProc; }
        }

        /// <summary>
        /// Reads into <paramref name="buffer"/>, or writes from it. A read always zero-fills first,
        /// so a failed or partial read leaves zeroes rather than whatever the caller had.
        /// </summary>
        public virtual void RWV(bool write, uint address, byte[] buffer, int offset, int count)
        {
            if (!write)
            {
                Array.Clear(buffer, offset, count);
                if (ClientAttached)
                {
                    ReadProcess(Selector.HProc, address, buffer, offset, count);
                }

                return;
            }

            if (ClientAttached)
            {
                WriteProcess(Selector.HProc, address, buffer, offset, count);
            }
        }

        /// <summary>The raw read; the one seam a test replaces to stand in for the client.</summary>
        protected virtual void ReadProcess(uint process, uint address, byte[] buffer, int offset, int count)
        {
            ProcessMemory.ReadMem(process, address, buffer, offset, count);
        }

        /// <summary>The raw write.</summary>
        protected virtual void WriteProcess(uint process, uint address, byte[] buffer, int offset, int count)
        {
            ProcessMemory.WriteMem(process, address, buffer, offset, count);
        }

        public void Read(uint address, byte[] buffer, int count)
        {
            RWV(false, address, buffer, 0, count);
        }

        public void Write(uint address, byte[] buffer, int count)
        {
            RWV(true, address, buffer, 0, count);
        }

        /// <summary>A dword, or 0.</summary>
        public uint ReadU32(uint address)
        {
            byte[] buffer = new byte[4];
            RWV(false, address, buffer, 0, 4);
            return BitConverter.ToUInt32(buffer, 0);
        }

        /// <summary>A dword as a signed integer, or 0.</summary>
        public int ReadInt32(uint address)
        {
            return unchecked((int)ReadU32(address));
        }

        /// <summary>A word, zero-extended, or 0.</summary>
        public ushort ReadU16(uint address)
        {
            byte[] buffer = new byte[2];
            RWV(false, address, buffer, 0, 2);
            return BitConverter.ToUInt16(buffer, 0);
        }

        /// <summary>A byte, or 0.</summary>
        public byte ReadU8(uint address)
        {
            byte[] buffer = new byte[1];
            RWV(false, address, buffer, 0, 1);
            return buffer[0];
        }

        /// <summary>A double, or 0.</summary>
        public double ReadDouble(uint address)
        {
            byte[] buffer = new byte[8];
            RWV(false, address, buffer, 0, 8);
            return BitConverter.ToDouble(buffer, 0);
        }

        public void WriteU32(uint address, uint value)
        {
            byte[] buffer = BitConverter.GetBytes(value);
            RWV(true, address, buffer, 0, 4);
        }

        public void WriteU16(uint address, ushort value)
        {
            byte[] buffer = BitConverter.GetBytes(value);
            RWV(true, address, buffer, 0, 2);
        }

        /// <summary>
        /// NUL-terminated 8-bit text, read page by page so that it never trips over an unreadable
        /// page, as the original did. Never longer than <paramref name="maxLength"/>.
        /// </summary>
        public string ReadText(uint address, int maxLength)
        {
            string result = string.Empty;
            if (address == 0)
            {
                return result;
            }

            byte[] buffer = new byte[256];

            while (result.Length < maxLength)
            {
                int chunk = 0x1000 - (int)(address & 0xFFF);
                if (chunk > buffer.Length)
                {
                    chunk = buffer.Length;
                }

                RWV(false, address, buffer, 0, chunk);

                int end = 0;
                while (end < chunk && buffer[end] != 0)
                {
                    end++;
                }

                if (end > 0)
                {
                    byte[] text = new byte[end];
                    Array.Copy(buffer, text, end);
                    result += Latin1.FromBytes(text);
                }

                if (end < chunk)
                {
                    break;
                }

                address = unchecked(address + (uint)chunk);
            }

            if (result.Length > maxLength)
            {
                result = result.Substring(0, maxLength);
            }

            return result;
        }

        /// <summary>A fixed number of bytes as 8-bit text, stopping at the first NUL.</summary>
        public string ReadFixedText(uint address, int length)
        {
            byte[] buffer = new byte[length];
            RWV(false, address, buffer, 0, length);
            return Latin1.FromZString(buffer);
        }

        /// <summary>
        /// The gump list is walked the way the shop reader does (name pointer at +8, next at
        /// <c>BCONTNEXT</c>).
        /// </summary>
        public uint FindGumpByName(string gumpName)
        {
            if (Cst.CONTPOS == 0)
            {
                return 0;
            }

            uint node = ReadU32(Cst.CONTPOS);
            int guard = 0;

            while (node != 0 && guard < 1024)
            {
                if (ReadText(ReadU32(node + 0x08), gumpName.Length + 1) == gumpName)
                {
                    return node;
                }

                node = ReadU32(node + Cst.BCONTNEXT);
                guard++;
            }

            return 0;
        }

        /// <summary>
        /// Exact lookup in an MSVC <c>std::map&lt;int,...&gt;</c> red-black tree: <paramref name="head"/>
        /// is the sentinel node (its +4 is the root; every leaf points back at it), nodes keep left
        /// at +0, right at +8 and the int key at <paramref name="keyOffset"/>. Returns the node, or 0.
        /// </summary>
        public uint StlFind(uint head, int key, uint keyOffset)
        {
            if (head == 0)
            {
                return 0;
            }

            uint node = ReadU32(head + 4);
            uint best = head;
            int guard = 0;

            while (node != 0 && node != head && guard < 256)
            {
                if (ReadInt32(node + keyOffset) < key)
                {
                    node = ReadU32(node + 8);
                }
                else
                {
                    best = node;
                    node = ReadU32(node);
                }

                guard++;
            }

            if (best != head && ReadInt32(best + keyOffset) == key)
            {
                return best;
            }

            return 0;
        }
    }
}
