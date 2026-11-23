// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Drawing;

namespace EasyUO.Menu.Design
{
    /// <summary>One edge of a rectangle, as a drag can move it.</summary>
    [Flags]
    public enum MdEdges
    {
        None = 0,
        Left = 1,
        Top = 2,
        Right = 4,
        Bottom = 8,
        All = Left | Top | Right | Bottom,
    }

    /// <summary>How a move or a resize snaps.</summary>
    public struct MdSnap
    {
        /// <summary>The grid step in pixels.</summary>
        public int Grid;

        /// <summary>Snap to the grid when nothing else is near.</summary>
        public bool ToGrid;

        /// <summary>Snap to siblings' and the parent's edges and centres.</summary>
        public bool ToEdges;

        /// <summary>How near an edge has to be, in pixels.</summary>
        public int Threshold;

        /// <summary>The canvas defaults: an 8-pixel grid, edges within 4 pixels.</summary>
        public static MdSnap Default()
        {
            return new MdSnap { Grid = 8, ToGrid = true, ToEdges = true, Threshold = 4 };
        }
    }

    /// <summary>A guide line the canvas draws while an edge is snapped.</summary>
    public struct MdGuide
    {
        /// <summary>A line at x = <see cref="Pos"/>, else at y = <see cref="Pos"/>.</summary>
        public bool Vertical;

        public int Pos;
    }

    /// <summary>The alignment and distribution commands of the canvas.</summary>
    public enum MdAlignOp
    {
        Left,
        Right,
        Top,
        Bottom,
        CentreH,
        CentreV,
        ParentH,
        ParentV,
        SpreadH,
        SpreadV,
        SameWidth,
        SameHeight,
        SameSize,
    }

    /// <summary>
    /// The MENU Designer's canvas geometry (a port of the Pascal <c>mdgeometry.pas</c>), as plain
    /// rectangle arithmetic so the tests reach it without a window. Rectangles are in their
    /// parent's client coordinates.
    ///
    /// While a component moves or one of its edges is dragged, an edge (or the centre) within
    /// <see cref="MdSnap.Threshold"/> pixels of a sibling's edge or centre, or of the parent's,
    /// jumps to it and a guide line marks it; otherwise the edge goes to the grid. Alignment and
    /// distribution act on a selection, relative to its first rectangle.
    /// </summary>
    public static class MdGeometry
    {
        /// <summary>
        /// <paramref name="rectangle"/> with the given edges moved by <paramref name="dx"/> and
        /// <paramref name="dy"/>: all four for a move, the dragged ones for a resize. A size
        /// never goes below 1 pixel.
        /// </summary>
        public static Rectangle MovedRect(Rectangle rectangle, MdEdges edges, int dx, int dy)
        {
            int left = rectangle.Left;
            int top = rectangle.Top;
            int right = rectangle.Right;
            int bottom = rectangle.Bottom;

            if ((edges & MdEdges.Left) != 0)
            {
                left += dx;
            }

            if ((edges & MdEdges.Right) != 0)
            {
                right += dx;
            }

            if ((edges & MdEdges.Top) != 0)
            {
                top += dy;
            }

            if ((edges & MdEdges.Bottom) != 0)
            {
                bottom += dy;
            }

            if ((edges & MdEdges.All) == MdEdges.Left && left > right - 1)
            {
                left = right - 1;
            }

            if ((edges & MdEdges.All) == MdEdges.Right && right < left + 1)
            {
                right = left + 1;
            }

            if ((edges & MdEdges.All) == MdEdges.Top && top > bottom - 1)
            {
                top = bottom - 1;
            }

            if ((edges & MdEdges.All) == MdEdges.Bottom && bottom < top + 1)
            {
                bottom = top + 1;
            }

            return Rectangle.FromLTRB(left, top, right, bottom);
        }

