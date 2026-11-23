// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;

namespace EasyUO.Engine.Pathfinding
{
    /// <summary>What a live object is: a ground item, a mobile, or a piece of a house.</summary>
    public enum LiveKind
    {
        Item,
        Mobile,
        Multi,
    }

    /// <summary>One thing the client holds near the character, as the overlay needs it.</summary>
    public struct LiveObj
    {
        public int X;
        public int Y;
        public int Z;

        /// <summary>The tile graphic of an item or a house piece; a mobile's body (unused).</summary>
        public int Graphic;

        public LiveKind Kind;

        /// <summary>Serial; 0 for a house piece.</summary>
        public uint ID;
    }

    /// <summary>A static graphic's tiledata: the low 32 bits of its flags, and its height.</summary>
    public delegate bool TileInfoFunc(int graphic, out uint flags, out int height);

    /// <summary>
    /// Port of <c>uo/walklive.pas</c>: the walker's live overlay -- a <see cref="WalkSource"/>
    /// that answers like the one it wraps (the world model read from the client's files,
    /// <see cref="WalkMap"/>) plus what the client holds near the character and the files don't
    /// have: ground items (doors among them), house pieces and mobiles, and the cells where a step
    /// was refused (learned blocks, which expire).
    ///
    ///   - An item or a house piece counts as a static: its tiledata flags and height, by graphic
    ///     (<see cref="TileInfo"/>), at the height the client holds it at, through
    ///     <see cref="WalkRules.StaticPathObj"/>.
    ///   - A mobile is an obstacle 16 high where it stands, as in ClassicUO
    ///     Pathfinder.CreateItemList's mobile case (DEFAULT_CHARACTER_HEIGHT; BSD-2-Clause, see
    ///     THIRD-PARTY-NOTICES.md), unless <see cref="IgnoreMobiles"/>. The character itself
    ///     (<see cref="SelfID"/>) never is.
    ///   - A door is left out when <see cref="OpenDoors"/> is set, since the walker opens it, and
    ///     its cell costs <see cref="DoorCost"/> more (<see cref="CellCost"/>), so a route goes
    ///     through a door only when that saves more than it costs. ClassicUO's pathfinder leaves
    ///     doors out the same way when it opens them itself (the tiledata Door flag, plus a few
    ///     door graphics without it).
    ///   - A door standing on a cell with a house piece is a player house's door. It stays a wall
    ///     unless <see cref="OpenHouseDoors"/>: walked live on the beta, a route through a house's
    ///     doors met a tile inside that the server refused although the client showed it free.
    ///   - A learned block is an obstacle from -128 up past 127 over the whole cell: nothing
    ///     stands there. Each has its own expiry time; <see cref="Expire"/> drops the old ones.
    ///     The walker learns them from refused steps and from the client's own step check, which
    ///     can add a hundred at once, so they are kept with the rectangle they lie in, and a cell
    ///     outside it is answered without looking at the list.
    ///
    /// Pure logic: the objects come from the caller (the commands layer reads them from the
    /// client), so the tests run it on a synthetic grid.
    ///
    /// The per-cell object table is the original's open-addressed chain, not a dictionary: it is
    /// built once per refresh over thousands of objects and then read once per cell the search
    /// reaches, and keeping one array per cell would cost more than the chain does.
    /// </summary>
    public sealed class LiveOverlay : WalkSource
    {
        /// <summary>ClassicUO <c>Constants.DEFAULT_CHARACTER_HEIGHT</c>: a mobile as an obstacle.</summary>
        public const int CHAR_HEIGHT = 16;

        /// <summary>
        /// Tiles around the character the overlay is filled for: past what either client keeps
        /// loaded (18 to 31 tiles, measured).
        /// </summary>
        public const int RANGE = 40;

        private struct LearnedBlock
        {
            public int Facet;
            public int X;
            public int Y;
            public long Expires;
        }

