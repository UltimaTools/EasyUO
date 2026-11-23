// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using EasyUO.Engine.ClientData;

namespace EasyUO.Engine.Client
{
    /// <summary>
    /// Port of <c>uo/uoevents.pas</c>'s cave builders: the machine code the event layer writes into
    /// the client at <c>BaseAddr+$20</c> and then enters through the hook at
    /// <c>Cst.EREDIR</c>.
    ///
    /// The code is data, assembled a byte at a time, and every absolute address in it is written
    /// as an immediate for the address it will actually run at -- which is why these are ported
    /// statement for statement rather than re-expressed. Two live crashes in the Pascal build came
    /// from a fixed offset left stale after a variant's length changed; the two <c>BlockInfo</c>
    /// variants therefore *check* that their code ends before the data it reads, and
    /// <c>StepInfoCode</c> that it ends before the done dword.
    ///
    /// The class is pure: it takes the client data table and the cave's base address and returns
    /// bytes. Nothing here reads the process, so the layouts can be checked on their own -- which
    /// is what <c>CodeCavesTests</c> does, at the same offsets the Pascal suite checks.
    ///
    /// <c>NumStr</c> in the Pascal wrote an integer little-endian when its third argument was
    /// <c>True</c>, and these caves always want that (x86); the packet builder wants the same
    /// helper with big-endian. Both live here.
    /// </summary>
    public sealed class CodeCaves
    {
        /// <summary>Where <c>StepInfoCode</c>'s last instruction stores its done dword.</summary>
        public const int StepInfoDone = 0xF0;

        /// <summary>Where <c>StepInfoCode</c> keeps its 16-byte entries.</summary>
        public const int StepInfoData = 0x100;

        /// <summary>The offset the code starts at, inside the protected page.</summary>
        public const int CodeOffset = 0x20;

        private readonly CstDb cst;

        /// <summary>The cave's base: <c>Cst.IMAGEBASE+$600</c> for a fixed-base client.</summary>
        public uint BaseAddr;

        public CodeCaves(CstDb clientData, uint baseAddress)
        {
            if (clientData == null)
            {
                throw new ArgumentNullException(nameof(clientData));
            }

            cst = clientData;
            BaseAddr = baseAddress;
        }

        /// <summary>
        /// Pick up an item. <c>E_DRAGADDR</c> is a fastcall (item in ecx, amount in edx); an amount
        /// of 0 on a stack makes the client open its "how many" gump instead of lifting.
        /// </summary>
        public byte[] DragFastCode(uint item, uint amount)
        {
            CodeBuilder code = new CodeBuilder();
            code.Add(0xB9).AddLE(item, 4);           // mov  ecx, PtrOnItem
            code.Add(0xBA).AddLE(amount, 4);         // mov  edx, Amount
            int s = code.Length;
            code.Add(0x68).AddLE(BaseAddr + 0x20 + (uint)s + 11, 4);   // push below ret
            code.Add(0x68).AddLE(cst.EDRAGADDR, 4);                    // push Proc
            code.Add(0xC3);                                            // ret
            code.Add(0xC3);                                            // below: ret
            return code.ToArray();
        }

        /// <summary>
        /// The macro executor reads its table pointer and index from two adjacent globals instead
        /// of taking arguments: point them at our one-entry table (at BaseAddr+$70), call it, put
        /// the originals back. <paramref name="par1"/> and <paramref name="par2"/> are the caller's
        /// table's contents; they play no part in this code.
        /// </summary>
        public byte[] MacroFastCode(uint par1, uint par2)
        {
            CodeBuilder code = new CodeBuilder();
            code.Add(0xFF, 0x35).AddLE(cst.EMACROTAB, 4);        // push [Tab]     (save)
            code.Add(0xFF, 0x35).AddLE(cst.EMACROTAB + 4, 4);    // push [Tab+4]   (save)
            code.Add(0xC7, 0x05).AddLE(cst.EMACROTAB, 4);        // mov  [Tab], 00800070
            code.AddLE(BaseAddr + 0x70, 4);
            code.Add(0xC7, 0x05).AddLE(cst.EMACROTAB + 4, 4);    // mov  [Tab+4], 0
            code.AddLE(0, 4);

            int s = code.Length;
            code.Add(0x68).AddLE(BaseAddr + 0x20 + (uint)s + 11, 4);   // push below ret
            code.Add(0x68).AddLE(cst.EMACROADDR, 4);                    // push Proc
            code.Add(0xC3);                                            // ret
            code.Add(0x8F, 0x05).AddLE(cst.EMACROTAB + 4, 4);          // below: pop [Tab+4]
            code.Add(0x8F, 0x05).AddLE(cst.EMACROTAB, 4);              // pop [Tab]
            code.Add(0xC3);                                            // ret
            return code.ToArray();
        }

