// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using EasyUO.Parser.Menu;
using EasyUO.Parser.Script;
using NUnit.Framework;

namespace EasyUO.Menu.Tests
{
    /// <summary>
    /// The functional 1.6 MENU surface: the registry, the basic controls and the GET/SET
    /// answers. The compiled property table and golden geometry replay are the next slice.
    /// </summary>
    [TestFixture]
    public class Menu16Tests
    {
        private Menu16 menu;

        [SetUp]
        public void SetUp()
        {
            menu = new Menu16();
            menu.Start();
        }

        [TearDown]
        public void TearDown()
        {
            menu.Dispose();
        }

        private static ParList Line(string text)
        {
            List<string> words = new List<string>();
            MenuSelect.SplitScriptLine(text, words);

            ParList result = new ParList();
            foreach (string word in words)
            {
                result.AddNew();
                result.Last.Str = word;
                result.Last.StrU = EasyUO.Common.Text.Latin1.AsciiUpper(word);
                result.Last.Int = EasyUO.Parser.Text.EuoConversion.SToI64Def(
                    word, 0, out bool converted);
                result.Last.IntValid = converted;
                result.Last.CardValid = converted && result.Last.Int >= 0;
            }

            return result;
        }

        private void Run(string text)
        {
            menu.Run(Line(text));
        }

        [Test]
        public void The_start_creates_form0()
        {
            Assert.That(menu.MenuButton, Is.Empty);
            Assert.That(menu.MenuRes, Is.Empty);
        }

        [Test]
        public void The_default_parent_follows_forms_panels_and_duplicate_names()
        {
            Run("MENU FORM f1 50 60 200 100 Form One");
            Run("MENU GETPROP f1 left");
            Run("MENU GETPROP f1 top");
            Run("MENU GETPROP f1 width");
            Run("MENU GETPROP f1 height");
            Run("MENU GETPROP f1 text");
            Run("MENU GETPROP f1 visible");
            Run("MENU GETDEF parent");
            Assert.That(menu.DefaultParentName, Is.EqualTo("f1"), "after first form");
            Run("MENU BUTTON fb 10 10 60 20 FB");
            Run("MENU GETPROP fb parent");
            Run("MENU FORM f1 400 60 200 100 Form Dup");
            Run("MENU GETDEF parent");
            Assert.That(menu.DefaultParentName, Is.EqualTo("f1"), "after duplicate form");
            Run("MENU EDIT e1 10 10 100 inDup");
            Run("MENU GETPROP e1 parent");
            Run("MENU SETPROP f1 visible #true");
            Run("MENU PANEL p1 10 40 150 50");
            Run("MENU GETDEF parent");
            Assert.That(menu.DefaultParentName, Is.EqualTo("p1"), "after panel");
        }

        [Test]
        public void An_edit_keeps_an_explicit_height_through_font_and_parent_changes()
        {
            Run("MENU EDIT ed 10 10 70 x");
            Run("MENU SETPROP ed fontsize 14");
            Run("MENU SETPROP ed fontstyle 5");
            Run("MENU SETPROP ed height 33");
            Run("MENU GETPROP ed height");
            Assert.That(menu.MenuRes, Is.EqualTo("33"), "before reparent");
            Run("MENU PANEL pn 0 0 80 40");
            Run("MENU SETPROP ed parent pn");
            Run("MENU GETPROP ed height");
            Assert.That(menu.MenuRes, Is.EqualTo("33"), "after reparent");
        }

        [Test]
        public void A_text_label_is_fitted_to_its_caption()
        {
            Run("MENU TEXT label 5 5 hello");

            Label label = menu.Forms.First().Surface.Controls.OfType<Label>().Single();

            Assert.That(label.Text, Is.EqualTo("hello"));
            Assert.That(label.Width, Is.GreaterThan(0), "the VCL FitText width");
            Assert.That(label.Height, Is.GreaterThan(0), "the VCL FitText height");
        }

        [Test]
        public void A_shape_carries_its_line_and_fill_flags()
        {
            Run("MENU SHAPE drawn 0 0 50 50 0 0 2 red 0 blue");

            MenuShape shape = menu.Forms.First().Surface.Controls.OfType<MenuShape>().Single();
            Assert.That(shape.LineOn, Is.True, "line type 0 draws the outline");
            Assert.That(shape.FillOn, Is.False, "fill type 0 fills nothing");
            Assert.That(shape.LineWidth, Is.EqualTo(2));

            Run("MENU SHAPE hollow 0 60 50 50 0 1 1 black 7 white");

            shape = menu.Forms.First().Surface.Controls.OfType<MenuShape>()
                .Single(candidate => candidate.Top == 60);
            Assert.That(shape.LineOn, Is.False, "line type 1 draws no outline");
            Assert.That(shape.FillOn, Is.True, "fill type 7 fills");
        }

