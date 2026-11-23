// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using EasyUO.Common.Interop;
using EasyUO.Common.Memory;
using EasyUO.Common.Text;
using NUnit.Framework;

namespace EasyUO.Common.Tests
{
    /// <summary>
    /// Port of tests/AccessTests.pas, plus the parts of the signature scanner that the Pascal suite
    /// covered indirectly.
    ///
    /// The scan tests deliberately use a real process handle to the test process and a real
    /// allocation, because that is the only way to exercise the read/bisect/scan path: a mocked
    /// ReadProcessMemory would prove nothing about a client whose memory ends mid-block.
    /// </summary>
    [TestFixture]
    public class AccessTests
    {
        private const uint RangeProbe = 0x10000000;   // a low address we can claim in a 64-bit process
        private const string Message = "The quick brown fox jumps over the lazy dog";

        [Test]
        public void FindPos_matches_exact_text()
        {
            Assert.That(Find(Message, "brown"), Is.EqualTo(10));
        }

        [Test]
        public void FindPos_matches_at_the_start()
        {
            Assert.That(Find(Message, "The"), Is.EqualTo(0));
        }

        [Test]
        public void FindPos_matches_at_the_end()
        {
            Assert.That(Find(Message, "dog"), Is.EqualTo(40));
        }

        [Test]
        public void FindPos_reports_not_found_as_minus_one()
        {
            Assert.That(Find(Message, "zzz"), Is.EqualTo(-1));
        }

        [Test]
        public void FindPos_treats_the_joker_as_a_wildcard()
        {
            Assert.That(Find(Message, "br?wn", (byte)'?'), Is.EqualTo(10), "? stands in for the letter o");
        }

        [Test]
        public void FindPos_resyncs_after_a_partial_match()
        {
            // "ver the" only appears starting inside "over the"; a false start earlier in the scan
            // must not desync the search.
            Assert.That(Find(Message, "ver the"), Is.EqualTo(27));
        }

        [Test]
        public void FindPos_of_a_pattern_longer_than_the_buffer_is_not_found()
        {
            Assert.That(Find("abc", "abcdef"), Is.EqualTo(-1));
        }

        [Test]
        public void FindPos_reports_the_first_of_several_matches()
        {
            Assert.That(Find("abab", "ab"), Is.EqualTo(0));
        }

        [Test]
        public void NumStr_writes_little_endian_when_asked_for_intel_order()
        {
            string text = ByteOrder.NumStr(0x12345678, 4, true);

            Assert.That(text.Length, Is.EqualTo(4));
            Assert.That((int)text[0], Is.EqualTo(0x78));
            Assert.That((int)text[1], Is.EqualTo(0x56));
            Assert.That((int)text[2], Is.EqualTo(0x34));
            Assert.That((int)text[3], Is.EqualTo(0x12));
        }

        [Test]
        public void NumStr_byte_swaps_when_not_intel_order()
        {
            string text = ByteOrder.NumStr(0x12345678, 4, false);

            Assert.That((int)text[0], Is.EqualTo(0x12));
            Assert.That((int)text[1], Is.EqualTo(0x34));
            Assert.That((int)text[2], Is.EqualTo(0x56));
            Assert.That((int)text[3], Is.EqualTo(0x78));
        }

        [Test]
        public void NumStr_of_two_bytes_keeps_the_low_half()
        {
            // The interpreter writes a 2-byte length this way, so the high half must be dropped.
            Assert.That(ByteOrder.NumStr(0x12345678, 2, true), Is.EqualTo("\u0078\u0056"));
            Assert.That(ByteOrder.NumStr(0x12345678, 2, false), Is.EqualTo("\u0056\u0078"));
        }

        [Test]
        public void SearchMem_with_an_invalid_handle_reports_not_found()
        {
            // Invalid handle must not crash, just report not-found.
            Assert.That(PeImage.SearchMem(0, "ABCD", '\u0011'), Is.EqualTo(0u));
        }

        [Test]
        public void GetImageBase_of_a_native_process_is_the_legacy_default()
        {
            // A 64-bit (non-WOW64) target has no 32-bit PEB to ask.
            using (TestProcess target = TestProcess.OpenSelf())
            {
                Assert.That(PeImage.GetImageBase(target.Handle), Is.EqualTo(PeImage.LegacyImageBase));
            }
        }