        /// <summary><c>call rel32</c> from the instruction at absolute address <paramref name="at"/>.</summary>
        public static byte[] CallRel(uint target, uint at)
        {
            CodeBuilder code = new CodeBuilder();
            code.Add(0xE8).AddLE(target - (at + 5), 4);
            return code.ToArray();
        }

        /// <summary>
        /// Item properties. If the client has the item's properties cached, make it fill two string
        /// objects (name at BaseAddr+$A0, properties at +$A4) and report 0 into the result word;
        /// otherwise -- on the first pass only -- ask the server for them and leave the result at
        /// "not processed" so the caller keeps polling (the same protocol as the original cave).
        /// </summary>
        public byte[] PropFastCode(uint id, bool firstPass)
        {
            CodeBuilder code = new CodeBuilder();
            code.Add(0xB9).AddLE(id, 4);                          // mov  ecx, ID
            code.Add(CallRel(cst.EITEMCHECKADDR, BaseAddr + 0x20 + (uint)code.Length));   // HaveProperties(ecx)
            code.Add(0x84, 0xC0);                                 // test al, al
            code.Add(0x74, 0x00);                                 // jz   REQUEST (fixed below)
            int jzFix = code.Length;

            code.Add(0xC7, 0x05).AddLE(cst.EITEMPROPID, 4).AddLE(id, 4);   // mov [ItemPropID], ID
            code.Add(0x6A, 0x01);                                          // push 1
            code.Add(0x68).AddLE(BaseAddr + 0xA0, 4);                      // push @name
            code.Add(CallRel(cst.EITEMNAMEADDR, BaseAddr + 0x20 + (uint)code.Length));

            code.Add(0x6A, 0x01);                                    // push 1
            code.Add(0x68).AddLE(BaseAddr + 0xB0, 4);                // push @props (own 16-byte object)
            code.Add(0xB9).AddLE(BaseAddr + 0xD4 - cst.BPROPFLAG, 4);   // mov ecx, fake this
            code.Add(CallRel(cst.EITEMPROPADDR, BaseAddr + 0x20 + (uint)code.Length));

            code.Add(0x31, 0xC0);                                    // xor  eax, eax
            code.Add(0x66, 0xA3).AddLE(BaseAddr - 4, 4);             // mov [result], ax
            code.Add(0xC3);                                          // ret

            code.Set(jzFix - 1, (byte)(code.Length - jzFix));        // REQUEST:

            if (firstPass)
            {
                code.Add(0xB9).AddLE(id, 4);                          // mov ecx, ID
                code.Add(CallRel(cst.EITEMREQADDR, BaseAddr + 0x20 + (uint)code.Length));
            }

            code.Add(0xC3);                                          // ret (result stays "not processed")
            return code.ToArray();
        }

        /// <summary>
        /// Pathfind. Same trick as the original -- enter the walk-to function after its tile lookup
        /// with a fake tile object holding X/Y/Z -- but that function builds an ebp frame with a
        /// security cookie and an SEH record, so the cave first runs a copy of those first
        /// <c>B_PATHPROLOGUE</c> bytes (read from the live client, so their absolute operands are
        /// already relocated). The stack on entry matches a real call: two zero arguments, the
        /// return address, then the frame.
        ///
        /// <paramref name="prologue"/> is those live bytes; the caller reads them because this
        /// class never touches the process.
        /// </summary>
        public byte[] PathfindFastCode(uint x, uint y, int z, byte[] prologue)
        {
            if (prologue == null || prologue.Length != (int)cst.BPATHPROLOGUE)
            {
                throw new ArgumentException(
                    "the pathfind prologue must be B_PATHPROLOGUE bytes long", nameof(prologue));
            }

            CodeBuilder code = new CodeBuilder();
            // layout: 6A00 6A00 68 imm32 | prologue | B8 imm32 | 68 imm32 | C3 | C3 | X Y Z
            uint below = BaseAddr + 0x20 + 4 + 5 + cst.BPATHPROLOGUE + 5 + 5 + 1;

            code.Add(0x6A, 0x00);                                    // push 0  (argument 1)
            code.Add(0x6A, 0x00);                                    // push 0  (argument 2)
            code.Add(0x68).AddLE(below, 4);                          // push below (return address)
            code.Add(prologue);                                      // the function's own prologue
            code.Add(0xB8).AddLE(below + 1 - cst.BPOS, 4);           // mov eax, fake tile (X at +BPOS)
            code.Add(0x68).AddLE(cst.EPATHFINDMID, 4);               // push mid
            code.Add(0xC3);                                          // ret -> mid
            code.Add(0xC3);                                          // below: ret
            code.AddLE(x, 2);                                        // tile X
            code.AddLE(y, 2);                                        // tile Y
            code.AddLE((uint)z, 2);                                  // tile Z
            return code.ToArray();
        }

