// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System.Collections.Generic;
using EasyUO.Menu.Design;
using NUnit.Framework;

namespace EasyUO.Menu.Tests
{
    /// <summary>
    /// The headless half of the designer's property inspector (a port of the value handling in
    /// the Pascal <c>mdinspector.pas</c>): what a typed value becomes in the model, what is
    /// refused with a reason, and how values are shown.
    /// </summary>
    [TestFixture]
    public class MenuDesignerPropertyTests
    {
        private MdDocument doc;

        [SetUp]
        public void SetUp()
        {
            doc = new MdDocument();
        }

        private void Apply(MdComponent component, string key, string value)
        {
            Assert.That(
                MdProperties.Apply(doc, component, key, value, out string problem, out _),
                Is.True, problem);
        }

        private string Refuse(MdComponent component, string key, string value)
        {
            Assert.That(
                MdProperties.Apply(doc, component, key, value, out string problem, out _),
                Is.False);
            return problem;
        }

        [Test]
        public void Text_and_numbers_reach_the_model()
        {
            MdComponent form0 = doc.Form0;
            Apply(form0, "text", "Loot settings");
            Apply(form0, "width", "250");
            Apply(form0, "height", "150");

            Assert.That(form0.Text, Is.EqualTo("Loot settings"));
            Assert.That(form0.Width, Is.EqualTo(250));
            Assert.That(form0.Height, Is.EqualTo(150));

            Assert.That(
                Refuse(form0, "width", "wide"),
                Is.EqualTo("\"wide\" is not a whole number."));
            Assert.That(form0.Width, Is.EqualTo(250), "a refused value changes nothing");
        }

        [Test]
        public void A_fixed_size_marks_an_auto_size()
        {
            MdComponent text = doc.Add(MdType.Text, doc.Form0, 0, 0, "t");

            Apply(text, "width", "90");
            Assert.That(text.FixedW, Is.True, "setting a width fixes it");

            MdComponent edit = doc.Add(MdType.Edit, doc.Form0, 0, 30, "e");
            Apply(edit, "height", "30");
            Assert.That(edit.FixedH, Is.True);
        }

        [Test]
        public void A_name_must_be_free_and_form0_keeps_its_own()
        {
            MdComponent button = doc.Add(MdType.Button, doc.Form0, 0, 0, "ok");
            Assert.That(
                Refuse(doc.Form0, "name", "main"),
                Is.EqualTo("form0 is the main window: its name cannot change."));

            Apply(button, "name", "OK2");
            Assert.That(button.Name, Is.EqualTo("ok2"), "names are lower-case");

            MdComponent other = doc.Add(MdType.Button, doc.Form0, 0, 30, "cancel");
            Assert.That(Refuse(other, "name", "ok2"), Does.Contain("already the name"));
            Assert.That(Refuse(other, "name", "%x"), Does.Contain("reads as a variable"));
        }

        [Test]
        public void Colours_are_names_or_numbers()
        {
            MdComponent button = doc.Add(MdType.Button, doc.Form0, 0, 0, "ok");

            Apply(button, "color", "red");
            Assert.That(button.Color, Is.EqualTo(255));

            Apply(button, "fontcolor", "clBtnFace");
            Assert.That(button.FontColor, Is.EqualTo(-16777201));

            Apply(button, "color", "12345");
            Assert.That(button.Color, Is.EqualTo(12345));

            Assert.That(Refuse(button, "color", "not a colour"), Does.Contain("is not a colour"));
            Assert.That(button.Color, Is.EqualTo(12345));
        }

        [Test]
        public void Colours_are_shown_by_the_name_the_script_knows()
        {
            Assert.That(MdProperties.ColorText(-16777201), Is.EqualTo("BtnFace"));
            Assert.That(MdProperties.ColorText(255), Is.EqualTo("Red"));
            Assert.That(MdProperties.ColorText(12345), Is.EqualTo("12345"));

            Assert.That(MdProperties.ReadColor("Window", out int window), Is.True);
            Assert.That(window, Is.EqualTo(-16777211));
            Assert.That(MdProperties.ReadColor("clRed", out int red), Is.True);
            Assert.That(red, Is.EqualTo(255));
            Assert.That(MdProperties.ReadColor("nonsense", out _), Is.False);
        }

        [Test]
        public void Styles_are_words()
        {
            Assert.That(MdProperties.StyleText(0), Is.EqualTo("plain"));
            Assert.That(MdProperties.StyleText(1 | 4), Is.EqualTo("bold underline"));
            Assert.That(MdProperties.ReadStyle("Bold Italic"), Is.EqualTo(3));
            Assert.That(MdProperties.ReadStyle("plain"), Is.EqualTo(0));
            Assert.That(MdProperties.ReadStyle("strikeout"), Is.EqualTo(8));

            MdComponent button = doc.Add(MdType.Button, doc.Form0, 0, 0, "ok");
            Apply(button, "fontstyle", "bold italic");
            Assert.That(button.FontStyle, Is.EqualTo(3));
        }

