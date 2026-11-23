// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using EasyUO.Engine.ClientData;
using EasyUO.Engine.World;
using EasyUO.TestSupport;
using NUnit.Framework;

namespace EasyUO.Engine.Tests
{
    /// <summary>
    /// Port of the Pascal <c>TilesTests.pas</c>: <c>uo/tiles.pas</c> against the synthetic
    /// <c>tests/fixtures/mul</c> and <c>tests/fixtures/uop</c> sets, which were generated from the
    /// documented <c>.mul</c> layout (and a from-scratch <c>.uop</c> packer) rather than by
    /// copying the reader's own formulas.
    ///
    /// What the fixtures pin down: a layer-0 read lands on the right block and tile, a static read
    /// finds the right layer without counting a neighbouring tile's statics, and the four changes
    /// the Pascal port made on purpose -- Trammel's own files, Ter Mur's block numbering, the
    /// width taken from the index size, and dif sets used only when complete -- all behave as
    /// scripts now expect. The <c>.uop</c> set has no classic <c>map0.mul</c> at all, so the
    /// fallback path is exercised end to end.
    /// </summary>
    [TestFixture]
    public class TileDataTests
    {
        private CstDb clientData;
        private TileData tiles;

        [SetUp]
        public void SetUp()
        {
            // F_FLAGS = 0, so land entries are 26 bytes and static entries 37 bytes, which is how
            // the fixture's tiledata.mul was laid out.
            clientData = new CstDb();
            tiles = new TileData(MulFixture(), false, clientData);
        }

        [TearDown]
        public void TearDown()
        {
            tiles.Dispose();
        }

        [Test]
        public void Layer_count_filters_by_coordinate()
        {
            byte count;

            Assert.That(tiles.GetLayerCount(3, 2, 0, out count), Is.True);
            Assert.That(count, Is.EqualTo(2), "two statics at (3,2); the (5,5) entry must not count");
        }

        [Test]
        public void Layer_0_is_the_map_tile()
        {
            ushort type;
            sbyte z;
            string name;
            uint flags;

            Assert.That(tiles.GetTileData(3, 2, 0, 0, out type, out z, out name, out flags), Is.True);
            Assert.That(type, Is.EqualTo(100));
            Assert.That(z, Is.EqualTo(5));
            Assert.That(name, Is.EqualTo("TestLand"));
            Assert.That(flags, Is.EqualTo(0x12345678u));
        }

        [Test]
        public void Layer_1_is_the_first_static()
        {
            ushort type;
            sbyte z;
            string name;
            uint flags;

            Assert.That(tiles.GetTileData(3, 2, 0, 1, out type, out z, out name, out flags), Is.True);
            Assert.That(type, Is.EqualTo(200));
            Assert.That(z, Is.EqualTo(10));
            Assert.That(name, Is.EqualTo("TestStatic1"));
            Assert.That(flags, Is.EqualTo(1u));
        }

        [Test]
        public void Layer_2_is_the_second_static()
        {
            ushort type;
            sbyte z;
            string name;
            uint flags;

            Assert.That(tiles.GetTileData(3, 2, 0, 2, out type, out z, out name, out flags), Is.True);
            Assert.That(type, Is.EqualTo(201));
            Assert.That(z, Is.EqualTo(11));
            Assert.That(name, Is.EqualTo("TestStatic2"));
            Assert.That(flags, Is.EqualTo(2u));
        }

        [Test]
        public void A_layer_that_does_not_exist_is_not_answered()
        {
            ushort type;
            sbyte z;
            string name;
            uint flags;

            Assert.That(tiles.GetTileData(3, 2, 0, 3, out type, out z, out name, out flags), Is.False);
        }

        /// <summary>
        /// The <c>.uop</c> set is the same tile data with <c>map0.mul</c> replaced by
        /// <c>map0LegacyMUL.uop</c> and removed from the folder, so a successful layer-0 read is a
        /// successful reconstruction of the classic byte stream.
        /// </summary>
        [Test]
        public void Layer_0_works_from_the_uop_fallback()
        {
            CstDb uopClientData = new CstDb();
            using (TileData uopTiles = new TileData(UopFixture(), false, uopClientData))
            {
                ushort type;
                sbyte z;
                string name;
                uint flags;

                Assert.That(
                    uopTiles.GetTileData(3, 2, 0, 0, out type, out z, out name, out flags),
                    Is.True,
                    "layer-0 (map) read via the UOP fallback");
                Assert.That(type, Is.EqualTo(100));
                Assert.That(z, Is.EqualTo(5));
                Assert.That(name, Is.EqualTo("TestLand"));
                Assert.That(flags, Is.EqualTo(0x12345678u));
            }
        }

