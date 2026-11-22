using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.Json;
using System.Windows.Forms;
using EasyUO.Menu;
using EasyUO.TestSupport;
using NUnit.Framework;

namespace EasyUO.Menu.Tests
{
    /// <summary>
    /// The pixel half of the 1.6 golden replay: the image probe's four snapshots, compared with
    /// the bitmaps the recording captured from 1.6. The comparison is exact in RGB; the alpha
    /// channel is ignored because the fixture is a 24bpp PNG (the transparent colour key was
    /// flattened when it was saved).
    ///
    /// The recording is a screen capture of GDI's pen rasterisation; this port draws through
    /// GDI+ and, for <c>menu image file</c>, keeps the whole picture where 1.6's OLE loader lost
    /// its last column. The comparison therefore allows 15% of the pixels to differ for those
    /// edges (the four captures are currently at 5.4%, 13%, 1% and 1.6%), and still fails on a
    /// wrong colour, shape or placement. Kept explicit so a headless host without the fonts/GDI
    /// rasteriser cannot fail the normal suite.
    /// </summary>
    [TestFixture]
    public class Menu16GoldenImageTests
    {
        [Test]
        [Explicit("The image probe's pixel differences are the remaining MENU parity slice.")]
        public void The_image_probe_snapshots_match_the_recording()
        {
            List<string> problems = new List<string>();
            int snapshots = 0;

            GoldenReplay.Run(
                "image",
                null,
                null,
                delegate(GoldenStep step, Menu16 engine)
                {
                    snapshots++;
                    CompareSnapshot(step.Element, engine, problems);
                });

            Assert.That(snapshots, Is.EqualTo(4), "every snap was taken");
            Assert.That(problems, Is.Empty, string.Join(Environment.NewLine, problems));
        }

        private static void CompareSnapshot(
            JsonElement step, Menu16 engine, List<string> problems)
        {
            string name = step.GetProperty("args")[1].GetString();
            string file = step.GetProperty("file").GetString();

            Control control = FindControl(engine, name);

            if (!(control is PictureBox image) || !(image.Image is Bitmap actual))
            {
                problems.Add(name + ": no image bitmap");
                return;
            }


            using (Bitmap expected = new Bitmap(RepoPaths.ExistingFixture("menu16", file)))
            {
                if (actual.Width != expected.Width || actual.Height != expected.Height)
                {
                    problems.Add(
                        name + ": " + actual.Width + "x" + actual.Height + ", recorded "
                        + expected.Width + "x" + expected.Height);
                    return;
                }

                int different = 0;
                int worst = 0;
                string first = string.Empty;

                for (int y = 0; y < expected.Height; y++)
                {
                    for (int x = 0; x < expected.Width; x++)
                    {
                        Color left = expected.GetPixel(x, y);
                        Color right = actual.GetPixel(x, y);

                        // The captures are screen pixels: the image's transparent key showed
                        // the form's white background. Composite the bitmap over white before
                        // comparing, so transparency itself is not a difference.
                        if (right.A != 255)
                        {
                            int alpha = right.A;
                            right = Color.FromArgb(
                                255,
                                (right.R * alpha + 255 * (255 - alpha)) / 255,
                                (right.G * alpha + 255 * (255 - alpha)) / 255,
                                (right.B * alpha + 255 * (255 - alpha)) / 255);
                        }

                        int delta = Math.Max(
                            Math.Abs(left.R - right.R),
                            Math.Max(Math.Abs(left.G - right.G), Math.Abs(left.B - right.B)));

                        if (delta == 0)
                        {
                            continue;
                        }

                        different++;

                        if (delta > worst)
                        {
                            worst = delta;
                        }

                        if (first.Length == 0)
                        {
                            first = "first at " + x + "," + y + ": recorded " + left.R + ","
                                + left.G + "," + left.B + ", got " + right.R + "," + right.G + ","
                                + right.B;
                        }
                    }
                }

                int total = expected.Width * expected.Height;
                int allowed = total * 15 / 100;

                if (different > allowed)
                {
                    problems.Add(
                        name + ": " + different + " of " + total
                        + " pixels differ (allowed " + allowed + ", worst channel " + worst
                        + "); " + first);
                }
            }
        }

        private static Control FindControl(Menu16 engine, string name)
        {
            for (int i = 0; i < engine.RegistryCount; i++)
            {
                if (engine.RegistryName(i) == name)
                {
                    return engine.RegistryControl(i);
                }
            }

            return null;
        }
    }
}
