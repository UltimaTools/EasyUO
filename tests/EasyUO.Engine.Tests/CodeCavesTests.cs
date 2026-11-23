// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using EasyUO.Engine.Client;
using EasyUO.Engine.ClientData;
using NUnit.Framework;

namespace EasyUO.Engine.Tests
{
    /// <summary>
    /// Port of the Pascal <c>CstDbModernBuildTests.pas</c> cave-layout cases: the bytes the event
    /// layer writes into the client, checked at the offsets the Pascal suite checks.
    ///
    /// These are the tests that matter most in this unit. The cave code is assembled a byte at a
    /// time with absolute addresses baked in, so a variant that grows by one byte silently moves
    /// everything after it; two live crashes in the Pascal build came from exactly that. Here no
    /// client is needed: the builders are pure, and the addresses come from the client data table
    /// for one known version.
    /// </summary>
    [TestFixture]
    public class CodeCavesTests
    {
        /// <summary>The cave sits at ImageBase+$600; the code starts at CaveBase+$20.</summary>
        private const uint CaveBase = 0x00E10600;

        private CstDb cst;
        private CodeCaves caves;

        [SetUp]
        public void SetUp()
        {
            cst = new CstDb();
            cst.Update("7.0.117.1");
            caves = new CodeCaves(cst, CaveBase);
        }

        private static byte Bt(byte[] code, int index)
        {
            return code[index];
        }

        private static uint Dw(byte[] code, int index)
        {
            return (uint)(code[index]
                | code[index + 1] << 8
                | code[index + 2] << 16
                | code[index + 3] << 24);
        }

        /// <summary>The 0-based offset a short jump at <paramref name="dispAt"/> lands on.</summary>
        private static int Rel8(byte[] code, int dispAt)
        {
            return dispAt + 1 + (sbyte)code[dispAt];
        }

        /// <summary>The absolute target of a <c>call rel32</c> at <paramref name="at"/>.</summary>
        private static uint CallTarget(byte[] code, int at)
        {
            return (uint)(CaveBase + 0x20 + at + 5 + (int)Dw(code, at + 1));
        }

        /// <summary>The 0-based index of <paramref name="pattern"/> in <paramref name="code"/>, -1 if absent.</summary>
        private static int Pos(byte[] pattern, byte[] code)
        {
            for (int i = 0; i + pattern.Length <= code.Length; i++)
            {
                bool match = true;
                for (int j = 0; j < pattern.Length; j++)
                {
                    if (code[i + j] != pattern[j])
                    {
                        match = false;
                        break;
                    }
                }

                if (match)
                {
                    return i;
                }
            }

            return -1;
        }

        private static byte[] Bytes(params byte[] values)
        {
            return values;
        }

        [Test]
        public void The_drag_cave_returns_to_its_own_final_ret()
        {
            byte[] code = caves.DragFastCode(0x93878A64, 1000);

            Assert.That(Bt(code, 0), Is.EqualTo(0xB9), "mov ecx");
            Assert.That(Dw(code, 1), Is.EqualTo(0x93878A64), "item");
            Assert.That(Bt(code, 5), Is.EqualTo(0xBA), "mov edx");
            Assert.That(Dw(code, 6), Is.EqualTo(1000u), "amount");
            Assert.That(Bt(code, 10), Is.EqualTo(0x68), "push below");
            Assert.That(Dw(code, 11), Is.EqualTo(CaveBase + 0x20 + (uint)code.Length - 1), "below is the last byte");
            Assert.That(Bt(code, code.Length - 1), Is.EqualTo(0xC3), "...and it is a ret");
            Assert.That(Bt(code, 15), Is.EqualTo(0x68), "push func");
            Assert.That(Dw(code, 16), Is.EqualTo(cst.EDRAGADDR), "func");
            Assert.That(Bt(code, 20), Is.EqualTo(0xC3), "ret into func");
        }

