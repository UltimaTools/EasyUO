// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;

namespace EasyUO.Engine.Pathfinding
{
    /// <summary>What the last <see cref="PathPlanner.Find"/> ended as; <c>#PathState</c>'s words.</summary>
    public enum PathResult
    {
        Ok,
        NoPath,
        Budget,
        Timeout,
        Stopped,
    }

    /// <summary>One step of a route: where it lands and the direction taken to get there.</summary>
    public struct PathStep
    {
        public int X;
        public int Y;
        public int Z;

        /// <summary>0..7 as <c>#CharDir</c>, or <see cref="PathPlanner.DIR_LINK"/> for a link.</summary>
        public int Dir;
    }

    /// <summary>A block (cost unused) or an avoid area, on one facet.</summary>
    public struct PathRect
    {
        public int Facet;
        public int X1;
        public int Y1;
        public int X2;
        public int Y2;
        public int Cost;
    }

    /// <summary>An extra edge -- a teleporter, a gate, a ladder -- with its own cost.</summary>
    public struct PathLink
    {
        public int Facet;
        public int X1;
        public int Y1;
        public int Z1;
        public int X2;
        public int Y2;
        public int Z2;
        public int Cost;
    }

    /// <summary>
    /// The pathfinder's planner: an A* search over (x, y, z) positions on one facet, with the step
    /// rules of <see cref="WalkRules"/>, on any <see cref="WalkSource"/>. Pure logic -- no client,
    /// no files -- which is why the tests can run it on synthetic grids.
    ///
    /// Costs are in hundredths of a step (<see cref="STEP_COST"/> = 100). A diagonal costs the same
    /// as a straight step because in UO it takes the same time. A change of direction adds
    /// <see cref="TurnCost"/>, since the client turns before it steps. Avoid areas add their cost
    /// to every step that ends inside them, and the source's <see cref="WalkSource.CellCost"/>
    /// (the walker's live overlay: doors) to every step onto the cell. Links are extra edges with
    /// their own cost.
    ///
    /// The heuristic is the Chebyshev distance in steps times <see cref="Heuristic"/> percent. At
    /// the default 100 the search is exact; above it is a weighted A*: on Felucca, 120 expanded
    /// about half the nodes from Britain to Minoc, but the path was ~4% longer with twice the turns.
    ///
    /// The turn cost looks at the direction of the step that reached a node, and nodes are keyed by
    /// (x, y, z) only, as in ClassicUO's own pathfinder. That keeps the search small; a path where
    /// turning early would have saved a turn may be missed.
    ///
    /// Budgets: <see cref="MaxNodes"/> expanded nodes, <see cref="TimeoutMs"/> milliseconds, and a
    /// search box around start and goal (<see cref="Margin"/> tiles on every side, widened for
    /// links that start inside it). Without them a goal that cannot be reached (an island, a
    /// closed room) would search the whole facet.
    ///
    /// The search reads the cell it expands once for all eight directions, and a diagonal reuses
    /// the two straight steps beside it: the same check <see cref="WalkRules.CanStep"/> makes, done
    /// once. If nothing can stand on the goal itself (a tree, a rock, a chest) and
    /// <see cref="AccuracyXY"/> is 0, the path ends next to it, as ClassicUO's WalkTo does
    /// (<see cref="GoalNear"/> says so).
    ///
    /// The heap and the hash table are transcribed as they are -- not replaced with
    /// <c>SortedSet</c> or a dictionary -- because the order in which equal-cost nodes leave the
    /// heap decides which of two equally short paths is found, and the original's choices are part
    /// of what a script's own route looks like.
    /// </summary>
    public sealed class PathPlanner
    {
        /// <summary>One step, in the units every cost here uses.</summary>
        public const int STEP_COST = 100;

        /// <summary>The direction of a step through a link.</summary>
        public const int DIR_LINK = 8;

        /// <summary>The eight directions, straight steps first so a diagonal can ask about them.</summary>
        private static readonly int[] ExpandOrder = { 0, 2, 4, 6, 1, 3, 5, 7 };

        /// <summary>A link starts from a height within this many units of its own.</summary>
        public const int LINK_Z_RANGE = 5;

        private struct Node
        {
            public int X;
            public int Y;
            public short Z;

            /// <summary>The step that reached it; -1 = none.</summary>
            public sbyte Dir;

            public bool Closed;
            public int G;
            public int H;
            public int Parent;
        }

        private struct HeapItem
        {
            public int F;
            public int Node;
        }

