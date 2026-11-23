// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System.Collections.Generic;
using EasyUO.Engine.Pathfinding;

namespace EasyUO.Engine.Tests
{
    /// <summary>
    /// Port of the Pascal test helper <c>WalkGridSource.pas</c>: a synthetic
    /// <see cref="WalkSource"/> -- a rectangle of flat land, with statics placed by hand, turned
    /// into <see cref="PathObj"/> records by the same
    /// <see cref="WalkRules.LandPathObj"/>/<see cref="WalkRules.StaticPathObj"/> the file reader
    /// uses.
    ///
    /// Flags are tiledata flags (<c>TDF_*</c>), so a test reads like the map it describes: a wall
    /// is <c>TDF_IMPASSABLE</c>, a floor <c>TDF_SURFACE</c>, stairs <c>TDF_SURFACE or
    /// TDF_BRIDGE</c>. Shared with the planner and walker suites, as the Pascal one is.
    /// </summary>
    public sealed class WalkGridSource : WalkSource
    {
        /// <summary>Any land graphic that is not a void tile.</summary>
        public const ushort Grass = 3;

        /// <summary>A void land graphic: no land object at all.</summary>
        public const ushort Void = 2;

        private struct GridLand
        {
            public ushort Graphic;
            public int Z;
            public uint Flags;
        }

        private readonly int width;
        private readonly int height;
        private readonly GridLand[] land;
        private readonly List<PathObj>[] extra;

        /// <summary><c>GetObjects</c> calls, for the tests that count reads.</summary>
        public int Calls;

        public WalkGridSource(int w, int h, int landZ = 0)
        {
            width = w;
            height = h;
            land = new GridLand[w * h];
            extra = new List<PathObj>[w * h];

            for (int i = 0; i < w * h; i++)
            {
                land[i].Graphic = Grass;
                land[i].Z = landZ;
                land[i].Flags = 0;
                extra[i] = new List<PathObj>();
            }
        }

        public void SetLand(int x, int y, int z, uint flags = 0, ushort graphic = Grass)
        {
            land[y * width + x].Graphic = graphic;
            land[y * width + x].Z = z;
            land[y * width + x].Flags = flags;
        }

        public void AddObj(int x, int y, PathObj obj)
        {
            extra[y * width + x].Add(obj);
        }

        public void AddStatic(int x, int y, int z, int heightValue, uint flags)
        {
            PathObj obj;
            if (WalkRules.StaticPathObj(flags, heightValue, z, out obj))
            {
                AddObj(x, y, obj);
            }
        }

        public void AddStaticRect(int x1, int y1, int x2, int y2, int z, int heightValue, uint flags)
        {
            for (int y = y1; y <= y2; y++)
            {
                for (int x = x1; x <= x2; x++)
                {
                    AddStatic(x, y, z, heightValue, flags);
                }
            }
        }

        public override bool GetObjects(int x, int y, PathObjList list)
        {
            Calls++;
            list.Count = 0;

            bool inside = x >= 0 && y >= 0 && x < width && y < height;
            if (!inside)
            {
                return false;
            }

            int cell = y * width + x;

            PathObj obj;
            if (WalkRules.LandPathObj(land[cell].Graphic, land[cell].Flags, land[cell].Z, out obj))
            {
                WalkRules.AddPathObj(list, obj);
            }

            List<PathObj> extras = extra[cell];
            for (int i = 0; i < extras.Count; i++)
            {
                WalkRules.AddPathObj(list, extras[i]);
            }

            return true;
        }
    }
}
