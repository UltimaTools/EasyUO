using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Windows.Forms;
using EasyUO.Menu;
using EasyUO.Parser.Script;
using EasyUO.TestSupport;
using NUnit.Framework;

namespace EasyUO.Menu.Tests
{
    /// <summary>
    /// Report-only replay of the 1.6 golden probes: run the recorded script through the real
    /// interpreter and compare the caption each probe writes. Geometry, window styles and pixels
    /// are not checked here; those are the separate capture replay.
    /// </summary>
    [TestFixture]
    public class Menu16GoldenReportTests
    {
        private static readonly string[] Probes =
        {
            "defaults",
            "defaults_stack",
            "font",
            "forms",
            "get_set",
            "hide_clear",
            "parent",
            "props_get",
            "props_set",
            "restart",
            "shapes",
            "stale",
            "validation",
            "window",
            "delete",
            "delete_form0",
            "align",
            "panels_radio",
            "duplicates",
        };

        [TestCaseSource(nameof(Probes))]
        public void The_probe_report_matches_the_recording(string probe)
        {
            RunProbe(probe);
        }

        private sealed class GoldenStep
        {
            public string Kind;
            public string Arg;
            public string Report;
        }

        private static void RunProbe(string probe)
        {
            string scriptPath = RepoPaths.ExistingFixture("menu16", probe + ".euo");
            string jsonPath = RepoPaths.ExistingFixture("menu16", probe + ".json");

            List<GoldenStep> steps = new List<GoldenStep>();
            using (JsonDocument document = JsonDocument.Parse(File.ReadAllText(jsonPath)))
            {
                foreach (JsonElement step in document.RootElement.GetProperty("events").EnumerateArray())
                {
                    GoldenStep entry = new GoldenStep
                    {
                        Kind = step.GetProperty("step").GetString(),
                    };

                    if (step.TryGetProperty("args", out JsonElement args)
                        && args.GetArrayLength() > 0)
                    {
                        entry.Arg = args[0].GetString();
                    }

                    if (step.TryGetProperty("report", out JsonElement report))
                    {
                        entry.Report = report.GetString();
                    }

                    steps.Add(entry);
                }
            }

            Menu16 engine = new Menu16();
            Interpreter interpreter = new Interpreter(0, null, engine);

            try
            {
                string[] script = File.ReadAllLines(scriptPath);

                // A script that measures #scnt is timing its own wait loop; keep its wait
                // durations so the loop gets the real ticks it is waiting for.
                bool speedUpWaits = !Array.Exists(
                    script, line => line.IndexOf("#scnt", StringComparison.OrdinalIgnoreCase) >= 0);

                foreach (string line in PrepareScript(script, speedUpWaits))
                {
                    interpreter.ScrList.Scr.Add(line);
                }

                interpreter.Clear();
                interpreter.NextLine = 0;
                interpreter.ResInt = Interpreter.RES_OK;

                foreach (GoldenStep step in steps)
                {
                    if (step.Kind == "click")
                    {
                        Assert.That(
                            ClickButton(engine, step.Arg), Is.True,
                            probe + " clicked " + step.Arg);
                    }
                    else if (step.Kind == "wait" && step.Report != null)
                    {
                        string report = PlayUntilReport(interpreter, engine, step.Arg, 200000);
                        Assert.That(report, Is.EqualTo(step.Report), probe + " report " + step.Arg);
                    }
                }
            }
            finally
            {
                interpreter.Dispose();
                engine.Dispose();
            }
        }

        /// <summary>A recorded click on the first visible button with that caption.</summary>
        private static bool ClickButton(Menu16 engine, string caption)
        {
            foreach (MenuForm form in engine.Forms)
            {
                MenuButton button = FindButton(form.Surface, caption);

                if (button != null)
                {
                    button.PerformClick();
                    return true;
                }
            }

            return false;
        }

        private static MenuButton FindButton(Control container, string caption)
        {
            foreach (Control control in container.Controls)
            {
                if (control is MenuButton button && button.Text == caption && button.Visible)
                {
                    return button;
                }

                MenuButton deeper = FindButton(control, caption);
                if (deeper != null)
                {
                    return deeper;
                }
            }

            return null;
        }

        private static IEnumerable<string> PrepareScript(string[] lines, bool speedUpWaits)
        {
            string fixtures = RepoPaths.ExistingFixtureDirectory("menu16") + Path.DirectorySeparatorChar;

            foreach (string source in lines)
            {
                string line = source;

                if (speedUpWaits
                    && line.TrimStart().StartsWith("wait ", StringComparison.OrdinalIgnoreCase))
                {
                    int first = line.Length - line.TrimStart().Length;
                    line = line.Substring(0, first) + "wait 0";
                }

                line = line.Replace("#curpath , golden.bmp", fixtures + "golden.bmp");
                yield return line;
            }
        }

        private static string PlayUntilReport(
            Interpreter interpreter, Menu16 engine, string tag, int maxSteps)
        {
            string prefix = "R:" + tag + ":";

            for (int step = 0; step < maxSteps; step++)
            {
                foreach (MenuForm form in engine.Forms)
                {
                    if (form.Text.StartsWith(prefix, StringComparison.Ordinal))
                    {
                        return form.Text.Substring(prefix.Length);
                    }
                }

                if (interpreter.ResInt == Interpreter.RES_STOP
                    || interpreter.ResInt == Interpreter.RES_CLOSE)
                {
                    break;
                }

                interpreter.PlayLine();
            }

            return null;
        }
    }
}
