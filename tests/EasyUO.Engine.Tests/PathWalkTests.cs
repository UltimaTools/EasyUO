// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Globalization;
using EasyUO.Engine.Pathfinding;
using NUnit.Framework;

namespace EasyUO.Engine.Tests
{
    /// <summary>
    /// Port of the Pascal <c>PathWalkTests.pas</c>: <c>uo/pathwalk.pas</c>, the walker, without a
    /// game client.
    ///
    /// A simulated client on a synthetic grid keeps the true world (the grid plus every object,
    /// doors shut) apart from what it shows the walker, so a test can hide a wall, refuse far
    /// waypoints, open a door, move a creature into the way or teleport. Its PathFind runs
    /// <see cref="PathWalker.ClientSearch"/> on the true world, as the real client does on what it
    /// has loaded, then walks the result one step every <c>StepMs</c>. Its CheckSteps answers the
    /// client's step check from the true world, as the client's own CalculateNewZ does. Time is
    /// simulated: Wait advances it, so a walk of minutes takes milliseconds.
    /// </summary>
    [TestFixture]
    public class PathWalkTests
    {
        // The made-up tiledata, as in WalkLiveTests.
        private const int WWall = 100;
        private const int WDoor = 102;
        private const int WRamp = 103;   // stairs the walker can't see: a bridge 8 high, stood on half way up

        /// <summary>A simulated client: the true world, the visible one, and simulated time.</summary>
        private sealed class SimClient : WalkClient
        {
            public LiveOverlay Truth;
            public LiveObj[] Visible = Array.Empty<LiveObj>();
            public LiveObj[] Hidden = Array.Empty<LiveObj>();

            public int X;
            public int Y;
            public int Z;
            public int Dir;
            public long T;
            public uint StepMs;

            public PathStep[] Queue = Array.Empty<PathStep>();
            public int QPos;
            public long NextAt;
            public bool Refused;

            public int PendingDir = -1;      // a walk-macro step waiting for the one before to end, -1 = none
            public long StepFree;            // when the character can step again
            public int AcceptDist;           // a PathFind farther than this is refused (0 = any)
            public int StallAfter;           // a PathFind walk ends after this many steps (0 = never)
            public bool Deaf;                // PathFind is taken without a word, and nothing happens

            public int BounceX = -1;         // a step onto this tile is shown, then the server puts the
            public int BounceY = -1;         //   character back
            public long BackAt;              // when it is put back, 0 = not pending
            public int BackX;
            public int BackY;
            public int TrapX = -1;           // any tile in this column sends the character back to its start
            public int StartX;
            public int StartY;
            public int StopAfter;            // Wait says "stopped" on this call (0 = never)
            public int Waits;
            public int PathFinds;
            public int StepsSent;
            public int BlockedSteps;         // steps the true world refused
            public int DoorsOpened;
            public int Refusals;
            public int MaxWpDist;            // the farthest PathFind target from the character

            public int TeleX = -1;           // a teleporter: stepping on it lands on (TeleX2, TeleY2)
            public int TeleY;
            public int TeleX2;
            public int TeleY2;

            public long SpawnAt;             // at this time Spawn appears (0 = never)
            public LiveObj Spawn;

            public readonly HashSet<string> Visits = new HashSet<string>();

            public bool CheckOn;             // CheckSteps answers (else it can't be asked)
            public bool CheckBlind;          // ... and refuses everything, the character's own tile included
            public int Checks;               // CheckSteps calls
            public int MaxCheckDist;         // the farthest tile asked about from the character

            public readonly HashSet<string> Asked = new HashSet<string>();   // every tile asked about

            public bool RunOn;               // the client's Always Run option
            public uint RunStepMs;           // a walk-macro step's time while Always Run is on (0 = StepMs)
            public bool IsMounted;
            public long LastStepAt;          // when Step was last called
            public long MinGap = long.MaxValue; // the shortest time between two Step calls

            public SimClient(WalkSource grid, TileInfoFunc info, int sx, int sy)
            {
                Truth = new LiveOverlay();
                Truth.Base = grid;
                Truth.TileInfo = info;
                Truth.SelfID = 1;
                Truth.OpenDoors = false;   // a shut door is shut
                X = sx;
                Y = sy;
                StepMs = 200;
                StartX = sx;
                StartY = sy;
            }

            public void Rebuild()
            {
                LiveObj[] all = new LiveObj[Visible.Length + Hidden.Length];
                Array.Copy(Visible, all, Visible.Length);
                Array.Copy(Hidden, 0, all, Visible.Length, Hidden.Length);
                Truth.SetObjects(all);
            }

            public void AddVisible(LiveObj obj)
            {
                Array.Resize(ref Visible, Visible.Length + 1);
                Visible[Visible.Length - 1] = obj;
                Rebuild();
            }

            public void AddHidden(LiveObj obj)
            {
                Array.Resize(ref Hidden, Hidden.Length + 1);
                Hidden[Hidden.Length - 1] = obj;
                Rebuild();
            }

            public bool Visited(int x, int y)
            {
                return Visits.Contains(Cell(x, y));
            }

            private static string Cell(int x, int y)
            {
                return x.ToString(CultureInfo.InvariantCulture) + "," +
                    y.ToString(CultureInfo.InvariantCulture);
            }

            private void MoveTo(int nx, int ny, int nz, int d)
            {
                if (nx == BounceX && ny == BounceY)
                {
                    BackX = X;
                    BackY = Y;
                    BackAt = T + StepMs;
                }

                if (nx == TrapX)
                {
                    nx = StartX;
                    ny = StartY;
                    Queue = Array.Empty<PathStep>();
                }

                X = nx;
                Y = ny;
                Z = nz;
                Dir = d;
                Visits.Add(Cell(X, Y));

                if (X == TeleX && Y == TeleY)
                {
                    X = TeleX2;
                    Y = TeleY2;
                    Queue = Array.Empty<PathStep>();
                }
            }