        /// <summary>
        /// BlockInfo's loop for a tile query that wants X in ecx, Y in edx and the four stack
        /// arguments Z, 0, @T, 0 (caller pops). Same layout as the original: code padded to
        /// BaseAddr+$70, then the dwords X, Y, W, T that the code reads and writes.
        /// </summary>
        public byte[] BlockInfoFastCode(int x, int y, int z, int w, int h)
        {
            return BlockInfoCode(x, y, z, w, h, true);
        }

        /// <summary>
        /// BlockInfo's loop for the cdecl tile query of the fixed-base clients. The original pushed
        /// five arguments (X, Y, Z, 0, @T). client.exe 7.0.117.1's function takes a sixth, a
        /// pointer to a byte it writes (a door flag that never gets set while walking: the tile's
        /// object list doesn't carry the Door flag); its own callers push it and pop 18h. With
        /// five, the sixth was the row counter pushad had saved, and the client wrote its byte to
        /// an address below 32. This pushes @flag as well: a five-argument build ignores it, since
        /// a cdecl function never pops its own arguments (the original's add esp, 14h).
        /// </summary>
        public byte[] BlockInfoCode(int x, int y, int z, int w, int h)
        {
            return BlockInfoCode(x, y, z, w, h, false);
        }

        private byte[] BlockInfoCode(int x, int y, int z, int w, int h, bool fast)
        {
            const int DataOfs = 0x80;

            CodeBuilder code = new CodeBuilder();
            code.Add(0xBA).AddLE(BaseAddr + 0xFE + (uint)(2 * w * h), 4);   // mov edx, _P_
            code.Add(0xBF).AddLE((uint)h, 4);                                // mov edi, _H_

            int l1 = code.Length;                                           // loop1:
            code.Add(0x4F);                                                 // dec edi
            code.Add(0x78, 0x00);                                           // js  ende (fixed below)
            int js1 = code.Length;

            code.Add(0x8B, 0x35).AddLE(BaseAddr + DataOfs + 8, 4);           // mov esi, W

            int l2 = code.Length;                                           // loop2:
            int before = code.Length;
            code.Add(0x4E);                                                 // dec esi
            code.Add(0x78);                                                 // js  loop1
            code.Add(0x00);
            code.Set(code.Length - 1, (byte)(l1 - (before + 3)));

            code.Add(0x60);                                                 // pushad
            code.Add(0x68).AddLE(BaseAddr + DataOfs + 0x10, 4);             // push @flag
            code.Add(0x68).AddLE(BaseAddr + DataOfs + 0x0C, 4);             // push @T
            code.Add(0x6A, 0x00);                                           // push 0
            code.Add(0x68).AddLE((uint)z, 4);                               // push _Z_

            if (fast)
            {
                code.Add(0xA1).AddLE(BaseAddr + DataOfs + 4, 4);             // mov eax, Y
                code.Add(0x01, 0xF8);                                        // add eax, edi
                code.Add(0x8B, 0xD0);                                        // mov edx, eax
                code.Add(0xA1).AddLE(BaseAddr + DataOfs, 4);                 // mov eax, X
                code.Add(0x01, 0xF0);                                        // add eax, esi
                code.Add(0x8B, 0xC8);                                        // mov ecx, eax
            }
            else
            {
                code.Add(0xA1).AddLE(BaseAddr + DataOfs + 4, 4);             // mov eax, Y
                code.Add(0x01, 0xF8);                                        // add eax, edi
                code.Add(0x50);                                              // push eax
                code.Add(0xA1).AddLE(BaseAddr + DataOfs, 4);                 // mov eax, X
                code.Add(0x01, 0xF0);                                        // add eax, esi
                code.Add(0x50);                                              // push eax
            }

            int weiter = code.Length + 5 + 5 + 1;                             // after push, push, ret
            code.Add(0x68).AddLE(BaseAddr + 0x20 + (uint)weiter, 4);          // push weiter
            code.Add(0x68).AddLE(cst.BLOCKINFO, 4);                           // push func
            code.Add(0xC3);                                                   // ret
            if (fast)
            {
                code.Add(0x83, 0xC4, 0x10);                                   // weiter: add esp, 10h
            }
            else
            {
                code.Add(0x83, 0xC4, 0x18);                                   // weiter: add esp, 18h
            }

            code.Add(0x61);                                                   // popad
            code.Add(0xA1).AddLE(BaseAddr + DataOfs + 0x0C, 4);               // mov eax, T
            code.Add(0x66, 0x89, 0x02);                                       // mov [edx], ax
            code.Add(0x83, 0xEA, 0x02);                                       // sub edx, 2
            before = code.Length;
            code.Add(0xEB);                                                   // jmp loop2
            code.Add(0x00);
            code.Set(code.Length - 1, (byte)(l2 - (before + 2)));

            int ende = code.Length;
            code.Set(js1 - 1, (byte)(ende - js1));                            // js ende
            code.Add(0xC3);                                                   // ende: ret

            // The code must end before the data it reads. This is exactly the kind of fixed-offset
            // contract a longer variant breaks silently, so it is checked rather than assumed.
            while (code.Length < DataOfs - CodeOffset)
            {
                code.Add(0x90);
            }

            if (code.Length > DataOfs - CodeOffset)
            {
                throw new InvalidOperationException("BlockInfo cave code overlaps its data");
            }

            code.AddLE((uint)x, 4);                                           // dd X
            code.AddLE((uint)y, 4);                                           // dd Y
            code.AddLE((uint)w, 4);                                           // dd W
            code.AddLE(0, 4);                                                 // dd T
            code.AddLE(0, 4);                                                 // dd flag byte (+3 spare)
            return code.ToArray();
        }

