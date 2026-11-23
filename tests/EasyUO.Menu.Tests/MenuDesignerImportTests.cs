// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System.Collections.Generic;
using System.Text;
using EasyUO.Common.Graphics;
using EasyUO.Menu.Design;
using NUnit.Framework;

namespace EasyUO.Menu.Tests
{
    /// <summary>
    /// The designer's importer (a port of the Pascal <c>MenuDesignerImportTests</c>): every
    /// sub-command it reads, 1.6's default and parent state machine as <see cref="Menu16"/>
    /// replays it, what it ignores, and the report of the lines it leaves out, with their line
    /// numbers. These tests make real hidden windows, like the 1.6 golden tests.
    /// </summary>
    [TestFixture]
    public class MenuDesignerImportTests
    {
        private static readonly string[] KindNames =
        {
            "logic15", "variable", "runtime", "removed", "unknown", "noeffect", "duplicate",
            "form0deleted", "noparent", "badparent", "badname",
        };

        private MdDocument doc;
        private MdImporter importer;

        [SetUp]
        public void SetUp()
        {
            doc = new MdDocument();
            importer = new MdImporter();
        }

        [TearDown]
        public void TearDown()
        {
            importer.Dispose();
        }

        private void Load(params string[] script)
        {
            importer.Dispose();
            importer = new MdImporter();
            importer.Import(script, doc);
        }

        private MdComponent C(string name)
        {
            MdComponent found = doc.FindName(name);
            Assert.That(found, Is.Not.Null, "\"" + name + "\" was loaded");
            return found;
        }

        /// <summary>The report's kinds and line numbers, e.g. <c>variable@3 runtime@4</c>.</summary>
        private string Kinds()
        {
            StringBuilder result = new StringBuilder();

            for (int i = 0; i < importer.Report.Count; i++)
            {
                MdReportEntry entry = importer.Report[i];
                result.Append(KindNames[(int)entry.Kind]).Append('@').Append(entry.LineNo).Append(' ');
            }

            return result.ToString().Trim();
        }

        private int EntryLine(MdReportKind kind)
        {
            for (int i = 0; i < importer.Report.Count; i++)
            {
                if (importer.Report[i].Kind == kind)
                {
                    return importer.Report[i].LineNo;
                }
            }

            return -1;
        }

        [Test]
        public void Only_menu_lines_are_read()
        {
            Load(
                "menu reforge mode 1.6", "set %x 5", "gosub build", "display ok hello", "halt",
                "sub build", "  menu button ok 10 20 80 25 OK", "  if %x > 3", "    menu text t 5 5 Hi",
                "return");

            Assert.That(Kinds(), Is.Empty, "nothing reported");
            Assert.That(doc.Form0.ChildCount, Is.EqualTo(2));
            Assert.That(C("ok").Text, Is.EqualTo("OK"));
            Assert.That(C("t").Text, Is.EqualTo("Hi"));
        }

        [Test]
        public void File_order_not_control_flow()
        {
            Load(
                "menu reforge mode 1.6", "for %i 1 3", "{", "  menu button b 0 0 50 20 B", "}",
                "goto skip", "menu text after 0 30 After", "skip:");

            Assert.That(Kinds(), Is.Empty, "read once, nothing duplicated");
            Assert.That(doc.FindName("after"), Is.Not.Null);
            Assert.That(doc.Form0.ChildCount, Is.EqualTo(2));
        }

        [Test]
        public void Form0_window()
        {
            Load(
                "menu reforge mode 1.6", "menu window title Loot settings", "menu window size 260 120",
                "menu window color red", "menu window transparent 40");

            Assert.That(doc.Form0.Text, Is.EqualTo("Loot settings"));
            Assert.That(doc.Form0.Width, Is.EqualTo(260));
            Assert.That(doc.Form0.Height, Is.EqualTo(120));
            Assert.That(doc.Form0.Color, Is.EqualTo(255));
            Assert.That(doc.Form0.Transparency, Is.EqualTo(40));
            Assert.That(doc.Form0.Visible, Is.False, "never shown");
        }

        [Test]
        public void Show_hide()
        {
            Load("menu reforge mode 1.6", "menu show 300 250");

            Assert.That(doc.Form0.Visible, Is.True);
            Assert.That(doc.Form0.Left, Is.EqualTo(300));
            Assert.That(doc.Form0.Top, Is.EqualTo(250));

            Load("menu reforge mode 1.6", "menu show", "menu hide");

            Assert.That(doc.Form0.Visible, Is.False);
            Assert.That(doc.Form0.Left, Is.EqualTo(100), "the start position");
        }