            public void Advance()
            {
                if (SpawnAt > 0 && T >= SpawnAt)
                {
                    SpawnAt = 0;
                    AddVisible(Spawn);
                }

                if (BackAt > 0 && T >= BackAt)
                {
                    BackAt = 0;
                    X = BackX;
                    Y = BackY;
                    Queue = Array.Empty<PathStep>();
                    PendingDir = -1;
                }

                // A walk-macro step: a new direction only turns the character, as in the client.
                if (PendingDir >= 0 && T >= StepFree)
                {
                    int d = PendingDir;
                    PendingDir = -1;
                    int nz;

                    if (d != Dir)
                    {
                        Dir = d;
                        StepFree = T + StepMs / 2;
                    }
                    else if (WalkRules.CanStep(Truth, X, Y, Z, d, out nz))
                    {
                        MoveTo(X + WalkRules.DirX[d], Y + WalkRules.DirY[d], nz, d);
                        if (RunOn && RunStepMs > 0)
                        {
                            StepFree = T + RunStepMs;
                        }
                        else
                        {
                            StepFree = T + StepMs;
                        }
                    }
                    else
                    {
                        BlockedSteps++;
                    }
                }

                while (QPos < Queue.Length && T >= NextAt)
                {
                    int nz;
                    if (WalkRules.CanStep(Truth, X, Y, Z, Queue[QPos].Dir, out nz))
                    {
                        MoveTo(Queue[QPos].X, Queue[QPos].Y, nz, Queue[QPos].Dir);
                        QPos++;
                    }
                    else
                    {
                        Queue = Array.Empty<PathStep>();
                    }

                    NextAt += StepMs;
                }
            }

            public override bool Position(out int x, out int y, out int z, out int dir, out int facet)
            {
                x = X;
                y = Y;
                z = Z;
                dir = Dir;
                facet = 0;
                return true;
            }

            public override void PathFind(int tx, int ty, int tz)
            {
                PathFinds++;

                int distance = Math.Max(Math.Abs(tx - X), Math.Abs(ty - Y));
                if (distance > MaxWpDist)
                {
                    MaxWpDist = distance;
                }

                Queue = Array.Empty<PathStep>();
                QPos = 0;
                if (Deaf)
                {
                    return;
                }

                PathStep[] path = Array.Empty<PathStep>();
                bool found = false;
                if (AcceptDist == 0 || distance <= AcceptDist)
                {
                    found = PathWalker.ClientSearch(
                            Truth, X, Y, Z, tx, ty, tz, PathWalker.CLIENT_SEARCH_POPS, 0, out path)
                        || PathWalker.ClientSearch(
                            Truth, X, Y, Z, tx, ty, tz, PathWalker.CLIENT_SEARCH_POPS, 1, out path);
                }

                if (found)
                {
                    Queue = path;
                    NextAt = T + StepMs;
                    if (StallAfter > 0 && Queue.Length > StallAfter)
                    {
                        Array.Resize(ref Queue, StallAfter);
                    }
                }
                else
                {
                    Refused = true;
                    Refusals++;
                }
            }

            /// <summary>Taken at once when the character is free, else when the step under way ends.</summary>
            public override void Step(int d)
            {
                if (StepsSent > 0 && T - LastStepAt < MinGap)
                {
                    MinGap = T - LastStepAt;
                }

                LastStepAt = T;
                StepsSent++;
                Queue = Array.Empty<PathStep>();
                PendingDir = d;
                Advance();
            }

            /// <summary>The door in front of the character opens: it is gone from the doorway.</summary>
            public override void OpenDoor()
            {
                DoorsOpened++;

                int doorX = X + WalkRules.DirX[Dir];
                int doorY = Y + WalkRules.DirY[Dir];

                int n = 0;
                for (int i = 0; i < Visible.Length; i++)
                {
                    if (!(Visible[i].X == doorX && Visible[i].Y == doorY && Visible[i].Graphic == WDoor))
                    {
                        Visible[n] = Visible[i];
                        n++;
                    }
                }

                Array.Resize(ref Visible, n);
                Rebuild();
            }

            public override void MarkJournal()
            {
                Refused = false;
            }

            public override bool CantGetThere()
            {
                bool result = Refused;
                Refused = false;
                return result;
            }

            public override void LiveObjects(int x, int y, out LiveObj[] objects)
            {
                objects = (LiveObj[])Visible.Clone();
            }

            public override bool CheckSteps(StepCheck[] checks)
            {
                Checks++;
                if (!CheckOn)
                {
                    return false;
                }

                for (int i = 0; i < checks.Length; i++)
                {
                    MaxCheckDist = Math.Max(
                        MaxCheckDist,
                        Math.Max(Math.Abs(checks[i].X - X), Math.Abs(checks[i].Y - Y)));
                    Asked.Add(Cell(checks[i].X, checks[i].Y));

                    int nz = checks[i].Z;
                    if (CheckBlind
                        || !WalkRules.CalculateNewZ(Truth, checks[i].X, checks[i].Y, ref nz, checks[i].Dir))
                    {
                        nz = -128;
                    }

                    checks[i].NewZ = nz;
                }

                return true;
            }

            public override long Now()
            {
                return T;
            }

            public override bool Wait(uint ms)
            {
                Waits++;
                if (StopAfter > 0 && Waits >= StopAfter)
                {
                    return false;
                }

                T += ms;
                Advance();
                return true;
            }