        /// <summary>
        /// The rectangle after snapping a move or a resize; <paramref name="guides"/> receives the
        /// guide lines that were hit.
        /// </summary>
        public static Rectangle SnapRect(
            Rectangle rectangle,
            MdEdges edges,
            Rectangle[] others,
            Rectangle parent,
            MdSnap snap,
            out MdGuide[] guides)
        {
            List<int> targetsX = new List<int>();
            List<int> targetsY = new List<int>();

            AddTargets(targetsX, targetsY, parent);

            if (others != null)
            {
                for (int i = 0; i < others.Length; i++)
                {
                    AddTargets(targetsX, targetsY, others[i]);
                }
            }

            int left = rectangle.Left;
            int top = rectangle.Top;
            int right = rectangle.Right;
            int bottom = rectangle.Bottom;
            List<MdGuide> hits = new List<MdGuide>();

            if (edges == MdEdges.All)
            {
                int jump = SnapAxis(
                    new[] { left, right, (left + right) / 2 },
                    targetsX, snap, left, out int hitX, out bool foundX);
                left += jump;
                right += jump;
                if (foundX)
                {
                    AddGuide(hits, true, hitX);
                }

                jump = SnapAxis(
                    new[] { top, bottom, (top + bottom) / 2 },
                    targetsY, snap, top, out int hitY, out bool foundY);
                top += jump;
                bottom += jump;
                if (foundY)
                {
                    AddGuide(hits, false, hitY);
                }

                guides = hits.ToArray();
                return Rectangle.FromLTRB(left, top, right, bottom);
            }

            if ((edges & MdEdges.Left) != 0)
            {
                int jump = SnapAxis(
                    new[] { left }, targetsX, snap, left, out int hit, out bool found);
                if (left + jump < right)
                {
                    left += jump;
                }

                if (found)
                {
                    AddGuide(hits, true, hit);
                }
            }
            else if ((edges & MdEdges.Right) != 0)
            {
                int jump = SnapAxis(
                    new[] { right }, targetsX, snap, right, out int hit, out bool found);
                if (right + jump > left)
                {
                    right += jump;
                }

                if (found)
                {
                    AddGuide(hits, true, hit);
                }
            }

            if ((edges & MdEdges.Top) != 0)
            {
                int jump = SnapAxis(
                    new[] { top }, targetsY, snap, top, out int hit, out bool found);
                if (top + jump < bottom)
                {
                    top += jump;
                }

                if (found)
                {
                    AddGuide(hits, false, hit);
                }
            }
            else if ((edges & MdEdges.Bottom) != 0)
            {
                int jump = SnapAxis(
                    new[] { bottom }, targetsY, snap, bottom, out int hit, out bool found);
                if (bottom + jump > top)
                {
                    bottom += jump;
                }

                if (found)
                {
                    AddGuide(hits, false, hit);
                }
            }

            guides = hits.ToArray();
            return Rectangle.FromLTRB(left, top, right, bottom);
        }

        /// <summary>
        /// Aligns or distributes <paramref name="rectangles"/> in place. The first one is the key
        /// the others go by; centring in the parent and spreading move the selection as a group.
        /// </summary>
        public static void AlignRects(Rectangle[] rectangles, MdAlignOp op, Rectangle parent)
        {
            if (rectangles == null || rectangles.Length == 0)
            {
                return;
            }

            Rectangle key = rectangles[0];
            Rectangle box = rectangles[0];

            for (int i = 1; i < rectangles.Length; i++)
            {
                box = Rectangle.Union(box, rectangles[i]);
            }

            switch (op)
            {
                case MdAlignOp.Left:
                    for (int i = 0; i < rectangles.Length; i++)
                    {
                        rectangles[i].Offset(key.Left - rectangles[i].Left, 0);
                    }

                    break;

                case MdAlignOp.Right:
                    for (int i = 0; i < rectangles.Length; i++)
                    {
                        rectangles[i].Offset(key.Right - rectangles[i].Right, 0);
                    }

                    break;

                case MdAlignOp.Top:
                    for (int i = 0; i < rectangles.Length; i++)
                    {
                        rectangles[i].Offset(0, key.Top - rectangles[i].Top);
                    }

                    break;

                case MdAlignOp.Bottom:
                    for (int i = 0; i < rectangles.Length; i++)
                    {
                        rectangles[i].Offset(0, key.Bottom - rectangles[i].Bottom);
                    }

                    break;

                case MdAlignOp.CentreH:
                    for (int i = 0; i < rectangles.Length; i++)
                    {
                        rectangles[i].Offset(
                            (key.Left + key.Right) / 2 - (rectangles[i].Left + rectangles[i].Right) / 2,
                            0);
                    }

                    break;

                case MdAlignOp.CentreV:
                    for (int i = 0; i < rectangles.Length; i++)
                    {
                        rectangles[i].Offset(
                            0,
                            (key.Top + key.Bottom) / 2 - (rectangles[i].Top + rectangles[i].Bottom) / 2);
                    }

                    break;

                case MdAlignOp.ParentH:
                    for (int i = 0; i < rectangles.Length; i++)
                    {
                        rectangles[i].Offset(
                            (parent.Left + parent.Right - box.Left - box.Right) / 2, 0);
                    }

                    break;

                case MdAlignOp.ParentV:
                    for (int i = 0; i < rectangles.Length; i++)
                    {
                        rectangles[i].Offset(
                            0, (parent.Top + parent.Bottom - box.Top - box.Bottom) / 2);
                    }

                    break;

                case MdAlignOp.SpreadH:
                case MdAlignOp.SpreadV:
                    Spread(rectangles, op, box);
                    break;

                case MdAlignOp.SameWidth:
                    for (int i = 0; i < rectangles.Length; i++)
                    {
                        rectangles[i] = Rectangle.FromLTRB(
                            rectangles[i].Left, rectangles[i].Top,
                            rectangles[i].Left + key.Width, rectangles[i].Bottom);
                    }

                    break;

                case MdAlignOp.SameHeight:
                    for (int i = 0; i < rectangles.Length; i++)
                    {
                        rectangles[i] = Rectangle.FromLTRB(
                            rectangles[i].Left, rectangles[i].Top,
                            rectangles[i].Right, rectangles[i].Top + key.Height);
                    }

                    break;

                case MdAlignOp.SameSize:
                    for (int i = 0; i < rectangles.Length; i++)
                    {
                        rectangles[i] = new Rectangle(
                            rectangles[i].Left, rectangles[i].Top, key.Width, key.Height);
                    }

                    break;
            }
        }

