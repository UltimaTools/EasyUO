// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.IO;
using EasyUO.Common.Text;
using EasyUO.Engine.ClientData;

namespace EasyUO.Engine.World
{
    /// <summary>
    /// Port of <c>uo/tiles.pas</c>: reads the tile data out of a UO install's own files -- the
    /// eight-by-eight map blocks (<c>mapN.mul</c>), the statics stacked on top of them
    /// (<c>staidxN.mul</c> + <c>staticsN.mul</c>), and the shared tile properties
    /// (<c>tiledata.mul</c>) -- and answers what layer 0 or a static layer of one world tile is.
    ///
    /// Nothing here touches a running client, which is why this unit can be, and is, tested
    /// against small synthetic files instead of a live game.
    ///
    /// Two things make the code look more complicated than "read a file at an offset":
    ///
    /// - <b>The dif override files.</b> Old clients could ship per-block patches (<c>mapdifl</c> /
    ///   <c>mapdif</c>, <c>stadifl</c> / <c>stadifi</c> / <c>stadif</c>). A facet's patch set is
    ///   used only when all of its files are present; a missing or partial set simply leaves that
    ///   facet unpatched, instead of raising as the original did.
    /// - <b>Per-facet geometry.</b> Block numbering differs by facet, and Felucca/Trammel's width
    ///   comes from the size of that facet's own index file, so current 7168-wide installs are
    ///   readable; the original stopped at 6144.
    ///
    /// Both are deliberate changes made in the Pascal port, after checking the files of a current
    /// EA install, because scripts see different data with them. They are ported unchanged here.
    ///
    /// The outputs are <c>out</c> parameters because the original's were <c>var</c> parameters;
    /// when a read fails they are zero (the original left them untouched, i.e. whatever the
    /// caller's variable already held). Every caller ignores them on a <c>false</c> answer.
    /// </summary>
    public sealed class TileData : IDisposable
    {
        /// <summary>Facets this unit knows: Felucca, Trammel, Ilshenar, Malas, Tokuno, Ter Mur.</summary>
        private const int Facets = 6;

        /// <summary><c>UseEntry.start</c> marking a block with no statics at all.</summary>
        private const uint EmptyBlock = 0xFFFFFFFF;

        /// <summary>Bytes of one map-block record in <c>mapN.mul</c>: 8x8 tiles of 3 bytes.</summary>
        private const int MapBlockLength = 196;

        /// <summary>Bytes of one 8x8 block's index record in <c>staidxN.mul</c>.</summary>
        private const int BlockIndexLength = 12;

        /// <summary>Bytes of one static entry in <c>staticsN.mul</c> (the record is packed).</summary>
        private const int StaticEntryLength = 7;

        /// <summary>Unticking Ter Mur's block numbering is possible in the original only by editing a const.</summary>
        private const bool EnableTerMur = true;

        private readonly CstDb clientData;

        /// <summary>
        /// Layer 0, per facet. A <see cref="Stream"/> rather than a <see cref="FileStream"/>
        /// because a facet whose classic <c>mapN.mul</c> is missing is served from a
        /// <see cref="MemoryStream"/> built out of its <c>.uop</c> package (see
        /// <see cref="UopFile"/>); every seek and read below is the same either way.
        /// </summary>
        private readonly Stream[] map = new Stream[Facets];
        private readonly Stream[] mapDif = new Stream[Facets];

        /// <summary>The statics index and data, per facet.</summary>
        private readonly FileStream[] staidx = new FileStream[Facets];
        private readonly FileStream[] statics = new FileStream[Facets];

        /// <summary>The statics patch index and data, per facet; only opened for a complete set.</summary>
        private readonly FileStream[] stadifi = new FileStream[Facets];
        private readonly FileStream[] stadif = new FileStream[Facets];

        private readonly FileStream tiledata;

        /// <summary>The overridden block numbers of each facet's patch files, ascending.</summary>
        private readonly List<BlockRecord>[] mapDifBlocks = new List<BlockRecord>[Facets];
        private readonly List<BlockRecord>[] staDifBlocks = new List<BlockRecord>[Facets];

        private readonly bool useDifData;

        /// <summary>Tile width of facets 0 and 1, in tiles, from each facet's own <c>staidx</c> size.</summary>
        private readonly int[] width = new int[2];