        private LiveObj[] objects = Array.Empty<LiveObj>();
        private uint[] flags = Array.Empty<uint>();      // per object: tiledata flags (items, pieces)
        private int[] heights = Array.Empty<int>();
        private bool[] known = Array.Empty<bool>();      // per object: TileInfo knew its graphic
        private bool[] house = Array.Empty<bool>();      // per object: a door on a house piece's cell
        private int[] next = Array.Empty<int>();         // next object on the same cell, -1 = none
        private uint[] slotKey = Array.Empty<uint>();    // open-addressed cell table: key, first object
        private int[] slotHead = Array.Empty<int>();
        private int slotMask;
        private int x1;                                  // the rectangle the objects lie in
        private int y1;
        private int x2;
        private int y2;
        private LearnedBlock[] learned = Array.Empty<LearnedBlock>();
        private int learnedX1;                           // the rectangle the learned blocks lie in
        private int learnedY1;
        private int learnedX2;
        private int learnedY2;

        /// <summary>The world model this overlay adds to.</summary>
        public WalkSource Base;

        /// <summary>Tiledata, for items and house pieces.</summary>
        public TileInfoFunc TileInfo;

        /// <summary>The facet Base answers for; learned blocks of others don't apply.</summary>
        public int Facet;

        /// <summary>The character: never an obstacle.</summary>
        public uint SelfID;

        public bool IgnoreMobiles;
        public bool OpenDoors;

        /// <summary>And the doors of player houses.</summary>
        public bool OpenHouseDoors;

        /// <summary>In the planner's units (100 = a step).</summary>
        public int DoorCost;

        /// <summary>Answer as if there were no learned blocks: the client's view.</summary>
        public bool IgnoreLearned;

        public LiveOverlay()
        {
            ResetOptions();
            ClearObjects();
        }

        /// <summary>Mobiles block; doors (not house doors) open at a cost of 50.</summary>
        public void ResetOptions()
        {
            IgnoreMobiles = false;
            OpenDoors = true;
            OpenHouseDoors = false;
            DoorCost = 50;
        }

        public int ObjectCount
        {
            get { return objects.Length; }
        }

        public int LearnedCount
        {
            get { return learned.Length; }
        }

        /// <summary>Replaces the live objects. TileInfo is read here, once per object.</summary>
        public void SetObjects(LiveObj[] newObjects)
        {
            ClearObjects();
            if (newObjects == null || newObjects.Length == 0)
            {
                return;
            }

            objects = (LiveObj[])newObjects.Clone();
            int count = objects.Length;
            flags = new uint[count];
            heights = new int[count];
            known = new bool[count];
            house = new bool[count];
            next = new int[count];

            int size = 64;
            while (size < 2 * count)
            {
                size *= 2;
            }

            slotKey = new uint[size];
            slotHead = new int[size];
            for (int i = 0; i < size; i++)
            {
                slotHead[i] = -1;
            }

            slotMask = size - 1;

            x1 = objects[0].X;
            x2 = x1;
            y1 = objects[0].Y;
            y2 = y1;

            for (int i = 0; i < count; i++)
            {
                known[i] = false;
                flags[i] = 0;
                heights[i] = 0;

                uint tileFlags;
                int height;
                if (objects[i].Kind != LiveKind.Mobile
                    && TileInfo != null
                    && TileInfo(objects[i].Graphic, out tileFlags, out height))
                {
                    known[i] = true;
                    flags[i] = tileFlags;
                    heights[i] = height;
                }

                int slot = Slot(objects[i].X, objects[i].Y);
                slotKey[slot] = CellKey(objects[i].X, objects[i].Y);
                next[i] = slotHead[slot];
                slotHead[slot] = i;

                if (objects[i].X < x1)
                {
                    x1 = objects[i].X;
                }

                if (objects[i].X > x2)
                {
                    x2 = objects[i].X;
                }

                if (objects[i].Y < y1)
                {
                    y1 = objects[i].Y;
                }

                if (objects[i].Y > y2)
                {
                    y2 = objects[i].Y;
                }
            }

            // A door on a house piece's cell belongs to a player house.
            for (int i = 0; i < count; i++)
            {
                house[i] = false;
                if (objects[i].Kind == LiveKind.Item && known[i] && DoorTile(objects[i].Graphic, flags[i]))
                {
                    int s = FirstAt(objects[i].X, objects[i].Y);
                    while (s >= 0 && !house[i])
                    {
                        house[i] = objects[s].Kind == LiveKind.Multi;
                        s = next[s];
                    }
                }
            }
        }

