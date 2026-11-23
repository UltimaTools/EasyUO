// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.IO;
using EasyUO.Engine.Pathfinding;
using EasyUO.TestSupport;
using NUnit.Framework;

namespace EasyUO.Engine.Tests
{
    /// <summary>
    /// Port of the Pascal <c>WalkMapTests.pas</c>: <c>uo/walkmap.pas</c>, the pathfinder's world
    /// model, against the synthetic fixture set in <c>tests/fixtures/walk</c> (generated
    /// independently by the Pascal repository's <c>tests/tools/GenerateWalkFixtures.ps1</c>, whose
    /// header lists what is where).
    ///
    /// Covers the facet size taken from staidx, the new tiledata format (64-bit flags), land and
    /// static objects as ClassicUO makes them (stairs half way up, ignored decorations, water,
    /// void, a slope), the map edge, and the dif files. Trammel's own files versus Felucca's are
    /// checked on small map0/map1 sets the tests write into a temporary folder: those only have to
    /// differ, not to cross-check the format.
    /// </summary>
    [TestFixture]
    public class WalkMapTests
    {
        private WalkMap map;

        private static string FixtureDirectory
        {
            get { return RepoPaths.ExistingFixtureDirectory("walk"); }
        }

        [SetUp]
        public void SetUp()
        {
            map = new WalkMap(FixtureDirectory, true, false);
        }

        [TearDown]
        public void TearDown()
        {
            map.Dispose();
        }

        private bool Objects(int x, int y, out PathObjList list)
        {
            list = new PathObjList();
            Assert.That(map.SelectFacet(4), Is.True, "facet 4 opens");
            return map.GetObjects(x, y, list);
        }

        /// <summary>The one object of <paramref name="list"/> that is not the land.</summary>
        private static PathObj Other(PathObjList list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (!list.Items[i].IsLand)
                {
                    return list.Items[i];
                }
            }

            Assert.Fail("no static on the cell");
            return default(PathObj);
        }

        [Test]
        public void The_facet_size_comes_from_staidx()
        {
            Assert.That(map.SelectFacet(4), Is.True);
            Assert.That(map.Width, Is.EqualTo(8), "one column of blocks");
            Assert.That(map.Height, Is.EqualTo(1448));
            Assert.That(map.FileNr, Is.EqualTo(4));
        }

        [Test]
        public void A_facet_without_files_does_not_open()
        {
            Assert.That(map.SelectFacet(3), Is.False);
            Assert.That(map.SelectFacet(1), Is.False);
            Assert.That(map.FileNr, Is.EqualTo(-1));
            Assert.That(map.SelectFacet(6), Is.False);
        }

        [Test]
        public void Flat_land_is_one_surface_object()
        {
            PathObjList list;
            Assert.That(Objects(3, 3, out list), Is.True);

            Assert.That(list.Count, Is.EqualTo(1));
            Assert.That(list.Items[0].IsLand, Is.True);
            Assert.That(
                list.Items[0].Flags,
                Is.EqualTo(
                    (byte)(WalkRules.POF_IMPASSABLE_OR_SURFACE
                        | WalkRules.POF_SURFACE | WalkRules.POF_BRIDGE)));
            Assert.That(list.Items[0].Z, Is.Zero);
            Assert.That(list.Items[0].AverageZ, Is.Zero);
            Assert.That(list.Items[0].Stretched, Is.False);
        }

        [Test]
        public void A_wall_stands_on_its_cell()
        {
            PathObjList list;
            Assert.That(Objects(3, 4, out list), Is.True);
            Assert.That(list.Count, Is.EqualTo(2));

            PathObj wall = Other(list);
            Assert.That(
                wall.Flags,
                Is.EqualTo(WalkRules.POF_IMPASSABLE_OR_SURFACE),
                "impassable, bit 40 of the flags ignored");
            Assert.That(wall.Height, Is.EqualTo(20));
            Assert.That(wall.AverageZ, Is.EqualTo(20));
        }

        [Test]
        public void A_stair_stands_half_way_up()
        {
            PathObjList list;
            Assert.That(Objects(4, 4, out list), Is.True);

            PathObj stair = Other(list);
            Assert.That(
                stair.Flags,
                Is.EqualTo(
                    (byte)(WalkRules.POF_IMPASSABLE_OR_SURFACE
                        | WalkRules.POF_SURFACE | WalkRules.POF_BRIDGE)));
            Assert.That(stair.Z, Is.EqualTo(5));
            Assert.That(stair.AverageZ, Is.EqualTo(7), "5 + 5 div 2");
        }

