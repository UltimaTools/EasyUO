// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.IO;
using System.Runtime.InteropServices;
using EasyUO.Engine.World;

namespace EasyUO.Engine.Pathfinding
{
    /// <summary>
    /// Port of <c>uo/walkmap.pas</c>: the pathfinder's world model, read from the client's own
    /// files -- land (<c>mapN</c>), statics (<c>staidxN</c>/<c>staticsN</c>), tiledata, and
    /// optionally the dif files. It answers <see cref="WalkSource"/> for one facet at a time.
    ///
    /// A reader of its own rather than <see cref="TileData"/>, so the tile command's behaviour
    /// stays as it is, and because a search needs things the tile command does not do:
    ///
    ///   - Each 8x8 block is decoded once into ready-made <see cref="PathObj"/> lists and cached.
    ///     A search reads the same cells many times; the tile command seeks the files on every
    ///     call.
    ///   - tiledata is read whole, including the static tiles' height byte, which the tile command
    ///     never reads and the step rules need.
    ///   - It reads current installs the way the client does: Trammel from map1/staidx1/statics1
    ///     when the install has them (falling back to Felucca's files on old installs, which have
    ///     none); each facet's width from its staidx size (Felucca/Trammel are 7168 wide on
    ///     current clients, 6144 on old ones); Ter Mur blocks 512 high.
    ///
    /// Land is turned into ClassicUO's PathObject form as ClassicUO does it (Pathfinder.cs
    /// CreateItemList, Land.cs ApplyStretch; BSD-2-Clause, see THIRD-PARTY-NOTICES.md): its height is the average
    /// of two opposite corners, and a textured land tile that isn't flat counts as "stretched".
    /// Whether a texture exists comes from texidx.mul, as in ClassicUO; without that file,
    /// texture 0 counts as none.
    ///
    /// Dif files (mapdif*, stadif*) are only used when asked for. The client applies them only
    /// when the server tells it to, which a script can't see, and current EA installs ship no
    /// mapdif*.
    ///
    /// Memory: a facet whose map exists only as UOP (mapNLegacyMUL.uop) is unpacked into memory by
    /// <see cref="UopFile.LoadAsStream"/>, as <see cref="TileData"/> does -- about 90 MB for
    /// Felucca or Trammel. A facet is opened only when a search needs it. The block cache starts
    /// over after <see cref="MAX_BLOCKS"/> decoded blocks.
    /// </summary>
    public sealed class WalkMap : WalkSource, IDisposable
    {
        /// <summary>Decoded 8x8 blocks kept before the cache starts over.</summary>
        public const int MAX_BLOCKS = 32768;

        /// <summary>
        /// Blocks per column (map height / 8) of each facet; the width comes from the files.
        /// </summary>
        public static readonly int[] FacetBlocksY = { 512, 512, 200, 256, 181, 512 };

        private const int LAND_Z_OUTSIDE = -125;   // the height ClassicUO's Map.GetTileZ gives outside

        // tiledata record sizes: flags(4 or 8), then the fields the readers need.
        private const int OLD_LAND_REC = 26;       // flags(4) texture(2) name(20)
        private const int NEW_LAND_REC = 30;       // flags(8) texture(2) name(20)
        private const int OLD_STATIC_REC = 37;     // ... stacking value height name(20)
        private const int NEW_STATIC_REC = 41;     // the same with 8-byte flags

        private const int LAND_GRAPHICS = 0x4000;
        private const int STATIC_GRAPHICS = 0x10000;

        /// <summary>One land tile as stored in mapN.mul: three bytes, packed.</summary>
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct LandCell
        {
            public ushort Graphic;
            public sbyte Z;
        }

        /// <summary>One record of staticsN.mul: seven bytes, packed.</summary>
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct StaticRec
        {
            public ushort Graphic;
            public byte X;
            public byte Y;
            public sbyte Z;
            public ushort Hue;
        }

        /// <summary>One decoded 8x8 block: the objects of cell i are Objects[Start[i]..Start[i+1]-1].</summary>
        private sealed class CellBlock
        {
            public readonly int[] Start = new int[65];
            public PathObj[] Objects = Array.Empty<PathObj>();
        }

        /// <summary>
        /// One facet's open files and decoded blocks. Reads nothing until its first block is
        /// asked for; <see cref="Flush"/> drops the cache, <see cref="Dispose"/> the files too.
        /// </summary>
        private sealed class Facet : IDisposable
        {
            public Stream Map;
            public Stream StaIdx;
            public Stream Statics;
            public Stream MapDif;
            public Stream StaDifIdx;
            public Stream StaDif;