        public void ClearObjects()
        {
            objects = Array.Empty<LiveObj>();
            flags = Array.Empty<uint>();
            heights = Array.Empty<int>();
            known = Array.Empty<bool>();
            house = Array.Empty<bool>();
            next = Array.Empty<int>();
            slotKey = Array.Empty<uint>();
            slotHead = Array.Empty<int>();
            slotMask = 0;
            x1 = 1;
            x2 = 0;
            y1 = 1;
            y2 = 0;
        }

        public override bool GetObjects(int x, int y, PathObjList list)
        {
            bool result = Base.GetObjects(x, y, list);
            if (!result)
            {
                return false;
            }

            int i = FirstAt(x, y);
            while (i >= 0)
            {
                PathObj obj;
                if (objects[i].Kind == LiveKind.Mobile)
                {
                    if (!IgnoreMobiles && objects[i].ID != SelfID)
                    {
                        obj = default(PathObj);
                        obj.Flags = WalkRules.POF_IMPASSABLE_OR_SURFACE;
                        obj.Z = (short)objects[i].Z;
                        obj.AverageZ = (short)(objects[i].Z + CHAR_HEIGHT);
                        obj.Height = CHAR_HEIGHT;
                        WalkRules.AddPathObj(list, obj);
                    }
                }
                else if (known[i]
                    && !(OpenDoors && IsDoorObj(i))
                    && WalkRules.StaticPathObj(flags[i], heights[i], objects[i].Z, out obj))
                {
                    WalkRules.AddPathObj(list, obj);
                }

                i = next[i];
            }

            if (learned.Length > 0 && !IgnoreLearned && LearnedAt(x, y))
            {
                PathObj obj = default(PathObj);
                obj.Flags = WalkRules.POF_IMPASSABLE_OR_SURFACE;
                obj.Z = -128;
                obj.AverageZ = 127;
                obj.Height = 255;
                WalkRules.AddPathObj(list, obj);
            }

            return result;
        }

        public override int CellCost(int x, int y)
        {
            return OpenDoors && DoorCost > 0 && DoorAt(x, y) ? DoorCost : 0;
        }

        /// <summary>
        /// Is there a door on the cell the walker may open (whatever <see cref="OpenDoors"/>
        /// says)? A house door counts only with <see cref="OpenHouseDoors"/>.
        /// </summary>
        public bool DoorAt(int x, int y)
        {
            int i = FirstAt(x, y);
            while (i >= 0)
            {
                if (IsDoorObj(i))
                {
                    return true;
                }

                i = next[i];
            }

            return false;
        }

        /// <summary>
        /// Is a mobile other than the character standing on the cell (whatever
        /// <see cref="IgnoreMobiles"/> says)?
        /// </summary>
        public bool MobileAt(int x, int y)
        {
            int i = FirstAt(x, y);
            while (i >= 0)
            {
                if (objects[i].Kind == LiveKind.Mobile && objects[i].ID != SelfID)
                {
                    return true;
                }

                i = next[i];
            }

            return false;
        }

        /// <summary>
        /// Learned blocks: <see cref="Learn"/> adds (or renews) one that lasts
        /// <paramref name="lifeMs"/> from <paramref name="now"/>.
        /// </summary>
        public void Learn(int facet, int x, int y, long now, uint lifeMs)
        {
            for (int i = 0; i < learned.Length; i++)
            {
                if (learned[i].X == x && learned[i].Y == y && learned[i].Facet == facet)
                {
                    learned[i].Expires = now + lifeMs;
                    return;
                }
            }

            Array.Resize(ref learned, learned.Length + 1);
            learned[learned.Length - 1].Facet = facet;
            learned[learned.Length - 1].X = x;
            learned[learned.Length - 1].Y = y;
            learned[learned.Length - 1].Expires = now + lifeMs;
            LearnedBounds();
        }

