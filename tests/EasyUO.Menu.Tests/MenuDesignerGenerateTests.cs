// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Linq;
using EasyUO.Menu.Design;
using NUnit.Framework;

namespace EasyUO.Menu.Tests
{
    /// <summary>
    /// The designer's generator (a port of the Pascal <c>MenuDesignerGenerateTests</c>): the file
    /// layout, the lines of each component type and each 1.6 quirk the generator works around, the
    /// default tracking, and the check that a text survives tokenising.
    /// </summary>
    [TestFixture]
    public class MenuDesignerGenerateTests
    {
        private static readonly string[] Resets =
        {
            "menu font name Arial",
            "menu setdef fontsize 10",
            "menu setdef fontstyle 0",
            "menu font color Black",
            "menu font bgcolor BtnFace",
            "menu setdef alignment 0",
        };

        private MdDocument doc;
        private MdGenerator generator;
        private List<string> got;

        [SetUp]
        public void SetUp()
        {
            doc = new MdDocument();
            generator = new MdGenerator();
            got = new List<string>();
        }

        private void Lines(MdComponent form)
        {
            got.Clear();
            generator.Warnings.Clear();
            generator.FormLines(doc, form, got);
        }

        private void AssertDoesNotHave(string line)
        {
            Assert.That(got, Does.Not.Contain(line), "did not expect \"" + line + "\"");
        }

        private void AssertHas(string line)
        {
            Assert.That(got, Does.Contain(line), "expected \"" + line + "\"");
        }

        [Test]
        public void The_file_has_a_header_and_one_sub_per_form()
        {
            doc.AddForm("opts");
            List<string> lines = new List<string>();
            generator.FileLines(doc, lines);

            Assert.That(lines[0][0], Is.EqualTo(';'), "a comment first");

            int at = 0;
            while (lines[at][0] == ';')
            {
                at++;
            }

            Assert.That(lines[at], Is.EqualTo("menu reforge mode 1.6"));
            Assert.That(lines[at + 1], Is.EqualTo("gosub menu_form0"));
            Assert.That(lines[at + 2], Is.EqualTo("gosub menu_opts"));
            Assert.That(lines[at + 3], Is.EqualTo("set #MenuButton N/A"));
            Assert.That(lines[at + 4], Is.EqualTo("while #MenuButton = N/A"));
            Assert.That(lines[at + 5], Is.EqualTo("  wait 1"));
            Assert.That(lines[at + 6], Is.EqualTo("halt"), "halt, before any sub");
            Assert.That(lines[at + 7], Is.Empty);
            Assert.That(lines[at + 8], Is.EqualTo("sub menu_form0"));
            Assert.That(lines[at + 9].StartsWith("  menu ", StringComparison.Ordinal), Is.True,
                "sub bodies are indented");
            Assert.That(lines.IndexOf("sub menu_opts"), Is.GreaterThan(at + 8));
            Assert.That(lines[lines.Count - 1], Is.EqualTo("return"));

            foreach (string line in lines)
            {
                Assert.That(line, Is.EqualTo(line.TrimEnd()), "no trailing spaces: " + line);
            }
        }

        [Test]
        public void Form0_builds_itself_again()
        {
            Lines(doc.Form0);

            Assert.That(got, Is.EqualTo(new[]
            {
                "menu window title EUO Menu",
                "menu window size 305 180",
                "menu window color BtnFace",
                "menu setdef parent form0",
            }.Concat(Resets).Concat(new[] { "menu show 100 100" })));
        }

        [Test]
        public void A_hidden_form0_deletes_its_children_and_hides()
        {
            MdComponent form0 = doc.Form0;
            form0.Visible = false;
            form0.Left = 20;
            form0.Top = 30;
            doc.Add(MdType.Button, form0, 0, 0, "ok");
            doc.Add(MdType.Text, form0, 0, 0, "hi");

            Lines(form0);

            Assert.That(got[0], Is.EqualTo("menu delete ok"),
                "its children go first, so the sub can run again");
            Assert.That(got[1], Is.EqualTo("menu delete hi"));
            Assert.That(got[got.Count - 3], Is.EqualTo("menu setprop form0 left 20"));
            Assert.That(got[got.Count - 2], Is.EqualTo("menu setprop form0 top 30"));
            Assert.That(got[got.Count - 1], Is.EqualTo("menu hide"));
            AssertDoesNotHave("menu clear");
        }

