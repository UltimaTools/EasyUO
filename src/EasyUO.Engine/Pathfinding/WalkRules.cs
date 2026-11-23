// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;

namespace EasyUO.Engine.Pathfinding
{
    /// <summary>
    /// The pathfinder's step rules: whether the character can step from one cell to the next, and
    /// at what height it lands.
    ///
    /// Ported twice: first from ClassicUO's <c>Pathfinder.cs</c> and <c>Land.cs</c> into the
    /// Pascal <c>uo/walkrules.pas</c>, and now from that unit verbatim. These are the rules the
    /// client itself uses to decide whether to send a step, so a step they allow is one the client
    /// would send -- which is why the port is line for line rather than a reimplementation from
    /// the format description.
    ///
    /// ClassicUO's constants are kept under their own names (<c>POF_*</c>, <c>TDF_*</c>,
    /// <c>BLOCK_HEIGHT</c>): they are cited by the other four pathfinding units and by the design
    /// notes in <c>docs/pathfinding.md</c>, so renaming them would break the trace between the
    /// two codebases.
    ///
    /// Only the normal walking state is here: no dead/GM, sea horse or flying rules. What stands
    /// on a cell comes from a <see cref="WalkSource"/> -- the world model read from the client's
    /// own files, or the walker's live overlay -- already in ClassicUO's object form, so the rules
    /// never read tiledata themselves.
    /// </summary>
    public static class WalkRules
    {
        // ClassicUO's PATH_OBJECT_FLAGS.
        public const byte POF_IMPASSABLE_OR_SURFACE = 0x01;
        public const byte POF_SURFACE = 0x02;
        public const byte POF_BRIDGE = 0x04;

        // tiledata flag bits the rules look at: the low 32 bits, the same in the old and the new
        // tiledata format (the bits #TileFlags shows).
        public const uint TDF_IMPASSABLE = 0x00000040;
        public const uint TDF_WET = 0x00000080;
        public const uint TDF_SURFACE = 0x00000200;
        public const uint TDF_BRIDGE = 0x00000400;
        public const uint TDF_DOOR = 0x20000000;

        /// <summary>ClassicUO <c>Constants.DEFAULT_BLOCK_HEIGHT</c>: head room a character needs.</summary>
        public const int BLOCK_HEIGHT = 16;

        /// <summary>Objects kept per cell; a real cell holds a few dozen at most.</summary>
        public const int MAX_CELL_OBJECTS = 256;

        /// <summary>Steps one check asks the client about, at most (the events layer's step check).</summary>
        public const int STEP_CHECK_MAX = 128;

        /// <summary>Direction offsets, numbered as <c>#CharDir</c>: 0 = north, clockwise to 7 = north-west.</summary>
        public static readonly int[] DirX = { 0, 1, 1, 1, 0, -1, -1, -1 };

        public static readonly int[] DirY = { -1, -1, 0, 1, 1, 1, 0, -1 };

        /// <summary>
        /// Appends <paramref name="obj"/>, keeping one slot free for
        /// <see cref="CalcNewZ"/>'s sentinel. False when the list is full.
        /// </summary>
        public static bool AddPathObj(PathObjList list, in PathObj obj)
        {
            if (list.Count >= MAX_CELL_OBJECTS - 1)
            {
                return false;
            }

            list.Items[list.Count] = obj;
            list.Count++;
            return true;
        }

        /// <summary>
        /// ClassicUO <c>CreateItemList</c>'s land case for a flat land tile of
        /// <paramref name="graphic"/> at height <paramref name="z"/> with the tiledata flags
        /// <paramref name="tileFlags"/>. False for the void tiles, which give no object at all.
        ///
        /// A sloped tile needs <c>Z</c>, <c>AverageZ</c>, <c>Height</c>, the corners and
        /// <c>Stretched</c> filled in afterwards; the file reader does that.
        /// </summary>
        public static bool LandPathObj(ushort graphic, uint tileFlags, int z, out PathObj obj)
        {
            obj = default(PathObj);

            // ClassicUO adds no land object for the void tiles: 2, $1AE..$1B5 and $1DB.
            if (graphic == 2 || (graphic >= 0x1AE && graphic <= 0x1B5) || graphic == 0x1DB)
            {
                return false;
            }

            obj.Flags = POF_IMPASSABLE_OR_SURFACE;
            if ((tileFlags & TDF_IMPASSABLE) == 0)
            {
                obj.Flags = (byte)(obj.Flags | POF_SURFACE | POF_BRIDGE);
            }

            obj.IsLand = true;
            obj.Z = (short)z;
            obj.AverageZ = (short)z;
            obj.CornerTop = (sbyte)z;
            obj.CornerRight = (sbyte)z;
            obj.CornerBottom = (sbyte)z;
            obj.CornerLeft = (sbyte)z;
            return true;
        }