        /// <summary>
        /// StepInfo's loop. It calls the tile query once per entry at BaseAddr+$100. Each entry is
        /// 16 bytes: the dwords X, Y, Z and Dir. The query writes the new height over Z, and its
        /// sixth argument's byte (see <see cref="BlockInfoCode"/>, unused) into byte 1 of Dir, after
        /// Dir was pushed. Fast: X in ecx, Y in edx, then Z, Dir, @newZ, @byte (the relocated
        /// builds, as <see cref="BlockInfoFastCode"/>). Else cdecl X, Y, Z, Dir, @newZ, @byte (as
        /// <see cref="BlockInfoCode"/>). Last, it sets the done dword, so that a client that never
        /// ran the event isn't read as having answered.
        /// </summary>
        public byte[] StepInfoCode(int n, bool fast)
        {
            CodeBuilder code = new CodeBuilder();
            code.Add(0xBE).AddLE(BaseAddr + StepInfoData, 4);            // mov esi, entries
            code.Add(0xBF).AddLE((uint)n, 4);                            // mov edi, N

            int l1 = code.Length;                                        // loop:
            code.Add(0x4F);                                              // dec edi
            code.Add(0x78, 0x00);                                        // js ende (fixed below)
            int js1 = code.Length;

            code.Add(0x60);                                              // pushad
            code.Add(0x8D, 0x46, 0x0D);                                  // lea eax, [esi+0Dh]  sixth's byte
            code.Add(0x50);                                              // push eax
            code.Add(0x8D, 0x46, 0x08);                                  // lea eax, [esi+8]    new height
            code.Add(0x50);                                              // push eax
            code.Add(0xFF, 0x76, 0x0C);                                  // push dword [esi+0Ch] Dir
            code.Add(0xFF, 0x76, 0x08);                                  // push dword [esi+8]   Z

            if (fast)
            {
                code.Add(0x8B, 0x0E);                                    // mov ecx, [esi]   X
                code.Add(0x8B, 0x56, 0x04);                              // mov edx, [esi+4] Y
            }
            else
            {
                code.Add(0xFF, 0x76, 0x04);                              // push dword [esi+4] Y
                code.Add(0xFF, 0x36);                                    // push dword [esi]   X
            }

            int weiter = code.Length + 5 + 5 + 1;                         // after push, push, ret
            code.Add(0x68).AddLE(BaseAddr + 0x20 + (uint)weiter, 4);      // push weiter
            code.Add(0x68).AddLE(cst.BLOCKINFO, 4);                       // push func
            code.Add(0xC3);                                               // ret

            if (fast)
            {
                code.Add(0x83, 0xC4, 0x10);                               // weiter: add esp, 10h
            }
            else
            {
                code.Add(0x83, 0xC4, 0x18);                               // weiter: add esp, 18h
            }

            code.Add(0x61);                                               // popad
            code.Add(0x83, 0xC6, 0x10);                                   // add esi, 10h
            int before = code.Length;
            code.Add(0xEB);                                               // jmp loop
            code.Add(0x00);
            code.Set(code.Length - 1, (byte)(l1 - (before + 2)));

            int ende = code.Length;
            code.Set(js1 - 1, (byte)(ende - js1));                        // js ende
            code.Add(0xC7, 0x05).AddLE(BaseAddr + StepInfoDone, 4).AddLE(1, 4);   // mov [done], 1
            code.Add(0xC3);                                               // ret

            if (code.Length > StepInfoDone - CodeOffset)
            {
                throw new InvalidOperationException("StepInfo cave code overlaps its data");
            }

            return code.ToArray();
        }