        /// <summary>
        /// Facet 1 has its own map1/staidx1/statics1 in the fixture, with different data at
        /// (3,2) than facet 0: reading facet 0's files here would answer 2 statics, tile 100 and
        /// tile 200.
        /// </summary>
        [Test]
        public void Trammel_reads_its_own_files()
        {
            byte count;
            ushort type;
            sbyte z;
            string name;
            uint flags;

            Assert.That(tiles.GetLayerCount(3, 2, 1, out count), Is.True);
            Assert.That(count, Is.EqualTo(1), "statics1.mul has one static at (3,2), statics0.mul two");

            Assert.That(tiles.GetTileData(3, 2, 1, 0, out type, out z, out name, out flags), Is.True);
            Assert.That(type, Is.EqualTo(110), "layer 0 from map1.mul");
            Assert.That(z, Is.EqualTo(6));

            Assert.That(tiles.GetTileData(3, 2, 1, 1, out type, out z, out name, out flags), Is.True);
            Assert.That(type, Is.EqualTo(210), "layer 1 from statics1.mul");
            Assert.That(z, Is.EqualTo(12));
        }

        /// <summary>
        /// Old installs have no Trammel files, so facet 1 keeps reading the facet-0 ones. The
        /// <c>.uop</c> set has none (and its map0 only as a package), which also walks the whole
        /// map1 <c>.mul</c> -> map1 <c>.uop</c> -> map0 <c>.uop</c> chain.
        /// </summary>
        [Test]
        public void Trammel_falls_back_to_felucca_files()
        {
            CstDb uopClientData = new CstDb();
            using (TileData uopTiles = new TileData(UopFixture(), false, uopClientData))
            {
                byte count;
                ushort type;
                sbyte z;
                string name;
                uint flags;

                Assert.That(uopTiles.GetLayerCount(3, 2, 1, out count), Is.True);
                Assert.That(count, Is.EqualTo(2), "statics0.mul has two statics at (3,2)");

                Assert.That(uopTiles.GetTileData(3, 2, 1, 0, out type, out z, out name, out flags), Is.True);
                Assert.That(type, Is.EqualTo(100), "layer 0 from map0LegacyMUL.uop");
                Assert.That(z, Is.EqualTo(5));

                Assert.That(uopTiles.GetTileData(3, 2, 1, 1, out type, out z, out name, out flags), Is.True);
                Assert.That(type, Is.EqualTo(200), "layer 1 from statics0.mul");
                Assert.That(z, Is.EqualTo(10));
            }
        }

        /// <summary>
        /// Ter Mur is 160 columns of 512 blocks, so world (8,0) is block 512. The old multiplier
        /// (196) lands on block 196, where the fixture keeps a decoy static.
        /// </summary>
        [Test]
        public void Ter_Mur_numbers_blocks_by_512_a_column()
        {
            byte count;
            ushort type;
            sbyte z;
            string name;
            uint flags;

            Assert.That(tiles.GetLayerCount(8, 0, 5, out count), Is.True);
            Assert.That(count, Is.EqualTo(1));

            Assert.That(tiles.GetTileData(8, 0, 5, 1, out type, out z, out name, out flags), Is.True);
            Assert.That(type, Is.EqualTo(205), "static of block 512, not the decoy at block 196");
            Assert.That(z, Is.EqualTo(15));
        }

        /// <summary>
        /// The Felucca/Trammel width comes from the index file's size (12 bytes per block, 512
        /// blocks per column) instead of a fixed 6144. A real 7168-wide fixture would be about
        /// 90 MB, so the sizes are checked on the helper, and the fixture's own 12-byte index
        /// proves GetBlockNumber uses the derived width at the boundary.
        /// </summary>
        [Test]
        public void The_felucca_width_comes_from_the_index_size()
        {
            Assert.That(TileData.FelTramWidth(5505024), Is.EqualTo(7168), "current installs: 896x512");
            Assert.That(TileData.FelTramWidth(4718592), Is.EqualTo(6144), "old installs: 768x512");
            Assert.That(TileData.FelTramWidth(12), Is.EqualTo(6144), "a short file keeps the old bound");

            byte count;
            Assert.That(tiles.GetLayerCount(6143, 0, 0, out count), Is.True, "x 6143 is inside the map");
            Assert.That(tiles.GetLayerCount(6144, 0, 0, out count), Is.False, "x 6144 is outside the map");
        }

