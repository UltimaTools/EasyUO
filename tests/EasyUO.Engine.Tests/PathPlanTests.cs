// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using EasyUO.Engine.Pathfinding;
using NUnit.Framework;

namespace EasyUO.Engine.Tests
{
    /// <summary>
    /// Port of the Pascal <c>PathPlanTests.pas</c>: <c>uo/pathplan.pas</c>, the A* planner, on
    /// synthetic grids.
    ///
    /// Straight and diagonal paths, a wall with a gap, a goal nobody can reach, the budgets and
    /// the stop callback, accuracy, a goal on a tree, climbing stairs to an upper floor, the
    /// script's rules (blocks, avoid areas, links) and the turn cost.
    ///
    /// Several cases assert an exact step count and the exact cells visited, not merely that a
    /// path exists. That is deliberate: with unit step costs many paths are equally short, and
    /// which one is found is decided by the order the heap releases equal-cost entries. Those
    /// expectations are the original's, so they also pin the port's heap to the original's.
    /// </summary>
    [TestFixture]
    public class PathPlanTests
    {
        private const uint Wall = WalkRules.TDF_IMPASSABLE;
        private const uint Floor = WalkRules.TDF_SURFACE;
        private const uint Stair = WalkRules.TDF_SURFACE | WalkRules.TDF_BRIDGE;

        private WalkGridSource grid;
        private PathPlanner planner;

        [SetUp]
        public void SetUp()
        {
            grid = new WalkGridSource(64, 64);
            planner = new PathPlanner();
        }