            /// <summary>Per block: its entry in the dif files, -1 = none.</summary>
            public int[] MapDifPos = Array.Empty<int>();

            public int[] StaDifPos = Array.Empty<int>();

            public LandCell[][] Land = Array.Empty<LandCell[]>();
            public CellBlock[] Cells = Array.Empty<CellBlock>();

            public int FacetNumber;          // the facet number
            public int FileNr;               // the N of mapN/staidxN/staticsN actually read
            public int BlocksX;
            public int BlocksY;

            public void Flush()
            {
                for (int i = 0; i < Cells.Length; i++)
                {
                    Cells[i] = null;
                }

                for (int i = 0; i < Land.Length; i++)
                {
                    Land[i] = null;
                }
            }

            public void Dispose()
            {
                Map?.Dispose();
                StaIdx?.Dispose();
                Statics?.Dispose();
                MapDif?.Dispose();
                StaDifIdx?.Dispose();
                StaDif?.Dispose();
                Map = null;
                StaIdx = null;
                Statics = null;
                MapDif = null;
                StaDifIdx = null;
                StaDif = null;
            }
        }

        private readonly string folder;
        private readonly bool newTileData;
        private readonly bool useDifs;
        private bool tileDataOk;
        private readonly Facet[] facets = new Facet[6];
        private readonly bool[] tried = new bool[6];
        private Facet current;
        private int decoded;
        private int landRead;

        private uint[] landFlags = Array.Empty<uint>();
        private ushort[] landTex = Array.Empty<ushort>();
        private uint[] staticFlags = Array.Empty<uint>();
        private byte[] staticHeight = Array.Empty<byte>();
        private bool[] texValid = Array.Empty<bool>();
        private bool hasTexIdx;

        /// <summary>
        /// <paramref name="folder"/> is the client folder (with or without a trailing backslash);
        /// <paramref name="newTileData"/> says tiledata has 64-bit flags (<c>CstDb.FFLAGS and 1</c>);
        /// <paramref name="useDifs"/> enables the dif files. Nothing is read from the map files
        /// until a facet is selected.
        /// </summary>
        public WalkMap(string folder, bool newTileData, bool useDifs)
        {
            this.folder = AppendDirectorySeparator(folder);
            this.newTileData = newTileData;
            this.useDifs = useDifs;
        }

        /// <summary>The client folder, with a trailing separator.</summary>
        public string Folder
        {
            get { return folder; }
        }

        public bool UseDifs
        {
            get { return useDifs; }
        }

        public bool NewTileData
        {
            get { return newTileData; }
        }

        /// <summary>Of the selected facet, in tiles.</summary>
        public int Width
        {
            get { return current != null ? current.BlocksX * 8 : 0; }
        }

        public int Height
        {
            get { return current != null ? current.BlocksY * 8 : 0; }
        }

        /// <summary>The N of the mapN files it reads; -1 = none.</summary>
        public int FileNr
        {
            get { return current != null ? current.FileNr : -1; }
        }

        /// <summary>
        /// The tiledata format a file of <paramref name="size"/> bytes has: true for 64-bit flags.
        /// For callers without a client to ask (<c>CstDb.FFLAGS</c>); a whole file of either
        /// format is told apart by its size.
        /// </summary>
        public static bool GuessNewTileData(long size)
        {
            long rest = size - 512 * (4 + 32 * NEW_LAND_REC);
            if (rest >= 0 && rest % (4 + 32 * NEW_STATIC_REC) == 0)
            {
                return true;
            }

            rest = size - 512 * (4 + 32 * OLD_LAND_REC);
            if (rest >= 0 && rest % (4 + 32 * OLD_STATIC_REC) == 0)
            {
                return false;
            }

            return true;   // neither fits exactly: assume a current client
        }

        /// <summary>
        /// Makes <paramref name="facet"/> the one <see cref="GetObjects"/> answers for, opening
        /// its files on first use. False when tiledata or the facet's files are missing.
        /// </summary>
        public bool SelectFacet(int facet)
        {
            current = null;
            if (facet < 0 || facet > 5)
            {
                return false;
            }

            if (!tried[facet])
            {
                tried[facet] = true;
                if (!tileDataOk && landFlags.Length == 0)
                {
                    LoadTileData();
                    LoadTexIdx();
                }

                if (tileDataOk)
                {
                    facets[facet] = OpenFacet(facet);
                }
            }

            current = facets[facet];
            return current != null;
        }