        [Test]
        public void A_text_shows_line_breaks_as_one_mark()
        {
            Assert.That(MdProperties.ShownText("a\r\nb"), Is.EqualTo("a" + MdProperties.LineMark + "b"));

            MdComponent text = doc.Add(MdType.Text, doc.Form0, 0, 0, "t");
            Apply(text, "text", "a" + MdProperties.LineMark + "b");
            Assert.That(text.Text, Is.EqualTo("a\r\nb"), "a text breaks its lines");

            MdComponent button = doc.Add(MdType.Button, doc.Form0, 0, 30, "b");
            Apply(button, "text", "a" + MdProperties.LineMark + "b");
            Assert.That(button.Text, Is.EqualTo("a" + MdProperties.LineMark + "b"),
                "a button keeps the character");
        }

        [Test]
        public void Selection_is_zero_or_an_item()
        {
            MdComponent combo = doc.Add(MdType.Combo, doc.Form0, 0, 0, "bag");
            combo.Items.Add("Backpack");
            combo.Items.Add("Bank box");

            Apply(combo, "selected", "2");
            Assert.That(combo.Selected, Is.EqualTo(2));

            Assert.That(Refuse(combo, "selected", "3"), Does.Contain("0 (none)"));
            Apply(combo, "selected", "0");
            Assert.That(combo.Selected, Is.EqualTo(0));
        }

        [Test]
        public void A_checked_radio_unchecks_its_siblings()
        {
            MdComponent first = doc.Add(MdType.Radio, doc.Form0, 0, 0, "one");
            MdComponent second = doc.Add(MdType.Radio, doc.Form0, 0, 20, "two");
            doc.SetChecked(first, true);

            Apply(second, "checked", "yes");
            Assert.That(second.Checked, Is.True);
            Assert.That(first.Checked, Is.False);
        }

        [Test]
        public void Alignment_speaks_the_row_s_own_words()
        {
            MdComponent text = doc.Add(MdType.Text, doc.Form0, 0, 0, "t");
            Apply(text, "alignment", "right");
            Assert.That(text.Alignment, Is.EqualTo(1));
            Apply(text, "alignment", "centre");
            Assert.That(text.Alignment, Is.EqualTo(2));
            Apply(text, "alignment", "left");
            Assert.That(text.Alignment, Is.EqualTo(0));

            MdComponent check = doc.Add(MdType.Check, doc.Form0, 0, 20, "c");
            Apply(check, "alignment", "left");
            Assert.That(check.Alignment, Is.EqualTo(1), "the text is left of the box");
            Apply(check, "alignment", "right");
            Assert.That(check.Alignment, Is.EqualTo(0));
        }

        [Test]
        public void A_square_shape_stays_square()
        {
            MdComponent shape = doc.Add(MdType.Shape, doc.Form0, 0, 0, "s");
            shape.Width = 80;
            shape.Height = 40;

            Apply(shape, "shapestyle", "1 circle");
            Assert.That(shape.ShapeStyle, Is.EqualTo(1));
            Assert.That(shape.Height, Is.EqualTo(80));
            Assert.That(shape.BitmapW, Is.EqualTo(80));
            Assert.That(shape.BitmapH, Is.EqualTo(80));

            Apply(shape, "width", "60");
            Assert.That(shape.Width, Is.EqualTo(60));
            Assert.That(shape.Height, Is.EqualTo(60));
        }

        [Test]
        public void Turning_stretch_off_returns_to_the_picture_size()
        {
            MdComponent image = doc.Add(MdType.Image, doc.Form0, 0, 0, "img");
            image.BitmapW = 40;
            image.BitmapH = 20;
            image.Stretch = true;
            image.Width = 80;
            image.Height = 40;

            Apply(image, "stretch", "no");
            Assert.That(image.Stretch, Is.False);
            Assert.That(image.Width, Is.EqualTo(40));
            Assert.That(image.Height, Is.EqualTo(20));
        }

        [Test]
        public void Transparency_is_none_or_a_percentage()
        {
            MdComponent form0 = doc.Form0;
            Apply(form0, "transparency", "40");
            Assert.That(form0.Transparency, Is.EqualTo(40));
            Apply(form0, "transparency", "none");
            Assert.That(form0.Transparency, Is.EqualTo(-1));
            Assert.That(
                Refuse(form0, "transparency", "120"),
                Is.EqualTo("Transparency is none or 0 to 100."));
        }

        [Test]
        public void A_parent_moves_the_component()
        {
            MdComponent panel = doc.Add(MdType.Panel, doc.Form0, 0, 0, "box");
            MdComponent button = doc.Add(MdType.Button, doc.Form0, 10, 10, "ok");

            Apply(button, "parent", "box");
            Assert.That(button.Parent, Is.SameAs(panel));
            Assert.That(panel.ChildCount, Is.EqualTo(1));

            Assert.That(Refuse(button, "parent", "ok"), Does.Contain("not a form or a panel"));
            Assert.That(Refuse(button, "parent", "nowhere"), Does.Contain("not a form or a panel"));
        }

        [Test]
        public void A_whole_document_change_is_marked()
        {
            MdComponent button = doc.Add(MdType.Button, doc.Form0, 0, 0, "ok");

            MdProperties.Apply(doc, button, "left", "5", out _, out bool plain);
            Assert.That(plain, Is.False);

            MdProperties.Apply(doc, button, "name", "done", out _, out bool renamed);
            Assert.That(renamed, Is.True);

            MdComponent panel = doc.Add(MdType.Panel, doc.Form0, 0, 30, "box");
            MdProperties.Apply(doc, button, "parent", "box", out _, out bool moved);
            Assert.That(moved, Is.True);
        }
    }
}
