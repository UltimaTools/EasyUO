// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using EasyUO.Engine.Pathfinding;
using NUnit.Framework;

namespace EasyUO.Engine.Tests
{
    /// <summary>
    /// Port of the Pascal <c>WalkRulesTests.pas</c>: <c>uo/walkrules.pas</c>, the step rules the
    /// client itself uses, against synthetic grids.
    ///
    /// Each case is a small map whose expected answer follows from the rules by hand: walls, the
    /// diagonal corner rule, the two-unit climb limit, stairs (stand half way up), head room, a
    /// bridge over water, a floor above the ground, void land, and the sloped-land heights
    /// <see cref="WalkRules.CalcMinMaxZ"/> takes from the corners. A rule that is wrong here is a
    /// walker that gets stuck or walks through a wall.
    /// </summary>
    [TestFixture]
    public class WalkRulesTests
    {
        private const uint Wall = WalkRules.TDF_IMPASSABLE;
        private const uint Floor = WalkRules.TDF_SURFACE;
        private const uint Stair = WalkRules.TDF_SURFACE | WalkRules.TDF_BRIDGE;
        private const uint Water = WalkRules.TDF_IMPASSABLE | WalkRules.TDF_WET;

        private WalkGridSource grid;

        [SetUp]
        public void SetUp()
        {
            grid = new WalkGridSource(20, 20);
        }

        private bool Step(int x, int y, int z, int direction, out int newZ)
        {
            return WalkRules.CanStep(grid, x, y, z, direction, out newZ);
        }

        [Test]
        public void Flat_ground_allows_all_directions()
        {
            for (int direction = 0; direction <= 7; direction++)
            {
                int newZ;

                Assert.That(Step(5, 5, 0, direction, out newZ), Is.True, "direction " + direction);
                Assert.That(newZ, Is.Zero, "direction " + direction);
            }
        }

        [Test]
        public void A_wall_blocks()
        {
            grid.AddStatic(6, 5, 0, 20, Wall);

            int newZ;
            Assert.That(Step(5, 5, 0, 2, out newZ), Is.False, "east into the wall");
            Assert.That(Step(5, 5, 0, 0, out newZ), Is.True, "north is open");
        }

        /// <summary>A diagonal needs both straight steps beside it: the client will not cut a corner.</summary>
        [Test]
        public void A_diagonal_needs_both_sides()
        {
            grid.AddStatic(6, 5, 0, 20, Wall);   // east of 5,5

            int newZ;
            Assert.That(Step(5, 5, 0, 1, out newZ), Is.False, "north-east: the east side is a wall");
            Assert.That(Step(5, 5, 0, 3, out newZ), Is.False, "south-east: the east side is a wall");
            Assert.That(Step(5, 5, 0, 7, out newZ), Is.True, "north-west is clear");
        }

        [Test]
        public void A_two_unit_step_up_is_allowed()
        {
            grid.AddStatic(6, 5, 0, 2, Floor);   // a surface 2 high: within the climb limit

            int newZ;
            Assert.That(Step(5, 5, 0, 2, out newZ), Is.True);
            Assert.That(newZ, Is.EqualTo(2));
        }

        [Test]
        public void A_five_unit_step_up_is_blocked()
        {
            grid.AddStatic(6, 5, 0, 5, Floor);

            int newZ;
            Assert.That(Step(5, 5, 0, 2, out newZ), Is.False);
        }

        [Test]
        public void Stepping_down_falls_to_the_ground()
        {
            grid.AddStatic(5, 5, 0, 10, Floor);   // standing on a 10-high platform at 5,5

            int newZ;
            Assert.That(Step(5, 5, 10, 2, out newZ), Is.True, "stepping off a platform");
            Assert.That(newZ, Is.Zero);
        }

        /// <summary>
        /// A staircase going east: stairs 5 high at z 0, 5, 10, 15. On a bridge a character stands
        /// half way up, and may climb onto the next one from there.
        /// </summary>
        [Test]
        public void Stairs_can_be_climbed()
        {
            for (int x = 6; x <= 9; x++)
            {
                grid.AddStatic(x, 5, (x - 6) * 5, 5, Stair);
            }

            int z = 0;
            for (int x = 5; x <= 8; x++)
            {
                int newZ;

                Assert.That(Step(x, 5, z, 2, out newZ), Is.True, "onto stair " + (x + 1));
                Assert.That(newZ, Is.EqualTo((x - 5) * 5 + 2), "stair " + (x + 1));
                z = newZ;
            }
        }

        [Test]
        public void A_low_ceiling_blocks()
        {
            grid.AddStatic(6, 5, 10, 5, Wall);   // a beam 10 above the ground: less head room than 16

            int newZ;
            Assert.That(Step(5, 5, 0, 2, out newZ), Is.False);
        }

        [Test]
        public void Exactly_enough_head_room_allows()
        {
            grid.AddStatic(6, 5, 16, 5, Wall);   // exactly 16 of head room

            int newZ;
            Assert.That(Step(5, 5, 0, 2, out newZ), Is.True);
            Assert.That(newZ, Is.Zero);
        }

        [Test]
        public void Water_blocks()
        {
            grid.SetLand(6, 5, -5, Water);

            int newZ;
            Assert.That(Step(5, 5, 0, 2, out newZ), Is.False);
        }