        /// <summary>
        /// The cave code the client's own inlined "say something" does -- allocate a $1800-byte
        /// message object and run its constructor <c>ctor(Obj, Text, Color, Font, 0, 0)</c>
        /// (thiscall, callee pops). Obj=0 is a system message and is subject to the client's
        /// "messages enabled" dword (<paramref name="gate"/>); an overhead message on Obj is not.
        /// Assembled for the cave at BaseAddr+$20.
        /// </summary>
        public byte[] NewMessageObject(
            uint obj, uint font, uint color, uint textAddress, bool gate)
        {
            CodeBuilder code = new CodeBuilder();
            int jeFix1 = 0;

            if (gate)
            {
                code.Add(0x83, 0x3D).AddLE(cst.EMSGGATE, 4).Add(0x00);   // cmp dword [Gate], 0
                code.Add(0x74, 0x00);                                     // je END (fixed below)
                jeFix1 = code.Length;
            }

            code.Add(0x68, 0x00, 0x18, 0x00, 0x00);                      // push 1800h
            if (cst.EMSGFLAGA != 0)
            {
                code.Add(0xC6, 0x05).AddLE(cst.EMSGFLAGA, 4).Add(0x01);  // mov byte [FlagA], 1
            }

            if (cst.EMSGFLAGB != 0)
            {
                code.Add(0xC7, 0x05).AddLE(cst.EMSGFLAGB, 4).AddLE(1, 4); // mov dword [FlagB], 1
            }

            code.Add(CallRel(cst.ENEWOBJ, BaseAddr + 0x20 + (uint)code.Length));   // operator new
            code.Add(0x83, 0xC4, 0x04);                                  // add esp, 4
            code.Add(0x85, 0xC0);                                        // test eax, eax
            code.Add(0x74, 0x00);                                        // je END (fixed below)
            int jeFix2 = code.Length;

            code.Add(0x6A, 0x00);                                        // push 0
            code.Add(0x6A, 0x00);                                        // push 0
            code.Add(0x68).AddLE(font, 4);                               // push Font
            code.Add(0x68).AddLE(color, 4);                              // push Color
            code.Add(0x68).AddLE(textAddress, 4);                        // push Text
            code.Add(0x68).AddLE(obj, 4);                                // push Obj
            code.Add(0x8B, 0xC8);                                        // mov ecx, eax
            code.Add(CallRel(cst.ESYSMSGADDR, BaseAddr + 0x20 + (uint)code.Length));   // call ctor

            if (gate)
            {
                code.Set(jeFix1 - 1, (byte)(code.Length - jeFix1));      // je END
            }

            code.Set(jeFix2 - 1, (byte)(code.Length - jeFix2));          // je END
            code.Add(0xC3);                                              // END: ret
            return code.ToArray();
        }

    }
}
