// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System.Globalization;
using EasyUO.Engine.Pathfinding;
using NUnit.Framework;

namespace EasyUO.Engine.Tests
{
    /// <summary>
    /// Port of the Pascal <c>WalkLiveTests.pas</c>: <c>uo/walklive.pas</c>, the walker's live
    /// overlay, on a synthetic grid with a made-up tiledata (<see cref="Info"/>): items, house
    /// pieces and mobiles on top of the map, doors left out at a cost, the character never in its
    /// own way, learned blocks and their expiry, and a refresh replacing what was there.
    /// </summary>
    [TestFixture]
    public class WalkLiveTests
    {
        // The graphics of the made-up tiledata.
        private const int GWall = 100;
        private const int GTable = 101;
        private const int GDoor = 102;
        private const int GPlant = 103;   // neither blocks nor can be stood on
        private const int GSlab = 104;    // a floor piece of a house: a surface 1 high

        private WalkGridSource grid;
        private LiveOverlay overlay;
        private PathPlanner planner;

        [SetUp]
        public void SetUp()
        {
            grid = new WalkGridSource(64, 64);
            overlay = new LiveOverlay();
            overlay.Base = grid;
            overlay.TileInfo = Info;
            overlay.SelfID = 1;
            planner = new PathPlanner();
        }

        private static bool Info(int graphic, out uint flags, out int height)
        {
            switch (graphic)
            {
                case GWall:
                    flags = WalkRules.TDF_IMPASSABLE;
                    height = 20;
                    return true;

                case GTable:
                    flags = WalkRules.TDF_SURFACE;
                    height = 5;
                    return true;

                case GDoor:
                    flags = WalkRules.TDF_IMPASSABLE | WalkRules.TDF_DOOR;
                    height = 20;
                    return true;

                case GPlant:
                    flags = 0;
                    height = 3;
                    return true;

                case GSlab:
                    flags = WalkRules.TDF_SURFACE;
                    height = 1;
                    return true;

                default:
                    flags = 0;
                    height = 0;
                    return false;
            }
        }

        private static LiveObj Obj(
            int x, int y, int z, int graphic, LiveKind kind = LiveKind.Item, uint id = 0x40000001)
        {
            LiveObj obj;
            obj.X = x;
            obj.Y = y;
            obj.Z = z;
            obj.Graphic = graphic;
            obj.Kind = kind;
            obj.ID = id;
            return obj;
        }

        private void Put(params LiveObj[] objs)
        {
            overlay.SetObjects(objs);
        }

        private bool Stand(int x, int y, out int z)
        {
            z = 0;
            return WalkRules.StandZ(overlay, x, y, ref z);
        }

        private bool OnPath(int x, int y)
        {
            for (int i = 0; i < planner.StepCount; i++)
            {
                if (planner.Steps[i].X == x && planner.Steps[i].Y == y)
                {
                    return true;
                }
            }

            return false;
        }

        [Test]
        public void With_no_objects_the_overlay_answers_as_the_map()
        {
            Assert.That(overlay.ObjectCount, Is.Zero);

            PathObjList a = new PathObjList();
            PathObjList b = new PathObjList();
            Assert.That(overlay.GetObjects(10, 10, a), Is.True);
            Assert.That(grid.GetObjects(10, 10, b), Is.True);
            Assert.That(a.Count, Is.EqualTo(b.Count));

            Assert.That(overlay.GetObjects(-1, 10, a), Is.False, "outside the map, as the map");

            int z;
            Assert.That(Stand(10, 10, out z), Is.True);
            Assert.That(z, Is.Zero);

            int newZ;
            Assert.That(WalkRules.CanStep(overlay, 10, 10, 0, 2, out newZ), Is.True);
            Assert.That(overlay.CellCost(10, 10), Is.Zero);
        }

        [Test]
        public void An_item_blocks()
        {
            Put(Obj(11, 10, 0, GWall));

            int z;
            int newZ;
            Assert.That(Stand(11, 10, out z), Is.False, "nobody stands in the crate");
            Assert.That(WalkRules.CanStep(overlay, 10, 10, 0, 2, out newZ), Is.False);
            Assert.That(WalkRules.StandZ(grid, 11, 10, ref z), Is.True, "the map itself is unchanged");
            Assert.That(Stand(12, 10, out z), Is.True, "the cell beside it is free");
        }

        [Test]
        public void A_table_raises_the_floor()
        {
            Put(Obj(20, 20, 0, GTable));

            int z = 10;
            Assert.That(WalkRules.StandZ(overlay, 20, 20, ref z), Is.True);
            Assert.That(z, Is.EqualTo(5), "on top of the table");
        }