        [Test]
        public void Forms_and_visibility()
        {
            Load(
                "menu form opts 400 200 200 100 Options", "menu button ok 10 10 80 25 OK",
                "menu setprop opts visible #true", "menu form pop 0 0 100 50 Pop");

            Assert.That(doc.FormCount, Is.EqualTo(3));

            MdComponent form = doc.Form(1);
            Assert.That(form.Name, Is.EqualTo("opts"));
            Assert.That(form.Text, Is.EqualTo("Options"));
            Assert.That(form.Visible, Is.True);
            Assert.That(form.Width, Is.GreaterThan(200), "1.6 makes the client area larger than asked");
            Assert.That(C("ok").Parent, Is.SameAs(form));
            Assert.That(doc.Form(2).Visible, Is.False);
            Assert.That(doc.Form(2).Name, Is.EqualTo("pop"), "the order they were made");
        }

        [Test]
        public void Default_parent()
        {
            Load(
                "menu form f 0 0 200 200", "menu panel p 10 10 100 100", "menu button a 0 0 10 10 A",
                "menu setdef parent f", "menu button b 0 0 10 10 B", "menu setdef parent form0",
                "menu button c 0 0 10 10 C", "menu setdef parent p", "menu button d 0 0 10 10 D");

            Assert.That(Kinds(), Is.Empty, "nothing reported");
            Assert.That(C("a").Parent.Name, Is.EqualTo("p"));
            Assert.That(C("b").Parent.Name, Is.EqualTo("f"));
            Assert.That(C("c").Parent.Name, Is.EqualTo("form0"));
            Assert.That(C("d").Parent.Name, Is.EqualTo("p"));
            Assert.That(C("p").Child(0).Name, Is.EqualTo("a"), "z-order kept");
            Assert.That(C("p").Child(1).Name, Is.EqualTo("d"));
        }

        /// <summary>As 1.6 does it: popdef takes the first copy pushed.</summary>
        [Test]
        public void Push_pop_first_in_first_out()
        {
            Load(
                "menu form f 0 0 200 200", "menu setdef fontsize 11", "menu pushdef",
                "menu setdef fontsize 12", "menu pushdef", "menu setdef fontsize 13", "menu popdef",
                "menu button a 0 0 10 10 A", "menu popdef", "menu button b 0 0 10 10 B");

            Assert.That(C("a").FontSize, Is.EqualTo(11));
            Assert.That(C("b").FontSize, Is.EqualTo(12));
        }

        [Test]
        public void Push_drops_alignment()
        {
            Load(
                "menu form f 0 0 200 200", "menu setdef alignment 2", "menu pushdef", "menu popdef",
                "menu text t 0 0 T", "menu setdef alignment 2", "menu text u 0 20 U");

            Assert.That(C("t").Alignment, Is.EqualTo(0), "lost by pushdef");
            Assert.That(C("u").Alignment, Is.EqualTo(2));
        }

        [Test]
        public void Clear_keeps_form0()
        {
            Load(
                "menu form f 0 0 200 200", "menu button a 0 0 10 10 A", "menu text t 0 0 T",
                "menu clear", "menu button b 0 0 10 10 B");

            Assert.That(doc.FormCount, Is.EqualTo(1));
            Assert.That(doc.FindName("a"), Is.Null);
            Assert.That(C("b").Parent.Name, Is.EqualTo("form0"), "after clear: form0");
        }

        [Test]
        public void Delete_frees_the_name()
        {
            Load(
                "menu reforge mode 1.6", "menu panel p 0 0 100 100", "menu button a 0 0 10 10 A",
                "menu setdef parent form0", "menu button b 0 0 10 10 B", "menu delete p",
                "menu button a 50 50 10 10 Again");

            Assert.That(doc.FindName("p"), Is.Null);
            Assert.That(C("a").Text, Is.EqualTo("Again"), "the name is free again");
            Assert.That(C("a").Parent.Name, Is.EqualTo("form0"));
            Assert.That(Kinds(), Is.Empty);
        }

