// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.Json;
using System.Windows.Forms;
using EasyUO.Menu;
using NUnit.Framework;

namespace EasyUO.Menu.Tests
{
    /// <summary>
    /// The geometry half of the 1.6 golden replay: at each recorded <c>forms</c> step, compare
    /// the windows the port made with the recording -- caption, shown state, client size and
    /// screen position, then every child's class, text, visibility and bounds.
    ///
    /// The outer form size, style and exstyle are not compared: they are the LCL/Lazarus frame
    /// chrome of the recording machine, while a WinForms frame is Windows' own. What a script
    /// can ask for -- the client area, the positions and the controls' rectangles -- is.
    /// </summary>
    [TestFixture]
    public class Menu16GoldenGeometryTests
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
        public void The_probe_windows_match_the_recording(string probe)
        {
            List<string> problems = new List<string>();

            GoldenReplay.Run(
                probe,
                null,
                delegate(GoldenStep step, Menu16 engine)
                {
                    CompareForms(probe, step.Element, engine, problems);
                });

            Assert.That(problems, Is.Empty, string.Join(Environment.NewLine, problems));
        }

        private static void CompareForms(
            string probe, JsonElement element, Menu16 engine, List<string> problems)
        {
            List<MenuForm> forms = engine.Forms.ToList();
            HashSet<MenuForm> used = new HashSet<MenuForm>();

            foreach (JsonElement recorded in element.GetProperty("forms").EnumerateArray())
            {
                string caption = recorded.GetProperty("caption").GetString();
                MenuForm form = forms.FirstOrDefault(
                    candidate => !used.Contains(candidate) && candidate.Text == caption);

                if (form == null)
                {
                    problems.Add(probe + ": no form with caption \"" + caption + "\"");
                    continue;
                }

                used.Add(form);
                CompareForm(probe, recorded, form, problems);
            }

            if (used.Count != forms.Count)
            {
                problems.Add(
                    probe + ": the recording has " + used.Count + " forms, the port has "
                    + forms.Count);
            }
        }

        private static void CompareForm(
            string probe, JsonElement recorded, MenuForm form, List<string> problems)
        {
            string where = probe + ": form \"" + form.Text + "\"";

            if (recorded.GetProperty("visible").GetBoolean() != form.Visible)
            {
                problems.Add(where + ": visible " + form.Visible + ", recorded "
                    + recorded.GetProperty("visible").GetBoolean());
            }

            JsonElement client = recorded.GetProperty("client");
            int width = client[0].GetInt32();
            int height = client[1].GetInt32();

            if (form.ClientSize.Width != width || form.ClientSize.Height != height)
            {
                problems.Add(where + ": client " + form.ClientSize.Width + "x"
                    + form.ClientSize.Height + ", recorded " + width + "x" + height);
            }

            if (form.Left != recorded.GetProperty("left").GetInt32()
                || form.Top != recorded.GetProperty("top").GetInt32())
            {
                problems.Add(where + ": at " + form.Left + "," + form.Top + ", recorded "
                    + recorded.GetProperty("left").GetInt32() + ","
                    + recorded.GetProperty("top").GetInt32());
            }

            if (recorded.TryGetProperty("children", out JsonElement children))
            {
                CompareChildren(where, children, form.Surface, problems);
            }
        }

        private static void CompareChildren(
            string where, JsonElement recorded, Control parent, List<string> problems)
        {
            List<Control> controls = parent.Controls.Cast<Control>().ToList();
            HashSet<Control> used = new HashSet<Control>();

            foreach (JsonElement child in recorded.EnumerateArray())
            {
                string expectedClass = child.GetProperty("class").GetString();
                string text = child.GetProperty("text").GetString();
                JsonElement rect = child.GetProperty("rect");

                Control control = controls.FirstOrDefault(
                    candidate => !used.Contains(candidate)
                        && MatchesClass(candidate, expectedClass)
                        && candidate.Text == text);

                if (control == null && text.Length > 0)
                {
                    control = controls.FirstOrDefault(
                        candidate => !used.Contains(candidate)
                            && MatchesClass(candidate, expectedClass));
                }

                if (control == null)
                {
                    problems.Add(where + ": no " + expectedClass + " \"" + text + "\"");
                    continue;
                }

                used.Add(control);

                Rectangle expected = Rectangle.FromLTRB(
                    rect[0].GetInt32(), rect[1].GetInt32(),
                    rect[0].GetInt32() + rect[2].GetInt32(),
                    rect[1].GetInt32() + rect[3].GetInt32());

                if (control.Bounds != expected)
                {
                    problems.Add(where + ": " + expectedClass + " \"" + text + "\" at "
                        + Describe(control.Bounds) + ", recorded " + Describe(expected));
                }

                if (child.GetProperty("visible").GetBoolean() != control.Visible)
                {
                    problems.Add(where + ": " + expectedClass + " \"" + text + "\" visible "
                        + control.Visible + ", recorded "
                        + child.GetProperty("visible").GetBoolean());
                }

                if (child.TryGetProperty("children", out JsonElement grandchildren))
                {
                    CompareChildren(where + " / " + text, grandchildren, control, problems);
                }
            }
        }

        private static bool MatchesClass(Control control, string recordedClass)
        {
            switch (recordedClass)
            {
                case "TBitBtnWithColor":
                    return control is MenuButton;

                case "TCheckBox":
                    return control is CheckBox;

                case "TRadioButton":
                    return control is RadioButton;

                case "TPanel":
                    return control is Panel;

                default:
                    return control.GetType().Name == recordedClass;
            }
        }

        private static string Describe(Rectangle rectangle)
        {
            return rectangle.Left + "," + rectangle.Top + " " + rectangle.Width + "x"
                + rectangle.Height;
        }
    }
}