            public override bool Mounted()
            {
                return IsMounted;
            }
        }

        private WalkGridSource grid;
        private LiveOverlay overlay;
        private PathPlanner planner;
        private PathWalker walker;
        private SimClient sim;
        private List<string> lines;

        [SetUp]
        public void SetUp()
        {
            grid = new WalkGridSource(64, 64);
            overlay = new LiveOverlay();
            overlay.Base = grid;
            overlay.TileInfo = Info;
            overlay.SelfID = 1;
            planner = new PathPlanner();
            walker = new PathWalker(planner, overlay);
            sim = null;
            lines = new List<string>();
        }

        [TearDown]
        public void TearDown()
        {
            sim = null;
        }

        private void Collect(string line)
        {
            lines.Add(line);
        }

        private static bool Info(int graphic, out uint flags, out int height)
        {
            height = 20;
            switch (graphic)
            {
                case WWall:
                    flags = WalkRules.TDF_IMPASSABLE;
                    return true;

                case WDoor:
                    flags = WalkRules.TDF_IMPASSABLE | WalkRules.TDF_DOOR;
                    return true;

                case WRamp:
                    flags = WalkRules.TDF_SURFACE | WalkRules.TDF_BRIDGE;
                    height = 8;
                    return true;

                default:
                    flags = 0;
                    height = 0;
                    return false;
            }
        }

        private static LiveObj Item(int x, int y, int graphic, LiveKind kind = LiveKind.Item)
        {
            LiveObj item;
            item.X = x;
            item.Y = y;
            item.Z = 0;
            item.Graphic = graphic;
            item.Kind = kind;
            item.ID = 0x40000000 + (uint)(y * 64 + x);
            if (kind == LiveKind.Mobile)
            {
                item.ID = 1000 + (uint)(y * 64 + x);
            }

            return item;
        }

        private void Sim(int sx, int sy)
        {
            sim = new SimClient(grid, Info, sx, sy);
        }

        private WalkState Walk(int gx, int gy, WalkMode mode, uint timeoutMs = 600000)
        {
            walker.Mode = mode;
            if (!walker.Start(sim, gx, gy, 0, false, 0, false))
            {
                return walker.State;
            }

            return walker.Run(sim, timeoutMs);
        }

        /// <summary>A route due east from 0,10, n steps long.</summary>
        private static PathStep[] Straight(int n)
        {
            PathStep[] result = new PathStep[n];
            for (int i = 0; i < n; i++)
            {
                result[i].X = i + 1;
                result[i].Y = 10;
                result[i].Z = 0;
                result[i].Dir = 2;
            }

            return result;
        }

        private bool Logged(string text)
        {
            foreach (string line in lines)
            {
                if (line.Contains(text))
                {
                    return true;
                }
            }

            return false;
        }

        [Test]
        public void The_clients_search_finds_a_straight_path()
        {
            PathStep[] path;
            Assert.That(
                PathWalker.ClientSearch(
                    grid, 5, 5, 0, 15, 5, 0, PathWalker.CLIENT_SEARCH_POPS, 0, out path),
                Is.True);
            Assert.That(path.Length, Is.EqualTo(10));
            Assert.That(path[9].X, Is.EqualTo(15));
            Assert.That(path[9].Y, Is.EqualTo(5));
            Assert.That(path[0].Dir, Is.EqualTo(2));
        }

        /// <summary>
        /// A long wall between start and goal: the straight line leads into a pocket, and finding
        /// the way round takes more than the client's 500 positions, though not more than its hard
        /// 5000.
        /// </summary>
        [Test]
        public void The_clients_search_runs_out_of_budget()
        {
            grid.AddStaticRect(20, 0, 20, 58, 0, 20, WalkRules.TDF_IMPASSABLE);

            Assert.That(
                PathWalker.ClientSearch(
                    grid, 10, 30, 0, 30, 30, 0, PathWalker.CLIENT_SEARCH_POPS, 0),
                Is.False,
                "\"Can't get there\"");
            Assert.That(
                PathWalker.ClientSearch(
                    grid, 10, 30, 0, 30, 30, 0, PathWalker.CLIENT_SEARCH_CAP, 0),
                Is.True,
                "a bigger budget finds it");
        }

        [Test]
        public void The_clients_search_tolerates_eight_units_of_height()
        {
            Assert.That(
                PathWalker.ClientSearch(grid, 5, 5, 0, 10, 5, 8, PathWalker.CLIENT_SEARCH_POPS, 0),
                Is.True,
                "8 off is close enough");
            Assert.That(
                PathWalker.ClientSearch(grid, 5, 5, 0, 10, 5, 9, PathWalker.CLIENT_SEARCH_POPS, 0),
                Is.False,
                "9 is not");
        }

        [Test]
        public void The_clients_search_stops_one_tile_off()
        {
            grid.AddStatic(10, 5, 0, 20, WalkRules.TDF_IMPASSABLE);

            Assert.That(
                PathWalker.ClientSearch(grid, 5, 5, 0, 10, 5, 0, PathWalker.CLIENT_SEARCH_POPS, 0),
                Is.False);

            PathStep[] path;
            Assert.That(
                PathWalker.ClientSearch(
                    grid, 5, 5, 0, 10, 5, 0, PathWalker.CLIENT_SEARCH_POPS, 1, out path),
                Is.True);
            Assert.That(
                Math.Max(Math.Abs(path[path.Length - 1].X - 10), Math.Abs(path[path.Length - 1].Y - 5)),
                Is.EqualTo(1),
                "it stops next to the tile");
        }