        [Test]
        public void Form0_carries_its_transparency_and_colour()
        {
            doc.Form0.Transparency = 40;
            doc.Form0.Color = 255;

            Lines(doc.Form0);

            AssertHas("menu window transparent 40");
            AssertHas("menu window color Red");
        }

        [Test]
        public void A_form_is_deleted_then_created_and_sized()
        {
            MdComponent form = doc.AddForm("opts");
            form.Left = 400;
            form.Top = 200;
            form.Width = 200;
            form.Height = 110;
            form.Text = "Options";

            Lines(form);

            Assert.That(got, Is.EqualTo(new[]
            {
                "menu delete opts",
                "menu form opts 400 200 200 110 Options",
                "menu setprop opts width 200",
                "menu setprop opts height 110",
            }.Concat(Resets)), "a hidden form");
        }

        [Test]
        public void A_visible_form_shows_at_the_end()
        {
            MdComponent form = doc.AddForm("opts");
            form.Visible = true;
            form.Color = 65280;
            form.Text = string.Empty;

            Lines(form);

            Assert.That(got[1], Is.EqualTo("menu form opts 400 200 200 100"), "an empty title");
            AssertHas("menu setprop opts color 65280");
            Assert.That(got[got.Count - 1], Is.EqualTo("menu setprop opts visible #true"));
        }

        [Test]
        public void Panels_take_the_parent_back_after_their_children()
        {
            MdComponent panel = doc.Add(MdType.Panel, doc.Form0, 10, 10, "p");
            panel.Width = 180;
            panel.Height = 50;
            panel.Color = 255;
            doc.Add(MdType.Button, panel, 5, 5, "a");
            MdComponent inner = doc.Add(MdType.Panel, panel, 5, 30, "q");
            doc.Add(MdType.Button, inner, 0, 0, "b");
            doc.Add(MdType.Button, panel, 100, 5, "c");
            doc.Add(MdType.Button, doc.Form0, 10, 70, "d");

            Lines(doc.Form0);

            Assert.That(got.IndexOf("menu font bgcolor Red"),
                Is.LessThan(got.IndexOf("menu panel p 10 10 180 50")),
                "the panel takes the default colour");
            Assert.That(got.IndexOf("menu setdef parent p"),
                Is.GreaterThan(got.IndexOf("menu button a 5 5 80 25 a")),
                "a goes into p with no setdef parent");
            Assert.That(got.IndexOf("menu panel q 5 30 120 60"), Is.GreaterThan(0),
                "q, a panel in a panel");
            Assert.That(got.IndexOf("menu setdef parent p"),
                Is.LessThan(got.IndexOf("menu button c 100 5 80 25 c")), "back to p after q");
            Assert.That(got.IndexOf("menu setdef parent p"),
                Is.GreaterThan(got.IndexOf("menu button b 0 0 80 25 b")));
            Assert.That(got.LastIndexOf("menu setdef parent form0"),
                Is.LessThan(got.IndexOf("menu button d 10 70 80 25 d")), "back to form0 for d");
            Assert.That(got.LastIndexOf("menu font bgcolor BtnFace"),
                Is.LessThan(got.IndexOf("menu button a 5 5 80 25 a")),
                "the button after the red panel gets the default colour back");
            AssertDoesNotHave("menu pushdef");
            AssertDoesNotHave("menu popdef");
        }

        [Test]
        public void A_text_writes_a_line_break_as_a_dollar()
        {
            MdComponent text = doc.Add(MdType.Text, doc.Form0, 10, 20, "t");
            text.Text = "Two\r\nlines";

            Lines(doc.Form0);

            AssertHas("menu text t 10 20 Two$lines");
            Assert.That(generator.Warnings, Is.Empty);
        }

        [Test]
        public void A_right_aligned_text_is_placed_after_1_6_fitted_it()
        {
            MdComponent text = doc.Add(MdType.Text, doc.Form0, 50, 20, "t");
            text.Alignment = 1;

            Lines(doc.Form0);

            Assert.That(got.IndexOf("menu setdef alignment 1"),
                Is.LessThan(got.IndexOf("menu text t 50 20 t")));
            Assert.That(got.IndexOf("menu text t 50 20 t") + 1,
                Is.EqualTo(got.IndexOf("menu setprop t left 50")));
        }

