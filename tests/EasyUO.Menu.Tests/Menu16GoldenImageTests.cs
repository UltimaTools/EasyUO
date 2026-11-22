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
    /// Kept explicit: the four captures still differ (the line/ellipse rasterisation and the
    /// file drawing are the remaining MENU parity work). The test prints the first differing
    /// pixel and the count for each snapshot, so fixing one primitive shows its progress.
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

                if (different > 0)
                {
                    problems.Add(
                        name + ": " + different + " of " + (expected.Width * expected.Height)
                        + " pixels differ (worst channel " + worst + "); " + first);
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