        [Test]
        public void A_waypoint_stays_within_MaxDist()
        {
            // from the start (0,10), step i is i+1 tiles away
            Assert.That(
                PathWalker.WaypointCandidate(Straight(40), -1, 0, 10, 36, 18, null),
                Is.EqualTo(17),
                "step 18 is 18 tiles away, step 19 too far");
            Assert.That(
                PathWalker.WaypointCandidate(Straight(40), 9, 10, 10, 36, 18, null),
                Is.EqualTo(27),
                "from step 9, with the character there");
            Assert.That(
                PathWalker.WaypointCandidate(Straight(5), -1, 0, 10, 36, 18, null),
                Is.EqualTo(4),
                "the end of a short route");
        }

        [Test]
        public void A_waypoint_stays_within_the_lead()
        {
            Assert.That(PathWalker.WaypointCandidate(Straight(40), -1, 0, 10, 5, 18, null), Is.EqualTo(4));
            Assert.That(PathWalker.WaypointCandidate(Straight(40), 10, 11, 10, 2, 18, null), Is.EqualTo(12));
        }

        [Test]
        public void A_waypoint_stops_before_a_link_and_a_door()
        {
            PathStep[] steps = Straight(40);
            steps[6].Dir = PathPlanner.DIR_LINK;
            Assert.That(
                PathWalker.WaypointCandidate(steps, -1, 0, 10, 36, 18, null),
                Is.EqualTo(5),
                "stand on the link's start");

            steps = Straight(40);
            overlay.SetObjects(new[] { Item(9, 10, WDoor) });
            Assert.That(
                PathWalker.WaypointCandidate(steps, -1, 0, 10, 36, 18, overlay),
                Is.EqualTo(7),
                "stop before the door");
            Assert.That(
                PathWalker.WaypointCandidate(steps, 7, 8, 10, 36, 18, overlay),
                Is.EqualTo(7),
                "none: the door is next");
        }

        [Test]
        public void A_waypoint_is_none_when_the_next_step_is_too_far()
        {
            Assert.That(PathWalker.WaypointCandidate(Straight(40), 3, 30, 40, 36, 18, null), Is.EqualTo(3));
        }

        [Test]
        public void Already_there_arrives()
        {
            Sim(10, 10);

            Assert.That(Walk(10, 10, WalkMode.Steps), Is.EqualTo(WalkState.Arrived));
            Assert.That(sim.StepsSent, Is.Zero);
        }

        [Test]
        public void Steps_mode_walks_there()
        {
            Sim(5, 5);

            Assert.That(Walk(20, 9, WalkMode.Steps), Is.EqualTo(WalkState.Arrived));
            Assert.That(sim.X, Is.EqualTo(20));
            Assert.That(sim.Y, Is.EqualTo(9));
            Assert.That(sim.PathFinds, Is.Zero);
            Assert.That(sim.BlockedSteps, Is.Zero);
        }

        [Test]
        public void Client_mode_walks_there()
        {
            grid.AddStaticRect(10, 0, 10, 50, 0, 20, WalkRules.TDF_IMPASSABLE);
            grid.AddStaticRect(30, 13, 30, 63, 0, 20, WalkRules.TDF_IMPASSABLE);
            Sim(2, 2);

            Assert.That(Walk(60, 60, WalkMode.Client), Is.EqualTo(WalkState.Arrived));
            Assert.That(sim.X, Is.EqualTo(60));
            Assert.That(sim.Y, Is.EqualTo(60));
            Assert.That(sim.PathFinds, Is.GreaterThanOrEqualTo(4), "several waypoints");
            Assert.That(sim.MaxWpDist, Is.LessThanOrEqualTo(18), "each within 18 tiles");
            Assert.That(sim.Refusals, Is.Zero, "the client took every one");
            Assert.That(walker.ClientMode, Is.True);
        }

        /// <summary>A client that refuses anything farther than 6 tiles: the waypoints come nearer until it takes them.</summary>
        [Test]
        public void Client_refusals_bring_the_waypoints_nearer()
        {
            Sim(5, 30);
            sim.AcceptDist = 6;

            Assert.That(Walk(55, 30, WalkMode.Client), Is.EqualTo(WalkState.Arrived));
            Assert.That(sim.X, Is.EqualTo(55));
            Assert.That(sim.Refusals, Is.GreaterThanOrEqualTo(3), "refused at first");
            Assert.That(walker.Lead, Is.LessThan(36), "the lead came down");
        }

        /// <summary>A wall the walker can't see: the step into it is refused, its cell learned, the route replanned.</summary>
        [Test]
        public void A_refused_step_becomes_a_learned_block()
        {
            Sim(5, 5);
            sim.AddHidden(Item(12, 5, WWall));

            Assert.That(Walk(20, 5, WalkMode.Steps), Is.EqualTo(WalkState.Arrived));
            Assert.That(sim.X, Is.EqualTo(20));
            Assert.That(overlay.IsLearned(0, 12, 5), Is.True);
            Assert.That(walker.Replans, Is.GreaterThanOrEqualTo(1));
            Assert.That(sim.Visited(12, 5), Is.False);
        }

        /// <summary>
        /// The client walks to the tile next to a waypoint it can't reach, silently: the walker
        /// learns the waypoint's cell. Here that is the goal, so the walk ends next to it.
        /// </summary>
        [Test]
        public void The_client_stops_one_short_of_a_hidden_block()
        {
            Sim(5, 5);
            sim.AddHidden(Item(12, 5, WWall));

            Assert.That(Walk(12, 5, WalkMode.Client), Is.EqualTo(WalkState.Arrived));
            Assert.That(overlay.IsLearned(0, 12, 5), Is.True);
            Assert.That(Math.Max(Math.Abs(sim.X - 12), Math.Abs(sim.Y - 5)), Is.EqualTo(1), "next to the goal");
        }

