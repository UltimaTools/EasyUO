// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using EasyUO.Common.Memory;
using EasyUO.Common.Text;

namespace EasyUO.Common.Interop
{
    /// <summary>
    /// Port of the PE-reading half of <c>access.pas</c>: where the client's image actually sits in
    /// memory, which bytes of it are code, and how to find a signature inside that range.
    ///
    /// The Pascal port added this because the "modern" clients are not linked at the fixed
    /// <c>$400000</c> base the original code assumed: they set DYNAMIC_BASE, get relocated by the
    /// loader (to, say, <c>$E10000</c>), and are far larger than the <c>$400000</c>-<c>$650000</c>
    /// window the original scan was hard-wired to. Everything here is read through
    /// <see cref="ProcessMemory"/>, so a client that is not running simply fails to attach.
    /// </summary>
    public static class PeImage
    {
        /// <summary>The image base every fixed-base client is linked at, and the fallback.</summary>
        public const uint LegacyImageBase = 0x00400000;

        /// <summary>The scan window of the original <c>SearchMem</c>, in a pre-relocation client.</summary>
        public const uint LegacyScanStart = 0x00400000;
        public const uint LegacyScanEnd = 0x00650000;

        /// <summary>How much a scan reads per step; the granularity of a scan window.</summary>
        public const int ScanBlockSize = 0x4000;

        /// <summary><c>IMAGE_DLLCHARACTERISTICS_DYNAMIC_BASE</c>: the loader may relocate the image.</summary>
        public const ushort DynamicBaseFlag = 0x0040;

        private const int HeaderBufferSize = 0x1000;
        private const int SectionHeaderSize = 40;
        private const uint SectionCodeOrExecute = 0x00000020 | 0x20000000;

        /// <summary>Port of the Pascal <c>TImageInfo</c> record.</summary>
        public struct ImageInfo
        {
            /// <summary>Set only when the header was read and both signatures matched.</summary>
            public bool Valid;

            /// <summary>Where the executable image is actually loaded in the target process.</summary>
            public uint Base;

            /// <summary><c>OptionalHeader.ImageBase</c>; the loader rewrites this to Base when it relocates.</summary>
            public uint PreferredBase;

            public uint SizeOfImage;

            /// <summary><c>FileHeader.TimeDateStamp</c>: identifies the exact build.</summary>
            public uint TimeDateStamp;

            /// <summary><c>OptionalHeader.DllCharacteristics</c>; see <see cref="DynamicBaseFlag"/>.</summary>
            public ushort DllChars;

            /// <summary>Live address range of the executable section(s), for scanning.</summary>
            public uint CodeStart;
            public uint CodeEnd;
        }

        /// <summary>
        /// The load address of the target's main executable. A 32-bit client under WOW64 is found
        /// through its 32-bit PEB; for anything else -- including a 64-bit process, which has no
        /// 32-bit PEB to ask -- this reports <see cref="LegacyImageBase"/>.
        /// </summary>
        public static uint GetImageBase(uint handle)
        {
            const uint ProcessWow64Information = 26;

            UIntPtr peb32 = UIntPtr.Zero;
            int status = NativeMethods.NtQueryInformationProcess(
                NativeMethods.ToHandle(handle),
                ProcessWow64Information,
                out peb32,
                (uint)UIntPtr.Size,
                IntPtr.Zero);

            if (status != 0 || peb32 == UIntPtr.Zero)
            {
                return LegacyImageBase;
            }

            // PEB32.ImageBaseAddress sits at +8.
            byte[] buffer = new byte[4];
            if (!ProcessMemory.ReadMem(handle, unchecked((uint)(ulong)peb32) + 8, buffer))
            {
                return LegacyImageBase;
            }

            uint imageBase = BitConverter.ToUInt32(buffer, 0);
            return imageBase != 0 ? imageBase : LegacyImageBase;
        }

        /// <summary>
        /// Reads the target's PE header: load address, timestamp, size, DLL characteristics, and
        /// the address range of its executable sections. False when the image was not recognised.
        /// </summary>
        public static bool ReadImageInfo(uint handle, out ImageInfo info)
        {
            uint imageBase = GetImageBase(handle);

            byte[] header = new byte[HeaderBufferSize];
            if (!ProcessMemory.ReadMem(handle, imageBase, header))
            {
                info = default(ImageInfo);
                info.Base = imageBase;
                return false;
            }

            return ParseHeader(header, imageBase, out info);
        }