        [Test]
        public void A_decoration_that_neither_blocks_nor_carries_is_left_out()
        {
            PathObjList list;
            Assert.That(Objects(1, 10, out list), Is.True);
            Assert.That(list.Count, Is.EqualTo(2), "land and floor; the decoration is left out");

            PathObj floor = Other(list);
            Assert.That(floor.Z, Is.EqualTo(20));
            Assert.That(
                floor.Flags,
                Is.EqualTo(
                    (byte)(WalkRules.POF_IMPASSABLE_OR_SURFACE | WalkRules.POF_SURFACE)));
        }

        [Test]
        public void Water_blocks_and_has_no_surface()
        {
            PathObjList list;
            Assert.That(Objects(5, 2, out list), Is.True);

            Assert.That(list.Count, Is.EqualTo(1));
            Assert.That(
                list.Items[0].Flags,
                Is.EqualTo(WalkRules.POF_IMPASSABLE_OR_SURFACE),
                "water only blocks");
            Assert.That(list.Items[0].Z, Is.EqualTo(-5));
        }

        [Test]
        public void Void_land_has_nothing_on_it()
        {
            PathObjList list;
            Assert.That(Objects(6, 2, out list), Is.True, "inside the map");
            Assert.That(list.Count, Is.Zero, "but nothing there");
        }

        /// <summary>
        /// z = x*4 in block 2: at 2,18 the corners are 8 (top), 12 (right), 12 (bottom),
        /// 8 (left). The object's height is the average of the top and bottom corners, and it is
        /// stretched because a textured tile's corners differ.
        /// </summary>
        [Test]
        public void A_slope_reports_its_corners()
        {
            PathObjList list;
            Assert.That(Objects(2, 18, out list), Is.True);
            Assert.That(list.Count, Is.EqualTo(1));

            PathObj slope = list.Items[0];
            Assert.That(slope.Stretched, Is.True);
            Assert.That(slope.Z, Is.EqualTo(8), "lowest corner");
            Assert.That(slope.AverageZ, Is.EqualTo(10), "average of top and bottom");
            Assert.That(slope.Height, Is.EqualTo(2));
            Assert.That(slope.CornerTop, Is.EqualTo(8));
            Assert.That(slope.CornerRight, Is.EqualTo(12));
            Assert.That(slope.CornerBottom, Is.EqualTo(12));
            Assert.That(slope.CornerLeft, Is.EqualTo(8));
        }

        [Test]
        public void Outside_the_map_answers_false()
        {
            PathObjList list = new PathObjList();
            Assert.That(map.SelectFacet(4), Is.True);

            Assert.That(map.GetObjects(8, 0, list), Is.False);
            Assert.That(map.GetObjects(0, 1448, list), Is.False);
            Assert.That(map.GetObjects(-1, 0, list), Is.False);
        }

        [Test]
        public void The_dif_files_replace_the_blocks_they_list()
        {
            using (WalkMap dif = new WalkMap(FixtureDirectory, true, true))
            {
                Assert.That(dif.SelectFacet(4), Is.True);

                PathObjList list = new PathObjList();
                Assert.That(dif.GetObjects(3, 3, list), Is.True);
                Assert.That(list.Items[0].Z, Is.EqualTo(7), "mapdif4 lifts block 0 to 7");

                Assert.That(dif.GetObjects(1, 10, list), Is.True);
                Assert.That(list.Count, Is.EqualTo(2));

                PathObj wall = Other(list);
                Assert.That(wall.Height, Is.EqualTo(20), "stadif4 puts a wall there instead of the floor");
                Assert.That(wall.Z, Is.Zero);
            }
        }

        [Test]
        public void The_tiledata_format_is_guessed_from_its_size()
        {
            Assert.That(WalkMap.GuessNewTileData(494884), Is.True, "the fixture: new format");
            Assert.That(
                WalkMap.GuessNewTileData(512 * (4 + 32 * 26) + 3 * (4 + 32 * 37)),
                Is.False,
                "a whole old-format file");
        }