        /// <summary>
        /// A creature steps onto the route ahead: the next refresh sees it and the walker goes round
        /// it, without ever being refused.
        /// </summary>
        [Test]
        public void A_creature_on_the_route_is_walked_around()
        {
            Sim(5, 30);
            sim.Spawn = Item(28, 30, 0, LiveKind.Mobile);
            sim.SpawnAt = 2000;

            Assert.That(PathWalker.StateName(Walk(45, 30, WalkMode.Steps)), Is.EqualTo("arrived"));
            Assert.That(sim.X, Is.EqualTo(45));
            Assert.That(walker.Replans, Is.GreaterThanOrEqualTo(1), "replanned");
            Assert.That(sim.BlockedSteps, Is.Zero, "it never walked into it");
            Assert.That(sim.Visited(28, 30), Is.False);
        }

        [Test]
        public void A_door_is_opened_and_walked_through()
        {
            grid.AddStaticRect(15, 0, 15, 4, 0, 20, WalkRules.TDF_IMPASSABLE);
            grid.AddStaticRect(15, 6, 15, 63, 0, 20, WalkRules.TDF_IMPASSABLE);
            Sim(10, 5);
            sim.AddVisible(Item(15, 5, WDoor));

            Assert.That(Walk(20, 5, WalkMode.Steps), Is.EqualTo(WalkState.Arrived));
            Assert.That(sim.X, Is.EqualTo(20));
            Assert.That(sim.DoorsOpened, Is.EqualTo(1));
        }

        [Test]
        public void A_door_is_opened_in_client_mode_too()
        {
            grid.AddStaticRect(15, 0, 15, 4, 0, 20, WalkRules.TDF_IMPASSABLE);
            grid.AddStaticRect(15, 6, 15, 63, 0, 20, WalkRules.TDF_IMPASSABLE);
            Sim(5, 5);
            sim.AddVisible(Item(15, 5, WDoor));

            Assert.That(Walk(30, 5, WalkMode.Client), Is.EqualTo(WalkState.Arrived));
            Assert.That(sim.X, Is.EqualTo(30));
            Assert.That(sim.DoorsOpened, Is.EqualTo(1));
            Assert.That(sim.Refusals, Is.Zero, "no waypoint past the shut door");
        }

        [Test]
        public void A_teleporter_link_is_followed()
        {
            grid.AddStaticRect(20, 0, 20, 63, 0, 20, WalkRules.TDF_IMPASSABLE);
            planner.AddLink(0, 18, 5, 0, 22, 5, 0, PathPlanner.STEP_COST);
            Sim(10, 5);
            sim.TeleX = 18;
            sim.TeleY = 5;
            sim.TeleX2 = 22;
            sim.TeleY2 = 5;

            Assert.That(Walk(30, 5, WalkMode.Steps), Is.EqualTo(WalkState.Arrived));
            Assert.That(sim.X, Is.EqualTo(30));
        }

        /// <summary>
        /// A gate or a ladder the walker can't use: it stops on the link's start; the script uses it
        /// and walks on.
        /// </summary>
        [Test]
        public void A_gate_link_stops_the_walk_with_link()
        {
            grid.AddStaticRect(20, 0, 20, 63, 0, 20, WalkRules.TDF_IMPASSABLE);
            planner.AddLink(0, 18, 5, 0, 22, 5, 0, PathPlanner.STEP_COST);
            Sim(10, 5);

            Assert.That(Walk(30, 5, WalkMode.Client), Is.EqualTo(WalkState.Link));
            Assert.That(sim.X, Is.EqualTo(18));
            Assert.That(sim.Y, Is.EqualTo(5));

            sim.X = 22;                         // the script used the gate
            Assert.That(walker.Start(sim, 30, 5, 0, false, 0, true), Is.True);
            Assert.That(walker.Run(sim, 600000), Is.EqualTo(WalkState.Arrived));
            Assert.That(sim.X, Is.EqualTo(30));
        }

        [Test]
        public void A_walk_that_runs_out_of_time_is_a_timeout()
        {
            Sim(2, 2);

            Assert.That(Walk(60, 60, WalkMode.Steps, 500), Is.EqualTo(WalkState.Timeout));
        }

        [Test]
        public void A_wait_that_returns_false_stops_the_walk()
        {
            Sim(2, 2);
            sim.StopAfter = 5;

            Assert.That(Walk(60, 60, WalkMode.Steps), Is.EqualTo(WalkState.Stopped));
        }

        /// <summary>Walls the walker can't see on every side: it learns them one by one, then has no route.</summary>
        [Test]
        public void A_walk_boxed_in_ends()
        {
            Sim(30, 30);
            for (int d = 0; d <= 7; d++)
            {
                sim.AddHidden(Item(30 + WalkRules.DirX[d], 30 + WalkRules.DirY[d], WWall));
            }

            WalkState state = Walk(40, 30, WalkMode.Steps);
            Assert.That(
                state == WalkState.Blocked || state == WalkState.Failed,
                Is.True,
                "blocked or failed, not " + state);
            Assert.That(overlay.LearnedCount, Is.GreaterThanOrEqualTo(4));
        }

