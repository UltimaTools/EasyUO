// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Text;
using EasyUO.Common;
using EasyUO.Common.Interop;
using EasyUO.Common.Text;
using EasyUO.Engine.ClientData;
using EasyUO.Engine.Pathfinding;

namespace EasyUO.Engine.Client
{
    /// <summary>
    /// Port of <c>uo/uoevents.pas</c>'s <c>TUOEvent</c>: runs a piece of code inside the client.
    ///
    /// The mechanism is the original's. One page at the client's image base is made writable, a
    /// small stub is written at <c>BaseAddr-4</c>, and the client's own event hook (<c>Cst.EREDIR</c>)
    /// is rerouted to it with a relative call. The stub clears a word at <c>BaseAddr-2</c> and
    /// returns. An operation then writes its code at <c>BaseAddr+$20</c>, sets that word to 1, and
    /// waits for the stub to clear it -- which happens the next time the client reaches the hook,
    /// i.e. on its next frame. Each operation is therefore synchronous from the script's point of
    /// view while never blocking the client.
    ///
    /// Everything the code does with absolute addresses is generated for the address it will run
    /// at (see <see cref="CodeCaves"/>), and a build whose addresses are unknown gets no cave at
    /// all: the original's later checks all guard against a zero address rather than pushing 0 and
    /// returning into it.
    ///
    /// The ExEvents are packets: they build the bytes the client would send and hand them to the
    /// client's own sender, so the server sees exactly what the client would have sent.
    /// </summary>
    public sealed class ClientEvents : IDisposable
    {
        private readonly ClientSelector selector;
        private readonly ClientVariables variables;
        private readonly DelayFunc delay;
        private readonly ClientMemory memory;
        private readonly CodeCaves caves;

        private uint initEventWnd;
        private uint baseAddress;
        private uint dragID;
        private uint dragType;

        public ClientEvents(
            ClientSelector selector, ClientVariables variables, DelayFunc delay, ClientMemory memory)
        {
            if (selector == null)
            {
                throw new ArgumentNullException(nameof(selector));
            }

            this.selector = selector;
            this.variables = variables;
            this.delay = delay;
            this.memory = memory ?? new ClientMemory(selector);
            caves = new CodeCaves(this.memory.Cst, 0);
        }

        /// <summary>The item properties of the last <see cref="EvProperty"/>.</summary>
        public string PropStr1 = string.Empty;

        public string PropStr2 = string.Empty;

        /// <summary>The block of tile heights <see cref="BlockInfo"/> read, two bytes per cell.</summary>
        public byte[] BlockStr = Array.Empty<byte>();

        /// <summary>Where the cave lives, 0 until a hook address is known.</summary>
        public uint BaseAddr
        {
            get { return baseAddress; }
        }

        private CstDb Cst
        {
            get { return memory.Cst; }
        }

        /// <summary>
        /// Installs the hook stub once per client window. Does nothing for a build without a hook
        /// address, and nothing again until the window changes.
        /// </summary>
        public void InitEvents()
        {
            if (initEventWnd == selector.HWnd)
            {
                return;
            }

            initEventWnd = selector.HWnd;

            if (Cst.EREDIR == 0)
            {
                return;
            }

            baseAddress = Cst.IMAGEBASE + 0x600;
            caves.BaseAddr = baseAddress;

            NativeMethods.VirtualProtectEx(
                NativeMethods.ToHandle(selector.HProc),
                NativeMethods.ToAddress(Cst.IMAGEBASE),
                (UIntPtr)0x1000,
                NativeMethods.PAGE_EXECUTE_READWRITE,
                out uint oldProtect);

            CodeBuilder stub = new CodeBuilder();
            stub.AddLE(0, 4);                                  // Flags (at BaseAddr-4)
            stub.Add(0x68).AddLE(Cst.EOLDDIR, 4);              // push OldDirection
            stub.Add(0x66, 0xA1).AddLE(baseAddress - 2, 4);    // mov ax, word [BaseAddr-2]
            stub.Add(0x66, 0x83, 0xF8, 0x00);                  // cmp ax, 0
            stub.Add(0x75, 0x01);                              // jne -> past the ret
            stub.Add(0xC3);                                    // ret
            stub.Add(0x66, 0x31, 0xC0);                        // xor ax, ax
            stub.Add(0x66, 0xA3).AddLE(baseAddress - 2, 4);    // mov [BaseAddr-2], ax
            stub.Add(0x90, 0x90, 0x90, 0x90, 0x90);            // nops

            byte[] stubBytes = stub.ToArray();
            memory.Write(baseAddress - 4, stubBytes, stubBytes.Length);

            CodeBuilder reroute = new CodeBuilder();
            reroute.Add(0xE8).AddLE(baseAddress - Cst.EREDIR - 5, 4);   // call BaseAddr
            byte[] call = reroute.ToArray();
            memory.Write(Cst.EREDIR, call, call.Length);
        }