        [Test]
        public void An_auto_size_is_only_written_when_it_is_fixed()
        {
            MdComponent text = doc.Add(MdType.Text, doc.Form0, 0, 0, "t");

            Lines(doc.Form0);
            AssertDoesNotHave("menu setprop t width 40");

            text.FixedW = true;
            text.Width = 90;
            text.FixedH = true;
            text.Height = 30;
            Lines(doc.Form0);

            AssertHas("menu setprop t width 90");
            AssertHas("menu setprop t height 30");
        }

        [Test]
        public void A_literal_dollar_in_a_text_goes_through_setprop()
        {
            MdComponent text = doc.Add(MdType.Text, doc.Form0, 5, 5, "t");
            text.Text = "Cost $5";

            Lines(doc.Form0);

            Assert.That(got.IndexOf("menu text t 5 5") + 1,
                Is.EqualTo(got.IndexOf("menu setprop t text Cost $5")),
                "created empty, given its text with setprop");
            Assert.That(generator.Warnings, Is.Empty);

            text.Text = "$5\r\neach";
            Lines(doc.Form0);

            Assert.That(generator.Warnings.Count, Is.EqualTo(1),
                "a $ and a line break cannot both be written");
        }

        [Test]
        public void A_button_s_dollar_is_literal()
        {
            MdComponent button = doc.Add(MdType.Button, doc.Form0, 10, 20, "ok");
            button.Text = "Cost $5";

            Lines(doc.Form0);

            AssertHas("menu button ok 10 20 80 25 Cost $5");
            Assert.That(generator.Warnings, Is.Empty);
        }

        [Test]
        public void An_edit_has_no_height_unless_it_is_fixed()
        {
            MdComponent edit = doc.Add(MdType.Edit, doc.Form0, 10, 20, "e");
            edit.Text = "250";

            Lines(doc.Form0);
            AssertHas("menu edit e 10 20 100 250");
            Assert.That(got.Any(line => line.StartsWith("menu setprop e height", StringComparison.Ordinal)),
                Is.False);

            edit.FixedH = true;
            edit.Height = 40;
            Lines(doc.Form0);
            AssertHas("menu setprop e height 40");
        }

        [Test]
        public void A_memo_writes_line_breaks_as_dollars()
        {
            MdComponent memo = doc.Add(MdType.Memo, doc.Form0, 0, 0, "m");
            memo.Text = "a\r\nb";

            Lines(doc.Form0);

            AssertHas("menu memo m 0 0 150 60 a$b");
        }

        [Test]
        public void A_check_box_s_alignment_is_inverted()
        {
            MdComponent check = doc.Add(MdType.Check, doc.Form0, 10, 10, "loot");
            check.Checked = true;
            check.Alignment = 1;
            check.Text = "Loot corpses";

            Lines(doc.Form0);

            Assert.That(got.IndexOf("menu setdef alignment 1"),
                Is.LessThan(got.IndexOf("menu check loot 10 10 100 20 #true Loot corpses")),
                "text on the left: 1.6 wants default alignment 1");
        }

        [Test]
        public void A_radio_writes_its_check()
        {
            MdComponent first = doc.Add(MdType.Radio, doc.Form0, 5, 5, "fast");
            doc.Add(MdType.Radio, doc.Form0, 5, 25, "safe");
            doc.SetChecked(first, true);

            Lines(doc.Form0);

            AssertHas("menu radio fast 5 5 100 20 #true fast");
            AssertHas("menu radio safe 5 25 100 20 #false safe");
        }

        [Test]
        public void A_combo_writes_its_items_and_selection()
        {
            MdComponent combo = doc.Add(MdType.Combo, doc.Form0, 10, 60, "bag");
            combo.Width = 150;
            combo.Items.Add("Backpack");
            combo.Items.Add("Bank box");
            combo.Selected = 2;

            Lines(doc.Form0);

            int create = got.IndexOf("menu combo create bag 10 60 150");
            Assert.That(create, Is.GreaterThanOrEqualTo(0));
            Assert.That(got[create + 1], Is.EqualTo("menu combo add bag Backpack"));
            AssertHas("menu combo add bag Bank box");
            Assert.That(got.IndexOf("menu combo add bag Bank box") + 1,
                Is.EqualTo(got.IndexOf("menu combo select bag 2")),
                "select takes the 1-based index (1.6 stores i-1)");

            combo.Selected = 0;
            Lines(doc.Form0);
            Assert.That(got.Any(line => line.Contains("select", StringComparison.Ordinal)), Is.False);
        }