        private static void AddTargets(List<int> targetsX, List<int> targetsY, Rectangle rectangle)
        {
            targetsX.Add(rectangle.Left);
            targetsX.Add(rectangle.Right);
            targetsX.Add((rectangle.Left + rectangle.Right) / 2);
            targetsY.Add(rectangle.Top);
            targetsY.Add(rectangle.Bottom);
            targetsY.Add((rectangle.Top + rectangle.Bottom) / 2);
        }

        private static void AddGuide(List<MdGuide> guides, bool vertical, int position)
        {
            guides.Add(new MdGuide { Vertical = vertical, Pos = position });
        }

        /// <summary>
        /// One axis: the values of the moving rectangle that can snap against the targets; the
        /// smallest jump within the threshold wins. Returns the jump, or the grid's when nothing
        /// is near.
        /// </summary>
        private static int SnapAxis(
            int[] candidates,
            List<int> targets,
            MdSnap snap,
            int gridCandidate,
            out int hit,
            out bool found)
        {
            found = false;
            int best = int.MaxValue;
            hit = 0;
            int result = 0;

            if (snap.ToEdges)
            {
                for (int c = 0; c < candidates.Length; c++)
                {
                    for (int t = 0; t < targets.Count; t++)
                    {
                        int distance = Math.Abs(targets[t] - candidates[c]);

                        if (distance <= snap.Threshold && distance < best)
                        {
                            best = distance;
                            result = targets[t] - candidates[c];
                            hit = targets[t];
                            found = true;
                        }
                    }
                }
            }

            if (!found && snap.ToGrid)
            {
                result = GridOf(gridCandidate, snap.Grid) - gridCandidate;
            }

            return result;
        }

        private static int GridOf(int value, int grid)
        {
            if (grid <= 1)
            {
                return value;
            }

            return (int)Math.Round((double)value / grid) * grid;
        }

        private static void Spread(Rectangle[] rectangles, MdAlignOp op, Rectangle box)
        {
            if (rectangles.Length < 3)
            {
                return;
            }

            int[] order = new int[rectangles.Length];
            for (int i = 0; i < order.Length; i++)
            {
                order[i] = i;
            }

            for (int i = 0; i < order.Length - 1; i++)
            {
                for (int j = i + 1; j < order.Length; j++)
                {
                    bool swap = op == MdAlignOp.SpreadH
                        ? rectangles[order[j]].Left < rectangles[order[i]].Left
                        : rectangles[order[j]].Top < rectangles[order[i]].Top;

                    if (swap)
                    {
                        int swapIndex = order[i];
                        order[i] = order[j];
                        order[j] = swapIndex;
                    }
                }
            }

            int total = 0;
            for (int i = 0; i < rectangles.Length; i++)
            {
                total += op == MdAlignOp.SpreadH ? rectangles[i].Width : rectangles[i].Height;
            }

            if (op == MdAlignOp.SpreadH)
            {
                double gap = (double)(box.Width - total) / (rectangles.Length - 1);
                double position = box.Left;

                for (int i = 0; i < order.Length; i++)
                {
                    Rectangle rectangle = rectangles[order[i]];
                    rectangle.Offset((int)Math.Round(position) - rectangle.Left, 0);
                    rectangles[order[i]] = rectangle;
                    position += rectangle.Width + gap;
                }
            }
            else
            {
                double gap = (double)(box.Height - total) / (rectangles.Length - 1);
                double position = box.Top;

                for (int i = 0; i < order.Length; i++)
                {
                    Rectangle rectangle = rectangles[order[i]];
                    rectangle.Offset(0, (int)Math.Round(position) - rectangle.Top);
                    rectangles[order[i]] = rectangle;
                    position += rectangle.Height + gap;
                }
            }
        }
    }
}