        [Test]
        public void ReadImageInfo_never_invents_an_image()
        {
            // A 64-bit host is reported at the legacy base, where there is normally nothing to
            // read; if this machine does have something mapped there, the reported values must at
            // least be consistent with what was read. Either way, no image is invented.
            using (TestProcess target = TestProcess.OpenSelf())
            {
                bool read = PeImage.ReadImageInfo(target.Handle, out PeImage.ImageInfo info);

                Assert.That(info.Base, Is.EqualTo(PeImage.LegacyImageBase));
                if (read)
                {
                    Assert.That(info.Valid, Is.True);
                    Assert.That(info.SizeOfImage, Is.GreaterThan(0u));
                }
                else
                {
                    Assert.That(info.Valid, Is.False);
                }
            }
        }

        [Test]
        public void ParseHeader_reads_the_fields_the_offset_tables_depend_on()
        {
            // A crafted header is the only way to pin the parsing: no real client is available in a
            // test run, and the offsets here (52, 80, 94 from the optional header) are exactly what
            // the updater's scans later rely on.
            byte[] header = BuildHeader(baseAddress: 0xE10000, withCodeSection: true);

            Assert.That(PeImage.ParseHeader(header, 0xE10000, out PeImage.ImageInfo info), Is.True);
            Assert.That(info.Valid, Is.True);
            Assert.That(info.TimeDateStamp, Is.EqualTo(0x5F5E1000u));
            Assert.That(info.PreferredBase, Is.EqualTo(0x00400000u));
            Assert.That(info.SizeOfImage, Is.EqualTo(0x00200000u));
            Assert.That(info.DllChars, Is.EqualTo(PeImage.DynamicBaseFlag));
            Assert.That(info.CodeStart, Is.EqualTo(0xE10000u + 0x1000u));
            Assert.That(info.CodeEnd, Is.EqualTo(0xE10000u + 0x1000u + 0x18000u));
        }

        [Test]
        public void ParseHeader_ignores_sections_that_are_not_code()
        {
            // The original selects executable sections only, so its scan window does not include
            // resources and data.
            byte[] header = BuildHeader(baseAddress: 0xE10000, withCodeSection: false);

            Assert.That(PeImage.ParseHeader(header, 0xE10000, out PeImage.ImageInfo info), Is.True);
            Assert.That(info.CodeStart, Is.EqualTo(0u));
            Assert.That(info.CodeEnd, Is.EqualTo(0u));
        }

        [Test]
        public void ParseHeader_rejects_what_is_not_a_pe_image()
        {
            byte[] header = BuildHeader(baseAddress: 0x400000, withCodeSection: true);

            header[0] = (byte)'Z';                      // not 'MZ'
            Assert.That(PeImage.ParseHeader(header, 0x400000, out _), Is.False);

            header = BuildHeader(baseAddress: 0x400000, withCodeSection: true);
            header[0x3C] = 0xFF;                        // PE offset beyond the header
            header[0x3D] = 0xFF;
            Assert.That(PeImage.ParseHeader(header, 0x400000, out _), Is.False);

            header = BuildHeader(baseAddress: 0x400000, withCodeSection: true);
            header[0x80] = 0;                           // signature no longer 'PE' 0 0
            Assert.That(PeImage.ParseHeader(header, 0x400000, out _), Is.False);

            Assert.That(PeImage.ParseHeader(new byte[8], 0x400000, out _), Is.False);
        }

        [Test]
        public void SearchMemRange_scans_only_inside_the_given_window()
        {
            using (TestProcess target = TestProcess.OpenSelf())
            using (TestAllocation allocation = TestAllocation.At(RangeProbe, 0x10000))
            {
                if (!allocation.Succeeded)
                {
                    Assert.Ignore("cannot claim a low address range in the test process");
                }

                const string Marker = "EUO-RANGE-PROBE";
                allocation.Write(0x2345, Marker);
                allocation.Write(0x9000, Marker);       // a second copy, far from the first

                Assert.That(target.Search(Marker, RangeProbe, RangeProbe + 0x8000), Is.EqualTo(RangeProbe + 0x2345),
                    "found inside the window");
                Assert.That(target.Search(Marker, RangeProbe, RangeProbe + 0x2000), Is.EqualTo(RangeProbe + 0x2345),
                    "window ends before the far copy");
                Assert.That(target.Search(Marker, RangeProbe + 0x4000, RangeProbe + 0xC000), Is.EqualTo(RangeProbe + 0x9000),
                    "window starts past the first copy");
                Assert.That(target.Search(Marker, RangeProbe + 0xA000, RangeProbe + 0xE000), Is.EqualTo(0u),
                    "window holds neither");
            }
        }