        [Test]
        public void An_unknown_or_harmless_graphic_changes_nothing()
        {
            Put(Obj(11, 10, 0, 999), Obj(12, 10, 0, GPlant));
            Assert.That(overlay.ObjectCount, Is.EqualTo(2));

            int z;
            int newZ;
            Assert.That(WalkRules.CanStep(overlay, 10, 10, 0, 2, out newZ), Is.True);
            Assert.That(WalkRules.CanStep(overlay, 11, 10, 0, 2, out newZ), Is.True);
            Assert.That(Stand(12, 10, out z), Is.True);
            Assert.That(z, Is.Zero);
        }

        [Test]
        public void House_pieces_count_as_statics()
        {
            // a wall piece and, inside, a floor raised to 7
            Put(
                Obj(30, 30, 0, GWall, LiveKind.Multi, 0),
                Obj(31, 30, 6, GSlab, LiveKind.Multi, 0));

            int z;
            Assert.That(Stand(30, 30, out z), Is.False);

            z = 7;
            Assert.That(WalkRules.StandZ(overlay, 31, 30, ref z), Is.True);
            Assert.That(z, Is.EqualTo(7));
        }

        [Test]
        public void A_mobile_blocks_unless_mobiles_are_ignored()
        {
            Put(Obj(11, 10, 0, 0x190, LiveKind.Mobile, 0x123));

            int newZ;
            Assert.That(
                WalkRules.CanStep(overlay, 10, 10, 0, 2, out newZ), Is.False, "a creature is in the way");

            overlay.IgnoreMobiles = true;
            Assert.That(WalkRules.CanStep(overlay, 10, 10, 0, 2, out newZ), Is.True, "walk through it");
        }

        [Test]
        public void The_character_is_never_in_its_own_way()
        {
            Put(Obj(10, 10, 0, 0x190, LiveKind.Mobile, 1));

            int newZ;
            Assert.That(
                WalkRules.CanStep(overlay, 10, 10, 0, 2, out newZ),
                Is.True,
                "the character can step off its own cell");
            Assert.That(WalkRules.CanStep(overlay, 11, 10, 0, 6, out newZ), Is.True, "and back onto it");
        }

        [Test]
        public void A_door_is_open_at_a_cost()
        {
            Put(Obj(11, 10, 0, GDoor));

            int newZ;
            Assert.That(overlay.DoorAt(11, 10), Is.True);
            Assert.That(overlay.DoorAt(12, 10), Is.False);
            Assert.That(WalkRules.CanStep(overlay, 10, 10, 0, 2, out newZ), Is.True, "the walker opens it");
            Assert.That(overlay.CellCost(11, 10), Is.EqualTo(50));
            Assert.That(overlay.CellCost(12, 10), Is.Zero);

            overlay.DoorCost = 120;
            Assert.That(overlay.CellCost(11, 10), Is.EqualTo(120));
        }

        [Test]
        public void A_door_is_shut_when_doors_are_off()
        {
            Put(Obj(11, 10, 0, GDoor));
            overlay.OpenDoors = false;

            int newZ;
            Assert.That(WalkRules.CanStep(overlay, 10, 10, 0, 2, out newZ), Is.False);
            Assert.That(overlay.CellCost(11, 10), Is.Zero);
            Assert.That(overlay.DoorAt(11, 10), Is.True, "still a door");
        }

        /// <summary>A door on a cell with a house piece is a player house's: a wall, unless OpenHouseDoors.</summary>
        [Test]
        public void A_house_door_stays_shut()
        {
            Put(
                Obj(11, 10, 0, GDoor),
                Obj(11, 10, 0, GSlab, LiveKind.Multi, 0),
                Obj(11, 20, 0, GDoor));

            int newZ;
            Assert.That(WalkRules.CanStep(overlay, 10, 10, 0, 2, out newZ), Is.False, "the house door");
            Assert.That(overlay.DoorAt(11, 10), Is.False);
            Assert.That(overlay.CellCost(11, 10), Is.Zero);
            Assert.That(
                WalkRules.CanStep(overlay, 10, 20, 0, 2, out newZ), Is.True, "a door elsewhere still opens");
            Assert.That(overlay.DoorAt(11, 20), Is.True);

            overlay.OpenHouseDoors = true;
            Assert.That(WalkRules.CanStep(overlay, 10, 10, 0, 2, out newZ), Is.True, "doors all");
            Assert.That(overlay.DoorAt(11, 10), Is.True);
        }