        [Test]
        public void Trammel_reads_its_own_files_when_the_install_has_them()
        {
            using (TempFolder temp = new TempFolder("tram"))
            {
                string dir = temp.Path;
                CopyFixture("tiledata.mul", dir);
                WriteFacet(dir, 0, 1);
                WriteFacet(dir, 1, 9);

                using (WalkMap trammel = new WalkMap(dir, true, false))
                {
                    PathObjList list = new PathObjList();

                    Assert.That(trammel.SelectFacet(1), Is.True);
                    Assert.That(trammel.FileNr, Is.EqualTo(1), "map1 and its statics");
                    Assert.That(trammel.GetObjects(3, 3, list), Is.True);
                    Assert.That(list.Items[0].Z, Is.EqualTo(9));
                    Assert.That(trammel.Width, Is.EqualTo(8), "one column of 512 blocks");
                    Assert.That(trammel.Height, Is.EqualTo(4096));
                }
            }
        }

        [Test]
        public void Trammel_falls_back_to_felucca_on_an_old_install()
        {
            using (TempFolder temp = new TempFolder("fel"))
            {
                string dir = temp.Path;
                CopyFixture("tiledata.mul", dir);
                WriteFacet(dir, 0, 1);
                File.Delete(Path.Combine(dir, "map1.mul"));

                using (WalkMap trammel = new WalkMap(dir, true, false))
                {
                    PathObjList list = new PathObjList();

                    Assert.That(trammel.SelectFacet(1), Is.True);
                    Assert.That(trammel.FileNr, Is.EqualTo(0), "an old install: Felucca's files");
                    Assert.That(trammel.GetObjects(3, 3, list), Is.True);
                    Assert.That(list.Items[0].Z, Is.EqualTo(1));
                }
            }
        }

        [Test]
        public void The_planner_walks_around_the_wall_and_the_stair()
        {
            // From 2,4 to 5,4 the wall (3,4) and the stair (4,4), whose bottom is too high to
            // step on from the ground, are in the way.
            Assert.That(map.SelectFacet(4), Is.True);

            PathPlanner planner = new PathPlanner();
            Assert.That(
                planner.Find(map, 4, 2, 4, 0, -1, 5, 4, 0, true, null),
                Is.EqualTo(PathResult.Ok));

            for (int i = 0; i < planner.StepCount; i++)
            {
                Assert.That(
                    planner.Steps[i].X == 3 && planner.Steps[i].Y == 4,
                    Is.False,
                    "not through the wall");
                Assert.That(
                    planner.Steps[i].X == 4 && planner.Steps[i].Y == 4,
                    Is.False,
                    "not over the stair");
            }

            Assert.That(planner.Steps[planner.StepCount - 1].X, Is.EqualTo(5));
            Assert.That(planner.Steps[planner.StepCount - 1].Y, Is.EqualTo(4));
        }