        [Test]
        public void ReadMem_reports_how_much_of_a_partly_readable_block_arrived()
        {
            using (TestProcess target = TestProcess.OpenSelf())
            using (TestAllocation allocation = TestAllocation.At(RangeProbe + 0x10000, 0x1000))
            {
                if (!allocation.Succeeded)
                {
                    Assert.Ignore("cannot claim a low address range in the test process");
                }

                allocation.Write(0xF00, "TAIL");

                // Ask for a block that starts near the end of the allocation and runs past it: the
                // bisection must shorten the request instead of failing, and the bytes that are
                // there must be the ones delivered.
                byte[] buffer = new byte[0x2000];
                bool read = ProcessMemory.ReadMem(target.Handle, allocation.Address + 0xF00, buffer);

                Assert.That(read, Is.True, "some of the block is readable");
                Assert.That(EncodingOf(buffer, 0, 4), Is.EqualTo("TAIL"));
            }
        }

        [Test]
        public void ReadMem_of_an_uncommitted_address_reports_failure_and_leaves_zeroes()
        {
            using (TestProcess target = TestProcess.OpenSelf())
            using (TestAllocation reserved = TestAllocation.ReservedAt(RangeProbe + 0x30000, 0x1000))
            {
                if (!reserved.Succeeded)
                {
                    Assert.Ignore("cannot claim a low address range in the test process");
                }

                byte[] buffer = new byte[16];
                for (int i = 0; i < buffer.Length; i++)
                {
                    buffer[i] = 0xAA;
                }

                // Reserved but not committed, so nothing is readable there. The read must fail
                // rather than crash, and the caller must see zeroes, not stale contents.
                bool read = ProcessMemory.ReadMem(target.Handle, reserved.Address, buffer);

                Assert.That(read, Is.False);
                Assert.That(buffer, Is.All.EqualTo((byte)0));
            }
        }

        [Test]
        public void WriteMem_changes_the_target_and_is_readable_back()
        {
            using (TestProcess target = TestProcess.OpenSelf())
            using (TestAllocation allocation = TestAllocation.At(RangeProbe + 0x20000, 0x1000))
            {
                if (!allocation.Succeeded)
                {
                    Assert.Ignore("cannot claim a low address range in the test process");
                }

                byte[] written = Latin1.ToBytes("patched");
                Assert.That(ProcessMemory.WriteMem(target.Handle, allocation.Address + 0x10, written), Is.True);

                byte[] read = new byte[written.Length];
                Assert.That(ProcessMemory.ReadMem(target.Handle, allocation.Address + 0x10, read), Is.True);
                Assert.That(read, Is.EqualTo(written));
            }
        }

        [Test]
        public void ReadMem_with_a_zero_length_reports_failure()
        {
            // The Pascal bisection never enters its loop and leaves Result False.
            using (TestProcess target = TestProcess.OpenSelf())
            {
                Assert.That(ProcessMemory.ReadMem(target.Handle, RangeProbe, new byte[0]), Is.False);
            }
        }

        private static int Find(string buffer, string pattern, byte joker = 0)
        {
            return BytePattern.FindPos(Latin1.ToBytes(buffer), Latin1.ToBytes(pattern), joker);
        }

        private static string EncodingOf(byte[] buffer, int offset, int count)
        {
            return Latin1.FromBytes(buffer, offset, count);
        }

