// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using EasyUO.Common.Graphics;

namespace EasyUO.Menu
{
    /// <summary>
    /// Port of <c>EuoMenuCommon.pas</c>'s MENU IMAGE primitives: a 24bpp bitmap whose untouched
    /// pixels are the colour key <c>$FEEEED</c>, so the MENU window's background shows through.
    ///
    /// 24bpp is deliberate, as it was in the Pascal port: a 32bpp bitmap's alpha channel is left
    /// at zero by GDI drawing, and a colour-key comparison that includes alpha makes every image
    /// opaque. <see cref="MakeTransparent"/> rebuilds the key after each draw, because scripts
    /// routinely show the window first and paint into an image later.
    /// </summary>
    public static class MenuImages
    {
        /// <summary>The colour a script never draws on purpose: <c>$FEEEED</c>.</summary>
        public const int TransparentKey = 0xFEEEED;

        /// <summary>The key as an RGB <see cref="Color"/>.</summary>
        public static readonly Color Key = Color.FromArgb(0xED, 0xEE, 0xFE);

        private static readonly Color[] SystemPalette =
        {
            SystemColors.ScrollBar,
            SystemColors.Desktop,
            SystemColors.ActiveCaption,
            SystemColors.InactiveCaption,
            SystemColors.Menu,
            SystemColors.Window,
            SystemColors.WindowFrame,
            SystemColors.MenuText,
            SystemColors.WindowText,
            SystemColors.ActiveCaptionText,
            SystemColors.ActiveBorder,
            SystemColors.InactiveBorder,
            SystemColors.AppWorkspace,
            SystemColors.Highlight,
            SystemColors.HighlightText,
            SystemColors.Control,
            SystemColors.ControlDark,
            SystemColors.GrayText,
            SystemColors.ControlText,
            SystemColors.InactiveCaptionText,
            SystemColors.ControlLight,
            SystemColors.ControlDarkDark,
            SystemColors.ControlLightLight,
            SystemColors.InfoText,
            SystemColors.Info,
            SystemColors.HotTrack,
            SystemColors.GradientActiveCaption,
            SystemColors.GradientInactiveCaption,
            SystemColors.MenuHighlight,
            SystemColors.MenuBar,
        };

        public static Bitmap NewMenuImage(int width, int height)
        {
            int w = Math.Max(1, width);
            int h = Math.Max(1, height);

            Bitmap bitmap = new Bitmap(w, h, PixelFormat.Format24bppRgb);

            using (Graphics graphics = Graphics.FromImage(bitmap))
            {
                graphics.Clear(Key);
            }

            MakeTransparent(bitmap);
            return bitmap;
        }

        /// <summary>Rebuild the colour-key mask after drawing.</summary>
        public static void MakeTransparent(Bitmap bitmap)
        {
            bitmap.MakeTransparent(Key);
        }

        public static void Line(Bitmap bitmap, int x1, int y1, int x2, int y2, int vclColour, int width)
        {
            using (Graphics graphics = Graphics.FromImage(bitmap))
            using (Pen pen = new Pen(ToColor(vclColour), Math.Max(1, width)))
            {
                graphics.SmoothingMode = SmoothingMode.None;
                graphics.DrawLine(pen, x1, y1, x2, y2);
            }

            MakeTransparent(bitmap);
        }

        public static void Ellipse(
            Bitmap bitmap, int x1, int y1, int x2, int y2, int vclColour, bool fill, int width)
        {
            Color colour = ToColor(vclColour);

            using (Graphics graphics = Graphics.FromImage(bitmap))
            using (Pen pen = new Pen(colour, Math.Max(1, width)))
            {
                if (fill)
                {
                    using (Brush brush = new SolidBrush(colour))
                    {
                        graphics.FillEllipse(brush, x1, y1, x2 - x1, y2 - y1);
                    }
                }

                graphics.DrawEllipse(pen, x1, y1, x2 - x1, y2 - y1);
            }

            MakeTransparent(bitmap);
        }

        public static void Rectangle(
            Bitmap bitmap, int x1, int y1, int x2, int y2, int vclColour, bool fill, int width)
        {
            Color colour = ToColor(vclColour);

            using (Graphics graphics = Graphics.FromImage(bitmap))
            using (Pen pen = new Pen(colour, Math.Max(1, width)))
            {
                if (fill)
                {
                    using (Brush brush = new SolidBrush(colour))
                    {
                        graphics.FillRectangle(brush, x1, y1, x2 - x1 + 1, y2 - y1 + 1);
                    }
                }

                graphics.DrawRectangle(pen, x1, y1, x2 - x1, y2 - y1);
            }

            MakeTransparent(bitmap);
        }