        /// <summary>
        /// Plans a few routes on the installed client's files, printing nodes and milliseconds.
        /// Explicit: it needs an install (<c>NEOEZUO_UO_DIR</c>, or the old <c>EUO_UO_DIR</c>) and
        /// takes seconds. The original read the EA install's registry key when the variable was
        /// unset; a test should not depend on the registry, so here the variable is the only way in.
        /// </summary>
        [Test]
        [Explicit("needs a UO client install in NEOEZUO_UO_DIR")]
        public void Routes_on_the_real_install_are_found()
        {
            string dir = Environment.GetEnvironmentVariable("NEOEZUO_UO_DIR")
                ?? Environment.GetEnvironmentVariable("EUO_UO_DIR");
            if (string.IsNullOrEmpty(dir) || !File.Exists(Path.Combine(dir, "tiledata.mul")))
            {
                Assert.Ignore("No UO client install found (set NEOEZUO_UO_DIR to its folder to run this test).");
            }

            dir = dir.TrimEnd('\\', '/') + Path.DirectorySeparatorChar;

            bool newTileData;
            using (FileStream tiledata = new FileStream(
                Path.Combine(dir, "tiledata.mul"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                newTileData = WalkMap.GuessNewTileData(tiledata.Length);
            }

            // x1 y1 x2 y2 on Felucca: around Britain's bank, Britain to its east side, to
            // Trinsic, to Minoc.
            int[,] routes =
            {
                { 1434, 1699, 1434, 1640 },
                { 1434, 1699, 1640, 1690 },
                { 1434, 1699, 1823, 2821 },
                { 1434, 1699, 2505, 552 },
            };

            using (WalkMap real = new WalkMap(dir, newTileData, false))
            {
                PathPlanner planner = new PathPlanner();

                if (!real.SelectFacet(0))
                {
                    Assert.Ignore("The install at " + dir + " has no Felucca map files.");
                }

                for (int i = 0; i < routes.GetLength(0); i++)
                {
                    int sx = routes[i, 0];
                    int sy = routes[i, 1];
                    int sz;
                    Assert.That(
                        StandNearest(real, ref sx, ref sy, out sz),
                        Is.True,
                        "a standable start near " + sx + "," + sy);

                    planner.AccuracyXY = 2;   // the default budgets, so this also checks they are enough

                    long started = Environment.TickCount64;
                    PathResult result = planner.Find(
                        real, 0, sx, sy, sz, -1, routes[i, 2], routes[i, 3], 0, false, null);
                    long elapsed = Environment.TickCount64 - started;

                    int turns = 0;
                    for (int k = 1; k < planner.StepCount; k++)
                    {
                        if (planner.Steps[k].Dir != planner.Steps[k - 1].Dir)
                        {
                            turns++;
                        }
                    }

                    TestContext.Out.WriteLine(
                        "  route " + sx + "," + sy + " -> " + routes[i, 2] + "," + routes[i, 3] +
                        ": " + PathPlanner.ResultName(result) + ", " + planner.StepCount +
                        " steps, " + turns + " turns, " + planner.Expanded + " nodes, " +
                        elapsed + " ms");

                    if (i <= 1)
                    {
                        Assert.That(result, Is.EqualTo(PathResult.Ok), "route " + (i + 1) + " in Britain is found");
                    }
                }
            }
        }

        /// <summary>The standable cell nearest to (x, y) (rings up to 8), its height in z.</summary>
        private static bool StandNearest(WalkSource source, ref int x, ref int y, out int z)
        {
            for (int radius = 0; radius <= 8; radius++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    for (int dy = -radius; dy <= radius; dy++)
                    {
                        if (Math.Abs(dx) != radius && Math.Abs(dy) != radius)
                        {
                            continue;
                        }

                        int test = 0;
                        if (WalkRules.StandZ(source, x + dx, y + dy, ref test))
                        {
                            x += dx;
                            y += dy;
                            z = test;
                            return true;
                        }
                    }
                }
            }

            z = 0;
            return false;
        }

        /// <summary>
        /// A facet-N set of one column of 512 blocks (Felucca/Trammel height), flat at
        /// <paramref name="landZ"/>, with no statics.
        /// </summary>
        private static void WriteFacet(string dir, int nr, int landZ)
        {
            byte[] block = new byte[196];
            for (int c = 0; c < 64; c++)
            {
                block[4 + c * 3] = 3;                       // grass
                block[4 + c * 3 + 2] = (byte)landZ;
            }

            string suffix = nr.ToString(System.Globalization.CultureInfo.InvariantCulture);
            using (FileStream file = File.Create(Path.Combine(dir, "map" + suffix + ".mul")))
            {
                for (int i = 0; i < 512; i++)
                {
                    file.Write(block, 0, block.Length);
                }
            }

            byte[] index = new byte[12];
            for (int i = 0; i < index.Length; i++)
            {
                index[i] = 0xFF;
            }

            using (FileStream file = File.Create(Path.Combine(dir, "staidx" + suffix + ".mul")))
            {
                for (int i = 0; i < 512; i++)
                {
                    file.Write(index, 0, index.Length);
                }
            }

            File.Create(Path.Combine(dir, "statics" + suffix + ".mul")).Dispose();
        }

        private static void CopyFixture(string name, string dir)
        {
            File.Copy(RepoPaths.ExistingFixture("walk", name), Path.Combine(dir, name), true);
        }

        /// <summary>A folder of this test's own under the temp directory, removed when the test ends.</summary>
        private sealed class TempFolder : IDisposable
        {
            public TempFolder(string name)
            {
                Path = System.IO.Path.Combine(
                    System.IO.Path.GetTempPath(),
                    "euo_walk_" + name + "_" +
                    Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
                Directory.CreateDirectory(Path);
            }

            public string Path { get; private set; }

            public void Dispose()
            {
                try
                {
                    Directory.Delete(Path, true);
                }
                catch (IOException)
                {
                    // A file still open: leaving a temp folder behind is not worth a failed test.
                }
            }
        }
    }
}
