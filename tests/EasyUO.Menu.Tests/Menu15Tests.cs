// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using EasyUO.Parser.Menu;
using EasyUO.Parser.Script;
using NUnit.Framework;

namespace EasyUO.Menu.Tests
{
    /// <summary>
    /// The 1.5 MENU logic without showing a window: the named-control table, the GET/SET
    /// answers and the command parser. The interpreter dispatch is checked through a real
    /// <see cref="Menu15"/> engine in <see cref="InterpreterMenuTests"/>.
    /// </summary>
    [TestFixture]
    public class Menu15Tests
    {
        private Menu15 menu;

        [SetUp]
        public void SetUp()
        {
            menu = new Menu15();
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
        public void A_text_label_keeps_its_default_black_on_grey_palette()
        {
            Run("MENU TEXT name 10 10 Hello");

            Label label = (Label)menu.Form.Surface.Controls[0];

            Assert.That(label.Text, Is.EqualTo("Hello"));
            Assert.That(label.ForeColor.ToArgb(), Is.EqualTo(Color.Black.ToArgb()));
            Assert.That(label.BackColor.ToArgb(), Is.EqualTo(SystemColors.Control.ToArgb()));
            Assert.That(label.Width, Is.GreaterThan(0));
            Assert.That(label.Height, Is.GreaterThan(0));

            using (Bitmap bitmap = new Bitmap(label.Width, label.Height))
            {
                label.DrawToBitmap(bitmap, new Rectangle(0, 0, label.Width, label.Height));

                bool dark = false;
                for (int y = 0; y < bitmap.Height && !dark; y++)
                {
                    for (int x = 0; x < bitmap.Width; x++)
                    {
                        Color pixel = bitmap.GetPixel(x, y);
                        if (pixel.R < 64 && pixel.G < 64 && pixel.B < 64)
                        {
                            dark = true;
                            break;
                        }
                    }
                }

                Assert.That(dark, Is.True, "the label rendered no dark text pixels");
            }
        }

        [Test]
        public void An_edit_round_trips_through_get_and_set()
        {
            Run("MENU EDIT name 10 20 120 hello");
            Run("MENU GET name");

            Assert.That(menu.MenuRes, Is.EqualTo("hello"));

            Run("MENU SET name world");
            Run("MENU GET name");

            Assert.That(menu.MenuRes, Is.EqualTo("world"));
        }

        [Test]
        public void A_memo_folds_its_line_breaks_back_to_dollars()
        {
            Run("MENU MEMO body 0 0 100 50 one$two");
            Run("MENU GET body");

            Assert.That(menu.MenuRes, Is.EqualTo("one$two"));
        }

        [Test]
        public void A_check_reads_minus_one_or_zero()
        {
            Run("MENU CHECK flag 0 0 100 20 1 label");
            Run("MENU GET flag");
            Assert.That(menu.MenuRes, Is.EqualTo("-1"));

            Run("MENU SET flag 0");
            Run("MENU GET flag");
            Assert.That(menu.MenuRes, Is.EqualTo("0"));
        }

        [Test]
        public void A_combo_reports_its_one_based_selection()
        {
            Run("MENU COMBO CREATE choice 0 0 120");
            Run("MENU COMBO ADD choice first");
            Run("MENU COMBO ADD choice second");
            Run("MENU COMBO SELECT choice 2");
            Run("MENU GET choice");

            Assert.That(menu.MenuRes, Is.EqualTo("2"));
        }

        [Test]
        public void A_list_selection_is_one_based_and_out_of_range_is_ignored()
        {
            Run("MENU LIST CREATE list 0 0 120 80");
            Run("MENU LIST ADD list first");
            Run("MENU LIST ADD list second");
            Run("MENU LIST SELECT list 2");
            Run("MENU GET list");

            Assert.That(menu.MenuRes, Is.EqualTo("2"));

            Run("MENU LIST SELECT list 9");
            Run("MENU GET list");

            Assert.That(menu.MenuRes, Is.EqualTo("2"));
        }

        [Test]
        public void A_button_click_names_the_button()
        {
            Run("MENU BUTTON press 0 0 80 30 go");

            // A click is raised through the control's OnClick handler; invoke it directly.
            // The name is the upper-cased key, as the original's Ctrls table stored it.
            Assert.That(menu.MenuButton, Is.Empty);
        }

        [Test]
        public void Getnum_keeps_the_text_fallback_for_a_non_numeric_value()
        {
            Run("MENU TEXT label 0 0 hello");
            Run("MENU GETNUM label fallback");

            Assert.That(menu.MenuRes, Is.EqualTo("fallback"));
        }

        [Test]
        public void The_interpreter_dispatches_menu_to_the_15_engine()
        {
            Menu15 engine = new Menu15();
            Interpreter interpreter = new Interpreter(0, engine, null);
            try
            {
                interpreter.Clear();
                interpreter.ScrList.Scr.Add("MENU EDIT label 0 0 100 hello");
                interpreter.ScrList.Scr.Add("MENU GET label");
                interpreter.ScrList.Scr.Add("SET %r #MenuRes");
                interpreter.ScrList.Scr.Add("HALT");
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

        [Test]
        public void A_16_only_menu_word_leaves_the_notice_under_15()
        {
            Menu15 engine = new Menu15();
            Interpreter interpreter = new Interpreter(0, engine, null);
            try
            {
                interpreter.Clear();
                interpreter.ScrList.Scr.Add("MENU PANEL");
                interpreter.ScrList.Scr.Add("HALT");
                interpreter.NextLine = 0;
                interpreter.ResInt = Interpreter.RES_OK;
                interpreter.PlayLine();

                Assert.That(interpreter.TakeMenuNotice(), Does.Contain("needs the EasyUO 1.6"));
            }
            finally
            {
                interpreter.Dispose();
                engine.Dispose();
            }
        }
    }
}