        [Test]
        public void The_macro_cave_returns_to_its_restore_code()
        {
            byte[] code = caves.MacroFastCode(17, 0);
            int pop = code.Length - 13;   // pop [Tab+4] ; pop [Tab] ; ret

            Assert.That(Bt(code, pop), Is.EqualTo(0x8F), "first pop opcode");
            Assert.That(Dw(code, 2), Is.EqualTo(cst.EMACROTAB), "saves the table");
            Assert.That(Dw(code, 8), Is.EqualTo(cst.EMACROTAB + 4), "saves the index");
            Assert.That(Dw(code, 33), Is.EqualTo(CaveBase + 0x20 + (uint)pop), "push below -> first pop");
            Assert.That(Dw(code, 38), Is.EqualTo(cst.EMACROADDR), "func");
            Assert.That(Dw(code, 18), Is.EqualTo(CaveBase + 0x70), "the table points at the one entry at +$70");
            Assert.That(code.Length, Is.LessThanOrEqualTo(0x70 - 0x20), "code stays clear of the table at +$70");
        }

        [Test]
        public void The_message_cave_jumps_and_calls_land_correctly()
        {
            foreach (bool gate in new[] { false, true })
            {
                byte[] code = caves.NewMessageObject(0, 3, 0x44C, CaveBase + 0x70, gate);

                Assert.That(Bt(code, code.Length - 1), Is.EqualTo(0xC3), "ends in ret");
                Assert.That(code.Length, Is.LessThanOrEqualTo(0x70 - 0x20), "the text at +$70 stays clear of the code");

                int p = Pos(Bytes(0x85, 0xC0, 0x74), code);   // test eax,eax ; je END
                Assert.That(p, Is.GreaterThanOrEqualTo(0), "je after the allocation");
                Assert.That(Rel8(code, p + 3), Is.EqualTo(code.Length - 1), "allocation failure -> final ret");
                Assert.That(CallTarget(code, code.Length - 6), Is.EqualTo(cst.ESYSMSGADDR), "last call is the constructor");
                Assert.That(Bt(code, code.Length - 8), Is.EqualTo(0x8B), "mov ecx, eax before it");
                Assert.That(CallTarget(code, p - 8), Is.EqualTo(cst.ENEWOBJ), "operator new");

                if (gate)
                {
                    Assert.That(Bt(code, 0), Is.EqualTo(0x83), "gate: cmp opcode");
                    Assert.That(Bt(code, 1), Is.EqualTo(0x3D), "gate: cmp modrm");
                    Assert.That(Dw(code, 2), Is.EqualTo(cst.EMSGGATE), "gate dword");
                    Assert.That(Bt(code, 7), Is.EqualTo(0x74), "gate: je");
                    Assert.That(Rel8(code, 8), Is.EqualTo(code.Length - 1), "gate closed -> final ret");
                }
                else
                {
                    Assert.That(Bt(code, 0), Is.EqualTo(0x68), "no gate: starts with push 1800h");
                }
            }
        }

        [Test]
        public void The_fast_blockinfo_cave_fits_before_its_data()
        {
            byte[] code = caves.BlockInfoFastCode(2563, 490, 7, 3, 3);   // throws if the code would overrun

            Assert.That(code.Length, Is.EqualTo(0x60 + 20), "code is padded up to the data, which holds 5 dwords");
            Assert.That(Dw(code, 0x60), Is.EqualTo(2563u), "X");
            Assert.That(Dw(code, 0x64), Is.EqualTo(490u), "Y");
            Assert.That(Dw(code, 0x68), Is.EqualTo(3u), "W");
            Assert.That(Dw(code, 1), Is.EqualTo(CaveBase + 0xFE + 2 * 3 * 3), "mov edx, row pointer");
            Assert.That(Dw(code, 15), Is.EqualTo(CaveBase + 0x80 + 8), "loop2 reads W where the data keeps it");

            int ende = Rel8(code, 12);   // js ende
            Assert.That(Bt(code, ende), Is.EqualTo(0xC3), "js ende lands on the ret");
            Assert.That(Rel8(code, 21), Is.EqualTo(10), "inner js goes back to loop1");
            Assert.That(Rel8(code, ende - 1), Is.EqualTo(19), "closing jmp goes back to loop2");
            Assert.That(Bt(code, ende - 2), Is.EqualTo(0xEB), "the jmp opcode");

            int weit = Pos(Bytes(0x83, 0xC4, 0x10), code);   // add esp, 10h
            Assert.That(weit, Is.GreaterThanOrEqualTo(0), "the caller pops four arguments");
            int pushFunc = Pos(Bytes(0x68, (byte)(cst.BLOCKINFO & 0xFF), (byte)(cst.BLOCKINFO >> 8),
                (byte)(cst.BLOCKINFO >> 16), (byte)(cst.BLOCKINFO >> 24), 0xC3), code);
            Assert.That(pushFunc, Is.GreaterThanOrEqualTo(0), "push func; ret");
            Assert.That(Dw(code, pushFunc - 4), Is.EqualTo(CaveBase + 0x20 + (uint)weit), "the call returns to the cleanup");
        }