        /// <summary>Waits up to half a second for the stub to clear the start word.</summary>
        private void WaitTillProcessed()
        {
            byte[] flag = new byte[2];

            for (int i = 0; i < 20; i++)
            {
                memory.Read(baseAddress - 2, flag, 2);
                if (BitConverter.ToUInt16(flag, 0) == 0)
                {
                    break;
                }

                if (delay != null && !delay(25))
                {
                    return;
                }
            }
        }

        /// <summary>Writes code at <c>BaseAddr+$20</c> and starts it.</summary>
        private void RunEvent(byte[] code)
        {
            memory.Write(baseAddress + CodeCaves.CodeOffset, code, code.Length);
            memory.Write(baseAddress - 2, new byte[] { 1, 0 }, 2);
            WaitTillProcessed();
        }

        ////////////////////////////////////////////////////////////////////////////////
        // The events.

        /// <summary>An overhead message on object <paramref name="id"/>.</summary>
        public void ExMsg(uint id, uint font, uint color, string message)
        {
            if (Cst.EEXMSGADDR == 0)
            {
                return;   // unknown for this build: never push 0; ret into the client
            }

            InitEvents();

            byte[] text = Text(message);
            memory.Write(baseAddress + 0x70, text, text.Length);   // the text buffer

            uint target = FindID(id);
            if (target == 0)
            {
                return;
            }

            byte[] code;
            if (Cst.ENEWOBJ != 0)
            {
                code = caves.NewMessageObject(target, font, color, baseAddress + 0x70, false);
            }
            else
            {
                CodeBuilder builder = new CodeBuilder();
                builder.Add(0xB9).AddLE(target, 4);                          // mov ecx, ObjPtr
                builder.Add(0x68).AddLE(0, 4);                               // push 0
                builder.Add(0x68).AddLE(0, 4);                               // push 0
                builder.Add(0x68).AddLE(font, 4);                            // push Font
                builder.Add(0x68).AddLE(color, 4);                           // push Color
                builder.Add(0x68).AddLE(baseAddress + 0x70, 4);              // push PtrOnMsg
                builder.Add(0x68).AddLE(baseAddress + 0x49, 4);              // push N1
                builder.Add(0x68).AddLE(Cst.EEXMSGADDR, 4);                  // push ExMsgAddr
                builder.Add(0xC3);                                           // ret
                builder.Add(0xC3);                                           // N1: ret
                code = builder.ToArray();
            }

            RunEvent(code);
        }

        /// <summary>Reads an item's name and properties into <see cref="PropStr1"/> and <see cref="PropStr2"/>.</summary>
        public void EvProperty(uint id)
        {
            PropStr1 = string.Empty;
            PropStr2 = string.Empty;

            if (Cst.FEVPROPERTY == 0)
            {
                return;
            }

            if (Cst.EITEMCHECKADDR == 0 || Cst.EITEMNAMEADDR == 0 || Cst.EITEMPROPADDR == 0
                || Cst.EITEMREQADDR == 0 || Cst.EITEMPROPID == 0)
            {
                return;   // unknown for this build
            }

            InitEvents();

            CodeBuilder builder = new CodeBuilder();

            for (int attempt = 1; attempt <= 100; attempt++)
            {
                if (attempt > 1)
                {
                    if (delay != null && !delay(30))
                    {
                        return;
                    }

                    ushort result = memory.ReadU16(baseAddress - 4);
                    if (result == 0)
                    {
                        uint name = memory.ReadU32(baseAddress + 0xA0);
                        uint properties = Cst.FPROPFAST == 1
                            ? memory.ReadU32(baseAddress + 0xB0)   // 16-byte string objects
                            : memory.ReadU32(baseAddress + 0xA4);

                        PropStr1 = GetFormStr(name);
                        if (PropStr1.Length != 0)
                        {
                            PropStr2 = GetFormStr(properties);
                        }

                        return;
                    }

                    if (result == 2)
                    {
                        continue;   // not yet processed
                    }
                }

                byte[] code;
                if (Cst.FPROPFAST == 1)
                {
                    code = caves.PropFastCode(id, attempt == 1);
                }
                else
                {
                    code = PropertyCave(id, attempt == 1);
                }

                memory.Write(baseAddress + CodeCaves.CodeOffset, code, code.Length);
                memory.Write(baseAddress - 4, new byte[] { 2, 0, 1, 0 }, 4);   // start, and clear the result
            }
        }