        [Test]
        public void A_list_writes_its_items_and_selection()
        {
            MdComponent list = doc.Add(MdType.List, doc.Form0, 0, 0, "l");
            list.Items.Add("one");
            list.Selected = 1;

            Lines(doc.Form0);

            AssertHas("menu list create l 0 0 100 80");
            AssertHas("menu list add l one");
            AssertHas("menu list select l 1");
        }

        [Test]
        public void An_image_draws_then_stretches()
        {
            MdComponent image = doc.Add(MdType.Image, doc.Form0, 10, 10, "img");
            image.BitmapW = 40;
            image.BitmapH = 20;
            image.AddOp(new MdDrawOp
            {
                Kind = MdDrawKind.Rectangle,
                X1 = 2, Y1 = 3, X2 = 30, Y2 = 15,
                Color = 255, Fill = true, PenWidth = 2,
            });
            image.AddOp(new MdDrawOp
            {
                Kind = MdDrawKind.Line,
                X1 = 2, Y1 = 3, X2 = 30, Y2 = 15,
                Color = -16777201, PenWidth = 2,
            });
            image.AddOp(new MdDrawOp
            {
                Kind = MdDrawKind.Pix,
                X1 = 2, Y1 = 3, Color = -16777201,
            });
            image.Stretch = true;
            image.Width = 80;
            image.Height = 40;

            Lines(doc.Form0);

            AssertHas("menu image create img 10 10 40 20");
            AssertHas("menu image rectangle img 2 3 30 15 Red 1 2");
            AssertHas("menu image line img 2 3 30 15 BtnFace 2");
            AssertHas("menu image pix img 2 3 BtnFace");
            Assert.That(got.IndexOf("menu image pix img 2 3 BtnFace") + 1,
                Is.EqualTo(got.IndexOf("menu image pos img 10 10 80 40")),
                "stretched after drawing");

            image.AddOp(new MdDrawOp
            {
                Kind = MdDrawKind.Ellipse,
                X1 = 2, Y1 = 3, X2 = -1, Y2 = 15, Color = 255,
            });
            Lines(doc.Form0);

            Assert.That(generator.Warnings.Count, Is.EqualTo(1),
                "a negative corner draws nothing in 1.6");
        }

        [Test]
        public void An_image_file_must_be_one_word()
        {
            MdComponent image = doc.Add(MdType.Image, doc.Form0, 0, 0, "img");
            image.AddOp(new MdDrawOp
            {
                Kind = MdDrawKind.File,
                FileName = @"C:\pics\logo.bmp",
            });
            image.AddOp(new MdDrawOp
            {
                Kind = MdDrawKind.File,
                FileName = @"C:\my pics\logo.bmp",
            });

            Lines(doc.Form0);

            AssertHas(@"menu image file img 0 0 C:\pics\logo.bmp");
            Assert.That(got.Any(line => line.Contains("my pics", StringComparison.Ordinal)), Is.False,
                "the name with a space is left out");
            Assert.That(generator.Warnings.Count, Is.EqualTo(1));
        }

        [Test]
        public void A_shape_writes_its_parameters()
        {
            MdComponent shape = doc.Add(MdType.Shape, doc.Form0, 10, 10, "s");
            shape.ShapeStyle = 2;
            shape.LineOn = true;
            shape.LineWidth = 3;
            shape.LineColor = -16777201;
            shape.FillOn = true;
            shape.FillColor = 255;

            Lines(doc.Form0);
            AssertHas("menu shape s 10 10 50 50 2 0 3 BtnFace 7 Red");

            shape.LineOn = false;
            shape.FillOn = false;
            Lines(doc.Form0);
            AssertHas("menu shape s 10 10 50 50 2 1 3 BtnFace 0 Red");
        }