        /// <summary>
        /// The static tile graphic's tiledata flags (the low 32 bits) and height, for the walker's
        /// live overlay: items and house pieces are looked up by graphic like statics. False when
        /// tiledata isn't loaded yet (no facet selected) or has no such tile.
        /// </summary>
        public bool StaticInfo(int graphic, out uint flags, out int height)
        {
            bool result = graphic >= 0 && graphic < staticFlags.Length;
            flags = 0;
            height = 0;
            if (!result)
            {
                return false;
            }

            flags = staticFlags[graphic];
            height = staticHeight[graphic];
            return true;
        }

        /// <summary>Drops every facet's decoded blocks; the files stay open.</summary>
        public void Flush()
        {
            for (int i = 0; i < 6; i++)
            {
                facets[i]?.Flush();
            }

            decoded = 0;
            landRead = 0;
        }

        public void Dispose()
        {
            for (int i = 0; i < 6; i++)
            {
                facets[i]?.Dispose();
                facets[i] = null;
            }

            current = null;
        }

        public override bool GetObjects(int x, int y, PathObjList list)
        {
            list.Count = 0;

            bool inside = current != null && x >= 0 && y >= 0
                && x < current.BlocksX * 8 && y < current.BlocksY * 8;
            if (!inside)
            {
                return false;
            }

            int bx = x >> 3;
            int by = y >> 3;
            int block = bx * current.BlocksY + by;

            CellBlock cellBlock = current.Cells[block];
            if (cellBlock == null)
            {
                cellBlock = Decode(current, block, bx, by);
            }

            int cell = (y & 7) * 8 + (x & 7);
            for (int i = cellBlock.Start[cell]; i < cellBlock.Start[cell + 1]; i++)
            {
                if (!WalkRules.AddPathObj(list, cellBlock.Objects[i]))
                {
                    break;
                }
            }

            return true;
        }

        private void LoadTileData()
        {
            string path = folder + "tiledata.mul";
            if (!File.Exists(path))
            {
                return;
            }

            int flagSize = newTileData ? 8 : 4;
            int landRec = flagSize + 22;
            int staticRec = flagSize + 33;

            byte[] data = File.ReadAllBytes(path);

            landFlags = new uint[LAND_GRAPHICS];
            landTex = new ushort[LAND_GRAPHICS];

            long pos = 0;
            for (int i = 0; i < LAND_GRAPHICS; i++)
            {
                if ((i & 31) == 0)
                {
                    pos += 4;   // each group of 32 starts with a 4-byte header
                }

                if (pos + landRec > data.Length)
                {
                    break;
                }

                landFlags[i] = ReadUInt32(data, pos);
                landTex[i] = ReadUInt16(data, pos + flagSize);
                pos += landRec;
            }

            pos = 512 * (4 + 32 * landRec);   // statics start after the whole land section
            staticFlags = new uint[STATIC_GRAPHICS];
            staticHeight = new byte[STATIC_GRAPHICS];

            int n = 0;
            while (n < STATIC_GRAPHICS)
            {
                if ((n & 31) == 0)
                {
                    pos += 4;
                }

                if (pos + staticRec > data.Length)
                {
                    break;
                }

                staticFlags[n] = ReadUInt32(data, pos);
                staticHeight[n] = data[pos + flagSize + 12];
                pos += staticRec;
                n++;
            }

            if (n < STATIC_GRAPHICS)
            {
                Array.Resize(ref staticFlags, n);
                Array.Resize(ref staticHeight, n);
            }

            tileDataOk = true;
        }

        /// <summary>
        /// texidx.mul: 12-byte entries (offset, length, extra); a texture exists when its offset
        /// isn't negative and its length is positive (ClassicUO's GetValidRefEntry).
        /// </summary>
        private void LoadTexIdx()
        {
            string path = folder + "texidx.mul";
            if (!File.Exists(path))
            {
                return;
            }

            byte[] data = File.ReadAllBytes(path);
            texValid = new bool[data.Length / 12];

            for (int i = 0; i < texValid.Length; i++)
            {
                int offset = ReadInt32(data, i * 12);
                int length = ReadInt32(data, i * 12 + 4);
                texValid[i] = offset >= 0 && length > 0;
            }

            hasTexIdx = true;
        }