        /// <summary>
        /// The fixed-base clients' BlockInfo: six cdecl arguments, the sixth the address of a byte
        /// the client writes. The original pushed five, and client.exe 7.0.117.1 wrote through the
        /// row counter pushad had saved.
        /// </summary>
        [Test]
        public void The_cdecl_blockinfo_cave_passes_the_sixth_argument()
        {
            byte[] code = caves.BlockInfoCode(2563, 490, 7, 3, 3);

            Assert.That(code.Length, Is.EqualTo(0x60 + 20), "code is padded up to the data, which holds 5 dwords");
            Assert.That(Dw(code, 0x60), Is.EqualTo(2563u), "X");
            Assert.That(Dw(code, 0x64), Is.EqualTo(490u), "Y");
            Assert.That(Dw(code, 0x68), Is.EqualTo(3u), "W");
            Assert.That(Dw(code, 1), Is.EqualTo(CaveBase + 0xFE + 2 * 3 * 3), "mov edx, row pointer");
            Assert.That(Dw(code, 15), Is.EqualTo(CaveBase + 0x80 + 8), "loop2 reads W where the data keeps it");

            int p = Pos(Bytes(0x60, 0x68), code);   // pushad; push @flag
            Assert.That(p, Is.GreaterThanOrEqualTo(0), "pushad, then a push");
            Assert.That(Dw(code, p + 2), Is.EqualTo(CaveBase + 0x80 + 0x10), "the sixth argument: the flag dword");
            Assert.That(Dw(code, p + 7), Is.EqualTo(CaveBase + 0x80 + 0x0C), "the fifth: T");
            Assert.That(Bt(code, p + 11) | Bt(code, p + 12) << 8, Is.EqualTo(0x006A), "the fourth: direction 0");
            Assert.That(Dw(code, p + 14), Is.EqualTo(7u), "the third: Z");

            int ende = Rel8(code, 12);
            Assert.That(Bt(code, ende), Is.EqualTo(0xC3), "js ende lands on the ret");
            Assert.That(Rel8(code, 21), Is.EqualTo(10), "inner js goes back to loop1");
            Assert.That(Rel8(code, ende - 1), Is.EqualTo(19), "closing jmp goes back to loop2");
            Assert.That(Bt(code, ende - 2), Is.EqualTo(0xEB), "the jmp opcode");

            int weit = Pos(Bytes(0x83, 0xC4, 0x18), code);   // add esp, 18h: six arguments
            Assert.That(weit, Is.GreaterThanOrEqualTo(0), "the caller pops six arguments");
            Assert.That(Pos(Bytes(0x83, 0xC4, 0x14), code), Is.EqualTo(-1), "not five");

            int pushFunc = Pos(Bytes(0x68, (byte)(cst.BLOCKINFO & 0xFF), (byte)(cst.BLOCKINFO >> 8),
                (byte)(cst.BLOCKINFO >> 16), (byte)(cst.BLOCKINFO >> 24), 0xC3), code);
            Assert.That(Dw(code, pushFunc - 4), Is.EqualTo(CaveBase + 0x20 + (uint)weit), "the call returns to the cleanup");
        }