        [Test]
        public void Defaults_are_written_only_when_they_change()
        {
            doc.Add(MdType.Button, doc.Form0, 0, 0, "a");
            MdComponent button = doc.Add(MdType.Button, doc.Form0, 0, 30, "b");
            button.FontStyle = 1;
            button.FontSize = 12;
            doc.Add(MdType.Button, doc.Form0, 0, 60, "c");

            Lines(doc.Form0);

            Assert.That(got.IndexOf("menu font name Arial"),
                Is.EqualTo(got.LastIndexOf("menu font name Arial")), "the font name is set once");
            Assert.That(got.IndexOf("menu setdef fontstyle 1"),
                Is.LessThan(got.IndexOf("menu button b 0 30 80 25 b")));
            Assert.That(got.IndexOf("menu setdef fontsize 12"),
                Is.LessThan(got.IndexOf("menu button b 0 30 80 25 b")));
            Assert.That(got.LastIndexOf("menu setdef fontstyle 0"),
                Is.GreaterThan(got.IndexOf("menu button b 0 30 80 25 b")), "back to plain for c");
            Assert.That(got.LastIndexOf("menu setdef fontsize 10"),
                Is.LessThan(got.IndexOf("menu button c 0 60 80 25 c")));
            Assert.That(got.IndexOf(Resets[5]) + 1, Is.EqualTo(got.IndexOf("menu button a 0 0 80 25 a")),
                "a needs no setdef of its own");
        }

        [Test]
        public void A_multi_word_font_name_survives_tokenising()
        {
            MdComponent button = doc.Add(MdType.Button, doc.Form0, 0, 0, "a");
            button.FontName = "Courier New";

            Lines(doc.Form0);

            AssertHas("menu font name Courier New");
        }

        [Test]
        public void Tooltip_enabled_and_visible_go_through_setprop()
        {
            MdComponent button = doc.Add(MdType.Button, doc.Form0, 0, 0, "ok");
            button.Tooltip = "Save and close";
            button.Enabled = false;
            button.Visible = false;

            Lines(doc.Form0);

            AssertHas("menu setprop ok tooltip Save and close");
            AssertHas("menu setprop ok enabled #false");
            AssertHas("menu setprop ok visible #false");
        }

        [Test]
        public void The_canvas_leaves_out_showing_and_hiding()
        {
            MdComponent button = doc.Add(MdType.Button, doc.Form0, 0, 0, "ok");
            button.Visible = false;

            got.Clear();
            generator.FormLines(doc, doc.Form0, got, true);
            AssertDoesNotHave("menu show 100 100");
            AssertDoesNotHave("menu setprop ok visible #false");

            MdComponent form = doc.AddForm("opts");
            form.Visible = true;

            got.Clear();
            generator.FormLines(doc, form, got, true);
            AssertDoesNotHave("menu setprop opts visible #true");
        }

        [Test]
        public void TextOnLine_matches_what_the_interpreter_will_take()
        {
            Assert.That(MdGenerator.TextOnLine("Hello world", false, out _, out _), Is.True);
            Assert.That(MdGenerator.TextOnLine("Hello, world", false, out _, out _), Is.True,
                "a comma inside a word");
            Assert.That(MdGenerator.TextOnLine("Hello ,", false, out _, out _), Is.True,
                "a last comma");
            Assert.That(MdGenerator.TextOnLine("50% done", false, out _, out _), Is.True, "50%");
            Assert.That(MdGenerator.TextOnLine("% done", false, out _, out _), Is.True, "a lone %");

            Assert.That(MdGenerator.TextOnLine("a  b", false, out _, out string shown), Is.False,
                "two spaces");
            Assert.That(shown, Is.EqualTo("a b"));
            Assert.That(MdGenerator.TextOnLine(" a", false, out _, out _), Is.False, "a leading space");
            Assert.That(MdGenerator.TextOnLine("Hi %name", false, out _, out _), Is.False, "a variable");
            Assert.That(MdGenerator.TextOnLine("Gold: #gold", false, out _, out _), Is.False,
                "a system variable");

            Assert.That(MdGenerator.TextOnLine("a ;b c", false, out _, out shown), Is.False, "a comment");
            Assert.That(shown, Is.EqualTo("a"));
            Assert.That(MdGenerator.TextOnLine("a . b", false, out _, out shown), Is.False, "a lone dot glues");
            Assert.That(shown, Is.EqualTo("ab"));
            Assert.That(MdGenerator.TextOnLine("a , b", false, out _, out _), Is.False, "a lone comma glues");
            Assert.That(MdGenerator.TextOnLine("a\tb", false, out _, out _), Is.False, "a tab");

            Assert.That(MdGenerator.TextOnLine("a\r\nb", true, out string written, out shown), Is.True,
                "a line break as $");
            Assert.That(written, Is.EqualTo("a$b"));
            Assert.That(MdGenerator.TextOnLine("$5", true, out _, out _), Is.False, "a $ that should stay");
            Assert.That(MdGenerator.TextOnLine("a\r\nb", false, out written, out _), Is.False,
                "a line break where $ is literal");
            Assert.That(written, Is.EqualTo("a b"));
            Assert.That(MdGenerator.TextOnLine(string.Empty, false, out _, out _), Is.True, "an empty text");
        }