        /// <summary>The original property cave, for the fixed-base builds.</summary>
        private byte[] PropertyCave(uint id, bool firstPass)
        {
            CodeBuilder builder = new CodeBuilder();
            builder.Add(0x68).AddLE(baseAddress + 0x76, 4);                      // push End
            builder.Add(0xB9).AddLE(id, 4);                                      // mov ecx, ID
            builder.Add(0x51);                                                   // push ecx
            builder.Add(0x51);                                                   // push ecx
            builder.Add(0x68).AddLE(baseAddress + 0x37, 4);                      // push below ret
            builder.Add(0x68).AddLE(Cst.EITEMCHECKADDR, 4);                      // push ItemCheckAddr
            builder.Add(0xC3);                                                   // ret
            builder.Add(0x59);                                                   // pop ecx
            builder.Add(0x59);                                                   // pop ecx
            builder.Add(0x84, 0xC0);                                             // test al, al
            builder.Add(0x66, 0xB8, 0x01, 0x00);                                 // mov ax, 1
            builder.Add(0x75, 60);                                               // jne N1

            builder.Add(0x89, 0x0D).AddLE(Cst.EITEMPROPID, 4);                   // mov [ItemPropID], ecx
            builder.Add(0x51);                                                   // push ecx
            builder.Add(0x6A, 0x01);                                             // push 1
            builder.Add(0x68).AddLE(baseAddress + 0xA0, 4);                      // push @name
            builder.Add(0x68).AddLE(baseAddress + 0x5A, 4);                      // push after ret
            builder.Add(0x68).AddLE(Cst.EITEMNAMEADDR, 4);                       // push ItemNameAddr
            builder.Add(0xC3);                                                   // ret
            builder.Add(0x6A, 0x01);                                             // push 1
            builder.Add(0x68).AddLE(baseAddress + 0xA4, 4);                      // push @props
            builder.Add(0x68).AddLE(baseAddress + 0x71, 4);                      // push after ret
            builder.Add(0x68).AddLE(Cst.EITEMPROPADDR, 4);                       // push ItemPropAddr
            builder.Add(0xB9).AddLE(baseAddress + 0xC0 - 0xB8, 4);               // mov ecx, ...
            builder.Add(0xC3);                                                   // ret
            builder.Add(0x83, 0xC4, 0x04);                                       // add esp, 4
            builder.Add(0x31, 0xC0);                                             // xor eax, eax

            builder.Add(0x66, 0xA3).AddLE(baseAddress - 4, 4);                   // End: mov [result], ax
            builder.Add(0xC3);                                                   // ret

            if (firstPass)
            {
                builder.Add(0x51);                                               // N1: push ecx
                builder.Add(0x68).AddLE(baseAddress + 0x89, 4);                  // push below ret
                builder.Add(0x68).AddLE(Cst.EITEMREQADDR, 4);                    // push ItemReqAddr
                builder.Add(0xC3);                                               // ret
                builder.Add(0x83, 0xC4, 0x04);                                   // add esp, 4
                builder.Add(0x66, 0xB8, 0x01, 0x00);                             // mov ax, 1
            }

            builder.Add(0xC3);                                                   // N1: ret
            return builder.ToArray();
        }

        /// <summary>Asks the client's own pathfinder to walk to (x, y, z).</summary>
        public void Pathfind(uint x, uint y, int z)
        {
            if (Cst.EPATHFINDADDR == 0)
            {
                return;
            }

            InitEvents();

            CodeBuilder builder = new CodeBuilder();
            builder.Add(0x6A, 0x00);                                             // push 0
            builder.Add(0x6A, 0x00);                                             // push 0
            builder.Add(0x68).AddLE(baseAddress + 0x39, 4);                      // push below
            builder.Add(0x51);                                                   // push ecx
            builder.Add(0x53);                                                   // push ebx
            builder.Add(0x55);                                                   // push ebp
            builder.Add(0x56);                                                   // push esi
            builder.Add(0x57);                                                   // push edi
            builder.Add(0x68).AddLE(Cst.EPATHFINDADDR, 4);                       // push func
            builder.Add(0xB8).AddLE(baseAddress + 0x3A - 0x24, 4);               // mov eax, ...
            builder.Add(0xC3);                                                   // ret
            builder.Add(0xC3);                                                   // ret
            builder.AddLE(x, 2);                                                 // tile X
            builder.AddLE(y, 2);                                                 // tile Y
            builder.AddLE((uint)z, 2);                                           // tile Z

            if (Cst.EPATHFINDMID != 0)
            {
                byte[] prologue = new byte[Cst.BPATHPROLOGUE];
                if (prologue.Length != 0)
                {
                    memory.Read(Cst.EPATHFINDADDR, prologue, prologue.Length);
                }

                RunEvent(caves.PathfindFastCode(x, y, z, prologue));
                return;
            }

            byte[] code = builder.ToArray();

            if (Cst.FPATHFINDVER == 1)
            {
                code[10] = 0x90;   // clients >= 6.0.6.2 do not need the register pops
                code[11] = 0x90;
                code[12] = 0x90;
                code[13] = 0x90;
            }

            RunEvent(code);
        }

