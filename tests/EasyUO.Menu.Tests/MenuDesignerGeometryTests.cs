// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System.Drawing;
using EasyUO.Menu.Design;
using NUnit.Framework;

namespace EasyUO.Menu.Tests
{
    /// <summary>
    /// The designer's canvas geometry (a port of the Pascal
    /// <c>MenuDesignerGeometryTests</c>): snapping to the grid and to siblings' and the parent's
    /// edges while moving and resizing, alignment and distribution.
    /// </summary>
    [TestFixture]
    public class MenuDesignerGeometryTests
    {
        private static readonly Rectangle Parent = Rectangle.FromLTRB(0, 0, 300, 200);

        private MdSnap snap;

        [SetUp]
        public void SetUp()
        {
            snap = MdSnap.Default();
        }

        private static Rectangle Rect(int left, int top, int right, int bottom)
        {
            return Rectangle.FromLTRB(left, top, right, bottom);
        }

        private static void AssertRect(string message, Rectangle got, int l, int t, int r, int b)
        {
            Assert.That(
                got,
                Is.EqualTo(Rect(l, t, r, b)),
                message + ": " + got.Left + "," + got.Top + "," + got.Right + "," + got.Bottom);
        }

        [Test]
        public void A_move_snaps_to_the_grid()
        {
            snap.ToEdges = false;

            Rectangle got = MdGeometry.SnapRect(
                Rect(19, 10, 99, 35), MdEdges.All, new Rectangle[0], Parent, snap, out MdGuide[] guides);

            AssertRect("to the nearest grid point", got, 16, 8, 96, 33);
            Assert.That(guides, Is.Empty, "no guide for the grid");
        }

        [Test]
        public void A_move_snaps_to_a_sibling_edge()
        {
            snap.ToGrid = false;
            Rectangle[] others = { Rect(50, 10, 130, 35) };

            Rectangle got = MdGeometry.SnapRect(
                Rect(52, 130, 92, 150), MdEdges.All, others, Parent, snap, out MdGuide[] guides);
            AssertRect("left to left", got, 50, 130, 90, 150);
            Assert.That(guides.Length, Is.EqualTo(1));
            Assert.That(guides[0].Vertical, Is.True);
            Assert.That(guides[0].Pos, Is.EqualTo(50));

            got = MdGeometry.SnapRect(
                Rect(133, 130, 173, 150), MdEdges.All, others, Parent, snap, out _);
            AssertRect("left to right", got, 130, 130, 170, 150);
        }

        [Test]
        public void A_move_snaps_centres()
        {
            snap.ToGrid = false;
            Rectangle[] others = { Rect(50, 10, 130, 35) };

            Rectangle got = MdGeometry.SnapRect(
                Rect(72, 100, 112, 120), MdEdges.All, others, Parent, snap, out _);

            AssertRect("centre to centre", got, 70, 100, 110, 120);
        }

        [Test]
        public void Edges_beat_the_grid()
        {
            Rectangle[] others = { Rect(51, 10, 130, 35) };

            Rectangle got = MdGeometry.SnapRect(
                Rect(53, 105, 93, 125), MdEdges.All, others, Parent, snap, out _);

            AssertRect("an edge nearby wins over the grid", got, 51, 104, 91, 124);
        }

        [Test]
        public void Nothing_near_without_the_grid_leaves_it_alone()
        {
            snap.ToGrid = false;
            Rectangle[] others = { Rect(10, 10, 30, 30) };

            Rectangle got = MdGeometry.SnapRect(
                Rect(163, 105, 203, 125), MdEdges.All, others, Parent, snap, out MdGuide[] guides);

            AssertRect("stays where it is", got, 163, 105, 203, 125);
            Assert.That(guides, Is.Empty);
        }

        [Test]
        public void A_resize_snaps_only_the_dragged_edge()
        {
            snap.ToGrid = false;
            Rectangle[] others = { Rect(50, 10, 130, 35) };

            Rectangle got = MdGeometry.SnapRect(
                Rect(10, 100, 128, 120), MdEdges.Right, others, Parent, snap, out _);
            AssertRect("the right edge only", got, 10, 100, 130, 120);

            snap.ToGrid = true;
            snap.ToEdges = false;

            got = MdGeometry.SnapRect(
                Rect(10, 100, 128, 118), MdEdges.Bottom, new Rectangle[0], Parent, snap, out _);
            AssertRect("the bottom to the grid", got, 10, 100, 128, 120);
        }