        /// <summary>
        /// The parsing half of <see cref="ReadImageInfo"/>, split out so it can be exercised against
        /// a crafted header instead of a live client. <paramref name="imageBase"/> is the address
        /// the header was read from, which is what the section addresses are relative to.
        /// </summary>
        public static bool ParseHeader(byte[] header, uint imageBase, out ImageInfo info)
        {
            if (header == null)
            {
                throw new ArgumentNullException(nameof(header));
            }

            info = default(ImageInfo);
            info.Base = imageBase;

            if (header.Length < 0x40 || UInt16At(header, 0) != 0x5A4D)          // 'MZ'
            {
                return false;
            }

            uint pe = UInt32At(header, 0x3C);
            if (pe > header.Length - 0x200 ||
                pe + 0x100 > header.Length ||
                UInt32At(header, (int)pe) != 0x00004550)                        // 'PE' 0 0
            {
                return false;
            }

            int peOffset = (int)pe;
            info.TimeDateStamp = UInt32At(header, peOffset + 8);
            info.PreferredBase = UInt32At(header, peOffset + 24 + 28);
            info.SizeOfImage = UInt32At(header, peOffset + 24 + 56);
            info.DllChars = UInt16At(header, peOffset + 24 + 70);

            ushort sectionCount = UInt16At(header, peOffset + 6);
            int section = peOffset + 24 + UInt16At(header, peOffset + 20);

            for (int i = 0; i < sectionCount; i++)
            {
                if ((long)section + SectionHeaderSize > header.Length)
                {
                    break;
                }

                if ((UInt32At(header, section + 36) & SectionCodeOrExecute) != 0)
                {
                    uint virtualAddress = UInt32At(header, section + 12);
                    uint virtualSize = UInt32At(header, section + 8);

                    if (info.CodeStart == 0)
                    {
                        info.CodeStart = info.Base + virtualAddress;
                    }

                    uint end = info.Base + virtualAddress + virtualSize;
                    if (end > info.CodeEnd)
                    {
                        info.CodeEnd = end;
                    }
                }

                section += SectionHeaderSize;
            }

            info.Valid = true;
            return true;
        }

        /// <summary>
        /// The original scan: the fixed <c>$400000</c>-<c>$650000</c> window, which is right only
        /// for a client linked at its preferred base. Kept because the updater and the version
        /// scanner still ask for it.
        /// </summary>
        public static uint SearchMem(uint handle, string pattern, char joker)
        {
            return SearchMemRange(handle, pattern, joker, LegacyScanStart, LegacyScanEnd);
        }

        public static uint SearchMemRange(uint handle, string pattern, char joker, uint startAddress, uint endAddress)
        {
            if (pattern == null)
            {
                throw new ArgumentNullException(nameof(pattern));
            }

            return SearchMemRange(handle, Latin1.ToBytes(pattern), (byte)joker, startAddress, endAddress);
        }

        /// <summary>
        /// Scans <c>[startAddress, endAddress]</c> for <paramref name="pattern"/>, stepping a block
        /// at a time. Returns the address of the first match, or 0.
        ///
        /// Preserved shape: each step advances by a block less the pattern length, so a match that
        /// straddles a block boundary is still found, and the window is honoured to block
        /// granularity -- a window that starts in the middle of a block still reads from its own
        /// start. A pattern longer than one block would make the original's step negative and never
        /// terminate; that is rejected here instead of hung on.
        /// </summary>
        public static uint SearchMemRange(uint handle, byte[] pattern, byte joker, uint startAddress, uint endAddress)
        {
            if (pattern == null)
            {
                throw new ArgumentNullException(nameof(pattern));
            }

            if (pattern.Length == 0)
            {
                throw new ArgumentException("an empty pattern cannot be scanned for", nameof(pattern));
            }

            if (pattern.Length > ScanBlockSize)
            {
                throw new ArgumentException(
                    "pattern is longer than one scan block (" + ScanBlockSize + " bytes)", nameof(pattern));
            }

            byte[] block = new byte[ScanBlockSize];

            // Int64 because the loop walks past the window end before it stops, and a window at the
            // top of the 32-bit space would otherwise wrap.
            long cursor = startAddress;
            int offset = -1;

            while (true)
            {
                if (!ProcessMemory.ReadMem(handle, (uint)cursor, block, 0, ScanBlockSize))
                {
                    break;
                }

                offset = BytePattern.FindPos(block, pattern, joker);
                if (offset > -1)
                {
                    break;
                }

                cursor = cursor + ScanBlockSize - pattern.Length + 1;
                if (cursor > endAddress)
                {
                    break;
                }
            }

            cursor += offset;
            return offset > -1 ? (uint)cursor : 0;
        }

        private static ushort UInt16At(byte[] buffer, int offset)
        {
            return (ushort)(buffer[offset] | (buffer[offset + 1] << 8));
        }

        private static uint UInt32At(byte[] buffer, int offset)
        {
            return (uint)(buffer[offset] |
                          (buffer[offset + 1] << 8) |
                          (buffer[offset + 2] << 16) |
                          (buffer[offset + 3] << 24));
        }
    }
}