        [Test]
        public void A_bridge_carries_over_water()
        {
            for (int x = 6; x <= 8; x++)
            {
                grid.SetLand(x, 5, -5, Water);
                grid.AddStatic(x, 5, 0, 0, Floor);   // the planks
            }

            int z = 0;
            for (int x = 5; x <= 8; x++)
            {
                int newZ;

                Assert.That(Step(x, 5, z, 2, out newZ), Is.True, "across the bridge at " + (x + 1));
                Assert.That(newZ, Is.Zero);
                z = newZ;
            }
        }

        /// <summary>
        /// An upper floor at 20 over both cells: from the ground the character walks under it, from
        /// the floor it stays on it.
        /// </summary>
        [Test]
        public void A_floor_above_the_ground_does_not_block_it()
        {
            grid.AddStatic(5, 5, 20, 0, Floor);
            grid.AddStatic(6, 5, 20, 0, Floor);

            int newZ;
            Assert.That(Step(5, 5, 0, 2, out newZ), Is.True, "under the floor");
            Assert.That(newZ, Is.Zero, "under the floor");

            Assert.That(Step(5, 5, 20, 2, out newZ), Is.True, "on the floor");
            Assert.That(newZ, Is.EqualTo(20), "on the floor");
        }

        [Test]
        public void Void_land_blocks()
        {
            grid.SetLand(6, 5, 0, 0, WalkGridSource.Void);

            int newZ;
            Assert.That(Step(5, 5, 0, 2, out newZ), Is.False);
        }

        [Test]
        public void Outside_the_map_blocks()
        {
            int newZ;
            Assert.That(Step(0, 5, 0, 6, out newZ), Is.False, "west of x 0");
            Assert.That(Step(5, 19, 0, 4, out newZ), Is.False, "south of the last row");
        }

        [Test]
        public void StandZ_finds_the_nearest_surface()
        {
            grid.AddStatic(3, 3, 0, 20, Wall);   // a tree

            int z = 0;
            Assert.That(WalkRules.StandZ(grid, 3, 3, ref z), Is.False, "nothing stands on a tree");

            z = 0;
            Assert.That(WalkRules.StandZ(grid, 4, 4, ref z), Is.True, "open ground");
            Assert.That(z, Is.Zero);

            grid.AddStatic(8, 8, 20, 0, Floor);

            z = 18;
            Assert.That(WalkRules.StandZ(grid, 8, 8, ref z), Is.True);
            Assert.That(z, Is.EqualTo(20), "the floor is nearest to 18");

            z = 3;
            Assert.That(WalkRules.StandZ(grid, 8, 8, ref z), Is.True);
            Assert.That(z, Is.Zero, "the ground is nearest to 3");
        }

        /// <summary>
        /// A sloped land tile, corners top 0, right 10, bottom 10, left 0, standing height 5.
        /// Leaving it, ClassicUO's <c>CalculateCurrentAverageZ</c> takes the height of the edge
        /// walked over: the right corner alone east, the right and top averaged north-east, and
        /// the average of two for a straight step.
        /// </summary>
        [Test]
        public void Sloped_land_gives_the_height_of_the_edge_walked_over()
        {
            PathObjList list = new PathObjList();

            PathObj land = default(PathObj);
            land.Flags = (byte)(WalkRules.POF_IMPASSABLE_OR_SURFACE
                | WalkRules.POF_SURFACE | WalkRules.POF_BRIDGE);
            land.IsLand = true;
            land.Stretched = true;
            land.Z = 0;
            land.AverageZ = 5;
            land.Height = 5;
            land.CornerTop = 0;
            land.CornerRight = 10;
            land.CornerBottom = 10;
            land.CornerLeft = 0;

            list.Items[0] = land;
            list.Count = 1;

            int minZ;
            int maxZ;

            WalkRules.CalcMinMaxZ(list, 5, 2, out minZ, out maxZ);   // east: right and bottom
            Assert.That(minZ, Is.EqualTo(10), "east min");
            Assert.That(maxZ, Is.EqualTo(12), "east max");

            WalkRules.CalcMinMaxZ(list, 5, 0, out minZ, out maxZ);   // north: right and top, averaged
            Assert.That(minZ, Is.EqualTo(5), "north min");
            Assert.That(maxZ, Is.EqualTo(7), "north max");

            WalkRules.CalcMinMaxZ(list, 5, 1, out minZ, out maxZ);   // north-east: the right corner alone
            Assert.That(minZ, Is.EqualTo(10), "north-east min");
            Assert.That(maxZ, Is.EqualTo(12), "north-east max");
        }

        [Test]
        public void Static_flags_follow_the_original_rules()
        {
            PathObj obj;

            Assert.That(
                WalkRules.StaticPathObj(0, 5, 0, out obj),
                Is.False,
                "a static that neither blocks nor carries is left out");

            Assert.That(WalkRules.StaticPathObj(Wall | WalkRules.TDF_BRIDGE, 10, 3, out obj), Is.True);
            Assert.That(obj.Flags, Is.EqualTo(WalkRules.POF_IMPASSABLE_OR_SURFACE),
                "impassable: no surface or bridge bits");
            Assert.That(obj.AverageZ, Is.EqualTo(3 + 5),
                "a bridge stands half way up even when impassable");

            Assert.That(WalkRules.StaticPathObj(Stair, 5, 0, out obj), Is.True);
            Assert.That(obj.Flags, Is.EqualTo(
                (byte)(WalkRules.POF_IMPASSABLE_OR_SURFACE | WalkRules.POF_SURFACE
                    | WalkRules.POF_BRIDGE)));
            Assert.That(obj.AverageZ, Is.EqualTo(2));
            Assert.That(obj.Height, Is.EqualTo(5));
        }
    }
}