        /// <summary>
        /// Opens one install's tile files. <c>staidx0.mul</c>, <c>statics0.mul</c> and
        /// <c>tiledata.mul</c> are required and raise when missing, as the original's unguarded
        /// <c>TFileStream.Create</c> calls did; every other file is optional and simply leaves its
        /// slot empty.
        /// </summary>
        /// <param name="path">the client's folder, with or without a trailing separator</param>
        /// <param name="useDif">whether block patches should be applied</param>
        /// <param name="clientData">supplies <c>F_FLAGS</c>, which says which tiledata layout is installed</param>
        public TileData(string path, bool useDif, CstDb clientData)
        {
            this.clientData = clientData;
            useDifData = useDif;

            // The original indexed p[Length(p)] and raised on an empty path; an empty path now
            // resolves to the root and fails on the first required file instead.
            if (path.Length == 0 || path[path.Length - 1] != '\\')
            {
                path += '\\';
            }

            try
            {
                OpenMapFiles(path);
                OpenStaidxFiles(path);

                width[0] = FelTramWidth(staidx[0].Length);
                width[1] = FelTramWidth(staidx[1].Length);

                OpenStaticsFiles(path);
                tiledata = OpenRead(path + "tiledata.mul");

                if (useDifData)
                {
                    ReadMapDifBlocks(path);
                    OpenMapDifFiles(path);
                    ReadStaDifBlocks(path);
                    OpenStadifiFiles(path);
                    OpenStadifFiles(path);
                }
            }
            catch
            {
                // A constructor that throws must not leave files open. The original's
                // constructor failure ran its destructor for the same reason.
                Dispose();
                throw;
            }
        }

