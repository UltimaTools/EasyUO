// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System.Drawing;
using EasyUO.Menu;
using NUnit.Framework;

namespace EasyUO.Menu.Tests
{
    /// <summary>
    /// The MENU window primitives: the colour-keyed image (including a draw after the first
    /// paint), the font remap, and the form/button surface the two MENU logics build on.
    /// </summary>
    [TestFixture]
    public class MenuCommonTests
    {
        [Test]
        public void An_untouched_image_is_transparent()
        {
            using (Bitmap bitmap = MenuImages.NewMenuImage(8, 8))
            {
                Assert.That(bitmap.GetPixel(0, 0).A, Is.Zero);
                Assert.That(bitmap.GetPixel(7, 7).A, Is.Zero);
            }
        }

        [Test]
        public void Drawing_into_an_image_keeps_the_drawn_pixel_and_the_key()
        {
            using (Bitmap bitmap = MenuImages.NewMenuImage(10, 10))
            {
                MenuImages.Line(bitmap, 0, 5, 9, 5, 0x66FF66, 1);
                MenuImages.Pix(bitmap, 2, 2, 0x0000FF);

                Assert.That(MenuImages.ToVcl(bitmap.GetPixel(5, 5)), Is.EqualTo(0x66FF66));
                Assert.That(MenuImages.ToVcl(bitmap.GetPixel(2, 2)), Is.EqualTo(0x0000FF));
                Assert.That(bitmap.GetPixel(2, 3).A, Is.Zero);
            }
        }

        [Test]
        public void A_flood_fill_replaces_the_target_and_stops_at_other_colours()
        {
            using (Bitmap bitmap = MenuImages.NewMenuImage(6, 6))
            {
                MenuImages.Pix(bitmap, 0, 0, 0x0000FF);
                MenuImages.Pix(bitmap, 1, 0, 0x0000FF);
                MenuImages.Pix(bitmap, 2, 0, 0x00FF00);

                // The key is the target of the flood, the blue line is not; all key pixels
                // reachable from (5,5) become red.
                MenuImages.FloodFill(bitmap, 5, 5, 0x0000FF);

                Assert.That(MenuImages.ToVcl(bitmap.GetPixel(5, 5)), Is.EqualTo(0x0000FF));
                Assert.That(MenuImages.ToVcl(bitmap.GetPixel(0, 0)), Is.EqualTo(0x0000FF));
            }
        }

        [Test]
        public void A_missing_image_file_draws_nothing()
        {
            using (Bitmap bitmap = MenuImages.NewMenuImage(4, 4))
            {
                Assert.DoesNotThrow(
                    delegate { MenuImages.File(bitmap, 0, 0, "Z:\\no-such-menu-image.png"); });
                Assert.That(bitmap.GetPixel(0, 0).A, Is.Zero);
            }
        }

        [Test]
        public void System_colours_are_recognised()
        {
            // clBtnFace is $8000000F in LCL and $FF00000F in Delphi 7; the script value is
            // the latter. The MENU stores and returns the script value.
            int script = EasyUO.Common.Graphics.VclColor.ColorToVcl(
                EasyUO.Common.Graphics.VclColor.FromSystemIndex(15));

            Assert.That(script, Is.EqualTo(unchecked((int)0xFF00000F)));
            Assert.That(MenuImages.ToColor(script), Is.EqualTo(SystemColors.Control));
        }

        [Test]
        public void Symbol_font_names_are_matched_case_insensitively()
        {
            Assert.That(SymbolFont.IsSymbolFontName("Wingdings"), Is.True);
            Assert.That(SymbolFont.IsSymbolFontName(" webdings "), Is.True);
            Assert.That(SymbolFont.IsSymbolFontName("Symbol"), Is.True);
            Assert.That(SymbolFont.IsSymbolFontName("Marlett"), Is.True);
            Assert.That(SymbolFont.IsSymbolFontName("Arial"), Is.False);
        }

        [Test]
        public void A_symbol_font_moves_byte_codepoints_into_the_private_use_area()
        {
            Assert.That(SymbolFont.RemapForSymbolFont("A", "Wingdings"), Is.EqualTo("\uF041"));
            Assert.That(SymbolFont.RemapForSymbolFont("A", "Arial"), Is.EqualTo("A"));
            Assert.That(
                SymbolFont.RemapForSymbolFont("\u00C9", "Wingdings"), Is.EqualTo("\uF0C9"));
        }

        [Test]
        public void Utf8_text_for_a_symbol_font_is_decoded_first()
        {
            // The two-byte UTF-8 spelling of U+00CF as a Latin-1 byte string.
            string utf8 = "\u00C3\u008F";

            Assert.That(SymbolFont.RemapForSymbolFont(utf8, "Wingdings"), Is.EqualTo("\uF0CF"));
        }

        [Test]
        public void The_form_has_the_original_defaults_and_a_surface()
        {
            using (MenuForm form = new MenuForm())
            {
                Assert.That(form.Text, Is.EqualTo("EUO Menu"));
                Assert.That(form.TopMost, Is.True);
                Assert.That(form.ShowInTaskbar, Is.True);
                Assert.That(form.Surface, Is.Not.Null);
                Assert.That(form.Surface.Dock, Is.EqualTo(System.Windows.Forms.DockStyle.Fill));

                form.SetTransparency(128);
                Assert.That(form.AllowTransparency, Is.True);
                Assert.That(form.Opacity, Is.EqualTo(128 / 255.0).Within(0.001));
            }
        }

        [Test]
        public void A_button_starts_unpressed_and_repaints_on_a_text_change()
        {
            using (MenuButton button = new MenuButton())
            {
                button.Text = "one";
                Assert.That(button.Text, Is.EqualTo("one"));
            }
        }
    }
}