        [Test]
        public void Text_and_fixed_size()
        {
            Load(
                "menu reforge mode 1.6", "menu text t 5 5 Two$lines", "menu text f 5 40 Fixed",
                "menu setprop f width 90", "menu text g 5 60 G", "menu setprop g width 90",
                "menu setprop g text Refitted");

            Assert.That(C("t").Text, Is.EqualTo("Two\r\nlines"));
            Assert.That(C("t").FixedW, Is.False);
            Assert.That(C("f").FixedW, Is.True);
            Assert.That(C("f").Width, Is.EqualTo(90));
            Assert.That(C("g").FixedW, Is.False, "a text change fits it again");
        }

        [Test]
        public void Right_aligned_text()
        {
            Load("menu reforge mode 1.6", "menu font align right", "menu text t 200 5 Right");

            MdComponent text = C("t");
            Assert.That(text.Alignment, Is.EqualTo(1));
            Assert.That(text.Left + text.Width, Is.EqualTo(200), "200 is its right edge");
        }

        [Test]
        public void Check_and_radio_alignment()
        {
            Load(
                "menu reforge mode 1.6", "menu check c1 0 0 80 20 0 A", "menu radio r1 0 20 80 20 0 B",
                "menu font align right", "menu check c2 0 40 80 20 0 C",
                "menu radio r2 0 60 80 20 0 D");

            Assert.That(C("c1").Alignment, Is.EqualTo(0), "text on the right");
            Assert.That(C("r1").Alignment, Is.EqualTo(0));
            Assert.That(C("c2").Alignment, Is.EqualTo(1), "text on the left");
            Assert.That(C("r2").Alignment, Is.EqualTo(1));
        }

        [Test]
        public void Radio_groups()
        {
            Load(
                "menu reforge mode 1.6", "menu radio a 0 0 80 20 1 A", "menu radio b 0 20 80 20 1 B",
                "menu panel p 0 50 100 50", "menu radio c 0 0 80 20 1 C");

            Assert.That(C("a").Checked, Is.False, "b unchecked a");
            Assert.That(C("b").Checked, Is.True);
            Assert.That(C("c").Checked, Is.True, "another parent");
        }

        [Test]
        public void Combo_and_list()
        {
            Load(
                "menu reforge mode 1.6", "menu combo create bag 0 0 100",
                "menu combo add bag Backpack", "menu combo add bag Bank box",
                "menu combo select bag 2", "menu list create l 0 30 100 50",
                "menu list add l one", "menu list add l two", "menu list select l 1",
                "menu list clear l", "menu list add l three");

            Assert.That(C("bag").Items.Count, Is.EqualTo(2));
            Assert.That(C("bag").Items[1], Is.EqualTo("Bank box"));
            Assert.That(C("bag").Selected, Is.EqualTo(2));
            Assert.That(C("l").Items.Count, Is.EqualTo(1));
            Assert.That(C("l").Items[0], Is.EqualTo("three"));
            Assert.That(C("l").Selected, Is.EqualTo(0), "clear dropped the selection");
        }

        [Test]
        public void Set_changes_state()
        {
            Load(
                "menu reforge mode 1.6", "menu edit e 0 0 100 old", "menu set e new value",
                "menu check k 0 30 50 20 0 K", "menu set k 1", "menu button b 0 60 50 20 B",
                "menu set b Pressed");

            Assert.That(C("e").Text, Is.EqualTo("new value"));
            Assert.That(C("k").Checked, Is.True);
            Assert.That(C("b").Text, Is.EqualTo("Pressed"));
        }

        [Test]
        public void Shape_squeezed()
        {
            Load("menu reforge mode 1.6", "menu shape s 0 0 60 30 1 0 2 red 7 blue");

            MdComponent shape = C("s");
            Assert.That(shape.TypeId, Is.EqualTo(MdType.Shape));
            Assert.That(shape.Left, Is.EqualTo(15), "1.6 centres the square");
            Assert.That(shape.Width, Is.EqualTo(30));
            Assert.That(shape.BitmapW, Is.EqualTo(30));
            Assert.That(shape.ShapeStyle, Is.EqualTo(1));
            Assert.That(shape.LineOn, Is.True);
            Assert.That(shape.LineWidth, Is.EqualTo(2));
            Assert.That(shape.LineColor, Is.EqualTo(255));
            Assert.That(shape.FillOn, Is.True);
            Assert.That(shape.FillColor, Is.EqualTo(16711680));
        }