        /// <summary>
        /// The fixture has a complete stadif set for facet 0's block 0 -- so it overrides -- and a
        /// mapdifl0.mul with no mapdif0.mul -- so it must not. Opening with dif data on used to
        /// raise on installs without the files; here it raises on neither an incomplete set nor a
        /// missing one.
        /// </summary>
        [Test]
        public void Dif_sets_apply_only_when_complete()
        {
            using (TileData difTiles = new TileData(MulFixture(), true, clientData))
            {
                byte count;
                ushort type;
                sbyte z;
                string name;
                uint flags;

                Assert.That(difTiles.GetLayerCount(3, 2, 0, out count), Is.True);
                Assert.That(count, Is.EqualTo(1), "stadif0.mul has one static at (3,2), statics0.mul two");

                Assert.That(difTiles.GetTileData(3, 2, 0, 1, out type, out z, out name, out flags), Is.True);
                Assert.That(type, Is.EqualTo(202), "layer 1 from stadif0.mul");
                Assert.That(z, Is.EqualTo(20));

                Assert.That(difTiles.GetTileData(3, 2, 0, 0, out type, out z, out name, out flags), Is.True);
                Assert.That(type, Is.EqualTo(100), "mapdifl0.mul alone is ignored: layer 0 from map0.mul");
                Assert.That(z, Is.EqualTo(5));
            }
        }

        /// <summary>A folder with no dif files at all opens with them enabled and simply has no overrides.</summary>
        [Test]
        public void Missing_dif_files_are_skipped()
        {
            CstDb uopClientData = new CstDb();
            using (TileData uopTiles = new TileData(UopFixture(), true, uopClientData))
            {
                byte count;

                Assert.That(uopTiles.GetLayerCount(3, 2, 0, out count), Is.True);
                Assert.That(count, Is.EqualTo(2), "base statics0.mul, nothing overridden");
            }
        }

        /// <summary>
        /// A facet number beyond the six the game has is outside every map, not an index error;
        /// scripts do pass arbitrary numbers to <c>tile</c>.
        /// </summary>
        [Test]
        public void An_unknown_facet_is_outside_the_map()
        {
            byte count;
            ushort type;
            sbyte z;
            string name;
            uint flags;

            Assert.That(tiles.GetLayerCount(3, 2, 9, out count), Is.False);
            Assert.That(tiles.GetTileData(3, 2, 9, 0, out type, out z, out name, out flags), Is.False);
        }

        /// <summary>
        /// A folder that is missing the base files cannot be opened. <c>staidx0.mul</c> is the
        /// first required file, and the original's unguarded create raised there too.
        /// </summary>
        [Test]
        public void A_folder_without_the_base_files_cannot_be_opened()
        {
            string folder = Path.Combine(
                Path.GetTempPath(), "easyuo-tiles-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                Assert.Throws<FileNotFoundException>(
                    () => new TileData(folder, false, clientData));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        /// <summary>
        /// The container's own stored hashes are the independent check on the name hash: a real
        /// <c>map0LegacyMUL.uop</c> matched 113 of 113 entries this way when the reader was first
        /// validated, and the fixture -- built by a separate packer implementation in
        /// <c>tests/tools/GenerateUopFixture.ps1</c> -- must agree entry for entry.
        /// </summary>
        [Test]
        public void The_container_s_own_hashes_agree_with_the_name_hash()
        {
            string container = RepoPaths.ExistingFixture("uop", "map0LegacyMUL.uop");

            HashSet<ulong> stored = new HashSet<ulong>();
            using (FileStream file = File.OpenRead(container))
            using (BinaryReader reader = new BinaryReader(file))
            {
                reader.ReadBytes(4);            // 'MYP' #0
                reader.ReadUInt32();            // version
                reader.ReadUInt32();            // signature
                long tableOffset = reader.ReadInt64();
                reader.ReadUInt32();            // entries per block
                reader.ReadUInt32();            // file count

                while (tableOffset != 0)
                {
                    file.Seek(tableOffset, SeekOrigin.Begin);
                    uint count = reader.ReadUInt32();
                    long nextBlock = reader.ReadInt64();

                    for (uint i = 0; i < count; i++)
                    {
                        reader.ReadInt64();     // data offset
                        reader.ReadUInt32();    // header length
                        reader.ReadUInt32();    // compressed size
                        reader.ReadUInt32();    // decompressed size
                        stored.Add(reader.ReadUInt64());
                        reader.ReadUInt32();    // checksum
                        reader.ReadUInt16();    // compression flag
                    }

                    tableOffset = nextBlock;
                }
            }

            Assert.That(stored, Is.Not.Empty, "the fixture must contain at least one entry");

            for (int index = 0; index < stored.Count; index++)
            {
                string name = "build/map0legacymul/"
                    + index.ToString("D8", CultureInfo.InvariantCulture)
                    + ".dat";

                Assert.That(
                    stored,
                    Does.Contain(UopFile.HashName(name)),
                    "no stored entry matches " + name);
            }
        }

        private static string MulFixture()
        {
            return RepoPaths.ExistingFixtureDirectory("mul");
        }

        private static string UopFixture()
        {
            return RepoPaths.ExistingFixtureDirectory("uop");
        }
    }
}