        [Test]
        public void An_unwritable_text_is_warned_and_made_safe()
        {
            MdComponent button = doc.Add(MdType.Button, doc.Form0, 0, 0, "ok");
            button.Text = ". Hi %name ;)";

            Lines(doc.Form0);

            AssertHas("menu button ok 0 0 80 25 Hi");
            Assert.That(generator.Warnings.Count, Is.EqualTo(1));
            Assert.That(generator.Warnings[0].Component, Is.SameAs(button));
            Assert.That(generator.Warnings[0].ToString(), Does.StartWith("ok: text:"));
            Assert.That(MdGenerator.SafeText("a  , b"), Is.EqualTo("a b"));
        }

        [Test]
        public void Colours_use_the_names_both_1_6_and_reforged_know()
        {
            Assert.That(MdGenerator.ColorWord(-16777201), Is.EqualTo("BtnFace"));
            Assert.That(MdGenerator.ColorWord(-16777211), Is.EqualTo("Window"));
            Assert.That(MdGenerator.ColorWord(-16777186), Is.EqualTo("MenuBar"),
                "the last system colour Delphi 7 has");
            Assert.That(MdGenerator.ColorWord(255), Is.EqualTo("Red"));
            Assert.That(MdGenerator.ColorWord(0), Is.EqualTo("Black"));
            Assert.That(MdGenerator.ColorWord(12632256), Is.EqualTo("Silver"));
            Assert.That(MdGenerator.ColorWord(12639424), Is.EqualTo("MoneyGreen"));
            Assert.That(MdGenerator.ColorWord(12345), Is.EqualTo("12345"), "a colour with no name");
            Assert.That(MdGenerator.ColorWord(-16777185), Is.EqualTo("-16777185"),
                "a system colour past Delphi 7's");
        }

        [Test]
        public void Default_colours_use_names_and_setdef_only_for_unnamed_system_colours()
        {
            MdComponent button = doc.Add(MdType.Button, doc.Form0, 0, 0, "a");
            button.FontColor = 255;
            button.Color = 65535;

            button = doc.Add(MdType.Button, doc.Form0, 0, 30, "b");
            button.FontColor = 255;
            button.Color = 12345;

            button = doc.Add(MdType.Button, doc.Form0, 0, 60, "c");
            button.FontColor = 255;
            button.Color = -16777185;

            Lines(doc.Form0);

            Assert.That(got.IndexOf("menu font color Red"),
                Is.LessThan(got.IndexOf("menu button a 0 0 80 25 a")));
            Assert.That(got.IndexOf("menu font bgcolor Yellow"),
                Is.LessThan(got.IndexOf("menu button a 0 0 80 25 a")));
            Assert.That(got.IndexOf("menu font bgcolor 12345"),
                Is.LessThan(got.IndexOf("menu button b 0 30 80 25 b")), "a number where there is no name");
            Assert.That(got.IndexOf("menu font bgcolor 12345"),
                Is.GreaterThan(got.IndexOf("menu button a 0 0 80 25 a")));
            Assert.That(got.IndexOf("menu setdef color -16777185"),
                Is.LessThan(got.IndexOf("menu button c 0 60 80 25 c")),
                "setdef for a system colour without a name");
            Assert.That(got.Any(line => line.StartsWith("menu setdef fontcolor", StringComparison.Ordinal)),
                Is.False);
        }
    }
}