        /// <summary>
        /// ClassicUO <c>CreateItemList</c>'s static/item case (normal walking state) for an object
        /// of tiledata flags <paramref name="tileFlags"/> and height <paramref name="height"/>
        /// standing at <paramref name="z"/>. False when it neither blocks nor can be stood on, so
        /// the rules never have to see it.
        /// </summary>
        public static bool StaticPathObj(uint tileFlags, int height, int z, out PathObj obj)
        {
            obj = default(PathObj);

            if ((tileFlags & (TDF_IMPASSABLE | TDF_SURFACE)) != 0)
            {
                obj.Flags = POF_IMPASSABLE_OR_SURFACE;
            }

            if ((tileFlags & TDF_IMPASSABLE) == 0)
            {
                if ((tileFlags & TDF_SURFACE) != 0)
                {
                    obj.Flags = (byte)(obj.Flags | POF_SURFACE);
                }

                if ((tileFlags & TDF_BRIDGE) != 0)
                {
                    obj.Flags = (byte)(obj.Flags | POF_BRIDGE);
                }
            }

            if (obj.Flags == 0)
            {
                return false;
            }

            int average = height;
            if ((tileFlags & TDF_BRIDGE) != 0)
            {
                average /= 2;   // stairs: stand half way up
            }

            obj.Z = (short)z;
            obj.AverageZ = (short)(z + average);
            obj.Height = (short)height;
            return true;
        }

        /// <summary>
        /// ClassicUO <c>CalculateMinMaxZ</c>, from the list of the cell being left: the lowest and
        /// highest height the character may land at when moving in <paramref name="direction"/>
        /// from <paramref name="currentZ"/>.
        /// </summary>
        public static void CalcMinMaxZ(
            PathObjList source, int currentZ, int direction, out int minZ, out int maxZ)
        {
            minZ = -128;
            maxZ = currentZ;
            direction &= 7;

            if (source.Count == 0)
            {
                // ClassicUO returns before the +2 below, so an empty cell does not grant head room.
                return;
            }

            for (int i = 0; i < source.Count; i++)
            {
                int averageZ = source.Items[i].AverageZ;

                if (averageZ <= currentZ && source.Items[i].IsLand && source.Items[i].Stretched)
                {
                    averageZ = CurrentAverageZ(source.Items[i], direction);
                    if (minZ < averageZ)
                    {
                        minZ = averageZ;
                    }

                    if (maxZ < averageZ)
                    {
                        maxZ = averageZ;
                    }
                }
                else
                {
                    if ((source.Items[i].Flags & POF_IMPASSABLE_OR_SURFACE) != 0
                        && averageZ <= currentZ
                        && minZ < averageZ)
                    {
                        minZ = averageZ;
                    }

                    if ((source.Items[i].Flags & POF_BRIDGE) != 0 && currentZ == averageZ)
                    {
                        int objectZ = source.Items[i].Z;
                        int top = objectZ + source.Items[i].Height;

                        if (maxZ < top)
                        {
                            maxZ = top;
                        }

                        if (minZ > objectZ)
                        {
                            minZ = objectZ;
                        }
                    }
                }
            }

            maxZ += 2;
        }