        [Test]
        public void A_resize_keeps_a_pixel()
        {
            AssertRect(
                "the left edge stops before the right",
                MdGeometry.MovedRect(Rect(10, 0, 50, 10), MdEdges.Left, 100, 0), 49, 0, 50, 10);
            AssertRect(
                "moving keeps the size",
                MdGeometry.MovedRect(Rect(10, 0, 50, 10), MdEdges.All, 5, 5), 15, 5, 55, 15);
        }

        [Test]
        public void A_move_snaps_to_the_parent()
        {
            snap.ToGrid = false;

            Rectangle got = MdGeometry.SnapRect(
                Rect(257, 50, 297, 70), MdEdges.All, new Rectangle[0], Parent, snap, out _);
            AssertRect("to the parent's right edge", got, 260, 50, 300, 70);

            got = MdGeometry.SnapRect(
                Rect(132, 50, 172, 70), MdEdges.All, new Rectangle[0], Parent, snap, out _);
            AssertRect("to the parent's centre", got, 130, 50, 170, 70);
        }

        [Test]
        public void Align_edges()
        {
            Rectangle[] rects =
            {
                Rect(10, 10, 50, 30),
                Rect(30, 50, 100, 70),
                Rect(70, 90, 80, 95),
            };

            MdGeometry.AlignRects(rects, MdAlignOp.Left, Parent);
            AssertRect("the first does not move", rects[0], 10, 10, 50, 30);
            AssertRect(string.Empty, rects[1], 10, 50, 80, 70);
            AssertRect(string.Empty, rects[2], 10, 90, 20, 95);

            rects = new[] { Rect(10, 10, 50, 30), Rect(30, 50, 100, 70) };
            MdGeometry.AlignRects(rects, MdAlignOp.Right, Parent);
            AssertRect(string.Empty, rects[1], -20, 50, 50, 70);

            rects = new[] { Rect(10, 10, 50, 30), Rect(30, 50, 100, 70) };
            MdGeometry.AlignRects(rects, MdAlignOp.Bottom, Parent);
            AssertRect(string.Empty, rects[1], 30, 10, 100, 30);
        }

        [Test]
        public void Align_centres()
        {
            Rectangle[] rects = { Rect(10, 10, 50, 30), Rect(0, 50, 20, 70) };
            MdGeometry.AlignRects(rects, MdAlignOp.CentreH, Parent);
            AssertRect(string.Empty, rects[1], 20, 50, 40, 70);

            rects = new[] { Rect(10, 10, 50, 30), Rect(0, 50, 20, 60) };
            MdGeometry.AlignRects(rects, MdAlignOp.CentreV, Parent);
            AssertRect(string.Empty, rects[1], 0, 15, 20, 25);
        }

        [Test]
        public void Centre_in_the_parent_moves_the_group()
        {
            Rectangle[] rects = { Rect(10, 10, 50, 30), Rect(60, 50, 90, 70) };

            MdGeometry.AlignRects(rects, MdAlignOp.ParentH, Parent);

            // The group is 10..90, centre 50; the parent's 150, so both move 100.
            AssertRect("as a group", rects[0], 110, 10, 150, 30);
            AssertRect(string.Empty, rects[1], 160, 50, 190, 70);
        }

        [Test]
        public void Spread_leaves_equal_gaps()
        {
            Rectangle[] rects =
            {
                Rect(0, 0, 10, 10),
                Rect(100, 0, 110, 10),
                Rect(20, 0, 30, 10),
            };

            MdGeometry.AlignRects(rects, MdAlignOp.SpreadH, Parent);

            AssertRect("the ends stay", rects[0], 0, 0, 10, 10);
            AssertRect(string.Empty, rects[1], 100, 0, 110, 10);
            AssertRect("equal gaps of 40", rects[2], 50, 0, 60, 10);

            rects = new[] { Rect(0, 0, 10, 10), Rect(100, 0, 110, 10) };
            MdGeometry.AlignRects(rects, MdAlignOp.SpreadH, Parent);
            AssertRect("two do not spread", rects[1], 100, 0, 110, 10);
        }

        [Test]
        public void Same_size_uses_the_first_rectangle()
        {
            Rectangle[] rects = { Rect(0, 0, 80, 25), Rect(10, 40, 30, 50) };
            MdGeometry.AlignRects(rects, MdAlignOp.SameWidth, Parent);
            AssertRect(string.Empty, rects[1], 10, 40, 90, 50);

            rects = new[] { Rect(0, 0, 80, 25), Rect(10, 40, 30, 50) };
            MdGeometry.AlignRects(rects, MdAlignOp.SameSize, Parent);
            AssertRect(string.Empty, rects[1], 10, 40, 90, 65);
        }
    }
}