        /// <summary>Lifts an item onto the cursor, if nothing is lifted already.</summary>
        public void Drag(uint id)
        {
            if (Cst.EDRAGADDR == 0)
            {
                return;
            }

            InitEvents();

            if (variables.LLiftedKind > 0)
            {
                return;
            }

            dragID = id;
            dragType = 0;

            uint address = Cst.CHARPTR - (Cst.BITEMID + 0xC);
            uint found;
            uint current;
            do
            {
                current = memory.ReadU32(address + Cst.BITEMID + 0xC);
                if (current == 0)
                {
                    return;
                }

                found = memory.ReadU32(current + Cst.BITEMID);
                address = current;   // the original reuses cBuf as the running node
            }
            while (found != id);

            byte[] code;
            if (Cst.FDRAGFASTCALL == 1)
            {
                uint amount = memory.ReadU16(current + Cst.BITEMSTACK);
                if (amount == 0)
                {
                    amount = 1;
                }

                code = caves.DragFastCode(current, amount);
            }
            else
            {
                CodeBuilder builder = new CodeBuilder();
                builder.Add(0x68).AddLE(0, 4);                                   // push 0
                builder.Add(0x68).AddLE(current, 4);                             // push PtrOnItem

                int s = builder.Length;
                builder.Add(0x68).AddLE(baseAddress + CodeCaves.CodeOffset + (uint)s + 0x0B, 4);   // push below ret
                builder.Add(0x68).AddLE(Cst.EDRAGADDR, 4);                       // push Proc
                builder.Add(0xC3);                                               // ret
                builder.Add(0x83, 0xC4, 0x08);                                   // add esp, 8
                builder.Add(0xC3);                                               // ret
                code = builder.ToArray();
            }

            RunEvent(code);
        }

        /// <summary>A system message in colour <paramref name="color"/>.</summary>
        public void SysMessage(string message, uint color)
        {
            if (Cst.ESYSMSGADDR == 0)
            {
                return;
            }

            InitEvents();

            byte[] code;
            if (Cst.ENEWOBJ != 0)
            {
                code = caves.NewMessageObject(0, 3, color, baseAddress + 0x100, true);
            }
            else
            {
                CodeBuilder builder = new CodeBuilder();
                builder.Add(0x68).AddLE(baseAddress + 0x100, 4);                 // push text
                builder.Add(0x68).AddLE(3, 4);                                   // push 3
                builder.Add(0x68).AddLE(color, 4);                               // push colour

                int s = builder.Length;
                builder.Add(0x68).AddLE(baseAddress + CodeCaves.CodeOffset + (uint)s + 0x0B, 4);   // push below ret
                builder.Add(0x68).AddLE(Cst.ESYSMSGADDR, 4);                     // push Proc
                builder.Add(0xC3);                                               // ret
                builder.Add(0x83, 0xC4, 0x0C);                                   // add esp, 12
                builder.Add(0xC3);                                               // ret
                code = builder.ToArray();
            }

            memory.Write(baseAddress + CodeCaves.CodeOffset, code, code.Length);

            byte[] text = Text(message);
            memory.Write(baseAddress + 0x100, text, text.Length);   // the text buffer
            memory.Write(baseAddress - 2, new byte[] { 1, 0 }, 2);
            WaitTillProcessed();
        }

        /// <summary>Runs a client macro: <c>Event Macro</c>.</summary>
        public void Macro(uint par1, uint par2, byte[] text = null)
        {
            if (Cst.EMACROADDR == 0)
            {
                return;
            }

            InitEvents();

            // Mapping fixes for the client versions whose macro ids moved.
            if (par1 == 15 && (Cst.FMACROMAP == 1 || Cst.FMACROMAP == 2))
            {
                if (par2 < 100)
                {
                    par2++;
                }

                if ((par2 >= 145 && par2 <= 150) || (par2 >= 245 && par2 <= 252))
                {
                    par2 += 256;
                }
            }

            if (par1 > 25 && Cst.FMACROMAP == 2)
            {
                if (par1 == 26 || par1 == 27)
                {
                    return;
                }

                par1 -= 2;
            }

            byte[] code;
            if (Cst.EMACROTAB == 0)
            {
                CodeBuilder builder = new CodeBuilder();
                builder.Add(0x68).AddLE(0, 4);                                   // push 0
                builder.Add(0x68).AddLE(baseAddress + 0x70, 4);                  // push table

                int s = builder.Length;
                builder.Add(0x68).AddLE(baseAddress + CodeCaves.CodeOffset + (uint)s + 0x0B, 4);   // push below ret
                builder.Add(0x68).AddLE(Cst.EMACROADDR, 4);                      // push Proc
                builder.Add(0xC3);                                               // ret
                builder.Add(0x83, 0xC4, 0x08);                                   // add esp, 8
                builder.Add(0xC3);                                               // ret
                code = builder.ToArray();
            }
            else
            {
                // The executor takes no arguments: it reads the table pointer and index from two
                // globals, so the cave points them at our one-entry table and puts them back.
                code = caves.MacroFastCode(par1, par2);
            }

            memory.Write(baseAddress + CodeCaves.CodeOffset, code, code.Length);

            CodeBuilder table = new CodeBuilder();
            table.Add(0x50, 0x00, 0x00, 0x00, 0x00, 0x00, 0x25, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00);   // the table's header
            table.AddLE(par1, 2).Add(0x00, 0x00);                            // Par1
            table.AddLE(par2, 2).Add(0x00, 0x00);                            // Par2
            table.AddLE(baseAddress + 0x100, 4);                             // StrBuf

            byte[] tableBytes = table.ToArray();
            memory.Write(baseAddress + 0x70, tableBytes, tableBytes.Length);

            byte[] buffer = new byte[256];
            if (text != null)
            {
                int copy = Math.Min(text.Length, 256);
                Array.Copy(text, buffer, copy);
            }

            memory.Write(baseAddress + 0x100, buffer, buffer.Length);
            memory.Write(baseAddress - 2, new byte[] { 1, 0 }, 2);
            WaitTillProcessed();
        }

