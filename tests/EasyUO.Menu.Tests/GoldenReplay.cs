// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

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
    /// <summary>One step of a recorded 1.6 probe.</summary>
    internal sealed class GoldenStep
    {
        public string Kind;
        public string Arg;
        public string Report;
        public JsonElement Element;
    }

    /// <summary>
    /// Runs a recorded 1.6 probe through the real interpreter and <see cref="Menu16"/>, injecting
    /// the recording's clicks at the points it made them. The report replay compares each wait's
    /// caption; the geometry replay compares the windows at each <c>forms</c> step.
    ///
    /// A script that measures <c>#scnt</c> is timing its own wait loop, so its waits keep their
    /// durations; the rest have <c>wait</c> shortened to <c>wait 0</c> to keep the suite quick.
    /// </summary>
    internal static class GoldenReplay
    {
        public static List<GoldenStep> LoadSteps(string probe)
        {
            string jsonPath = RepoPaths.ExistingFixture("menu16", probe + ".json");
            List<GoldenStep> steps = new List<GoldenStep>();

            using (JsonDocument document = JsonDocument.Parse(File.ReadAllText(jsonPath)))
            {
                foreach (JsonElement step in document.RootElement.GetProperty("events").EnumerateArray())
                {
                    GoldenStep entry = new GoldenStep
                    {
                        Kind = step.GetProperty("step").GetString(),
                        Element = step.Clone(),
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

            return steps;
        }

        public static void Run(
            string probe,
            Action<GoldenStep, string> onReport,
            Action<GoldenStep, Menu16> onForms,
            Action<GoldenStep, Menu16> onSnap = null)
        {
            string scriptPath = RepoPaths.ExistingFixture("menu16", probe + ".euo");
            string[] script = File.ReadAllLines(scriptPath);
            List<GoldenStep> steps = LoadSteps(probe);

            bool measured = Array.Exists(
                script, line => line.IndexOf("#scnt", StringComparison.OrdinalIgnoreCase) >= 0);

            List<string> lines = new List<string>(PrepareScript(script, !measured));
            Menu16 engine = new Menu16();
            Interpreter interpreter = new Interpreter(0, null, engine);

            try
            {
                Load(interpreter, lines);

                foreach (GoldenStep step in steps)
                {
                    if (step.Kind == "click")
                    {
                        Assert.That(
                            ClickButton(engine, step.Arg), Is.True,
                            probe + " clicked " + step.Arg);
                    }
                    else if ((step.Kind == "wait" || step.Kind == "rewait")
                        && step.Report != null)
                    {
                        string report = PlayUntilReport(interpreter, engine, step.Arg, 200000);
                        onReport?.Invoke(step, report);
                    }
                    else if (step.Kind == "start")
                    {
                        // The recorder's Start button: the interpreter and the MENU layer start
                        // again from the top. Stop and sleep leave the windows as they are.
                        Load(interpreter, lines);
                    }
                    else if (step.Kind == "forms")
                    {
                        onForms?.Invoke(step, engine);
                    }
                    else if (step.Kind == "snap")
                    {
                        onSnap?.Invoke(step, engine);
                    }
                }
            }
            finally
            {
                interpreter.Dispose();
                engine.Dispose();
            }
        }

        private static void Load(Interpreter interpreter, List<string> lines)
        {
            // Clear keeps frame 0's lines and uses them to choose and start the MENU logic, so
            // the script goes in first. A restart replaces the old lines, then clears again.
            interpreter.ScrList.Scr.Clear();

            foreach (string line in lines)
            {
                interpreter.ScrList.Scr.Add(line);
            }

            interpreter.Clear();
            interpreter.NextLine = 0;
            interpreter.ResInt = Interpreter.RES_OK;
        }

        public static IEnumerable<string> PrepareScript(string[] lines, bool speedUpWaits)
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

        /// <summary>A recorded click on the first visible button with that caption.</summary>
        public static bool ClickButton(Menu16 engine, string caption)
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