        private PathResult Find(int sx, int sy, int gx, int gy)
        {
            return planner.Find(grid, 0, sx, sy, 0, -1, gx, gy, 0, false, null);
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

        private int Turns()
        {
            int result = 0;
            for (int i = 1; i < planner.StepCount; i++)
            {
                if (planner.Steps[i].Dir != planner.Steps[i - 1].Dir)
                {
                    result++;
                }
            }

            return result;
        }

        /// <summary>Every step is one tile in its own direction from the one before (links aside).</summary>
        private void AssertConnected()
        {
            for (int i = 1; i < planner.StepCount; i++)
            {
                if (planner.Steps[i].Dir == PathPlanner.DIR_LINK)
                {
                    continue;
                }

                int x = planner.Steps[i - 1].X + WalkRules.DirX[planner.Steps[i].Dir];
                int y = planner.Steps[i - 1].Y + WalkRules.DirY[planner.Steps[i].Dir];

                Assert.That(planner.Steps[i].X, Is.EqualTo(x), "step " + (i + 1) + " x");
                Assert.That(planner.Steps[i].Y, Is.EqualTo(y), "step " + (i + 1) + " y");
            }
        }

        /// <summary>An enclosure of walls with the goal inside, so the search can never reach it.</summary>
        private void BuildEnclosure()
        {
            for (int i = 37; i <= 43; i++)
            {
                grid.AddStatic(i, 37, 0, 20, Wall);
                grid.AddStatic(i, 43, 0, 20, Wall);
                grid.AddStatic(37, i, 0, 20, Wall);
                grid.AddStatic(43, i, 0, 20, Wall);
            }
        }

        [Test]
        public void A_straight_line_is_ten_steps_east()
        {
            Assert.That(Find(5, 10, 15, 10), Is.EqualTo(PathResult.Ok));
            Assert.That(planner.StepCount, Is.EqualTo(10));

            for (int i = 0; i < planner.StepCount; i++)
            {
                Assert.That(planner.Steps[i].Dir, Is.EqualTo(2), "east");
            }

            Assert.That(planner.Steps[9].X, Is.EqualTo(15));
            Assert.That(planner.Steps[9].Y, Is.EqualTo(10));
            Assert.That(planner.Steps[9].Z, Is.Zero);
        }

        [Test]
        public void A_diagonal_costs_the_same_as_a_straight_step()
        {
            Assert.That(Find(5, 5, 10, 10), Is.EqualTo(PathResult.Ok));
            Assert.That(
                planner.StepCount,
                Is.EqualTo(5),
                "five diagonal steps, as fast as five straight ones");
        }

        [Test]
        public void A_goal_that_is_the_start_is_no_steps()
        {
            Assert.That(Find(5, 5, 5, 5), Is.EqualTo(PathResult.Ok));
            Assert.That(planner.StepCount, Is.Zero);
        }

        [Test]
        public void A_wall_with_one_gap_is_crossed_at_the_gap()
        {
            for (int i = 0; i <= 63; i++)
            {
                if (i != 40)
                {
                    grid.AddStatic(20, i, 0, 20, Wall);
                }
            }

            Assert.That(Find(10, 10, 30, 10), Is.EqualTo(PathResult.Ok));
            Assert.That(OnPath(20, 40), Is.True, "through the gap");

            for (int i = 0; i <= 63; i++)
            {
                if (i != 40)
                {
                    Assert.That(OnPath(20, i), Is.False, "never on the wall");
                }
            }

            AssertConnected();
        }

        [Test]
        public void A_goal_nobody_can_reach_has_no_path()
        {
            BuildEnclosure();

            Assert.That(Find(5, 5, 40, 40), Is.EqualTo(PathResult.NoPath));
            Assert.That(planner.StepCount, Is.Zero);
        }

        [Test]
        public void The_node_budget_stops_the_search()
        {
            planner.MaxNodes = 10;

            Assert.That(Find(5, 5, 60, 60), Is.EqualTo(PathResult.Budget));
        }

        [Test]
        public void The_stop_callback_stops_the_search()
        {
            // An enclosed goal makes the search run through the whole grid, past the first check.
            BuildEnclosure();

            Assert.That(
                planner.Find(grid, 0, 5, 5, 0, -1, 40, 40, 0, false, () => true),
                Is.EqualTo(PathResult.Stopped));
        }

        [Test]
        public void Accuracy_stops_within_the_given_tiles()
        {
            planner.AccuracyXY = 3;

            Assert.That(Find(5, 10, 15, 10), Is.EqualTo(PathResult.Ok));
            Assert.That(planner.StepCount, Is.EqualTo(7));
            Assert.That(planner.Steps[6].X, Is.EqualTo(12));
        }

        [Test]
        public void A_goal_on_a_tree_ends_next_to_it()
        {
            grid.AddStatic(15, 10, 0, 20, Wall);

            Assert.That(Find(5, 10, 15, 10), Is.EqualTo(PathResult.Ok));
            Assert.That(planner.GoalNear, Is.True);
            Assert.That(planner.StepCount, Is.EqualTo(9));
            Assert.That(planner.Steps[8].X, Is.EqualTo(14));
        }

        [Test]
        public void Stairs_lead_to_an_upper_floor()
        {
            // Stairs going east at x 10..13 (z 0, 5, 10, 15), then an upper floor at 20 over
            // x 14..20.
            for (int x = 10; x <= 13; x++)
            {
                grid.AddStatic(x, 10, (x - 10) * 5, 5, Stair);
            }

            grid.AddStaticRect(14, 8, 20, 12, 20, 0, Floor);

            Assert.That(
                planner.Find(grid, 0, 5, 10, 0, -1, 18, 10, 20, true, null),
                Is.EqualTo(PathResult.Ok),
                "to the upper floor");
            Assert.That(planner.Steps[planner.StepCount - 1].Z, Is.EqualTo(20), "ends up there");
            Assert.That(OnPath(13, 10), Is.True, "by the stairs");
            AssertConnected();

            Assert.That(
                planner.Find(grid, 0, 5, 9, 0, -1, 18, 9, 0, true, null),
                Is.EqualTo(PathResult.Ok),
                "to the ground under it");
            Assert.That(planner.Steps[planner.StepCount - 1].Z, Is.Zero);
        }

        [Test]
        public void A_block_is_walked_around()
        {
            planner.AddBlock(0, 10, 5, 10, 15);

            Assert.That(Find(5, 10, 15, 10), Is.EqualTo(PathResult.Ok));

            for (int i = 5; i <= 15; i++)
            {
                Assert.That(OnPath(10, i), Is.False, "not through the block");
            }

            Assert.That(planner.StepCount, Is.GreaterThan(10));
            AssertConnected();
        }

        [Test]
        public void A_block_on_another_facet_is_ignored()
        {
            planner.AddBlock(1, 10, 5, 10, 15);

            Assert.That(Find(5, 10, 15, 10), Is.EqualTo(PathResult.Ok));
            Assert.That(planner.StepCount, Is.EqualTo(10));
        }

        [Test]
        public void RemoveBlocks_removes_only_the_overlapping_blocks()
        {
            planner.AddBlock(0, 10, 10, 12, 12);
            planner.AddBlock(0, 20, 20, 20, 20);
            planner.AddBlock(1, 11, 11, 11, 11);

            Assert.That(
                planner.RemoveBlocks(0, 11, 11, 11, 11),
                Is.EqualTo(1),
                "only the block overlapping 11,11 on facet 0");
            Assert.That(planner.Blocks.Count, Is.EqualTo(2));
        }

        [Test]
        public void An_avoid_area_is_walked_around()
        {
            planner.AddAvoid(0, 8, 6, 12, 14, 1000);   // each step inside costs 10 extra steps

            Assert.That(Find(5, 10, 15, 10), Is.EqualTo(PathResult.Ok));

            for (int x = 8; x <= 12; x++)
            {
                for (int y = 6; y <= 14; y++)
                {
                    Assert.That(OnPath(x, y), Is.False, "goes around the area");
                }
            }
        }

        [Test]
        public void A_link_crosses_a_wall()
        {
            for (int i = 0; i <= 63; i++)
            {
                grid.AddStatic(20, i, 0, 20, Wall);
            }

            Assert.That(Find(10, 10, 30, 10), Is.EqualTo(PathResult.NoPath), "no way across without the link");

            planner.AddLink(0, 19, 10, 0, 21, 10, 0, PathPlanner.STEP_COST);
            Assert.That(Find(10, 10, 30, 10), Is.EqualTo(PathResult.Ok));

            bool found = false;
            for (int i = 0; i < planner.StepCount; i++)
            {
                if (planner.Steps[i].Dir == PathPlanner.DIR_LINK)
                {
                    found = true;
                    Assert.That(planner.Steps[i].X, Is.EqualTo(21));
                    Assert.That(planner.Steps[i - 1].X, Is.EqualTo(19));
                }
            }

            Assert.That(found, Is.True, "a step through the link");
            AssertConnected();
        }

        [Test]
        public void The_turn_cost_keeps_a_path_straight()
        {
            Assert.That(Find(5, 5, 15, 8), Is.EqualTo(PathResult.Ok));
            Assert.That(planner.StepCount, Is.EqualTo(10), "ten steps: three diagonal, seven east");
            Assert.That(Turns(), Is.EqualTo(1), "one change of direction");
        }
    }
}