        /// <summary>Brings container <paramref name="index"/> to the top of the client's gump stack.</summary>
        public void ContTop(int index)
        {
            if (Cst.ECONTTOP == 0)
            {
                return;
            }

            uint container;
            if (!variables.GetContAddr(out container, index))
            {
                return;
            }

            InitEvents();

            CodeBuilder builder = new CodeBuilder();
            builder.Add(0xB9).AddLE(container, 4);                               // mov ecx, GumpPtr
            builder.Add(0x68).AddLE(0, 4);                                       // push 0
            builder.Add(0x68).AddLE(baseAddress + 0x20 + 21, 4);                 // push N1
            builder.Add(0x68).AddLE(Cst.ECONTTOP, 4);                            // push Proc
            builder.Add(0xC3);                                                   // ret
            builder.Add(0xC3);                                                   // N1: ret

            RunEvent(builder.ToArray());
        }

        /// <summary>Opens the status bar of a mobile.</summary>
        public void StatBar(uint id)
        {
            if (Cst.ESTATBAR == 0)
            {
                return;
            }

            uint target = FindID(id);
            if (target == 0)
            {
                return;
            }

            InitEvents();

            CodeBuilder builder = new CodeBuilder();
            builder.Add(0xB9).AddLE(baseAddress - 0x21, 4);                      // mov ecx, @NPCPtr
            builder.Add(0x68).AddLE(Cst.ESTATBAR, 4);                            // push OpenStatBar
            builder.Add(0xC3);                                                   // ret
            builder.AddLE(target, 4);                                            // NPCPtr

            RunEvent(builder.ToArray());
        }

        /// <summary>
        /// Asks the client for the heights of a W×H block of tiles at (x, y, z), two bytes per cell
        /// into <see cref="BlockStr"/>. A block larger than 32×32 is refused, and a build without
        /// the address answers zeroes -- as an unreadable block does.
        /// </summary>
        public void BlockInfo(int x, int y, int z, int w, int h)
        {
            BlockStr = Array.Empty<byte>();
            if (w * h > 32 * 32)
            {
                return;
            }

            if (Cst.BLOCKINFO == 0)
            {
                BlockStr = new byte[w * h * 2];
                return;
            }

            InitEvents();

            byte[] code = Cst.FBLOCKINFOFAST == 1
                ? caves.BlockInfoFastCode(x, y, z, w, h)
                : caves.BlockInfoCode(x, y, z, w, h);

            RunEvent(code);

            BlockStr = new byte[w * h * 2];
            memory.Read(baseAddress + BlockData, BlockStr, BlockStr.Length);
        }

        /// <summary>Where <see cref="BlockInfo"/>'s heights land, from the cave base.</summary>
        private const int BlockData = 0x100;