        private Node[] nodes = Array.Empty<Node>();
        private int nodeCount;
        private int[] hash = Array.Empty<int>();
        private int hashMask;
        private HeapItem[] heap = Array.Empty<HeapItem>();
        private int heapCount;

        // the rules of the facet being searched
        private List<PathRect> blocks = new List<PathRect>();
        private List<PathRect> avoids = new List<PathRect>();
        private List<PathLink> links = new List<PathLink>();

        // the search in progress
        private int goalX;
        private int goalY;
        private int goalZ;
        private bool hasGoalZ;
        private int accuracy;
        private int boxX1;
        private int boxY1;
        private int boxX2;
        private int boxY2;

        /// <summary>Arrive within this many tiles of the goal.</summary>
        public int AccuracyXY;

        /// <summary>And, when the goal has a height, within this many units of it.</summary>
        public int AccuracyZ;

        public int MaxNodes;
        public int TimeoutMs;
        public int Margin;
        public int TurnCost;

        /// <summary>Percent.</summary>
        public int Heuristic;

        /// <summary>The rules, for every facet.</summary>
        public readonly List<PathRect> Blocks = new List<PathRect>();

        public readonly List<PathRect> Avoids = new List<PathRect>();

        public readonly List<PathLink> Links = new List<PathLink>();

        /// <summary>Where the last search started (the walker finds the character on it).</summary>
        public int StartX;

        public int StartY;
        public int StartZ;
        public int StartFacet;

        /// <summary>The route of the last search; <see cref="StepCount"/> entries are meaningful.</summary>
        public PathStep[] Steps = Array.Empty<PathStep>();

        public int StepCount;

        /// <summary>Nodes the search expanded.</summary>
        public int Expanded;

        /// <summary>The goal could not be stood on: the path ends next to it.</summary>
        public bool GoalNear;

        public PathPlanner()
        {
            ResetOptions();
        }

        /// <summary>The word <c>#PathState</c> shows for a result.</summary>
        public static string ResultName(PathResult result)
        {
            switch (result)
            {
                case PathResult.Ok:
                    return "ok";

                case PathResult.NoPath:
                    return "nopath";

                case PathResult.Budget:
                    return "budget";

                case PathResult.Timeout:
                    return "timeout";

                case PathResult.Stopped:
                    return "stopped";

                default:
                    return "";
            }
        }

        public void ResetOptions()
        {
            AccuracyXY = 0;
            AccuracyZ = 5;
            MaxNodes = 1000000;   // as TazUO's long-range pathfinder; Britain to Minoc takes ~450k
            TimeoutMs = 5000;
            Margin = 100;
            TurnCost = 30;
            Heuristic = 100;      // exact; 120 halves the nodes but walks ~4% further with twice the turns
        }

        public void AddBlock(int facet, int x1, int y1, int x2, int y2)
        {
            Blocks.Add(MakeRect(facet, x1, y1, x2, y2, 0));
        }

        /// <summary>Removes the blocks overlapping the area; answers how many.</summary>
        public int RemoveBlocks(int facet, int x1, int y1, int x2, int y2)
        {
            PathRect r = MakeRect(facet, x1, y1, x2, y2, 0);
            int removed = 0;

            for (int i = Blocks.Count - 1; i >= 0; i--)
            {
                PathRect block = Blocks[i];
                if (block.Facet == facet
                    && block.X1 <= r.X2 && block.X2 >= r.X1
                    && block.Y1 <= r.Y2 && block.Y2 >= r.Y1)
                {
                    Blocks.RemoveAt(i);
                    removed++;
                }
            }

            return removed;
        }

        public void AddAvoid(int facet, int x1, int y1, int x2, int y2, int cost)
        {
            Avoids.Add(MakeRect(facet, x1, y1, x2, y2, cost));
        }

        public void AddLink(
            int facet, int x1, int y1, int z1, int x2, int y2, int z2, int cost)
        {
            PathLink link = new PathLink();
            link.Facet = facet;
            link.X1 = x1;
            link.Y1 = y1;
            link.Z1 = z1;
            link.X2 = x2;
            link.Y2 = y2;
            link.Z2 = z2;
            link.Cost = cost;
            Links.Add(link);
        }

        public void ClearRules(bool clearBlocks, bool clearAvoids, bool clearLinks)
        {
            if (clearBlocks)
            {
                Blocks.Clear();
            }

            if (clearAvoids)
            {
                Avoids.Clear();
            }

            if (clearLinks)
            {
                Links.Clear();
            }
        }