        /// <summary>
        /// A minimal but well-formed PE header: 'MZ', the PE signature, the optional-header fields
        /// the offset tables read, and a section table with an optional code section.
        /// </summary>
        private static byte[] BuildHeader(uint baseAddress, bool withCodeSection)
        {
            byte[] header = new byte[0x1000];

            header[0] = (byte)'M';
            header[1] = (byte)'Z';
            PutInt(header, 0x3C, 0x80);                 // e_lfanew

            const int Pe = 0x80;
            PutInt(header, Pe, 0x00004550);             // 'PE' 0 0
            PutShort(header, Pe + 6, 2);                // NumberOfSections
            PutInt(header, Pe + 8, 0x5F5E1000);         // TimeDateStamp
            PutShort(header, Pe + 20, 0xE0);            // SizeOfOptionalHeader

            int optional = Pe + 24;
            PutInt(header, optional + 28, 0x00400000);  // ImageBase
            PutInt(header, optional + 56, 0x00200000);  // SizeOfImage
            PutShort(header, optional + 70, PeImage.DynamicBaseFlag);

            int section = optional + 0xE0;
            PutInt(header, section + 8, 0x18000);       // VirtualSize
            PutInt(header, section + 12, 0x1000);       // VirtualAddress
            PutInt(header, section + 36, withCodeSection ? 0x60000020u : 0x40000040u);

            int second = section + 40;
            PutInt(header, second + 8, 0x2000);
            PutInt(header, second + 12, 0x19000);
            PutInt(header, second + 36, 0x40000040);    // initialised data: not code

            return header;
        }

        private static void PutInt(byte[] buffer, int offset, uint value)
        {
            buffer[offset] = (byte)value;
            buffer[offset + 1] = (byte)(value >> 8);
            buffer[offset + 2] = (byte)(value >> 16);
            buffer[offset + 3] = (byte)(value >> 24);
        }

        private static void PutShort(byte[] buffer, int offset, int value)
        {
            buffer[offset] = (byte)value;
            buffer[offset + 1] = (byte)(value >> 8);
        }

        /// <summary>A handle to this process, so the scan path runs against real memory.</summary>
        private sealed class TestProcess : IDisposable
        {
            private TestProcess(uint handle)
            {
                Handle = handle;
            }

            public uint Handle { get; }

            public static TestProcess OpenSelf()
            {
                IntPtr handle = NativeMethods.OpenProcess(
                    NativeMethods.PROCESS_ALL_ACCESS, false, (uint)Environment.ProcessId);

                if (handle == IntPtr.Zero)
                {
                    Assert.Ignore("cannot open the test process");
                }

                return new TestProcess((uint)(nint)handle);
            }

            public uint Search(string pattern, uint start, uint end)
            {
                return PeImage.SearchMemRange(Handle, pattern, '\0', start, end);
            }

            public void Dispose()
            {
                NativeMethods.CloseHandle(NativeMethods.ToHandle(Handle));
            }
        }

        /// <summary>A fixed-address, page-aligned allocation we can search and patch.</summary>
        private sealed class TestAllocation : IDisposable
        {
            private TestAllocation(IntPtr pointer)
            {
                Pointer = pointer;
            }

            public IntPtr Pointer { get; }

            public uint Address
            {
                get { return (uint)(ulong)(nint)Pointer; }
            }

            public bool Succeeded
            {
                get { return Pointer != IntPtr.Zero; }
            }

            public static TestAllocation At(uint address, uint size)
            {
                IntPtr pointer = NativeMethods.VirtualAlloc(
                    NativeMethods.ToAddress(address),
                    (UIntPtr)size,
                    NativeMethods.MEM_RESERVE | NativeMethods.MEM_COMMIT,
                    NativeMethods.PAGE_READWRITE);

                return new TestAllocation(pointer);
            }

            /// <summary>Reserved but never committed: the address is real, nothing is readable there.</summary>
            public static TestAllocation ReservedAt(uint address, uint size)
            {
                IntPtr pointer = NativeMethods.VirtualAlloc(
                    NativeMethods.ToAddress(address),
                    (UIntPtr)size,
                    NativeMethods.MEM_RESERVE,
                    NativeMethods.PAGE_READWRITE);

                return new TestAllocation(pointer);
            }

            /// <summary>Writes into the allocation through this process's own memory.</summary>
            public unsafe void Write(int offset, string text)
            {
                byte[] bytes = Latin1.ToBytes(text);
                for (int i = 0; i < bytes.Length; i++)
                {
                    *((byte*)Pointer + offset + i) = bytes[i];
                }
            }

            public void Dispose()
            {
                if (Succeeded)
                {
                    NativeMethods.VirtualFree(Pointer, UIntPtr.Zero, NativeMethods.MEM_RELEASE);
                }
            }
        }
    }
}