        /// <summary>
        /// StepInfo's loop, in both conventions: one call per 16-byte entry at BaseAddr+$100,
        /// X/Y/Z/Dir read from the entry, the new height written over its Z and the sixth
        /// argument's byte into its Dir, then the done dword set before the final ret.
        /// </summary>
        [Test]
        public void The_stepinfo_cave_calls_each_entry()
        {
            foreach (bool fast in new[] { false, true })
            {
                string name = fast ? "fast: " : "cdecl: ";
                byte[] code = caves.StepInfoCode(3, fast);

                Assert.That(Bt(code, 0), Is.EqualTo(0xBE), name + "mov esi, the entries");
                Assert.That(Dw(code, 1), Is.EqualTo(CaveBase + 0x100), name + "the entries at BaseAddr+$100");
                Assert.That(Bt(code, 5), Is.EqualTo(0xBF), name + "mov edi, N");
                Assert.That(Dw(code, 6), Is.EqualTo(3u), name + "N");
                Assert.That(Bt(code, 10), Is.EqualTo(0x4F), name + "loop: dec edi");

                Assert.That(
                    Pos(Bytes(
                        0x60, 0x8D, 0x46, 0x0D, 0x50, 0x8D, 0x46, 0x08, 0x50,
                        0xFF, 0x76, 0x0C, 0xFF, 0x76, 0x08), code),
                    Is.EqualTo(13),
                    name + "pushad; @byte; @newZ; Dir; Z");

                if (fast)
                {
                    Assert.That(Pos(Bytes(0x8B, 0x0E, 0x8B, 0x56, 0x04), code), Is.GreaterThanOrEqualTo(0), name + "X in ecx, Y in edx");
                }
                else
                {
                    Assert.That(Pos(Bytes(0xFF, 0x76, 0x04, 0xFF, 0x36), code), Is.GreaterThanOrEqualTo(0), name + "Y, then X, on the stack");
                }

                int p = Pos(Bytes(0x68, (byte)(cst.BLOCKINFO & 0xFF), (byte)(cst.BLOCKINFO >> 8),
                    (byte)(cst.BLOCKINFO >> 16), (byte)(cst.BLOCKINFO >> 24), 0xC3), code);
                Assert.That(p, Is.GreaterThanOrEqualTo(0), name + "push func; ret");

                int w = p + 6;   // weiter
                Assert.That(Dw(code, p - 4), Is.EqualTo(CaveBase + 0x20 + (uint)w), name + "the call returns right after the ret");
                Assert.That(Bt(code, w) << 8 | Bt(code, w + 1), Is.EqualTo(0x83C4), name + "add esp");
                Assert.That(Bt(code, w + 2), Is.EqualTo((byte)(fast ? 0x10 : 0x18)), name + "stack arguments");
                Assert.That(Bt(code, w + 3), Is.EqualTo(0x61), name + "popad");
                Assert.That(
                    Bt(code, w + 4) << 16 | Bt(code, w + 5) << 8 | Bt(code, w + 6),
                    Is.EqualTo(0x83C610),
                    name + "add esi, 10h");
                Assert.That(Rel8(code, w + 8), Is.EqualTo(10), name + "jmp back to the loop");

                int ende = Rel8(code, 12);
                Assert.That(Bt(code, ende), Is.EqualTo(0xC7), name + "js ende lands on the done store");
                Assert.That(Bt(code, ende + 1), Is.EqualTo(0x05), name + "mov dword [disp32], imm32");
                Assert.That(Dw(code, ende + 2), Is.EqualTo(CaveBase + 0xF0), name + "the done dword at BaseAddr+$F0");
                Assert.That(Dw(code, ende + 6), Is.EqualTo(1u), name + "set to 1");
                Assert.That(ende + 10, Is.EqualTo(code.Length - 1), name + "then ret, the last byte");
                Assert.That(Bt(code, code.Length - 1), Is.EqualTo(0xC3), name + "ret");

                code = caves.StepInfoCode(128, fast);
                Assert.That(code.Length, Is.LessThanOrEqualTo(0xF0 - 0x20), name + "the code ends before the done dword");
                int entriesEnd = CodeCaves.StepInfoData + 16 * 128;
                Assert.That(entriesEnd, Is.LessThanOrEqualTo(0x900), name + "128 entries end by BaseAddr+$900");
            }
        }