        /// <summary>
        /// Plans from (sx, sy, sz), facing <paramref name="startDir"/> (-1 when unknown), to
        /// (gx, gy) and gz when <paramref name="hasGoalZ"/>, on the facet the source answers for;
        /// <paramref name="facet"/> only picks the rules. <paramref name="stop"/>, when not null,
        /// interrupts the search when it becomes true.
        /// </summary>
        public PathResult Find(
            WalkSource source,
            int facet,
            int sx, int sy, int sz, int startDir,
            int gx, int gy, int gz,
            bool goalHasZ,
            Func<bool> stop)
        {
            StepCount = 0;
            Steps = Array.Empty<PathStep>();
            StartX = sx;
            StartY = sy;
            StartZ = sz;
            StartFacet = facet;
            Expanded = 0;
            GoalNear = false;
            nodeCount = 0;
            heapCount = 0;
            if (hash.Length == 0)
            {
                Rehash(1 << 16);
            }
            else
            {
                for (int i = 0; i < hash.Length; i++)
                {
                    hash[i] = -1;
                }
            }

            goalX = gx;
            goalY = gy;
            goalZ = gz;
            hasGoalZ = goalHasZ;
            accuracy = AccuracyXY;
            if (accuracy < 0)
            {
                accuracy = 0;
            }

            PrepareRules(facet, sx, sy);

            // Nothing to stand on at the goal: arrive next to it instead.
            if (accuracy == 0)
            {
                int testZ = goalHasZ ? gz : sz;
                if (Blocked(gx, gy) || !WalkRules.StandZ(source, gx, gy, ref testZ))
                {
                    accuracy = 1;
                    GoalNear = true;
                }
            }

            int start = AddNode(sx, sy, sz);
            nodes[start].G = 0;
            nodes[start].H = Heur(sx, sy);
            nodes[start].Parent = -1;
            nodes[start].Dir = (startDir >= 0 && startDir <= 7) ? (sbyte)startDir : (sbyte)(-1);
            Push(nodes[start].H, start);

            long started = Environment.TickCount64;

            while (Pop(out int node, out int f))
            {
                // stale: the node was relaxed again after this entry was pushed
                if (nodes[node].Closed || f != nodes[node].G + nodes[node].H)
                {
                    continue;
                }

                nodes[node].Closed = true;
                if (AtGoal(nodes[node]))
                {
                    Reconstruct(node);
                    return PathResult.Ok;
                }

                Expanded++;
                if (Expanded > MaxNodes)
                {
                    return PathResult.Budget;
                }

                if ((Expanded & 1023) == 0)
                {
                    if (stop != null && stop())
                    {
                        return PathResult.Stopped;
                    }

                    if (Environment.TickCount64 - started > TimeoutMs)
                    {
                        return PathResult.Timeout;
                    }
                }

                Expand(source, node);
            }

            return PathResult.NoPath;
        }

        private static bool Inside(in PathRect r, int x, int y)
        {
            return x >= r.X1 && x <= r.X2 && y >= r.Y1 && y <= r.Y2;
        }

        private static PathRect MakeRect(int facet, int x1, int y1, int x2, int y2, int cost)
        {
            PathRect r;
            r.Facet = facet;
            r.X1 = Math.Min(x1, x2);
            r.X2 = Math.Max(x1, x2);
            r.Y1 = Math.Min(y1, y2);
            r.Y2 = Math.Max(y1, y2);
            r.Cost = cost;
            return r;
        }

        /// <summary>
        /// Cardinal arithmetic, as the original: the xor of three multiplied coordinates, masked to
        /// the table. Kept as it is so the probing order -- and with it which equal-cost node the
        /// search finds first -- stays identical.
        /// </summary>
        private int HashOf(int x, int y, int z)
        {
            uint mixed = (uint)x * 73856093u
                ^ (uint)y * 19349663u
                ^ (uint)(z + 128) * 83492791u;
            return (int)(mixed & (uint)hashMask);
        }

        private void Rehash(int newSize)
        {
            hash = new int[newSize];
            for (int i = 0; i < newSize; i++)
            {
                hash[i] = -1;
            }

            hashMask = newSize - 1;

            for (int i = 0; i < nodeCount; i++)
            {
                int h = HashOf(nodes[i].X, nodes[i].Y, nodes[i].Z);
                while (hash[h] >= 0)
                {
                    h = (h + 1) & hashMask;
                }

                hash[h] = i;
            }
        }

        private int FindNode(int x, int y, int z)
        {
            int h = HashOf(x, y, z);

            while (true)
            {
                int result = hash[h];
                if (result < 0)
                {
                    return result;
                }

                if (nodes[result].X == x && nodes[result].Y == y && nodes[result].Z == z)
                {
                    return result;
                }

                h = (h + 1) & hashMask;
            }
        }