        /// <summary>
        /// ClassicUO <c>CalculateNewZ</c>'s search, on the list of the cell being entered: the list
        /// is sorted in place and a sentinel appended. <paramref name="z"/> is the height stepped
        /// from in, the height landed at out.
        /// </summary>
        public static bool CalcNewZ(PathObjList dest, int minZ, int maxZ, ref int z)
        {
            if (dest.Count == 0)
            {
                // ClassicUO: CreateItemList found nothing.
                return false;
            }

            SortObjects(dest);

            PathObj sentinel = default(PathObj);
            sentinel.Flags = POF_IMPASSABLE_OR_SURFACE;
            sentinel.Z = 128;
            sentinel.AverageZ = 128;
            sentinel.Height = 128;

            // AddPathObj always leaves this slot free.
            dest.Items[dest.Count] = sentinel;

            int resultZ = -128;
            if (z < minZ)
            {
                z = minZ;
            }

            int currentTempZ = 1000000;
            int currentZ = -128;

            for (int i = 0; i <= dest.Count; i++)   // Count itself is the sentinel
            {
                if ((dest.Items[i].Flags & POF_IMPASSABLE_OR_SURFACE) == 0)
                {
                    continue;
                }

                int objectZ = dest.Items[i].Z;
                if (objectZ - minZ >= BLOCK_HEIGHT)
                {
                    for (int j = i - 1; j >= 0; j--)
                    {
                        byte tempFlags = dest.Items[j].Flags;
                        if ((tempFlags & (POF_SURFACE | POF_BRIDGE)) == 0)
                        {
                            continue;
                        }

                        int tempAverage = dest.Items[j].AverageZ;
                        if (tempAverage >= currentZ
                            && objectZ - tempAverage >= BLOCK_HEIGHT
                            && ((tempAverage <= maxZ && (tempFlags & POF_SURFACE) != 0)
                                || ((tempFlags & POF_BRIDGE) != 0 && dest.Items[j].Z <= maxZ)))
                        {
                            int delta = Math.Abs(z - tempAverage);
                            if (delta < currentTempZ)
                            {
                                currentTempZ = delta;
                                resultZ = tempAverage;
                            }
                        }
                    }
                }

                if (minZ < dest.Items[i].AverageZ)
                {
                    minZ = dest.Items[i].AverageZ;
                }

                if (currentZ < dest.Items[i].AverageZ)
                {
                    currentZ = dest.Items[i].AverageZ;
                }
            }

            z = resultZ;
            return resultZ != -128;
        }

        /// <summary>
        /// ClassicUO <c>CalculateNewZ</c>: can the character standing at height
        /// <paramref name="z"/> next to cell (x, y) step onto it in
        /// <paramref name="direction"/>? <paramref name="z"/> becomes the landing height; false
        /// also outside the map.
        /// </summary>
        public static bool CalculateNewZ(
            WalkSource source, int x, int y, ref int z, int direction)
        {
            // ClassicUO's CalculateMinMaxZ reads the cell the step comes from: one step back.
            int back = (direction & 7) ^ 4;

            PathObjList sourceList = new PathObjList();
            if (!source.GetObjects(x + DirX[back], y + DirY[back], sourceList))
            {
                sourceList.Count = 0;
            }

            int minZ;
            int maxZ;
            CalcMinMaxZ(sourceList, z, direction, out minZ, out maxZ);

            PathObjList destList = new PathObjList();
            bool result = source.GetObjects(x, y, destList) && CalcNewZ(destList, minZ, maxZ, ref z);
            if (!result)
            {
                z = -128;
            }

            return result;
        }