        [Test]
        public void The_property_cave_branches_to_the_request()
        {
            byte[] first = caves.PropFastCode(0x40000003, true);
            byte[] later = caves.PropFastCode(0x40000003, false);

            Assert.That(CallTarget(first, 5), Is.EqualTo(cst.EITEMCHECKADDR), "HaveProperties");
            Assert.That(first.Length, Is.LessThanOrEqualTo(0xA0 - 0x20), "the strings at +$A0 stay clear of the code");

            int p = Pos(Bytes(0x84, 0xC0, 0x74), first);   // test al,al ; jz REQUEST
            Assert.That(p, Is.GreaterThanOrEqualTo(0), "jz present");

            int request = Rel8(first, p + 3);
            Assert.That(Bt(first, request), Is.EqualTo(0xB9), "first pass: REQUEST starts with mov ecx");
            Assert.That(CallTarget(first, request + 5), Is.EqualTo(cst.EITEMREQADDR), "first pass: then the request call");
            Assert.That(Bt(first, first.Length - 1), Is.EqualTo(0xC3), "first pass: then ret");
            Assert.That(Bt(first, request - 1), Is.EqualTo(0xC3), "the code before REQUEST ends in ret");

            p = Pos(Bytes(0x84, 0xC0, 0x74), later);
            Assert.That(Rel8(later, p + 3), Is.EqualTo(later.Length - 1), "later passes: REQUEST is just the ret");
            Assert.That(Bt(later, later.Length - 1), Is.EqualTo(0xC3), "...which is a ret");
        }

        [Test]
        public void The_pathfind_cave_lays_out_its_fake_tile()
        {
            byte[] prologue = new byte[cst.BPATHPROLOGUE];
            byte[] code = caves.PathfindFastCode(2569, 510, 7, prologue);

            uint below = Dw(code, 5);
            Assert.That(Bt(code, 0), Is.EqualTo(0x6A), "two zero arguments first");
            Assert.That(Bt(code, (int)(below - (CaveBase + 0x20))), Is.EqualTo(0xC3), "below is the final ret");
            Assert.That((int)(below - (CaveBase + 0x20)), Is.EqualTo(code.Length - 6 - 1), "...the last code byte, before the tile");
            Assert.That(Bt(code, 9 + prologue.Length), Is.EqualTo(0xB8), "mov eax opcode after the prologue");
            Assert.That(Dw(code, 9 + prologue.Length + 1), Is.EqualTo(below + 1 - cst.BPOS), "fake tile keeps X at +BPOS");
            Assert.That(Dw(code, 9 + prologue.Length + 6), Is.EqualTo(cst.EPATHFINDMID), "mid entry");
            Assert.That(Bt(code, code.Length - 6) | Bt(code, code.Length - 5) << 8, Is.EqualTo(2569), "X");
            Assert.That(Bt(code, code.Length - 4) | Bt(code, code.Length - 3) << 8, Is.EqualTo(510), "Y");
            Assert.That(Bt(code, code.Length - 2) | Bt(code, code.Length - 1) << 8, Is.EqualTo(7), "Z");
        }

        [Test]
        public void A_relative_call_points_at_its_target()
        {
            byte[] call = CodeCaves.CallRel(0x00401000, 0x00402000);

            Assert.That(call.Length, Is.EqualTo(5));
            Assert.That(call[0], Is.EqualTo(0xE8));
            Assert.That(
                (uint)(0x00402000 + 5 + (int)(call[1] | call[2] << 8 | call[3] << 16 | call[4] << 24)),
                Is.EqualTo(0x00401000u));
        }
    }
}