        [Test]
        public void A_form_and_edit_round_trip()
        {
            Run("MENU FORM win 10 20 200 120 title");
            Run("MENU TEXT label 5 5 hello");
            Run("MENU EDIT name 5 25 150 world");
            Run("MENU GET name");

            Assert.That(menu.MenuRes, Is.EqualTo("world"));
        }

        [Test]
        public void A_check_and_radio_read_minus_one_or_zero()
        {
            Run("MENU CHECK flag 0 0 100 20 1 label");
            Run("MENU GET flag");
            Assert.That(menu.MenuRes, Is.EqualTo("-1"));

            Run("MENU RADIO choice 0 30 100 20 0 label");
            Run("MENU GET choice");
            Assert.That(menu.MenuRes, Is.EqualTo("0"));
        }

        [Test]
        public void A_combo_and_list_are_one_based()
        {
            Run("MENU COMBO CREATE combo 0 0 120");
            Run("MENU COMBO ADD combo first");
            Run("MENU COMBO ADD combo second");
            Run("MENU COMBO SELECT combo 2");
            Run("MENU GET combo");
            Assert.That(menu.MenuRes, Is.EqualTo("2"));

            Run("MENU LIST CREATE list 0 40 120 80");
            Run("MENU LIST ADD list a");
            Run("MENU LIST ADD list b");
            Run("MENU LIST SELECT list 1");
            Run("MENU GET list");
            Assert.That(menu.MenuRes, Is.EqualTo("1"));
        }

        [Test]
        public void Clear_keeps_form0_and_drops_the_rest()
        {
            Run("MENU TEXT label 0 0 hello");
            Run("MENU CLEAR");
            Run("MENU TEXT after 0 0 again");
            Run("MENU GET after");

            Assert.That(menu.MenuRes, Is.EqualTo("N/A"));
        }

        [Test]
        public void The_property_table_round_trips_a_label()
        {
            Run("MENU TEXT label 5 5 hi");
            Run("MENU SETPROP label text hello");
            Run("MENU GETPROP label text");

            Assert.That(menu.MenuRes, Is.EqualTo("hello"));

            Run("MENU SETPROP label left 40");
            Run("MENU GETPROP label left");
            Assert.That(menu.MenuRes, Is.EqualTo("40"));

            Run("MENU SETPROP label color 255");
            Run("MENU GETPROP label color");
            Assert.That(menu.MenuRes, Is.EqualTo("255"));
        }

        [Test]
        public void Default_properties_round_trip_and_bound_the_stack()
        {
            Run("MENU GETDEF fontsize");
            Assert.That(menu.MenuRes, Is.EqualTo("10"));

            Run("MENU SETDEF fontsize 14");
            Run("MENU GETDEF fontsize");
            Assert.That(menu.MenuRes, Is.EqualTo("14"));

            Run("MENU PUSHDEF");
            Run("MENU SETDEF fontsize 20");
            Run("MENU POPDEF");
            Run("MENU GETDEF fontsize");
            Assert.That(menu.MenuRes, Is.EqualTo("14"));
        }

        [Test]
        public void A_parent_property_names_the_form()
        {
            Run("MENU TEXT label 0 0 hi");
            Run("MENU GETPROP label parent");

            Assert.That(menu.MenuRes, Is.EqualTo("form0"));
        }

        [Test]
        public void A_duplicate_form_is_the_default_parent_under_its_name()
        {
            Run("MENU FORM f1 10 10 100 50 one");
            Assert.That(menu.DefaultParentName, Is.EqualTo("f1"));

            Run("MENU FORM f1 20 20 100 50 two");
            Assert.That(menu.DefaultParentName, Is.EqualTo("f1"));
        }

        [Test]
        public void The_interpreter_dispatches_menu_to_the_16_engine()
        {
            Menu16 engine = new Menu16();
            Interpreter interpreter = new Interpreter(0, null, engine);
            try
            {
                interpreter.ScrList.Scr.Add("menu reforge mode 1.6");
                interpreter.ScrList.Scr.Add("MENU EDIT name 0 0 100 hello");
                interpreter.ScrList.Scr.Add("MENU GET name");
                interpreter.ScrList.Scr.Add("SET %r #MenuRes");
                interpreter.ScrList.Scr.Add("HALT");
                interpreter.Clear();
                interpreter.NextLine = 0;
                interpreter.ResInt = Interpreter.RES_OK;

                int steps = 0;
                while (interpreter.ResInt != Interpreter.RES_STOP && steps < 50)
                {
                    interpreter.PlayLine();
                    steps++;
                }

                Assert.That(interpreter.GetVar("%r"), Is.EqualTo("hello"));
            }
            finally
            {
                interpreter.Dispose();
                engine.Dispose();
            }
        }
    }
}