        /// <summary>
        /// ClassicUO <c>CanWalk</c> for one direction, without its fall-back to a straight step
        /// when a diagonal is blocked: the step from (x, y, z) in
        /// <paramref name="direction"/>, landing at <paramref name="newZ"/>.
        ///
        /// A diagonal step also needs both straight steps beside it, because the client refuses to
        /// cut a corner -- that is the whole reason the fall-back exists.
        /// </summary>
        public static bool CanStep(
            WalkSource source, int x, int y, int z, int direction, out int newZ)
        {
            direction &= 7;
            newZ = z;

            bool result = CalculateNewZ(
                source, x + DirX[direction], y + DirY[direction], ref newZ, direction);

            if (result && (direction & 1) != 0)
            {
                for (int i = 0; i <= 1; i++)
                {
                    int testDirection = i == 0
                        ? (direction + 1) & 7
                        : (direction - 1) & 7;

                    int testZ = z;
                    result = CalculateNewZ(
                        source, x + DirX[testDirection], y + DirY[testDirection], ref testZ,
                        testDirection);

                    if (!result)
                    {
                        break;
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Can a character stand on cell (x, y) at all, with no limit on climbing? The wanted
        /// height goes in, the surface with head room nearest to it comes out.
        /// </summary>
        public static bool StandZ(WalkSource source, int x, int y, ref int z)
        {
            PathObjList list = new PathObjList();
            return source.GetObjects(x, y, list) && CalcNewZ(list, -128, 127, ref z);
        }

        /// <summary>ClassicUO <c>PathObject.CompareTo</c>: by Z, then by height. Stable insertion sort; lists are short.</summary>
        private static void SortObjects(PathObjList list)
        {
            for (int i = 1; i < list.Count; i++)
            {
                PathObj temp = list.Items[i];
                int j = i - 1;

                while (j >= 0
                    && (list.Items[j].Z > temp.Z
                        || (list.Items[j].Z == temp.Z && list.Items[j].Height > temp.Height)))
                {
                    list.Items[j + 1] = list.Items[j];
                    j--;
                }

                list.Items[j + 1] = temp;
            }
        }

        /// <summary>ClassicUO <c>Land.GetDirectionZ</c>: the corner heights by direction pair.</summary>
        private static int DirectionZ(in PathObj land, int direction)
        {
            return land.Corner(direction);
        }

        /// <summary>
        /// ClassicUO <c>Land.CalculateCurrentAverageZ</c>: the height of the edge of a sloped tile
        /// the character walks over, averaged across a straight step.
        /// </summary>
        private static int CurrentAverageZ(in PathObj land, int direction)
        {
            int result = DirectionZ(land, ((direction >> 1) + 1) & 3);
            if ((direction & 1) != 0)
            {
                return result;
            }

            // C#'s >> on a signed value is an arithmetic shift, which is SarLongint here.
            result = (result + DirectionZ(land, direction >> 1)) >> 1;
            return result;
        }
    }

    /// <summary>
    /// One step asked of the client's own step check (walkrules' <c>TStepCheck</c>): would the
    /// client walk from (X, Y, Z) in <see cref="Dir"/>, and at what height does it land?
    /// </summary>
    public struct StepCheck
    {
        public int X;
        public int Y;
        public int Z;
        public int Dir;

        /// <summary>The height the client lands at, or -128 when it refuses the step.</summary>
        public int NewZ;
    }

    /// <summary>
    /// One thing standing on a cell, as ClassicUO's <c>PathObject</c>: land or a static.
    ///
    /// A mutable struct with public fields, exactly as the Pascal record: the walker clones these,
    /// adjusts a <c>Z</c>, and puts them back, and the tests build them field by field.
    /// </summary>
    public struct PathObj
    {
        /// <summary><c>POF_*</c> bits.</summary>
        public byte Flags;

        public bool IsLand;

        /// <summary>Land only: textured and not flat (ClassicUO <c>Land.IsStretched</c>).</summary>
        public bool Stretched;

        /// <summary>Bottom; for land its lowest corner.</summary>
        public short Z;

        /// <summary>Where a character stands on it.</summary>
        public short AverageZ;

        public short Height;

        /// <summary>Land only: the corner heights named as the map draws them.</summary>
        public sbyte CornerTop;
        public sbyte CornerRight;
        public sbyte CornerBottom;
        public sbyte CornerLeft;

        /// <summary><c>CornerZ[index]</c>: 0 top, 1 right, 2 bottom, 3 left; anything else is top.</summary>
        public sbyte Corner(int index)
        {
            switch (index)
            {
                case 1:
                    return CornerRight;

                case 2:
                    return CornerBottom;

                case 3:
                    return CornerLeft;

                default:
                    return CornerTop;
            }
        }
    }

    /// <summary>
    /// A cell's objects, with one unused slot at the end for the sentinel
    /// <see cref="WalkRules.CalcNewZ"/> appends. A class rather than a struct: the callers fill it
    /// in place through a parameter, which is what the Pascal's <c>var</c> record parameter did.
    /// </summary>
    public sealed class PathObjList
    {
        public int Count;

        public readonly PathObj[] Items = new PathObj[WalkRules.MAX_CELL_OBJECTS];
    }

    /// <summary>
    /// Answers "what stands on cell (x, y)" for one facet.
    ///
    /// The implementation either reads the world model built from the client's files, or overlays
    /// what the running client holds on top of it. The rules only ever see this interface, which
    /// is what lets them be tested against a synthetic grid.
    /// </summary>
    public abstract class WalkSource
    {
        /// <summary>
        /// Fills <paramref name="list"/> with the objects on the cell, in any order. False when
        /// the cell is outside the map; a cell inside it may still give an empty list (nothing to
        /// stand on).
        /// </summary>
        public abstract bool GetObjects(int x, int y, PathObjList list);

        /// <summary>
        /// What a step onto the cell costs on top of a plain step, in the planner's units (see
        /// <c>PathPlan</c>). 0 here; the live overlay charges a little for a closed door.
        /// </summary>
        public virtual int CellCost(int x, int y)
        {
            return 0;
        }
    }
}