        [Test]
        public void A_walk_on_an_existing_plan_finds_the_character_on_it()
        {
            Assert.That(
                planner.Find(overlay, 0, 5, 5, 0, -1, 40, 5, 0, false, null),
                Is.EqualTo(PathResult.Ok));
            Sim(15, 5);

            Assert.That(walker.Start(sim, 40, 5, 0, false, 0, true), Is.True);
            Assert.That(walker.Index, Is.EqualTo(9), "x 15 is step 10");
            Assert.That(walker.Run(sim, 600000), Is.EqualTo(WalkState.Arrived));
            Assert.That(sim.X, Is.EqualTo(40));
        }

        /// <summary>PATH SET LOG: a line for each decision, with the time since the walk started.</summary>
        [Test]
        public void The_log_says_what_happened()
        {
            Sim(5, 5);
            sim.AddHidden(Item(12, 5, WWall));
            walker.OnLog = Collect;

            Assert.That(Walk(20, 5, WalkMode.Steps), Is.EqualTo(WalkState.Arrived));

            Assert.That(Logged("start at 5,5,0 to 20,5 (acc 0), steps mode"), Is.True);
            Assert.That(Logged("step 7 refused: learned 12,5"), Is.True, "the refused step");
            Assert.That(Logged("full plan from 11,5,0: ok"), Is.True, "the replan");
            Assert.That(Logged("end: arrived at 20,5,0"), Is.True, "the end");
            Assert.That(lines[0], Is.EqualTo("     0  full plan from 5,5,0: ok, 15 steps"), "the time first, in ms");
        }

        /// <summary>
        /// The beta's own walk ends after a handful of steps: fresh waypoints keep it going, and an
        /// early end neither shrinks the lead nor makes a learned block.
        /// </summary>
        [Test]
        public void A_client_walk_that_ends_early_is_not_a_refusal()
        {
            Sim(5, 30);
            sim.StallAfter = 5;

            Assert.That(Walk(55, 30, WalkMode.Client), Is.EqualTo(WalkState.Arrived));
            Assert.That(sim.X, Is.EqualTo(55));
            Assert.That(sim.Y, Is.EqualTo(30));
            Assert.That(sim.Refusals, Is.Zero, "no refusals");
            Assert.That(overlay.LearnedCount, Is.Zero, "no learned blocks");
            Assert.That(walker.Lead, Is.EqualTo(36), "the lead never shrank");
            Assert.That(sim.PathFinds, Is.GreaterThanOrEqualTo(10), "a waypoint every few steps");
            Assert.That(
                sim.T,
                Is.LessThan(11500),
                "50 steps of 200 ms, without stopping: " +
                sim.T.ToString(CultureInfo.InvariantCulture) + " ms");
        }

        /// <summary>
        /// The walk ends one tile before the waypoint, here the goal: the walker takes that step
        /// itself. (EndSteps 1 here: stopping next to the waypoint is the case that matters.)
        /// </summary>
        [Test]
        public void A_client_stopping_next_to_the_waypoint_steps_onto_it()
        {
            Sim(5, 30);
            sim.StallAfter = 5;
            walker.KeepAliveSteps = 1000;
            walker.EndSteps = 1;

            Assert.That(Walk(11, 30, WalkMode.Client), Is.EqualTo(WalkState.Arrived));
            Assert.That(sim.X, Is.EqualTo(11), "on the goal itself");
            Assert.That(overlay.LearnedCount, Is.Zero);
            Assert.That(sim.StepsSent, Is.GreaterThanOrEqualTo(1), "one step with the walk macro");
        }

        /// <summary>A client that takes every PathFind and never walks: after one wait, the walker steps.</summary>
        [Test]
        public void A_client_that_never_starts_gets_steps()
        {
            Sim(5, 30);
            sim.Deaf = true;

            Assert.That(Walk(15, 30, WalkMode.Client), Is.EqualTo(WalkState.Arrived));
            Assert.That(sim.X, Is.EqualTo(15));
            Assert.That(sim.PathFinds, Is.EqualTo(1), "one waypoint, then steps");
            Assert.That(
                sim.T,
                Is.LessThan(5000),
                "without trying nearer ones first: " + sim.T.ToString(CultureInfo.InvariantCulture) + " ms");
        }

        /// <summary>
        /// The server refuses a step the client has already shown and puts the character back: after
        /// the second time, the tile is a learned block and the walk goes round it. As walked live
        /// near a house.
        /// </summary>
        [Test]
        public void A_tile_the_character_is_put_back_off_is_learned()
        {
            Sim(5, 30);
            sim.BounceX = 15;
            sim.BounceY = 30;
            walker.OnLog = Collect;

            WalkState state = Walk(25, 30, WalkMode.Client);
            Assert.That(PathWalker.StateName(state), Is.EqualTo("arrived"));
            Assert.That(sim.X, Is.EqualTo(25));
            Assert.That(overlay.IsLearned(0, 15, 30), Is.True);
        }

        /// <summary>
        /// A column that sends the character back to its start whenever it gets there: the walk keeps
        /// moving, but never gets closer than that column, so it ends.
        /// </summary>
        [Test]
        public void A_walk_that_gets_no_closer_ends()
        {
            Sim(5, 30);
            sim.TrapX = 15;

            WalkState state = Walk(25, 30, WalkMode.Steps);
            Assert.That(
                state == WalkState.Failed || state == WalkState.Blocked,
                Is.True,
                "failed or blocked, not " + state);
            Assert.That(
                sim.T,
                Is.LessThan(120000),
                "in reasonable time: " + sim.T.ToString(CultureInfo.InvariantCulture) + " ms");
        }

        /// <summary>The default: single steps, even where the client's pathfinder is known.</summary>
        [Test]
        public void Auto_mode_walks_in_steps()
        {
            Sim(5, 30);

            Assert.That(Walk(15, 30, WalkMode.Auto), Is.EqualTo(WalkState.Arrived));
            Assert.That(walker.ClientMode, Is.False);
            Assert.That(sim.PathFinds, Is.Zero);
            Assert.That(sim.X, Is.EqualTo(15));
        }

