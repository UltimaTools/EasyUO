// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using EasyUO.Common.Text;

namespace EasyUO.Engine.World
{
    /// <summary>
    /// Port of <c>uo/uopfile.pas</c>: reads the MythicPackage (<c>.uop</c>) container that EA
    /// started using around 2014 for files that used to ship as loose <c>.mul</c> files, and
    /// rebuilds the classic byte stream the <c>.mul</c> reader expects.
    ///
    /// This is a port addition, not part of the original Delphi 7 program; it exists because a
    /// current "Ultima Online Classic" install ships <c>map0LegacyMUL.uop</c> and no
    /// <c>map0.mul</c> at all. <see cref="TileData"/> prefers the loose file and only falls back
    /// here, so an install that still has the classic files behaves exactly as it always did.
    ///
    /// The reconstruction is not guesswork: the packer chopped the original flat file into
    /// entries named <c>build/map0legacymul/NNNNNNNN.dat</c> (eight digits, from zero), so
    /// concatenating them in index order yields the same bytes the <c>.mul</c> file held. That is
    /// why the result can be dropped in wherever a <see cref="FileStream"/> on the classic file
    /// would have gone.
    ///
    /// <see cref="LoadAsStream"/> answers <c>null</c> -- never throws -- for a missing or
    /// malformed container, or one with no entries under the requested prefix: the caller decides
    /// what "this facet's data is not installed" means, matching the Pascal's file-existence-gated
    /// "leave the slot nil" pattern. It does throw for data it cannot honestly interpret (a
    /// compression flag it does not implement, or a decompression that fails), because that is a
    /// real install problem worth surfacing, not something to paper over.
    /// </summary>
    public static class UopFile
    {
        /// <summary>24 bytes of header, as <c>LoadUopAsStream</c> read them.</summary>
        private const int HeaderLength = 24;

        /// <summary>The only combination the packer's header magic accepts: <c>'MYP'#$00</c>.</summary>
        private static readonly byte[] Magic = { (byte)'M', (byte)'Y', (byte)'P', 0 };

        /// <summary>The two flags the format uses: 0 stores the bytes as they are, 1 zlib-deflates them.</summary>
        private const ushort CompressionStored = 0;
        private const ushort CompressionZlib = 1;

        /// <summary>One entry of a block table, with the per-entry checksum field dropped.</summary>
        private struct Entry
        {
            public long DataOffset;
            public uint HeaderLength;
            public uint CompressedSize;
            public uint DecompressedSize;
            public ulong Hash;
            public ushort CompressionFlag;
        }