        public void Unlearn(int facet, int x, int y)
        {
            int n = 0;
            for (int i = 0; i < learned.Length; i++)
            {
                if (!(learned[i].X == x && learned[i].Y == y && learned[i].Facet == facet))
                {
                    learned[n] = learned[i];
                    n++;
                }
            }

            Array.Resize(ref learned, n);
            LearnedBounds();
        }

        public void Expire(long now)
        {
            int n = 0;
            for (int i = 0; i < learned.Length; i++)
            {
                if (learned[i].Expires > now)
                {
                    learned[n] = learned[i];
                    n++;
                }
            }

            Array.Resize(ref learned, n);
            LearnedBounds();
        }

        public void ClearLearned()
        {
            learned = Array.Empty<LearnedBlock>();
            LearnedBounds();
        }

        public bool IsLearned(int facet, int x, int y)
        {
            for (int i = 0; i < learned.Length; i++)
            {
                if (learned[i].X == x && learned[i].Y == y && learned[i].Facet == facet)
                {
                    return true;
                }
            }

            return false;
        }

        private static uint CellKey(int x, int y)
        {
            return ((uint)(y & 0xFFFF) << 16) | (uint)(x & 0xFFFF);
        }

        /// <summary>
        /// ClassicUO's ignoreDoors test: the Door flag, or one of the door graphics tiledata
        /// doesn't flag.
        /// </summary>
        private static bool DoorTile(int graphic, uint tileFlags)
        {
            return (tileFlags & WalkRules.TDF_DOOR) != 0
                || graphic == 0x0692
                || graphic == 0x0846
                || graphic == 0x0873
                || (graphic >= 0x06F5 && graphic <= 0x06F6);
        }

        /// <summary>A door the walker may open.</summary>
        private bool IsDoorObj(int i)
        {
            return objects[i].Kind == LiveKind.Item
                && known[i]
                && DoorTile(objects[i].Graphic, flags[i])
                && (OpenHouseDoors || !house[i]);
        }

        private int Slot(int x, int y)
        {
            uint key = CellKey(x, y);
            int result = (int)((key * 2654435761u) >> 8) & slotMask;
            while (slotHead[result] >= 0 && slotKey[result] != key)
            {
                result = (result + 1) & slotMask;
            }

            return result;
        }

        private int FirstAt(int x, int y)
        {
            if (x < x1 || x > x2 || y < y1 || y > y2)
            {
                return -1;
            }

            return slotHead[Slot(x, y)];
        }

        /// <summary>
        /// The client's step check can learn a hundred cells at once, and the planner asks about
        /// every cell it reaches: the rectangle keeps a search far from them from scanning the
        /// list.
        /// </summary>
        private void LearnedBounds()
        {
            learnedX1 = 1;
            learnedX2 = 0;
            learnedY1 = 1;
            learnedY2 = 0;

            for (int i = 0; i < learned.Length; i++)
            {
                if (i == 0 || learned[i].X < learnedX1)
                {
                    learnedX1 = learned[i].X;
                }

                if (i == 0 || learned[i].X > learnedX2)
                {
                    learnedX2 = learned[i].X;
                }

                if (i == 0 || learned[i].Y < learnedY1)
                {
                    learnedY1 = learned[i].Y;
                }

                if (i == 0 || learned[i].Y > learnedY2)
                {
                    learnedY2 = learned[i].Y;
                }
            }
        }

        private bool LearnedAt(int x, int y)
        {
            if (x < learnedX1 || x > learnedX2 || y < learnedY1 || y > learnedY2)
            {
                return false;
            }

            for (int i = 0; i < learned.Length; i++)
            {
                if (learned[i].X == x && learned[i].Y == y && learned[i].Facet == Facet)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