        /// <summary>
        /// Facing south-east, 22 tiles due east: a straight line, not 11 + 11 diagonal steps (as
        /// walked live before the facing was left out of the plan).
        /// </summary>
        [Test]
        public void Facing_south_east_does_not_bend_the_route()
        {
            Sim(5, 30);
            sim.Dir = 3;
            walker.Mode = WalkMode.Steps;

            Assert.That(walker.Start(sim, 27, 30, 0, false, 0, false), Is.True);
            Assert.That(walker.Steps.Length, Is.EqualTo(22));

            for (int i = 0; i < walker.Steps.Length; i++)
            {
                Assert.That(walker.Steps[i].Dir, Is.EqualTo(2), "step " + (i + 1) + " east");
            }
        }

        // The client check.

        /// <summary>
        /// A wall the overlay can't see but the client can: the check learns it before the character
        /// gets there, so no step is ever refused.
        /// </summary>
        [Test]
        public void The_client_check_learns_a_hidden_wall_before_stepping()
        {
            Sim(5, 5);
            sim.CheckOn = true;
            sim.AddHidden(Item(12, 5, WWall));

            Assert.That(Walk(20, 5, WalkMode.Steps), Is.EqualTo(WalkState.Arrived));
            Assert.That(sim.X, Is.EqualTo(20));
            Assert.That(overlay.IsLearned(0, 12, 5), Is.True, "learned");
            Assert.That(sim.BlockedSteps, Is.Zero, "never walked into it");
            Assert.That(sim.Visited(12, 5), Is.False);
            Assert.That(sim.Checks, Is.GreaterThanOrEqualTo(1));
        }

        /// <summary>
        /// A house the overlay lacks, 8 by 11, across the route: the probe round the first refused
        /// tile learns a block of it at once, so the walk gets round it in a few replans, never
        /// refused.
        /// </summary>
        [Test]
        public void The_client_check_learns_a_hidden_house_in_few_replans()
        {
            Sim(5, 7);
            sim.CheckOn = true;
            for (int y = 2; y <= 12; y++)
            {
                for (int x = 15; x <= 22; x++)
                {
                    sim.AddHidden(Item(x, y, WWall));
                }
            }

            walker.OnLog = Collect;

            Assert.That(Walk(35, 7, WalkMode.Steps), Is.EqualTo(WalkState.Arrived));
            Assert.That(sim.X, Is.EqualTo(35));
            Assert.That(sim.BlockedSteps, Is.Zero, "never walked into it");
            Assert.That(
                overlay.LearnedCount,
                Is.GreaterThanOrEqualTo(30),
                "learned a block of it: " + overlay.LearnedCount);
            Assert.That(walker.Replans, Is.LessThanOrEqualTo(6), "in few replans: " + walker.Replans);
            Assert.That(Logged("client check round "), Is.True);
        }

        /// <summary>
        /// The diagonal from 7,7 to 8,8 needs both 8,7 and 7,8 free; the client refuses 8,7, so that
        /// flank is learned and the route goes another way.
        /// </summary>
        [Test]
        public void The_client_check_refuses_a_diagonal_by_its_flank()
        {
            Sim(5, 5);
            sim.CheckOn = true;
            sim.AddHidden(Item(8, 7, WWall));
            walker.OnLog = Collect;

            Assert.That(Walk(15, 15, WalkMode.Steps), Is.EqualTo(WalkState.Arrived));
            Assert.That(overlay.IsLearned(0, 8, 7), Is.True, "the flank learned");
            Assert.That(Logged("refused at 8,7"), Is.True);
            Assert.That(sim.BlockedSteps, Is.Zero);
        }

        /// <summary>A shut door the walker opens: the client refuses it, as any shut door, but it is not learned.</summary>
        [Test]
        public void The_client_check_leaves_a_door_to_open()
        {
            grid.AddStaticRect(15, 0, 15, 4, 0, 20, WalkRules.TDF_IMPASSABLE);
            grid.AddStaticRect(15, 6, 15, 63, 0, 20, WalkRules.TDF_IMPASSABLE);
            Sim(10, 5);
            sim.CheckOn = true;
            sim.AddVisible(Item(15, 5, WDoor));
            walker.OnLog = Collect;

            Assert.That(Walk(20, 5, WalkMode.Steps), Is.EqualTo(WalkState.Arrived));
            Assert.That(sim.X, Is.EqualTo(20));
            Assert.That(sim.DoorsOpened, Is.EqualTo(1));
            Assert.That(Logged("15,5 refused, a door to open"), Is.True);
        }

        /// <summary>
        /// A creature on the route with mobiles ignored: the client refuses its tile, but the check
        /// leaves it to the overlay rather than learning it for a minute.
        /// </summary>
        [Test]
        public void The_client_check_leaves_a_mobile()
        {
            Sim(5, 30);
            sim.CheckOn = true;
            overlay.IgnoreMobiles = true;
            sim.AddVisible(Item(12, 30, 0, LiveKind.Mobile));
            walker.OnLog = Collect;
            walker.Mode = WalkMode.Steps;

            Assert.That(walker.Start(sim, 20, 30, 0, false, 0, false), Is.True);
            walker.Tick(sim);

            Assert.That(Logged("12,30 refused, a mobile there"), Is.True);
            Assert.That(overlay.IsLearned(0, 12, 30), Is.False);
        }