        [Test]
        public void The_planner_goes_around_a_live_wall()
        {
            // a live wall across x=20, y 0..40: the map alone would go straight through
            LiveObj[] wall = new LiveObj[41];
            for (int y = 0; y <= 40; y++)
            {
                wall[y] = Obj(20, y, 0, GWall);
            }

            overlay.SetObjects(wall);

            Assert.That(
                planner.Find(grid, 0, 10, 10, 0, -1, 30, 10, 0, false, null),
                Is.EqualTo(PathResult.Ok));
            Assert.That(planner.StepCount, Is.EqualTo(20), "the map alone: straight");

            Assert.That(
                planner.Find(overlay, 0, 10, 10, 0, -1, 30, 10, 0, false, null),
                Is.EqualTo(PathResult.Ok));
            Assert.That(OnPath(20, 41), Is.True, "round the end of the wall");

            for (int y = 0; y <= 40; y++)
            {
                Assert.That(OnPath(20, y), Is.False);
            }
        }

        [Test]
        public void A_refresh_replaces_what_was_there()
        {
            Put(Obj(11, 10, 0, GWall));

            int z;
            Assert.That(Stand(11, 10, out z), Is.False);

            Put(Obj(12, 10, 0, GWall));
            Assert.That(Stand(11, 10, out z), Is.True, "the crate was moved");
            Assert.That(Stand(12, 10, out z), Is.False);

            overlay.ClearObjects();
            Assert.That(Stand(12, 10, out z), Is.True);
            Assert.That(overlay.ObjectCount, Is.Zero);
        }

        /// <summary>Thousands of objects, several on a cell, as a house gives: every cell finds its own.</summary>
        [Test]
        public void Thousands_of_objects_on_a_grid_each_land_on_their_own_cell()
        {
            LiveObj[] objects = new LiveObj[40 * 40 * 2];
            int n = 0;
            for (int y = 10; y <= 49; y++)
            {
                for (int x = 10; x <= 49; x++)
                {
                    objects[n] = Obj(x, y, 0, GSlab, LiveKind.Multi, 0);
                    n++;

                    objects[n] = (x + y) % 3 == 0
                        ? Obj(x, y, 1, GWall, LiveKind.Multi, 0)
                        : Obj(x, y, 1, GPlant, LiveKind.Multi, 0);
                    n++;
                }
            }

            overlay.SetObjects(objects);
            Assert.That(overlay.ObjectCount, Is.EqualTo(n));

            for (int y = 10; y <= 49; y++)
            {
                for (int x = 10; x <= 49; x++)
                {
                    int z;
                    Assert.That(
                        Stand(x, y, out z),
                        Is.EqualTo((x + y) % 3 != 0),
                        x.ToString(CultureInfo.InvariantCulture) + "," +
                        y.ToString(CultureInfo.InvariantCulture));
                }
            }

            int outside;
            Assert.That(Stand(5, 5, out outside), Is.True, "outside the house");
        }

        [Test]
        public void A_learned_block_expires()
        {
            overlay.Learn(0, 15, 15, 1000, 500);

            Assert.That(overlay.LearnedCount, Is.EqualTo(1));
            Assert.That(overlay.IsLearned(0, 15, 15), Is.True);

            int z;
            Assert.That(Stand(15, 15, out z), Is.False, "nothing stands on a learned block");

            overlay.Expire(1499);
            Assert.That(Stand(15, 15, out z), Is.False, "it lasts 500 ms");

            overlay.Expire(1500);
            Assert.That(overlay.LearnedCount, Is.Zero);
            Assert.That(Stand(15, 15, out z), Is.True, "then it is gone");
        }

        [Test]
        public void A_learned_block_belongs_to_its_own_facet()
        {
            overlay.Facet = 0;
            overlay.Learn(1, 15, 15, 0, 60000);

            int z;
            Assert.That(Stand(15, 15, out z), Is.True, "learned on Trammel, walking Felucca");

            overlay.Facet = 1;
            Assert.That(Stand(15, 15, out z), Is.False);
        }

        [Test]
        public void Learning_again_renews_a_block_and_unlearning_removes_it()
        {
            overlay.Learn(0, 15, 15, 1000, 500);
            overlay.Learn(0, 15, 15, 2000, 500);
            Assert.That(overlay.LearnedCount, Is.EqualTo(1), "one block, renewed");

            overlay.Expire(2400);

            int z;
            Assert.That(Stand(15, 15, out z), Is.False);

            overlay.Learn(0, 16, 15, 2000, 500);
            overlay.Unlearn(0, 15, 15);
            Assert.That(overlay.LearnedCount, Is.EqualTo(1));
            Assert.That(Stand(15, 15, out z), Is.True);
            Assert.That(Stand(16, 15, out z), Is.False);

            overlay.ClearLearned();
            Assert.That(Stand(16, 15, out z), Is.True);
        }
    }
}