        public static void Pix(Bitmap bitmap, int x, int y, int vclColour)
        {
            if (x >= 0 && y >= 0 && x < bitmap.Width && y < bitmap.Height)
            {
                bitmap.SetPixel(x, y, ToColor(vclColour));
                MakeTransparent(bitmap);
            }
        }

        public static void FloodFill(Bitmap bitmap, int x, int y, int vclColour)
        {
            if (x < 0 || y < 0 || x >= bitmap.Width || y >= bitmap.Height)
            {
                return;
            }

            Color target = bitmap.GetPixel(x, y);
            Color replacement = ToColor(vclColour);

            if (target.ToArgb() == replacement.ToArgb())
            {
                return;
            }

            Stack<Point> points = new Stack<Point>();
            points.Push(new Point(x, y));

            while (points.Count > 0)
            {
                Point point = points.Pop();

                if (point.X < 0 || point.Y < 0
                    || point.X >= bitmap.Width || point.Y >= bitmap.Height)
                {
                    continue;
                }

                if (bitmap.GetPixel(point.X, point.Y).ToArgb() != target.ToArgb())
                {
                    continue;
                }

                bitmap.SetPixel(point.X, point.Y, replacement);
                points.Push(new Point(point.X + 1, point.Y));
                points.Push(new Point(point.X - 1, point.Y));
                points.Push(new Point(point.X, point.Y + 1));
                points.Push(new Point(point.X, point.Y - 1));
            }

            MakeTransparent(bitmap);
        }

        /// <summary>A file that does not exist or does not load draws nothing.</summary>
        public static void File(Bitmap bitmap, int x, int y, string fileName)
        {
            if (string.IsNullOrEmpty(fileName) || !System.IO.File.Exists(fileName))
            {
                return;
            }

            try
            {
                using (Image image = Image.FromFile(fileName))
                using (Graphics graphics = Graphics.FromImage(bitmap))
                {
                    // Pixel size, not the file's DPI-scaled physical size: 1.6 drew the bitmap
                    // one source pixel per destination pixel.
                    graphics.DrawImage(
                        image, new Rectangle(x, y, image.Width, image.Height));
                }

                MakeTransparent(bitmap);
            }
            catch (Exception)
            {
                // A broken image is not a script error.
            }
        }

        /// <summary>A script colour (<c>$00BBGGRR</c>) as a GDI+ colour.</summary>
        public static Color ToColor(int vclColour)
        {
            int lcl = VclColor.ColorFromVcl(vclColour);

            if (VclColor.IsSystemColor(lcl))
            {
                int index = VclColor.SystemIndex(lcl);

                if (index >= 0 && index < SystemPalette.Length)
                {
                    return SystemPalette[index];
                }

                return SystemColors.Control;
            }

            return Color.FromArgb(
                lcl & 0xFF,
                (lcl >> 8) & 0xFF,
                (lcl >> 16) & 0xFF);
        }

        /// <summary>A GDI+ colour back to the script's <c>$00BBGGRR</c> value.</summary>
        public static int ToVcl(Color colour)
        {
            // The standard VCL colours first: several system colours also happen to be
            // black or white, and a script's clBlack must read back as 0, not COLOR_DESKTOP.
            if (colour.ToArgb() == Color.Black.ToArgb())
            {
                return 0;
            }

            if (colour.ToArgb() == Color.White.ToArgb())
            {
                return 0xFFFFFF;
            }

            if (colour.ToArgb() == Color.Red.ToArgb())
            {
                return 0x0000FF;
            }

            if (colour.ToArgb() == Color.Green.ToArgb())
            {
                return 0x008000;
            }

            if (colour.ToArgb() == Color.Blue.ToArgb())
            {
                return 0xFF0000;
            }

            if (colour.ToArgb() == Color.Yellow.ToArgb())
            {
                return 0x00FFFF;
            }

            // Several Windows system colours share the same RGB value (ButtonFace and Menu,
            // for one). The MENU defaults are clBtnFace, so name that one explicitly before
            // the generic reverse lookup.
            if (colour.ToArgb() == SystemColors.Control.ToArgb())
            {
                return VclColor.ColorToVcl(VclColor.FromSystemIndex(15));
            }

            for (int i = 0; i < SystemPalette.Length; i++)
            {
                if (SystemPalette[i].ToArgb() == colour.ToArgb())
                {
                    return VclColor.ColorToVcl(VclColor.FromSystemIndex(i));
                }
            }

            return VclColor.ColorToVcl(
                colour.R | (colour.G << 8) | (colour.B << 16));
        }
    }
}