        /// <summary>
        /// A client that refuses even the character's own tile hasn't loaded the area: its answer is
        /// dropped, and the hidden wall is found the old way, by a refused step.
        /// </summary>
        [Test]
        public void The_client_check_is_dropped_when_the_characters_own_tile_is_refused()
        {
            Sim(5, 5);
            sim.CheckOn = true;
            sim.CheckBlind = true;
            sim.AddHidden(Item(12, 5, WWall));
            walker.OnLog = Collect;

            Assert.That(Walk(20, 5, WalkMode.Steps), Is.EqualTo(WalkState.Arrived));
            Assert.That(Logged("own tile refused, answer dropped"), Is.True);
            Assert.That(overlay.LearnedCount, Is.EqualTo(1), "only the refused step learned");
            Assert.That(sim.BlockedSteps, Is.GreaterThanOrEqualTo(1));
        }

        [Test]
        public void The_client_check_without_an_answer_changes_nothing()
        {
            Sim(5, 5);
            sim.AddHidden(Item(12, 5, WWall));

            Assert.That(Walk(20, 5, WalkMode.Steps), Is.EqualTo(WalkState.Arrived));
            Assert.That(sim.Checks, Is.GreaterThanOrEqualTo(1), "asked");
            Assert.That(overlay.LearnedCount, Is.EqualTo(1), "found by a refused step");
            Assert.That(sim.BlockedSteps, Is.GreaterThanOrEqualTo(1));
        }

        /// <summary>
        /// Nothing farther than CheckDist from the character is asked about (the character may be a
        /// step ahead of what the walker last saw); 0 asks nothing.
        /// </summary>
        [Test]
        public void The_client_check_stays_within_CheckDist()
        {
            Sim(5, 30);
            sim.CheckOn = true;

            Assert.That(Walk(50, 30, WalkMode.Steps), Is.EqualTo(WalkState.Arrived));
            Assert.That(
                sim.MaxCheckDist,
                Is.GreaterThanOrEqualTo(walker.CheckDist - 1),
                "looked ahead: " + sim.MaxCheckDist);
            Assert.That(
                sim.MaxCheckDist,
                Is.LessThanOrEqualTo(walker.CheckDist + 1),
                "no farther: " + sim.MaxCheckDist);

            sim = null;
            Sim(5, 30);
            sim.CheckOn = true;
            walker.CheckDist = 0;

            Assert.That(Walk(50, 30, WalkMode.Steps), Is.EqualTo(WalkState.Arrived));
            Assert.That(sim.Checks, Is.Zero);
        }

        /// <summary>The route jumps from 18,5 to 22,5: the tiles between are never asked about.</summary>
        [Test]
        public void The_client_check_never_asks_across_a_link()
        {
            grid.AddStaticRect(20, 0, 20, 63, 0, 20, WalkRules.TDF_IMPASSABLE);
            planner.AddLink(0, 18, 5, 0, 22, 5, 0, PathPlanner.STEP_COST);
            Sim(10, 5);
            sim.CheckOn = true;
            sim.TeleX = 18;
            sim.TeleY = 5;
            sim.TeleX2 = 22;
            sim.TeleY2 = 5;

            Assert.That(Walk(30, 5, WalkMode.Steps), Is.EqualTo(WalkState.Arrived));
            Assert.That(sim.X, Is.EqualTo(30));
            Assert.That(sim.Checks, Is.GreaterThanOrEqualTo(2));
            Assert.That(sim.Asked.Contains("19,5"), Is.False);
            Assert.That(sim.Asked.Contains("20,5"), Is.False);
            Assert.That(sim.Asked.Contains("21,5"), Is.False);
        }

        /// <summary>
        /// Stairs the overlay can't see: the client lands the character 4 up, and the route takes
        /// that height rather than its own.
        /// </summary>
        [Test]
        public void The_client_check_takes_the_clients_height()
        {
            Sim(5, 5);
            sim.CheckOn = true;
            for (int x = 10; x <= 13; x++)
            {
                sim.AddHidden(Item(x, 5, WRamp));
            }

            walker.OnLog = Collect;

            Assert.That(Walk(20, 5, WalkMode.Steps), Is.EqualTo(WalkState.Arrived));
            Assert.That(Logged("step 5 (10,5) lands at 4, planned 0"), Is.True);
            Assert.That(sim.BlockedSteps, Is.Zero);
            Assert.That(overlay.LearnedCount, Is.Zero);
        }

        // The mounted pace.

        /// <summary>
        /// With Always Run on, the client takes a step in 100 ms. On foot the steps still go out
        /// StepGapMs apart; mounted they go out MountGapMs apart, so the walk takes clearly less
        /// time (live, a mounted run had been held to a mounted walk's pace).
        /// </summary>
        [Test]
        public void Mounted_steps_go_out_faster()
        {
            Sim(5, 5);
            sim.RunOn = true;
            sim.RunStepMs = 100;

            Assert.That(Walk(25, 5, WalkMode.Steps), Is.EqualTo(WalkState.Arrived));
            long onFoot = sim.T;
            Assert.That(sim.MinGap, Is.GreaterThanOrEqualTo(200), "on foot, never closer than StepGapMs");
            sim = null;

            Sim(5, 5);
            sim.RunOn = true;
            sim.RunStepMs = 100;
            sim.IsMounted = true;

            Assert.That(Walk(25, 5, WalkMode.Steps), Is.EqualTo(WalkState.Arrived));
            long mounted = sim.T;
            Assert.That(sim.MinGap, Is.GreaterThanOrEqualTo(100), "mounted, never closer than MountGapMs");
            Assert.That(
                mounted * 10 < onFoot * 7,
                Is.True,
                "mounted " + mounted + " ms, on foot " + onFoot + " ms");
        }
    }
}