        /// <summary>
        /// The classic <c>.mul</c> byte stream rebuilt from <paramref name="uopPath"/>, positioned
        /// at its start, or <c>null</c> when there is nothing to rebuild (see the class comment).
        /// </summary>
        /// <param name="uopPath">the container, e.g. <c>...\map0LegacyMUL.uop</c></param>
        /// <param name="entryPrefix">the synthetic path prefix, e.g. <c>build/map0legacymul/</c></param>
        public static MemoryStream LoadAsStream(string uopPath, string entryPrefix)
        {
            if (!File.Exists(uopPath))
            {
                return null;
            }

            using (FileStream file = new FileStream(
                uopPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (BinaryReader reader = new BinaryReader(file, Encoding.ASCII))
            {
                if (file.Length < HeaderLength)
                {
                    return null;
                }

                byte[] magic = reader.ReadBytes(Magic.Length);
                if (magic.Length != Magic.Length)
                {
                    return null;
                }

                for (int i = 0; i < Magic.Length; i++)
                {
                    if (magic[i] != Magic[i])
                    {
                        return null;
                    }
                }

                reader.ReadUInt32();                    // format version
                reader.ReadUInt32();                    // build signature / timestamp
                long tableOffset = reader.ReadInt64();  // first block-entry table
                reader.ReadUInt32();                    // entries per block
                reader.ReadUInt32();                    // total file count

                List<Entry> entries = ReadEntries(reader, tableOffset);
                MemoryStream result = BuildStream(file, entries, entryPrefix);

                if (result != null)
                {
                    result.Position = 0;
                }

                return result;
            }
        }

        /// <summary>
        /// Walks the block chain and collects every entry whose <c>DataOffset</c> is set. A zero
        /// offset marks an unused or removed slot, which every MythicPackage reader skips the same
        /// way.
        /// </summary>
        private static List<Entry> ReadEntries(BinaryReader reader, long tableOffset)
        {
            List<Entry> entries = new List<Entry>();

            while (tableOffset != 0)
            {
                reader.BaseStream.Seek(tableOffset, SeekOrigin.Begin);

                uint entryCount = reader.ReadUInt32();
                long nextBlock = reader.ReadInt64();

                for (uint i = 0; i < entryCount; i++)
                {
                    Entry entry = new Entry();
                    entry.DataOffset = reader.ReadInt64();
                    entry.HeaderLength = reader.ReadUInt32();
                    entry.CompressedSize = reader.ReadUInt32();
                    entry.DecompressedSize = reader.ReadUInt32();
                    entry.Hash = reader.ReadUInt64();
                    reader.ReadUInt32();                // per-entry data checksum
                    entry.CompressionFlag = reader.ReadUInt16();

                    if (entry.DataOffset != 0)
                    {
                        entries.Add(entry);
                    }
                }

                tableOffset = nextBlock;
            }

            return entries;
        }

        /// <summary>
        /// Looks the entries up by the hash of <c>&lt;prefix&gt;00000000.dat</c>,
        /// <c>...00000001.dat</c>, and so on, appending each one until a name is not found. The
        /// sequential stop is what makes the concatenation a faithful reconstruction rather than a
        /// best-effort scan: the packer numbered the pieces in file order.
        /// </summary>
        private static MemoryStream BuildStream(FileStream file, List<Entry> entries, string entryPrefix)
        {
            MemoryStream result = null;

            for (int index = 0; ; index++)
            {
                string name = entryPrefix
                    + index.ToString("D8", CultureInfo.InvariantCulture)
                    + ".dat";
                ulong hash = HashName(name);

                bool found = false;
                Entry match = new Entry();
                for (int i = 0; i < entries.Count; i++)
                {
                    if (entries[i].Hash == hash)
                    {
                        found = true;
                        match = entries[i];
                        break;
                    }
                }

                if (!found)
                {
                    return result;
                }

                if (result == null)
                {
                    result = new MemoryStream();
                }

                AppendEntry(file, match, result);
            }
        }

        /// <summary>Copies one entry's decompressed bytes onto the end of <paramref name="output"/>.</summary>
        private static void AppendEntry(FileStream file, Entry entry, MemoryStream output)
        {
            file.Seek(entry.DataOffset + entry.HeaderLength, SeekOrigin.Begin);

            switch (entry.CompressionFlag)
            {
                case CompressionStored:
                    CopyExactly(file, output, entry.CompressedSize);
                    break;

                case CompressionZlib:
                    using (MemoryStream compressed = new MemoryStream())
                    {
                        CopyExactly(file, compressed, entry.CompressedSize);
                        compressed.Position = 0;

                        using (ZLibStream decompressor = new ZLibStream(compressed, CompressionMode.Decompress))
                        {
                            CopyExactly(decompressor, output, entry.DecompressedSize);
                        }
                    }

                    break;

                default:
                    throw new InvalidDataException(
                        "LoadUopAsStream(" + file.Name + "): entry has an unsupported CompressionFlag ("
                        + entry.CompressionFlag + ") -- only 0 (stored) and 1 (zlib) are implemented");
            }
        }

        /// <summary>
        /// <c>TStream.CopyFrom(src, count)</c>: exactly <paramref name="count"/> bytes, or a raise.
        /// A short read is a truncated container, and silently accepting it would hand
        /// <see cref="TileData"/> a stream shorter than its own index files claim.
        /// </summary>
        private static void CopyExactly(Stream source, Stream destination, long count)
        {
            byte[] buffer = new byte[81920];
            long remaining = count;

            while (remaining > 0)
            {
                int wanted = remaining > buffer.Length ? buffer.Length : (int)remaining;
                int read = source.Read(buffer, 0, wanted);
                if (read <= 0)
                {
                    throw new EndOfStreamException(
                        "UOP entry is shorter than its own recorded size: " + count + " bytes expected");
                }

                destination.Write(buffer, 0, read);
                remaining -= read;
            }
        }

        /// <summary>
        /// The 64-bit lookup key for an entry name:
        /// <c>(PB &lt;&lt; 32) or PC</c> from <see cref="HashLittle2"/> with both seeds zero.
        /// </summary>
        internal static ulong HashName(string name)
        {
            uint pc = 0;
            uint pb = 0;

            // The names are ASCII, one byte per char; the hash is over the bytes, not the chars.
            HashLittle2(Latin1.ToBytes(name), ref pc, ref pb);

            return ((ulong)pb << 32) | pc;
        }

        /// <summary>
        /// Bob Jenkins' public-domain <c>hashlittle2</c> from lookup3.c -- the hash MythicPackage
        /// uses to look an entry up by its synthetic internal path name.
        ///
        /// <paramref name="pc"/> and <paramref name="pb"/> are the two seeds on the way in and the
        /// two halves of the result on the way out, exactly like the C reference's in/out pointers.
        /// The Pascal port was validated against 113 of 113 entries of a real
        /// <c>map0LegacyMUL.uop</c>, so a single wrong bit anywhere in the mixing would have shown
        /// up as zero matches rather than as approximate ones.
        /// </summary>
        internal static void HashLittle2(byte[] data, ref uint pc, ref uint pb)
        {
            uint a = 0xDEADBEEF + (uint)data.Length + pc;
            uint b = a;
            uint c = a + pb;

            int position = 0;
            int length = data.Length;

            while (length > 12)
            {
                a += data[position]
                    + ((uint)data[position + 1] << 8)
                    + ((uint)data[position + 2] << 16)
                    + ((uint)data[position + 3] << 24);
                b += data[position + 4]
                    + ((uint)data[position + 5] << 8)
                    + ((uint)data[position + 6] << 16)
                    + ((uint)data[position + 7] << 24);
                c += data[position + 8]
                    + ((uint)data[position + 9] << 8)
                    + ((uint)data[position + 10] << 16)
                    + ((uint)data[position + 11] << 24);

                a -= c;  a ^= Rotate(c, 4);   c += b;
                b -= a;  b ^= Rotate(a, 6);   a += c;
                c -= b;  c ^= Rotate(b, 8);   b += a;
                a -= c;  a ^= Rotate(c, 16);  c += b;
                b -= a;  b ^= Rotate(a, 19);  a += c;
                c -= b;  c ^= Rotate(b, 4);   b += a;

                length -= 12;
                position += 12;
            }

            if (length == 0)
            {
                pc = c;
                pb = b;
                return;
            }

            byte[] tail = new byte[12];
            Array.Copy(data, position, tail, 0, length);

            if (length >= 12) { c += (uint)tail[11] << 24; }
            if (length >= 11) { c += (uint)tail[10] << 16; }
            if (length >= 10) { c += (uint)tail[9] << 8; }
            if (length >= 9) { c += tail[8]; }
            if (length >= 8) { b += (uint)tail[7] << 24; }
            if (length >= 7) { b += (uint)tail[6] << 16; }
            if (length >= 6) { b += (uint)tail[5] << 8; }
            if (length >= 5) { b += tail[4]; }
            if (length >= 4) { a += (uint)tail[3] << 24; }
            if (length >= 3) { a += (uint)tail[2] << 16; }
            if (length >= 2) { a += (uint)tail[1] << 8; }
            a += tail[0];

            c ^= b;  c -= Rotate(b, 14);
            a ^= c;  a -= Rotate(c, 11);
            b ^= a;  b -= Rotate(a, 25);
            c ^= b;  c -= Rotate(b, 16);
            a ^= c;  a -= Rotate(c, 4);
            b ^= a;  b -= Rotate(a, 14);
            c ^= b;  c -= Rotate(b, 24);

            pc = c;
            pb = b;
        }

        /// <summary><c>(x shl k) or (x shr (32-k))</c>, with k in 1..31.</summary>
        private static uint Rotate(uint value, int bits)
        {
            return (value << bits) | (value >> (32 - bits));
        }
    }
}