        /// <summary>
        /// The client's own step check for up to <see cref="WalkRules.STEP_CHECK_MAX"/> steps in one
        /// event. <c>C_BLOCKINFO</c> is the client's CalculateNewZ: from height Z next to X,Y, can
        /// the character step onto it in Dir, and at what height does it land (-128: no)? False, and
        /// <paramref name="checks"/> untouched, when the address is unknown, there is no client, or
        /// the client didn't run the event in time.
        /// </summary>
        public bool StepInfo(StepCheck[] checks)
        {
            int count = checks == null ? 0 : checks.Length;
            if (count == 0 || count > WalkRules.STEP_CHECK_MAX)
            {
                return false;
            }

            if (Cst.BLOCKINFO == 0)
            {
                return false;
            }

            InitEvents();
            if (baseAddress == 0)
            {
                return false;   // no hook for this build: no event runs
            }

            byte[] entries = new byte[count * 16];
            for (int i = 0; i < count; i++)
            {
                WriteU32(entries, i * 16, unchecked((uint)checks[i].X));
                WriteU32(entries, i * 16 + 4, unchecked((uint)checks[i].Y));
                WriteU32(entries, i * 16 + 8, unchecked((uint)checks[i].Z));
                WriteU32(entries, i * 16 + 12, (uint)(checks[i].Dir & 7));   // byte 1 stays zero
            }

            byte[] code = caves.StepInfoCode(count, Cst.FBLOCKINFOFAST == 1);

            memory.Write(baseAddress + CodeCaves.StepInfoData, entries, entries.Length);
            memory.Write(baseAddress + CodeCaves.StepInfoDone, new byte[4], 4);
            RunEvent(code);

            uint done = memory.ReadU32(baseAddress + CodeCaves.StepInfoDone);
            if (done != 1)
            {
                return false;
            }

            memory.Read(baseAddress + CodeCaves.StepInfoData, entries, entries.Length);
            for (int i = 0; i < count; i++)
            {
                checks[i].NewZ = unchecked((int)BitConverter.ToUInt32(entries, i * 16 + 8));
            }

            return true;
        }

        ////////////////////////////////////////////////////////////////////////////////
        // ExEvents: packets the client itself would have sent.

        /// <summary>Hands a packet to the client's own sender. Nothing happens without a sender address.</summary>
        public void SendExEvent(byte[] packet)
        {
            if (Cst.ESENDPACKET == 0)
            {
                return;   // unknown for this build
            }

            InitEvents();

            CodeBuilder builder = new CodeBuilder();

            // The network object must exist, or the thiscall would run with this=0 in the client.
            if (Cst.ESENDECX > 0 && Cst.FSENDTHISCALL == 1 && memory.ReadU32(Cst.ESENDECX) == 0)
            {
                return;
            }

            if (Cst.ESENDLEN > 0)
            {
                builder.Add(0xC7, 0x05).AddLE(Cst.ESENDLEN, 4).AddLE((uint)packet.Length, 4);   // mov [len], n
            }

            if (Cst.ESENDECX > 0)
            {
                builder.Add(0x8B, 0x0D).AddLE(Cst.ESENDECX, 4);                  // mov ecx, [net]
            }

            int s = builder.Length;
            builder.Add(0x68).AddLE(baseAddress + CodeCaves.CodeOffset + (uint)s + 20, 4);   // push packet
            builder.Add(0x68).AddLE(baseAddress + CodeCaves.CodeOffset + (uint)s + 16, 4);   // push below
            builder.Add(0x68).AddLE(Cst.ESENDPACKET, 4);                        // push sender
            builder.Add(0xC3);                                                  // ret
            if (Cst.FSENDTHISCALL == 1)
            {
                builder.Add(0x90, 0x90, 0x90);                                  // `ret 4`: already popped
            }
            else
            {
                builder.Add(0x83, 0xC4, 0x04);                                  // add esp, 4
            }

            builder.Add(0xC3);                                                  // ret
            builder.Add(packet);

            byte[] code = builder.ToArray();
            memory.Write(baseAddress + CodeCaves.CodeOffset, code, code.Length);
            memory.Write(baseAddress - 2, new byte[] { 1, 0 }, 2);
            WaitTillProcessed();
        }

        /// <summary>The client's object node for a serial, 0 when it isn't loaded.</summary>
        public uint FindID(uint id)
        {
            uint address = Cst.CHARPTR - (Cst.BITEMID + 0xC);
            while (true)
            {
                uint node = memory.ReadU32(address + Cst.BITEMID + 0xC);
                if (node == 0)
                {
                    return 0;
                }

                if (memory.ReadU32(node + Cst.BITEMID) == id)
                {
                    return node;
                }

                address = node;
            }
        }

        /// <summary>Lifts <paramref name="amount"/> of an item.</summary>
        public void ExEv_Drag(uint id, uint amount = 1)
        {
            uint node = FindID(id);
            if (node == 0)
            {
                return;
            }

            dragID = id;
            dragType = memory.ReadU16(node + Cst.BITEMTYPE);

            PacketBuilder packet = new PacketBuilder();
            packet.Add(7);                              // Cmd
            packet.AddBE(id, 4);                        // ID
            packet.AddBE(amount, 2);                    // Amount
            SendExEvent(packet.ToArray());
        }

        /// <summary>Drops the lifted item into a container, at (-1,-1) when the coordinates are negative.</summary>
        public void ExEv_DropC(uint containerID, int x = -1, int y = -1)
        {
            if (x < 0 || y < 0)
            {
                x = -1;
                y = -1;
            }

            PacketBuilder packet = new PacketBuilder();
            packet.Add(8);                              // Cmd
            packet.AddBE(dragID, 4);                    // ID
            packet.AddBE(unchecked((uint)x), 2);        // X
            packet.AddBE(unchecked((uint)y), 2);        // Y
            if (Cst.BPACKETVER > 0)
            {
                packet.Add(0, 0xFF);                    // Z, two bytes
            }
            else
            {
                packet.Add(0);
            }

            packet.AddBE(containerID, 4);               // ContID
            SendExEvent(packet.ToArray());
        }