        [Test]
        public void Image_drawing_and_stretch()
        {
            Load(
                "menu reforge mode 1.6", "menu image create img 5 5 40 20",
                "menu image rectangle img 0 0 40 20 red 1", "menu image line img 0 0 39 19 blue 3",
                "menu image line img 0 0 -5 19 blue 3", "menu image pix img 1 1 btnface",
                "menu image pos img 10 10 80 40");

            MdComponent image = C("img");
            Assert.That(image.TypeId, Is.EqualTo(MdType.Image));
            Assert.That(image.Ops.Count, Is.EqualTo(3));
            Assert.That(image.Ops[0].Kind, Is.EqualTo(MdDrawKind.Rectangle));
            Assert.That(image.Ops[0].Fill, Is.True);
            Assert.That(image.Ops[0].X2, Is.EqualTo(40));
            Assert.That(image.Ops[1].PenWidth, Is.EqualTo(3));
            Assert.That(image.Ops[2].Color, Is.EqualTo(VclColor.ColorToVcl(VclColor.FromSystemIndex(15))));
            Assert.That(image.Stretch, Is.True);
            Assert.That(image.Width, Is.EqualTo(80));
            Assert.That(image.BitmapW, Is.EqualTo(40));
            Assert.That(image.Left, Is.EqualTo(10));
            Assert.That(EntryLine(MdReportKind.NoEffect), Is.EqualTo(5), "the negative corner draws nothing");
        }

        [Test]
        public void Constants_are_substituted()
        {
            Load(
                "menu form f 0 0 100 100", "menu check c 0 0 50 20 #true Yes",
                "menu setprop f visible #true", "menu button b 0 30 50 20 a , #spc , b");

            Assert.That(Kinds(), Is.Empty);
            Assert.That(C("c").Checked, Is.True);
            Assert.That(doc.Form(1).Visible, Is.True);
            Assert.That(C("b").Text, Is.EqualTo("a b"));
        }

        [Test]
        public void Font_defaults()
        {
            Load(
                "menu reforge mode 1.6", "menu font name Courier New", "menu font size 12",
                "menu font style bi", "menu font color red", "menu font bgcolor blue",
                "menu button b 0 0 50 20 B");

            MdComponent button = C("b");
            Assert.That(button.FontName, Is.EqualTo("Courier New"));
            Assert.That(button.FontSize, Is.EqualTo(12));
            Assert.That(button.FontStyle, Is.EqualTo(3));
            Assert.That(button.FontColor, Is.EqualTo(255));
            Assert.That(button.Color, Is.EqualTo(16711680));
        }

        [Test]
        public void Reported_lines()
        {
            Load(
                "menu reforge mode 1.6",      // 1
                "menu text t 0 0 %name",      // 2 variable
                "menu get t",                 // 3 runtime
                "menu getprop t text",        // 4 runtime
                "menu activate t",            // 5 runtime
                "menu hideeuo",               // 6 removed
                "menu font transparent",      // 7 removed
                "menu image pixline img 0 0 1",   // 8 removed
                "menu frobnicate",            // 9 unknown
                "menu delete form0",          // 10
                "; menu get t",               // a comment
                "menu button ok 0 0 50 20 OK");   // 12

            Assert.That(
                Kinds(),
                Is.EqualTo(
                    "variable@2 runtime@3 runtime@4 runtime@5 removed@6 removed@7 removed@8 "
                    + "unknown@9 form0deleted@10"));
            Assert.That(C("ok").Parent.IsForm0, Is.True, "form0 is kept");
            Assert.That(doc.FindName("t"), Is.Null, "the variable line is not loaded");
        }

        [Test]
        public void Continuation_line_numbers()
        {
            Load(
                "menu reforge mode 1.6",       // 1
                "menu text a 0 0 one",         // 2
                "+ two",                       // 3
                "menu text b 0 20 %x",         // 4
                "+ more");                     // 5

            Assert.That(Kinds(), Is.EqualTo("variable@4"));
            Assert.That(C("a").Text, Is.EqualTo("one two"));
        }

        [Test]
        public void Duplicate_name()
        {
            Load(
                "menu reforge mode 1.6", "menu button ok 0 0 50 20 First",
                "menu button ok 0 30 50 20 Second");

            Assert.That(Kinds(), Is.EqualTo("duplicate@3"));
            Assert.That(C("ok").Text, Is.EqualTo("First"), "the first one is the one that works");
        }

        [Test]
        public void Duplicate_form_swallows_what_follows()
        {
            Load(
                "menu form f 0 0 100 100", "menu form f 0 0 100 100", "menu button b 0 0 50 20 B");

            Assert.That(Kinds(), Is.EqualTo("duplicate@2 noparent@3"));
            Assert.That(doc.FormCount, Is.EqualTo(2));
        }