        private int AddNode(int x, int y, int z)
        {
            if (nodeCount >= nodes.Length)
            {
                Array.Resize(ref nodes, nodes.Length * 2 + 1024);
            }

            int result = nodeCount;
            nodeCount++;
            nodes[result].X = x;
            nodes[result].Y = y;
            nodes[result].Z = (short)z;
            nodes[result].Closed = false;

            if (nodeCount * 2 > hash.Length)
            {
                Rehash(hash.Length * 2);
            }
            else
            {
                int h = HashOf(x, y, z);
                while (hash[h] >= 0)
                {
                    h = (h + 1) & hashMask;
                }

                hash[h] = result;
            }

            return result;
        }

        private void Push(int f, int node)
        {
            if (heapCount >= heap.Length)
            {
                Array.Resize(ref heap, heap.Length * 2 + 1024);
            }

            HeapItem item;
            item.F = f;
            item.Node = node;

            int i = heapCount;
            heapCount++;
            while (i > 0)
            {
                int p = (i - 1) >> 1;
                if (heap[p].F <= f)
                {
                    break;
                }

                heap[i] = heap[p];
                i = p;
            }

            heap[i] = item;
        }

        private bool Pop(out int node, out int f)
        {
            node = 0;
            f = 0;
            if (heapCount == 0)
            {
                return false;
            }

            node = heap[0].Node;
            f = heap[0].F;
            heapCount--;
            if (heapCount == 0)
            {
                return true;
            }

            HeapItem last = heap[heapCount];
            int i = 0;
            while (true)
            {
                int c = i * 2 + 1;
                if (c >= heapCount)
                {
                    break;
                }

                if (c + 1 < heapCount && heap[c + 1].F < heap[c].F)
                {
                    c++;
                }

                if (heap[c].F >= last.F)
                {
                    break;
                }

                heap[i] = heap[c];
                i = c;
            }

            heap[i] = last;
            return true;
        }

        private int Heur(int x, int y)
        {
            int d = Math.Abs(x - goalX);
            if (Math.Abs(y - goalY) > d)
            {
                d = Math.Abs(y - goalY);
            }

            d -= accuracy;
            if (d < 0)
            {
                d = 0;
            }

            return d * Heuristic;   // d steps of STEP_COST, times Heuristic percent
        }

        private bool AtGoal(in Node node)
        {
            return Math.Abs(node.X - goalX) <= accuracy
                && Math.Abs(node.Y - goalY) <= accuracy
                && (!hasGoalZ || Math.Abs(node.Z - goalZ) <= AccuracyZ);
        }

        private bool Blocked(int x, int y)
        {
            if (x < boxX1 || x > boxX2 || y < boxY1 || y > boxY2)
            {
                return true;
            }

            for (int i = 0; i < blocks.Count; i++)
            {
                if (Inside(blocks[i], x, y))
                {
                    return true;
                }
            }

            return false;
        }

        private int AvoidCost(int x, int y)
        {
            int result = 0;
            for (int i = 0; i < avoids.Count; i++)
            {
                if (Inside(avoids[i], x, y))
                {
                    result += avoids[i].Cost;
                }
            }

            return result;
        }

        private void Relax(int x, int y, int z, int dir, int parent, int cost)
        {
            int g = nodes[parent].G + cost;
            int i = FindNode(x, y, z);

            if (i < 0)
            {
                i = AddNode(x, y, z);
                nodes[i].H = Heur(x, y);
            }
            else if (nodes[i].Closed || g >= nodes[i].G)
            {
                return;
            }

            nodes[i].G = g;
            nodes[i].Dir = (sbyte)dir;
            nodes[i].Parent = parent;
            Push(g + nodes[i].H, i);
        }