        /// <summary>Drops the lifted item on the ground at (x, y, z).</summary>
        public void ExEv_DropG(uint x, uint y, int z = -1000)
        {
            if (z == -1000)
            {
                z = variables.CharPosZ;
            }

            PacketBuilder packet = new PacketBuilder();
            packet.Add(8);                              // Cmd
            packet.AddBE(dragID, 4);                    // ID
            packet.AddBE(x, 2);                         // X
            packet.AddBE(y, 2);                         // Y
            packet.Add((byte)z);                        // Z
            if (Cst.BPACKETVER > 0)
            {
                packet.Add((byte)(z >> 8));
            }

            packet.Add(0xFF, 0xFF, 0xFF, 0xFF);         // the ground
            SendExEvent(packet.ToArray());
        }

        /// <summary>Drops the lifted item onto the paperdoll, at the layer its type is worn on.</summary>
        public void ExEv_DropPD()
        {
            uint layer = Wearables.GetWearableLayer((ushort)dragType);
            if (layer == 0)
            {
                return;
            }

            PacketBuilder packet = new PacketBuilder();
            packet.Add(19);                             // Cmd
            packet.AddBE(dragID, 4);                    // ID
            packet.Add((byte)layer);                    // Layer
            packet.AddBE(variables.CharID, 4);          // CharID
            SendExEvent(packet.ToArray());
        }

        /// <summary>Locks one skill, or every skill when the name is <c>ALL</c>.</summary>
        public void ExEv_SkillLock(string skill, uint lockState)
        {
            if (lockState > 2)
            {
                return;
            }

            string name = (skill ?? string.Empty).ToUpperInvariant();
            if (name.Length > 4)
            {
                name = name.Substring(0, 4);
            }

            int code = 0;
            if (name != "ALL")
            {
                code = Skills.Find(0, Skills.List.Length - 1, name, Skills.List);
                if (code < 0)
                {
                    return;
                }

                code = Skills.List[code].Code;
            }

            do
            {
                memory.Write(Cst.SKILLLOCK + (uint)code, new[] { (byte)lockState }, 1);

                PacketBuilder packet = new PacketBuilder();
                packet.Add(58);                         // Cmd
                packet.Add(0x06, 0x00);                 // Len
                packet.AddBE((uint)code, 2);            // Skill
                packet.Add((byte)lockState);            // Lock
                SendExEvent(packet.ToArray());

                code++;
            }
            while (code <= Skills.List.Length - 1 && name == "ALL");
        }

        /// <summary>Locks one stat.</summary>
        public void ExEv_StatLock(string stat, uint lockState)
        {
            if (lockState > 2)
            {
                return;
            }

            stat = (stat ?? string.Empty).ToUpperInvariant();
            InitEvents();

            int code = -1;
            if (stat == "STR")
            {
                code = 0;
            }

            if (stat == "DEX")
            {
                code = 1;
            }

            if (stat == "INT")
            {
                code = 2;
            }

            if (code < 0)
            {
                return;
            }

            PacketBuilder packet = new PacketBuilder();
            packet.Add(191);                            // Cmd
            packet.Add(0x07, 0x00);                     // Len
            packet.Add(0x00, 0x26);                     // SubCmd
            packet.Add((byte)code);                     // Stat
            packet.Add((byte)lockState);                // Lock
            SendExEvent(packet.ToArray());
        }

        /// <summary>Renames a pet, padded with NULs to the client's 30-byte field.</summary>
        public void ExEv_RenamePet(uint id, string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return;
            }

            if (FindID(id) == 0)
            {
                return;
            }

            PacketBuilder packet = new PacketBuilder();
            packet.Add(117);                            // Cmd
            packet.AddBE(id, 4);                        // ID

            byte[] nameBytes = Latin1.ToBytes(name);
            packet.Add(nameBytes);
            for (int i = nameBytes.Length; i < 30; i++)
            {
                packet.Add(0);
            }

            SendExEvent(packet.ToArray());
        }

        /// <summary>Opens an object's context menu at (x, y).</summary>
        public void ExEv_PopUp(uint id, int x, int y)
        {
            if (FindID(id) == 0)
            {
                return;
            }

            if (Cst.POPUPID == 0)
            {
                return;
            }

            CodeBuilder position = new CodeBuilder();
            position.AddLE(unchecked((uint)x), 4);      // the client reads these little-endian
            position.AddLE(unchecked((uint)y), 4);
            position.AddLE(id, 4);
            byte[] block = position.ToArray();
            memory.Write(Cst.POPUPID - 8, block, block.Length);

            PacketBuilder packet = new PacketBuilder();
            packet.Add(191);                            // Cmd
            packet.Add(0x09, 0x00);                     // Len
            packet.Add(0x00, 0x13);                     // SubCmd
            packet.AddBE(id, 4);                        // ID
            SendExEvent(packet.ToArray());
        }

