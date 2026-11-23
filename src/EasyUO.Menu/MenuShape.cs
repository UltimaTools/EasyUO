// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace EasyUO.Menu
{
    /// <summary>
    /// The 1.5 MENU SHAPE control: a TShape with the shape, pen and brush properties the command
    /// accepts. WinForms has no shape control, so this paints the same combinations.
    /// </summary>
    public sealed class MenuShape : Control
    {
        public int ShapeType;
        public int LineType;
        public int LineWidth = 1;
        public int LineColor;
        public int FillType;
        public int FillColor;

        /// <summary>The 1.6 logic draws a shape's outline and fill independently.</summary>
        public bool LineOn = true;

        /// <summary>False for <c>menu shape ... 0 fillcolor</c>.</summary>
        public bool FillOn = true;

        public MenuShape()
        {
            SetStyle(
                ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.SupportsTransparentBackColor,
                true);

            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);

            Rectangle bounds = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));

            using (GraphicsPath path = BuildPath(bounds))
            using (Pen pen = new Pen(MenuImages.ToColor(LineColor), Math.Max(1, LineWidth)))
            {
                ConfigurePen(pen);

                if (FillOn)
                {
                    using (Brush brush = BuildBrush(bounds))
                    {
                        if (brush != null)
                        {
                            e.Graphics.FillPath(brush, path);
                        }
                    }
                }

                if (LineOn)
                {
                    e.Graphics.DrawPath(pen, path);
                }
            }
        }

        private GraphicsPath BuildPath(Rectangle bounds)
        {
            GraphicsPath path = new GraphicsPath();

            switch (ShapeType)
            {
                case 1:
                    path.AddEllipse(bounds);
                    break;

                case 2:
                    path.AddEllipse(bounds);
                    break;

                case 4:
                    int radius = Math.Max(2, Math.Min(bounds.Width, bounds.Height) / 4);
                    path.AddArc(bounds.Left, bounds.Top, radius, radius, 180, 90);
                    path.AddArc(bounds.Right - radius, bounds.Top, radius, radius, 270, 90);
                    path.AddArc(
                        bounds.Right - radius, bounds.Bottom - radius, radius, radius, 0, 90);
                    path.AddArc(bounds.Left, bounds.Bottom - radius, radius, radius, 90, 90);
                    path.CloseFigure();
                    break;

                case 5:
                    int square = Math.Max(2, Math.Min(bounds.Width, bounds.Height) / 4);
                    path.AddArc(bounds.Left, bounds.Top, square, square, 180, 90);
                    path.AddArc(bounds.Right - square, bounds.Top, square, square, 270, 90);
                    path.AddArc(
                        bounds.Right - square, bounds.Bottom - square, square, square, 0, 90);
                    path.AddArc(bounds.Left, bounds.Bottom - square, square, square, 90, 90);
                    path.CloseFigure();
                    break;

                case 6:
                    path.AddRectangle(bounds);
                    break;

                default:
                    path.AddRectangle(bounds);
                    break;
            }

            return path;
        }

        private void ConfigurePen(Pen pen)
        {
            switch (LineType)
            {
                case 1:
                    pen.Color = Color.Transparent;
                    break;

                case 2:
                    pen.DashStyle = DashStyle.Dash;
                    break;

                case 3:
                    pen.DashStyle = DashStyle.DashDot;
                    break;

                case 4:
                    pen.DashStyle = DashStyle.DashDotDot;
                    break;

                case 5:
                    pen.DashStyle = DashStyle.Dot;
                    break;

                default:
                    pen.DashStyle = DashStyle.Solid;
                    break;
            }
        }

        private Brush BuildBrush(Rectangle bounds)
        {
            Color colour = MenuImages.ToColor(FillColor);

            switch (FillType)
            {
                case 2:
                    return null;

                case 1:
                    return new HatchBrush(HatchStyle.BackwardDiagonal, colour, Color.Transparent);

                case 3:
                    return new HatchBrush(HatchStyle.Cross, colour, Color.Transparent);

                case 4:
                    return new HatchBrush(HatchStyle.DiagonalCross, colour, Color.Transparent);

                case 5:
                    return new HatchBrush(HatchStyle.ForwardDiagonal, colour, Color.Transparent);

                case 6:
                    return new HatchBrush(HatchStyle.Horizontal, colour, Color.Transparent);

                case 8:
                    return new HatchBrush(HatchStyle.Vertical, colour, Color.Transparent);

                default:
                    return new SolidBrush(colour);
            }
        }
    }
}