        /// <summary>
        /// Expands one node: the cell it stands on is read once, then the eight directions in the
        /// original's order -- the four straight ones first, so a diagonal can ask about them.
        /// </summary>
        private void Expand(WalkSource source, int node)
        {
            int x = nodes[node].X;
            int y = nodes[node].Y;
            int z = nodes[node].Z;
            int previousDir = nodes[node].Dir;

            PathObjList sourceList = new PathObjList();
            if (!source.GetObjects(x, y, sourceList))
            {
                sourceList.Count = 0;
            }

            bool[] ok = new bool[8];
            int[] newZ = new int[8];
            PathObjList destList = new PathObjList();

            for (int k = 0; k <= 7; k++)
            {
                int d = ExpandOrder[k];
                ok[d] = false;

                int nx = x + WalkRules.DirX[d];
                int ny = y + WalkRules.DirY[d];
                if (Blocked(nx, ny))
                {
                    continue;
                }

                if ((d & 1) != 0 && !(ok[(d + 1) & 7] && ok[(d - 1) & 7]))
                {
                    continue;
                }

                if (!source.GetObjects(nx, ny, destList))
                {
                    continue;
                }

                int minZ;
                int maxZ;
                WalkRules.CalcMinMaxZ(sourceList, z, d, out minZ, out maxZ);

                int nz = z;
                if (!WalkRules.CalcNewZ(destList, minZ, maxZ, ref nz))
                {
                    continue;
                }

                ok[d] = true;
                newZ[d] = nz;
            }

            for (int d = 0; d <= 7; d++)
            {
                if (!ok[d])
                {
                    continue;
                }

                int nx = x + WalkRules.DirX[d];
                int ny = y + WalkRules.DirY[d];
                int cost = STEP_COST + AvoidCost(nx, ny) + source.CellCost(nx, ny);
                if (previousDir >= 0 && previousDir <= 7 && previousDir != d)
                {
                    cost += TurnCost;
                }

                Relax(nx, ny, newZ[d], d, node, cost);
            }

            for (int i = 0; i < links.Count; i++)
            {
                PathLink link = links[i];
                if (link.X1 == x && link.Y1 == y && Math.Abs(z - link.Z1) <= LINK_Z_RANGE)
                {
                    Relax(link.X2, link.Y2, link.Z2, DIR_LINK, node, link.Cost);
                }
            }
        }

        private void Reconstruct(int goal)
        {
            StepCount = 0;
            for (int n = goal; nodes[n].Parent >= 0; n = nodes[n].Parent)
            {
                StepCount++;
            }

            Steps = new PathStep[StepCount];
            int node = goal;
            for (int i = StepCount - 1; i >= 0; i--)
            {
                Steps[i].X = nodes[node].X;
                Steps[i].Y = nodes[node].Y;
                Steps[i].Z = nodes[node].Z;
                Steps[i].Dir = nodes[node].Dir;
                node = nodes[node].Parent;
            }
        }

        /// <summary>
        /// The rules of this facet only, and the search box around start and goal, widened for
        /// every link that starts inside it.
        /// </summary>
        private void PrepareRules(int facet, int sx, int sy)
        {
            blocks.Clear();
            avoids.Clear();
            links.Clear();

            for (int i = 0; i < Blocks.Count; i++)
            {
                if (Blocks[i].Facet == facet)
                {
                    blocks.Add(Blocks[i]);
                }
            }

            for (int i = 0; i < Avoids.Count; i++)
            {
                if (Avoids[i].Facet == facet)
                {
                    avoids.Add(Avoids[i]);
                }
            }

            for (int i = 0; i < Links.Count; i++)
            {
                if (Links[i].Facet == facet)
                {
                    links.Add(Links[i]);
                }
            }

            boxX1 = sx;
            boxX2 = sx;
            boxY1 = sy;
            boxY2 = sy;
            if (goalX < boxX1)
            {
                boxX1 = goalX;
            }

            if (goalX > boxX2)
            {
                boxX2 = goalX;
            }

            if (goalY < boxY1)
            {
                boxY1 = goalY;
            }

            if (goalY > boxY2)
            {
                boxY2 = goalY;
            }

            boxX1 -= Margin;
            boxY1 -= Margin;
            boxX2 += Margin;
            boxY2 += Margin;

            bool changed;
            do
            {
                changed = false;
                for (int i = 0; i < links.Count; i++)
                {
                    PathLink link = links[i];
                    if (link.X1 >= boxX1 && link.X1 <= boxX2
                        && link.Y1 >= boxY1 && link.Y1 <= boxY2)
                    {
                        if (link.X2 - Margin < boxX1)
                        {
                            boxX1 = link.X2 - Margin;
                            changed = true;
                        }

                        if (link.X2 + Margin > boxX2)
                        {
                            boxX2 = link.X2 + Margin;
                            changed = true;
                        }

                        if (link.Y2 - Margin < boxY1)
                        {
                            boxY1 = link.Y2 - Margin;
                            changed = true;
                        }

                        if (link.Y2 + Margin > boxY2)
                        {
                            boxY2 = link.Y2 + Margin;
                            changed = true;
                        }
                    }
                }
            }
            while (changed);
        }
    }
}