        [Test]
        public void Line_that_does_nothing()
        {
            Load("menu reforge mode 1.6", "menu button b 0 0 -5 20 B", "menu text t x 0 T");

            Assert.That(Kinds(), Is.EqualTo("noeffect@2 noeffect@3"));
        }

        [Test]
        public void Logic15_warning()
        {
            Load("menu text t 0 0 Old", "menu button b 0 20 50 20 OK");

            Assert.That(Kinds(), Is.EqualTo("logic15@0"));
            Assert.That(C("t").Text, Is.EqualTo("Old"), "still read");

            Load("menu reforge mode 1.6", "menu text t 0 0 New");
            Assert.That(Kinds(), Is.Empty);

            Load("menu form f 0 0 10 10");
            Assert.That(Kinds(), Is.Empty, "a 1.6-only sub-command chooses 1.6");
        }

        [Test]
        public void A_generated_script_comes_back_the_same()
        {
            MdDocument source = new MdDocument();
            MdComponent form0 = source.Form0;
            form0.Text = "Loot";
            form0.Transparency = 20;

            MdComponent panel = source.Add(MdType.Panel, form0, 8, 8, "box");
            panel.Width = 180;
            panel.Height = 80;
            panel.Color = 255;

            MdComponent text = source.Add(MdType.Text, panel, 4, 4, "label");
            text.Text = "Two\r\nlines";
            text.Alignment = 1;
            text.Left = 120;
            text.FixedW = true;
            text.Width = 100;
            text.FixedH = true;
            text.Height = 30;

            MdComponent check = source.Add(MdType.Check, panel, 4, 40, "loot");
            check.Text = "Loot corpses";
            check.Checked = true;
            check.Alignment = 1;

            MdComponent radio = source.Add(MdType.Radio, form0, 8, 100, "fast");
            radio.Text = "Fast";
            radio.Alignment = 1;
            source.SetChecked(radio, true);

            MdComponent button = source.Add(MdType.Button, form0, 8, 130, "ok");
            button.Text = "OK";
            button.Tooltip = "Save and close";
            button.Enabled = false;
            button.FontStyle = 1;

            MdComponent edit = source.Add(MdType.Edit, form0, 100, 130, "name");
            edit.Text = "hello";
            edit.FixedH = true;
            edit.Height = 30;

            MdComponent memo = source.Add(MdType.Memo, form0, 200, 8, "notes");
            memo.Text = "a\r\nb";

            MdComponent combo = source.Add(MdType.Combo, form0, 200, 40, "bag");
            combo.Items.Add("Backpack");
            combo.Items.Add("Bank box");
            combo.Selected = 2;
            combo.FixedH = true;
            combo.Height = 24;

            MdComponent list = source.Add(MdType.List, form0, 200, 70, "slots");
            list.Items.Add("one");
            list.Selected = 1;

            MdComponent image = source.Add(MdType.Image, form0, 200, 160, "pic");
            image.BitmapW = 20;
            image.BitmapH = 10;
            image.AddOp(new MdDrawOp
            {
                Kind = MdDrawKind.Rectangle, X1 = 1, Y1 = 2, X2 = 10, Y2 = 8,
                Color = 255, Fill = true, PenWidth = 2,
            });
            image.Stretch = true;
            image.Width = 40;
            image.Height = 20;

            MdComponent shape = source.Add(MdType.Shape, form0, 100, 170, "shape");
            shape.ShapeStyle = 1;
            shape.LineWidth = 2;
            shape.LineColor = 255;
            shape.FillOn = true;
            shape.FillColor = 16711680;

            MdComponent form = source.AddForm("opts");
            form.Left = 400;
            form.Top = 200;
            form.Width = 240;
            form.Height = 140;
            form.Text = "Options";
            form.Visible = true;
            form.Tooltip = "Settings";

            MdComponent combo2 = source.Add(MdType.Combo, form, 10, 10, "choice");
            combo2.Width = 120;
            combo2.Items.Add("One");
            combo2.Selected = 1;
            combo2.FixedH = true;
            combo2.Height = 24;

            source.Add(MdType.Button, form, 10, 50, "close").Text = "Close";

            List<string> lines = new List<string>();
            new MdGenerator().FileLines(source, lines);

            importer.Dispose();
            importer = new MdImporter();
            importer.Import(lines, doc);

            Assert.That(Kinds(), Is.Empty);
            Assert.That(doc.Dump(), Is.EqualTo(source.Dump()));
        }
    }
}