        private Facet OpenFacet(int facet)
        {
            int nr = facet;
            if (facet == 1 && !Has(nr))
            {
                nr = 0;   // old installs: Trammel shares Felucca's files
            }

            if (!Has(nr))
            {
                return null;
            }

            string n = nr.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Facet fa = new Facet();
            try
            {
                fa.FacetNumber = facet;
                fa.FileNr = nr;

                string mapPath = folder + "map" + n + ".mul";
                fa.Map = File.Exists(mapPath)
                    ? new FileStream(mapPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                    : (Stream)UopFile.LoadAsStream(
                        folder + "map" + n + "LegacyMUL.uop", "build/map" + n + "legacymul/");

                fa.StaIdx = OpenIfExists(folder + "staidx" + n + ".mul");
                fa.Statics = OpenIfExists(folder + "statics" + n + ".mul");
                if (fa.Map == null || fa.StaIdx == null || fa.Statics == null)
                {
                    fa.Dispose();
                    return null;
                }

                fa.BlocksY = FacetBlocksY[facet];
                fa.BlocksX = (int)(fa.StaIdx.Length / 12) / fa.BlocksY;
                if (fa.BlocksX <= 0)
                {
                    fa.Dispose();
                    return null;
                }

                fa.Land = new LandCell[fa.BlocksX * fa.BlocksY][];
                fa.Cells = new CellBlock[fa.BlocksX * fa.BlocksY];
                if (useDifs)
                {
                    OpenDifs(fa, facet);
                }

                return fa;
            }
            catch (Exception)
            {
                fa.Dispose();
                return null;
            }
        }

        private bool Has(int nr)
        {
            string s = nr.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return File.Exists(folder + "staidx" + s + ".mul")
                && File.Exists(folder + "statics" + s + ".mul")
                && (File.Exists(folder + "map" + s + ".mul")
                    || File.Exists(folder + "map" + s + "LegacyMUL.uop"));
        }

        /// <summary>
        /// The dif files of a facet, when all of a set are present. The facet number, not the file
        /// number: an old install's Trammel reads Felucca's map files but still asks for dif1,
        /// as the original did.
        /// </summary>
        private void OpenDifs(Facet fa, int facet)
        {
            string s = facet.ToString(System.Globalization.CultureInfo.InvariantCulture);
            int blocks = fa.BlocksX * fa.BlocksY;

            if (File.Exists(folder + "mapdifl" + s + ".mul")
                && File.Exists(folder + "mapdif" + s + ".mul"))
            {
                fa.MapDifPos = NewDifPositions(blocks);
                LoadDifList(folder + "mapdifl" + s + ".mul", fa.MapDifPos);
                fa.MapDif = OpenIfExists(folder + "mapdif" + s + ".mul");
            }

            if (File.Exists(folder + "stadifl" + s + ".mul")
                && File.Exists(folder + "stadifi" + s + ".mul")
                && File.Exists(folder + "stadif" + s + ".mul"))
            {
                fa.StaDifPos = NewDifPositions(blocks);
                LoadDifList(folder + "stadifl" + s + ".mul", fa.StaDifPos);
                fa.StaDifIdx = OpenIfExists(folder + "stadifi" + s + ".mul");
                fa.StaDif = OpenIfExists(folder + "stadif" + s + ".mul");
            }
        }

        private static int[] NewDifPositions(int blocks)
        {
            int[] pos = new int[blocks];
            for (int i = 0; i < blocks; i++)
            {
                pos[i] = -1;
            }

            return pos;
        }

        /// <summary>The block numbers listed in a mapdifl/stadifl file, into <paramref name="pos"/> (block -> entry), later wins.</summary>
        private static void LoadDifList(string fileName, int[] pos)
        {
            byte[] data = File.ReadAllBytes(fileName);

            for (int i = 0; i < data.Length / 4; i++)
            {
                uint block = ReadUInt32(data, i * 4);
                if (block < (uint)pos.Length)
                {
                    pos[block] = i;
                }
            }
        }

        /// <summary>
        /// One block of land: the file's 192 bytes after its 4-byte header, or all zeroes for a
        /// block the file does not have (which reads as void, as the original did).
        /// </summary>
        private LandCell[] ReadLand(Facet fa, int block)
        {
            LandCell[] result = fa.Land[block];
            if (result != null)
            {
                return result;
            }

            Stream stream = fa.Map;
            long pos = (long)block * 196;
            if (fa.MapDifPos.Length > 0 && fa.MapDifPos[block] >= 0 && fa.MapDif != null)
            {
                stream = fa.MapDif;
                pos = (long)fa.MapDifPos[block] * 196;
            }

            result = new LandCell[64];
            byte[] raw = new byte[192];
            ReadAt(stream, pos + 4, raw, raw.Length);   // past the block header
            MemoryMarshal.Cast<byte, LandCell>(raw.AsSpan()).CopyTo(result);

            fa.Land[block] = result;
            landRead++;
            return result;
        }

        private bool LandCellAt(int x, int y, out LandCell cell)
        {
            cell = default(LandCell);
            bool inside = current != null && x >= 0 && y >= 0
                && x < current.BlocksX * 8 && y < current.BlocksY * 8;
            if (!inside)
            {
                return false;
            }

            LandCell[] block = ReadLand(current, (x >> 3) * current.BlocksY + (y >> 3));
            cell = block[(y & 7) * 8 + (x & 7)];
            return true;
        }

        private int LandZ(int x, int y)
        {
            LandCell cell;
            return LandCellAt(x, y, out cell) ? cell.Z : LAND_Z_OUTSIDE;
        }

        /// <summary>ClassicUO CreateItemList's land case, with the heights ApplyStretch gives it.</summary>
        private bool LandObject(int x, int y, in LandCell cell, out PathObj obj)
        {
            int graphic = cell.Graphic;
            uint flags = 0;
            int tex = 0;
            if (graphic < landFlags.Length)
            {
                flags = landFlags[graphic];
                tex = landTex[graphic];
            }

            if (!WalkRules.LandPathObj(cell.Graphic, flags, cell.Z, out obj))
            {
                return false;
            }

            int zt = cell.Z;
            bool flat;
            if (hasTexIdx)
            {
                flat = (tex == 0 && (flags & WalkRules.TDF_WET) != 0)
                    || tex >= texValid.Length
                    || !texValid[tex];
            }
            else
            {
                flat = tex == 0;
            }

            if (flat)
            {
                return true;   // LandPathObj's heights are the flat ones
            }

            int zr = LandZ(x + 1, y);
            int zl = LandZ(x, y + 1);
            int zb = LandZ(x + 1, y + 1);

            int average = Math.Abs(zt - zb) <= Math.Abs(zl - zr)
                ? (zt + zb) >> 1
                : (zl + zr) >> 1;

            int minZ = zt;
            if (zr < minZ)
            {
                minZ = zr;
            }

            if (zl < minZ)
            {
                minZ = zl;
            }

            if (zb < minZ)
            {
                minZ = zb;
            }

            int t10 = LandZ(x, y - 1);
            int t20 = LandZ(x + 1, y - 1);
            int t01 = LandZ(x - 1, y);
            int t31 = LandZ(x + 2, y);
            int t02 = LandZ(x - 1, y + 1);
            int t32 = LandZ(x + 2, y + 1);
            int t13 = LandZ(x, y + 2);
            int t23 = LandZ(x + 1, y + 2);

            obj.Stretched = NotFlat(zt, t10, zr, zl, t01) || NotFlat(zr, t20, t31, zb, zt)
                || NotFlat(zb, zr, t32, t23, zl) || NotFlat(zl, zt, zb, t13, t02);

            obj.Z = (short)minZ;
            obj.AverageZ = (short)average;
            obj.Height = (short)(average - minZ);
            obj.CornerTop = (sbyte)zt;
            obj.CornerRight = (sbyte)zr;
            obj.CornerBottom = (sbyte)zb;
            obj.CornerLeft = (sbyte)zl;
            return true;
        }

        private static bool NotFlat(int tile, int top, int right, int bottom, int left)
        {
            return !(tile == top && tile == right && tile == bottom && tile == left);
        }

        private CellBlock Decode(Facet fa, int block, int bx, int by)
        {
            if (decoded >= MAX_BLOCKS || landRead >= 2 * MAX_BLOCKS)
            {
                Flush();
            }

            LandCell[] land = ReadLand(fa, block);

            PathObj[][] cellObjects = new PathObj[64][];
            int[] counts = new int[64];

            for (int c = 0; c < 64; c++)
            {
                PathObj obj;
                if (LandObject(bx * 8 + (c & 7), by * 8 + (c >> 3), land[c], out obj))
                {
                    cellObjects[c] = new PathObj[4];
                    cellObjects[c][0] = obj;
                    counts[c] = 1;
                }
            }

            Stream indexStream = fa.StaIdx;
            Stream dataStream = fa.Statics;
            long indexPos = (long)block * 12;
            if (fa.StaDifPos.Length > 0 && fa.StaDifPos[block] >= 0
                && fa.StaDifIdx != null && fa.StaDif != null)
            {
                indexStream = fa.StaDifIdx;
                dataStream = fa.StaDif;
                indexPos = (long)fa.StaDifPos[block] * 12;
            }

            byte[] index = new byte[12];
            if (ReadAt(indexStream, indexPos, index, index.Length) == 12)
            {
                uint start = ReadUInt32(index, 0);
                uint length = ReadUInt32(index, 4);

                if (start != 0xFFFFFFFF && length >= 7)
                {
                    ReadStatics(dataStream, start, length, cellObjects, counts);
                }
            }

            CellBlock result = new CellBlock();
            int n = 0;
            for (int c = 0; c < 64; c++)
            {
                result.Start[c] = n;
                n += counts[c];
            }

            result.Start[64] = n;
            result.Objects = new PathObj[n];
            for (int c = 0; c < 64; c++)
            {
                for (int i = 0; i < counts[c]; i++)
                {
                    result.Objects[result.Start[c] + i] = cellObjects[c][i];
                }
            }

            fa.Cells[block] = result;
            decoded++;
            return result;
        }

        /// <summary>
        /// Appends the block's statics to the cells they stand on, keeping the ones the step rules
        /// can see. A record outside the block, or one of a graphic tiledata does not describe, is
        /// skipped exactly as before.
        /// </summary>
        private void ReadStatics(
            Stream dataStream, uint start, uint length,
            PathObj[][] cellObjects, int[] counts)
        {
            long bytes = (long)(length / 7) * 7;
            if (bytes > int.MaxValue)
            {
                return;
            }

            byte[] data = new byte[bytes];
            int records = ReadAt(dataStream, start, data, data.Length) / 7;
            ReadOnlySpan<StaticRec> recs = MemoryMarshal.Cast<byte, StaticRec>(data.AsSpan());

            for (int i = 0; i < records; i++)
            {
                StaticRec rec = recs[i];

                if (rec.X >= 8 || rec.Y >= 8 || rec.Graphic >= staticFlags.Length)
                {
                    continue;
                }

                PathObj obj;
                if (!WalkRules.StaticPathObj(
                    staticFlags[rec.Graphic], staticHeight[rec.Graphic], rec.Z, out obj))
                {
                    continue;
                }

                int c = rec.Y * 8 + rec.X;
                if (counts[c] >= WalkRules.MAX_CELL_OBJECTS - 1)
                {
                    continue;
                }

                if (counts[c] >= cellObjects[c].Length)
                {
                    Array.Resize(ref cellObjects[c], counts[c] * 2 + 4);
                }

                cellObjects[c][counts[c]] = obj;
                counts[c]++;
            }
        }

        private static Stream OpenIfExists(string fileName)
        {
            return File.Exists(fileName)
                ? new FileStream(fileName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                : null;
        }

        /// <summary>
        /// Reads up to <paramref name="count"/> bytes at <paramref name="position"/>, answering how
        /// many were available; a short file leaves the rest of the buffer alone, as a stream read
        /// into a zero-filled record did.
        /// </summary>
        private static int ReadAt(Stream stream, long position, byte[] buffer, int count)
        {
            stream.Seek(position, SeekOrigin.Begin);
            int total = 0;
            while (total < count)
            {
                int read = stream.Read(buffer, total, count - total);
                if (read <= 0)
                {
                    break;
                }

                total += read;
            }

            return total;
        }

        private static uint ReadUInt32(byte[] data, long position)
        {
            int p = (int)position;
            return (uint)(data[p] | data[p + 1] << 8 | data[p + 2] << 16 | data[p + 3] << 24);
        }

        private static int ReadInt32(byte[] data, int position)
        {
            return data[position] | data[position + 1] << 8 | data[position + 2] << 16
                | data[position + 3] << 24;
        }

        private static ushort ReadUInt16(byte[] data, long position)
        {
            int p = (int)position;
            return (ushort)(data[p] | data[p + 1] << 8);
        }

        private static string AppendDirectorySeparator(string path)
        {
            if (path.Length == 0)
            {
                return path;
            }

            char last = path[path.Length - 1];
            return last == '\\' || last == '/'
                ? path
                : path + Path.DirectorySeparatorChar;
        }
    }
}