        /// <summary>A packet as the script wrote it.</summary>
        public void ExEv_Custom(byte[] packet)
        {
            if (packet != null && packet.Length != 0)
            {
                SendExEvent(packet);
            }
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Text helpers.

        /// <summary>An 8-bit, NUL-terminated copy of a string, as the client's buffers hold text.</summary>
        private static byte[] Text(string text)
        {
            byte[] bytes = Latin1.ToBytes(text ?? string.Empty);
            byte[] result = new byte[bytes.Length + 1];
            Array.Copy(bytes, result, bytes.Length);
            return result;
        }

        /// <summary>Replaces every occurrence of <paramref name="what"/> with <paramref name="with"/>.</summary>
        internal static string ReplaceStr(string text, string what, string with)
        {
            while (true)
            {
                int at = text.IndexOf(what, StringComparison.Ordinal);
                if (at < 0)
                {
                    return text;
                }

                text = text.Substring(0, at) + with + text.Substring(at + what.Length);
            }
        }

        /// <summary>
        /// The client's form string at <paramref name="address"/>: 4000 UTF-16 characters of which
        /// only the low byte is kept (the inherited byte handling), control characters turned into
        /// spaces, <c>&lt;BR&gt;</c> into a line break, and every other tag dropped.
        /// </summary>
        public string GetFormStr(uint address)
        {
            byte[] raw = new byte[8000];
            memory.Read(address, raw, raw.Length);

            StringBuilder text = new StringBuilder(4000);
            for (int i = 0; i < 4000; i++)
            {
                char c = (char)raw[i * 2];
                if (c == '\0')
                {
                    break;
                }

                text.Append(c);
            }

            string result = text.ToString();
            char[] characters = result.ToCharArray();
            for (int i = 0; i < characters.Length; i++)
            {
                if (characters[i] < 32)
                {
                    characters[i] = ' ';   // remove possible control characters
                }
            }

            result = ReplaceStr(new string(characters), "<BR>", "\r\n");

            for (int i = 0; i < 500; i++)
            {
                int open = result.IndexOf('<');
                int close = result.IndexOf('>');
                if (open < 0 || close < 0)
                {
                    break;
                }

                result = result.Remove(open, close - open + 1);
            }

            return result;
        }

        private static void WriteU32(byte[] buffer, int offset, uint value)
        {
            buffer[offset] = (byte)value;
            buffer[offset + 1] = (byte)(value >> 8);
            buffer[offset + 2] = (byte)(value >> 16);
            buffer[offset + 3] = (byte)(value >> 24);
        }

        public void Dispose()
        {
        }
    }

    /// <summary>
    /// A growable byte buffer for the cave code and the packets, with the two byte orders the
    /// original's <c>NumStr</c> had: little-endian for code, big-endian for the network.
    /// </summary>
    internal sealed class CodeBuilder
    {
        private readonly List<byte> bytes = new List<byte>();

        public int Length
        {
            get { return bytes.Count; }
        }

        public CodeBuilder Add(byte value)
        {
            bytes.Add(value);
            return this;
        }

        public CodeBuilder Add(params byte[] values)
        {
            bytes.AddRange(values);
            return this;
        }

        /// <summary>Little-endian bytes, low byte first, truncated to <paramref name="size"/>.</summary>
        public CodeBuilder AddLE(uint value, int size)
        {
            for (int i = 0; i < size; i++)
            {
                bytes.Add((byte)(value >> (i * 8)));
            }

            return this;
        }

        /// <summary>Patches a byte after the fact (the jump displacements).</summary>
        public void Set(int index, byte value)
        {
            bytes[index] = value;
        }

        public byte[] ToArray()
        {
            return bytes.ToArray();
        }
    }

    /// <summary>A packet under construction: its numbers are big-endian, as the wire is.</summary>
    internal sealed class PacketBuilder
    {
        private readonly List<byte> bytes = new List<byte>();

        public int Length
        {
            get { return bytes.Count; }
        }

        public PacketBuilder Add(params byte[] values)
        {
            bytes.AddRange(values);
            return this;
        }

        /// <summary>Big-endian bytes, high byte first, truncated to <paramref name="size"/>.</summary>
        public PacketBuilder AddBE(uint value, int size)
        {
            for (int i = size - 1; i >= 0; i--)
            {
                bytes.Add((byte)(value >> (i * 8)));
            }

            return this;
        }

        public byte[] ToArray()
        {
            return bytes.ToArray();
        }
    }
}