        /// <summary>
        /// The width in tiles of Felucca/Trammel, derived from the byte size of that facet's
        /// <c>staidx</c> file: 12 bytes per 8x8 block, 512 blocks per column. Current installs
        /// answer 7168, old ones 6144. Never below 6144, so a short or truncated file keeps the
        /// bound the unit always used.
        /// </summary>
        public static int FelTramWidth(long staidxSize)
        {
            int result = (int)(staidxSize / 12 / 512) * 8;
            if (result < 6144)
            {
                result = 6144;
            }

            return result;
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Opening
        ////////////////////////////////////////////////////////////////////////////////

        /// <summary>
        /// Layer 0 of every facet: the classic <c>mapN.mul</c> when it exists, else the same map
        /// rebuilt from <c>mapNLegacyMUL.uop</c>. A facet with neither is left empty -- the
        /// original raised here for facets 0 and 1, which is why a current install (no
        /// <c>map*.mul</c> at all) could not use the <c>tile</c> command before the Pascal port
        /// taught it about <c>.uop</c>.
        ///
        /// Facet 1 (Trammel) reads its own map1 and falls back to map0 only when the install has
        /// neither form of map1; current installs ship Trammel's own map, old ones did not.
        /// </summary>
        private void OpenMapFiles(string path)
        {
            OpenMapFacet(path, 0, "map0");
            OpenMapFacet(path, 1, "map1");
            if (map[1] == null)
            {
                OpenMapFacet(path, 1, "map0");
            }

            OpenMapFacet(path, 2, "map2");
            OpenMapFacet(path, 3, "map3");
            OpenMapFacet(path, 4, "map4");
            OpenMapFacet(path, 5, "map5");
        }

        private void OpenMapFacet(string path, int facet, string baseName)
        {
            string mul = path + baseName + ".mul";
            if (File.Exists(mul))
            {
                map[facet] = OpenRead(mul);
            }
            else
            {
                map[facet] = UopFile.LoadAsStream(
                    path + baseName + "LegacyMUL.uop",
                    "build/" + Latin1.AsciiLower(baseName) + "legacymul/");
            }
        }

        /// <summary>Trammel's own statics are only usable as a pair: one indexes into the other.</summary>
        private static bool HasStatics1(string path)
        {
            return File.Exists(path + "staidx1.mul") && File.Exists(path + "statics1.mul");
        }

        private void OpenStaidxFiles(string path)
        {
            staidx[0] = OpenRead(path + "staidx0.mul");
            staidx[1] = HasStatics1(path)
                ? OpenRead(path + "staidx1.mul")
                : OpenRead(path + "staidx0.mul");

            for (int facet = 2; facet < Facets; facet++)
            {
                string file = path + "staidx" + facet + ".mul";
                if (File.Exists(file))
                {
                    staidx[facet] = OpenRead(file);
                }
            }
        }

        private void OpenStaticsFiles(string path)
        {
            statics[0] = OpenRead(path + "statics0.mul");
            statics[1] = HasStatics1(path)
                ? OpenRead(path + "statics1.mul")
                : OpenRead(path + "statics0.mul");

            for (int facet = 2; facet < Facets; facet++)
            {
                string file = path + "statics" + facet + ".mul";
                if (File.Exists(file))
                {
                    statics[facet] = OpenRead(file);
                }
            }
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Patch files
        ////////////////////////////////////////////////////////////////////////////////

        /// <summary>A facet's map patches are used only when both the list and the data exist.</summary>
        private static bool HasMapDif(string path, int facet)
        {
            return File.Exists(path + "mapdifl" + facet + ".mul")
                && File.Exists(path + "mapdif" + facet + ".mul");
        }

        /// <summary>
        /// A facet's static patches need all three files: the block list, the index, and the data.
        /// Partial sets are ignored; the original opened them unconditionally and raised, or read
        /// a nil stream at the first patched block.
        /// </summary>
        private static bool HasStadif(string path, int facet)
        {
            return File.Exists(path + "stadifl" + facet + ".mul")
                && File.Exists(path + "stadifi" + facet + ".mul")
                && File.Exists(path + "stadif" + facet + ".mul");
        }

        private void ReadMapDifBlocks(string path)
        {
            for (int facet = 0; facet < Facets; facet++)
            {
                if (HasMapDif(path, facet))
                {
                    mapDifBlocks[facet] = LoadBlockList(path + "mapdifl" + facet + ".mul");
                }
            }
        }

        private void ReadStaDifBlocks(string path)
        {
            for (int facet = 0; facet < Facets; facet++)
            {
                if (HasStadif(path, facet))
                {
                    staDifBlocks[facet] = LoadBlockList(path + "stadifl" + facet + ".mul");
                }
            }
        }

        private void OpenMapDifFiles(string path)
        {
            for (int facet = 0; facet < Facets; facet++)
            {
                if (HasMapDif(path, facet))
                {
                    mapDif[facet] = OpenRead(path + "mapdif" + facet + ".mul");
                }
            }
        }

        private void OpenStadifiFiles(string path)
        {
            for (int facet = 0; facet < Facets; facet++)
            {
                if (HasStadif(path, facet))
                {
                    stadifi[facet] = OpenRead(path + "stadifi" + facet + ".mul");
                }
            }
        }

        private void OpenStadifFiles(string path)
        {
            for (int facet = 0; facet < Facets; facet++)
            {
                if (HasStadif(path, facet))
                {
                    stadif[facet] = OpenRead(path + "stadif" + facet + ".mul");
                }
            }
        }

        /// <summary>
        /// A <c>*difl.mul</c> block list: one 32-bit block number per record. The list is kept in
        /// ascending order, so the lookup is a binary search, and each record remembers its slot
        /// in the list because that slot addresses the matching entry of the index/data file.
        /// </summary>
        private static List<BlockRecord> LoadBlockList(string fileName)
        {
            byte[] bytes = File.ReadAllBytes(fileName);
            List<BlockRecord> list = new List<BlockRecord>(bytes.Length / 4);

            for (int i = 0; i < bytes.Length / 4; i++)
            {
                uint blockNumber = BitConverter.ToUInt32(bytes, i * 4);
                int position;
                if (FindBlock(list, blockNumber, out position))
                {
                    BlockRecord existing = list[position];
                    existing.Offset = (uint)i;
                    list[position] = existing;
                }
                else
                {
                    BlockRecord added = new BlockRecord();
                    added.Offset = (uint)i;
                    added.BlockNumber = blockNumber;
                    list.Insert(position, added);
                }
            }

            return list;
        }

        /// <summary>
        /// The original's <c>Find</c>: a binary search over the ascending block numbers that lands
        /// on the first record whose number is not below <paramref name="value"/> -- the position
        /// to insert at when there is no exact match -- and reports whether it is an exact match.
        ///
        /// The comparison is the difference as an <c>int</c>, reproducing the Pascal's
        /// <c>Cardinal - Cardinal</c> bit pattern read back as a signed <c>Integer</c>.
        /// </summary>
        private static bool FindBlock(List<BlockRecord> list, uint value, out int position)
        {
            bool found = false;
            int low = 0;
            int high = list.Count - 1;

            while (low <= high)
            {
                int middle = (low + high) >> 1;
                int compare = unchecked((int)(list[middle].BlockNumber - value));
                if (compare < 0)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle - 1;
                    if (compare == 0)
                    {
                        found = true;
                        low = middle;
                    }
                }
            }

            position = low;
            return found;
        }

        /// <summary>
        /// Whether <paramref name="blockNumber"/> is patched by <paramref name="list"/>, and if so
        /// which entry of the patch data holds it.
        /// </summary>
        private static bool BlockOverride(List<BlockRecord> list, uint blockNumber, out uint position)
        {
            position = 0;

            // The original returned early for a nil list. It had no guard for an existing but
            // empty one -- LoadList on a zero-record file -- and would have dereferenced index -1
            // there; an empty patch list simply patches nothing.
            if (list == null || list.Count == 0)
            {
                return false;
            }

            if (blockNumber > list[list.Count - 1].BlockNumber || blockNumber < list[0].BlockNumber)
            {
                return false;
            }

            int index;
            bool found = FindBlock(list, blockNumber, out index);
            if (!found || index >= list.Count)
            {
                return false;
            }

            position = list[index].Offset;
            return true;
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Queries
        ////////////////////////////////////////////////////////////////////////////////

        /// <summary>
        /// The number of static layers on a tile; layer 0 (the map tile) is not counted, which is
        /// why scripts add one when they want a layer count. False only when the coordinate is
        /// outside that facet's map; a tile with no statics answers true with a count of 0.
        /// </summary>
        public bool GetLayerCount(ushort x, ushort y, byte facet, out byte tileCount)
        {
            tileCount = 0;

            uint blockNumber;
            if (!GetBlockNumber(x, y, facet, out blockNumber))
            {
                return false;
            }

            ushort localX = (ushort)(x % 8);
            ushort localY = (ushort)(y % 8);

            uint difPosition;
            if (useDifData && BlockOverride(staDifBlocks[facet], blockNumber, out difPosition))
            {
                stadifi[facet].Seek(difPosition * BlockIndexLength, SeekOrigin.Begin);
                return CountLayers(stadifi[facet], stadif[facet], localX, localY, ref tileCount);
            }

            if (staidx[facet] == null || statics[facet] == null)
            {
                // A facet whose base files are not installed. The original dereferenced nil here;
                // answering "no such tile" is the only useful reading of the same situation.
                return false;
            }

            staidx[facet].Seek(blockNumber * BlockIndexLength, SeekOrigin.Begin);
            return CountLayers(staidx[facet], statics[facet], localX, localY, ref tileCount);
        }

        /// <summary>
        /// One tile: its tile type, altitude and properties. <paramref name="layer"/> is 0 for the
        /// map tile itself and 1..n for the statics stacked on it, in file order.
        /// </summary>
        public bool GetTileData(
            ushort x,
            ushort y,
            byte facet,
            byte layer,
            out ushort tileType,
            out sbyte tileZ,
            out string tileName,
            out uint tileFlags)
        {
            uint landDataSize = 26 + 4 * (clientData.FFLAGS & 1);
            uint tileDataSize = 37 + 4 * (clientData.FFLAGS & 1);

            tileType = 0;
            tileZ = 0;
            tileName = string.Empty;
            tileFlags = 0;

            uint blockNumber;
            if (!GetBlockNumber(x, y, facet, out blockNumber))
            {
                return false;
            }

            ushort localX = (ushort)(x % 8);
            ushort localY = (ushort)(y % 8);
            bool result;

            if (layer > 0)
            {
                uint difPosition;
                if (useDifData && BlockOverride(staDifBlocks[facet], blockNumber, out difPosition))
                {
                    stadifi[facet].Seek(difPosition * BlockIndexLength, SeekOrigin.Begin);
                    result = FromStatics(
                        stadifi[facet], stadif[facet], localX, localY, layer, ref tileType, ref tileZ);
                }
                else
                {
                    if (staidx[facet] == null || statics[facet] == null)
                    {
                        return false;
                    }

                    staidx[facet].Seek(blockNumber * BlockIndexLength, SeekOrigin.Begin);
                    result = FromStatics(
                        staidx[facet], statics[facet], localX, localY, layer, ref tileType, ref tileZ);
                }

                // Static properties live in the second half of tiledata.mul, behind the land
                // half and its per-group headers.
                tiledata.Seek(
                    512 * (4 + 32 * landDataSize) + 4 * (1 + tileType / 32) + tileType * tileDataSize,
                    SeekOrigin.Begin);
                tileFlags = ReadTileFlags(tiledata);
                tileName = ReadTileName(tiledata, tileDataSize);
            }
            else
            {
                uint difPosition;
                if (useDifData && BlockOverride(mapDifBlocks[facet], blockNumber, out difPosition))
                {
                    mapDif[facet].Seek(
                        4 + difPosition * MapBlockLength + localY * 24 + localX * 3,
                        SeekOrigin.Begin);
                    result = FromMap(mapDif[facet], ref tileType, ref tileZ);
                }
                else
                {
                    if (map[facet] == null)
                    {
                        // No classic file and no .uop: this facet's map is not installed.
                        return false;
                    }

                    map[facet].Seek(
                        4 + blockNumber * MapBlockLength + localY * 24 + localX * 3,
                        SeekOrigin.Begin);
                    result = FromMap(map[facet], ref tileType, ref tileZ);
                }

                tiledata.Seek(4 * (1 + tileType / 32) + tileType * landDataSize, SeekOrigin.Begin);
                tileFlags = ReadTileFlags(tiledata);
                tileName = ReadTileName(tiledata, landDataSize);
            }

            return result;
        }

        /// <summary>
        /// The 8x8 block a tile belongs to, and whether the tile is inside that facet's map. The
        /// numbering differs by facet: columns of 512 blocks on Felucca/Trammel and Ter Mur, 200
        /// on Ilshenar, 256 on Malas, 181 on Tokuno.
        ///
        /// The bounds are what keep a stray coordinate from producing a block number that points
        /// past the end of the files.
        /// </summary>
        private bool GetBlockNumber(ushort x, ushort y, byte facet, out uint blockNumber)
        {
            blockNumber = 0;

            switch (facet)
            {
                case 0:
                case 1:
                    if (x < width[facet] && y < 4096)
                    {
                        blockNumber = (uint)((x / 8) * 512 + y / 8);
                        return true;
                    }

                    return false;

                case 2:
                    if (x < 2304 && y < 1600)
                    {
                        blockNumber = (uint)((x / 8) * 200 + y / 8);
                        return true;
                    }

                    return false;

                case 3:
                    if (x < 2560 && y < 2048)
                    {
                        blockNumber = (uint)((x / 8) * 256 + y / 8);
                        return true;
                    }

                    return false;

                case 4:
                    if (x < 1448 && y < 1448)
                    {
                        blockNumber = (uint)((x / 8) * 181 + y / 8);
                        return true;
                    }

                    return false;

                case 5:
                    if (x < 1280 && y < 4096 && EnableTerMur)
                    {
                        // 4096 / 8 = 512 blocks per column. The original used 196, apparently a
                        // slip for the 196-byte map block size, which put every Ter Mur tile in
                        // the wrong 8x8 block.
                        blockNumber = (uint)((x / 8) * 512 + y / 8);
                        return true;
                    }

                    return false;

                default:
                    return false;
            }
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Reading one record
        ////////////////////////////////////////////////////////////////////////////////

        /// <summary>
        /// Counts the statics of local tile (x, y) in the block that <paramref name="indexFile"/>
        /// is positioned at. Always answers true -- the original's own return, regardless of
        /// whether the block exists -- because an empty or missing block is a legal answer, not a
        /// failure.
        /// </summary>
        private static bool CountLayers(
            FileStream indexFile, FileStream staticsFile, ushort x, ushort y, ref byte tileCount)
        {
            byte[] record = new byte[BlockIndexLength];
            int read = indexFile.Read(record, 0, BlockIndexLength);
            if (read != BlockIndexLength || BitConverter.ToUInt32(record, 0) == EmptyBlock)
            {
                return true;
            }

            uint start = BitConverter.ToUInt32(record, 0);
            uint length = BitConverter.ToUInt32(record, 4);
            staticsFile.Seek(start, SeekOrigin.Begin);

            byte[] entry = new byte[StaticEntryLength];
            for (uint i = 1; i <= length / StaticEntryLength; i++)
            {
                if (staticsFile.Read(entry, 0, StaticEntryLength) != StaticEntryLength)
                {
                    break;
                }

                if (entry[2] == x && entry[3] == y)
                {
                    tileCount++;
                }
            }

            return true;
        }

        /// <summary>
        /// The <paramref name="layer"/>-th static at local tile (x, y) in the block
        /// <paramref name="indexFile"/> is positioned at: each layer number walks forward to the
        /// next entry with those coordinates, so layer 1 is the first, layer 2 the second.
        ///
        /// The walk stops at the end of the block; an entry that begins inside the block but runs
        /// past its end is not accepted. A short read means a truncated file -- the original would
        /// have spun on it forever, so the scan gives up and answers false.
        /// </summary>
        private static bool FromStatics(
            FileStream indexFile,
            FileStream staticsFile,
            ushort x,
            ushort y,
            byte layer,
            ref ushort tileType,
            ref sbyte tileZ)
        {
            byte[] record = new byte[BlockIndexLength];
            int read = indexFile.Read(record, 0, BlockIndexLength);
            if (read != BlockIndexLength || BitConverter.ToUInt32(record, 0) == EmptyBlock)
            {
                return false;
            }

            uint start = BitConverter.ToUInt32(record, 0);
            uint length = BitConverter.ToUInt32(record, 4);
            uint stopOffset = start + length;
            staticsFile.Seek(start, SeekOrigin.Begin);

            byte[] entry = new byte[StaticEntryLength];
            for (int i = 1; i <= layer; i++)
            {
                while (true)
                {
                    if (staticsFile.Read(entry, 0, StaticEntryLength) != StaticEntryLength)
                    {
                        return false;
                    }

                    if ((entry[2] == x && entry[3] == y) || staticsFile.Position > stopOffset)
                    {
                        break;
                    }
                }
            }

            if (staticsFile.Position > stopOffset)
            {
                return false;
            }

            tileType = BitConverter.ToUInt16(entry, 0);
            tileZ = (sbyte)entry[4];
            return true;
        }

        /// <summary>One layer-0 tile: the three bytes at its place in the block. Always true, as the original was.</summary>
        private static bool FromMap(Stream mapFile, ref ushort tileType, ref sbyte tileZ)
        {
            byte[] entry = new byte[3];
            mapFile.Read(entry, 0, entry.Length);

            tileType = BitConverter.ToUInt16(entry, 0);
            tileZ = (sbyte)entry[2];
            return true;
        }

        /// <summary>The 4-byte property flags at the current position. A short read answers 0.</summary>
        private static uint ReadTileFlags(FileStream file)
        {
            byte[] flags = new byte[4];
            if (file.Read(flags, 0, flags.Length) != flags.Length)
            {
                return 0;
            }

            return BitConverter.ToUInt32(flags, 0);
        }

        /// <summary>
        /// The 20-byte name at the end of a tiledata entry, read from just after the flags and
        /// trimmed like the original's <c>Trim(temptilename)</c>: a NUL-terminated C string with
        /// every leading and trailing character up to a space removed.
        /// </summary>
        private static string ReadTileName(FileStream file, uint dataSize)
        {
            file.Seek(dataSize - 24, SeekOrigin.Current);

            byte[] name = new byte[20];
            file.Read(name, 0, name.Length);

            return TrimField(Latin1.FromZString(name));
        }

        /// <summary>Delphi's <c>Trim</c>: strips everything up to and including space at both ends.</summary>
        private static string TrimField(string text)
        {
            int start = 0;
            int end = text.Length;

            while (start < end && text[start] <= ' ')
            {
                start++;
            }

            while (end > start && text[end - 1] <= ' ')
            {
                end--;
            }

            return text.Substring(start, end - start);
        }

        /// <summary>Read-only, shared for reading, as <c>fmOpenRead or fmShareDenyNone</c> was.</summary>
        private static FileStream OpenRead(string fileName)
        {
            return new FileStream(fileName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Lifetime
        ////////////////////////////////////////////////////////////////////////////////

        public void Dispose()
        {
            for (int facet = 0; facet < Facets; facet++)
            {
                Dispose(map[facet]);
                Dispose(staidx[facet]);
                Dispose(statics[facet]);
                Dispose(mapDif[facet]);
                Dispose(stadifi[facet]);
                Dispose(stadif[facet]);

                map[facet] = null;
                staidx[facet] = null;
                statics[facet] = null;
                mapDif[facet] = null;
                stadifi[facet] = null;
                stadif[facet] = null;
            }

            Dispose(tiledata);
        }

        private static void Dispose(Stream stream)
        {
            if (stream != null)
            {
                stream.Dispose();
            }
        }

        /// <summary>One entry of a patch list: the block number and its slot in the patch data.</summary>
        private struct BlockRecord
        {
            public uint Offset;
            public uint BlockNumber;
        }
    }
}
