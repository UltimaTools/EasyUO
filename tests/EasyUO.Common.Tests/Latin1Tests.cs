// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using EasyUO.Common.Text;
using NUnit.Framework;

namespace EasyUO.Common.Tests
{
    [TestFixture]
    public class Latin1Tests
    {
        [Test]
        public void FromBytes_maps_every_byte_to_one_char()
        {
            byte[] bytes = AllByteValues();
            string text = Latin1.FromBytes(bytes);

            Assert.That(text.Length, Is.EqualTo(256));
            for (int i = 0; i < bytes.Length; i++)
            {
                Assert.That((int)text[i], Is.EqualTo(i));
            }
        }

        [Test]
        public void ToBytes_round_trips_every_byte()
        {
            byte[] bytes = AllByteValues();

            Assert.That(Latin1.ToBytes(Latin1.FromBytes(bytes)), Is.EqualTo(bytes));
        }

        [Test]
        public void FromZString_stops_at_the_first_nul()
        {
            byte[] bytes = { (byte)'U', (byte)'O', 0, (byte)'x' };

            Assert.That(Latin1.FromZString(bytes), Is.EqualTo("UO"));
        }

        [Test]
        public void FromZString_without_a_nul_keeps_everything()
        {
            Assert.That(Latin1.FromZString(new byte[] { 0xE9, 0xFF }), Is.EqualTo("\u00E9\u00FF"));
        }

        [Test]
        public void ToBytes_rejects_a_char_above_ff()
        {
            // A stray U+20AC means text was decoded with the wrong encoding at some
            // boundary; failing loudly here is the point of the invariant.
            ArgumentException error = Assert.Throws<ArgumentException>(() => Latin1.ToBytes("a\u20AC"));

            Assert.That(error.Message, Does.Contain("U+20AC"));
        }

        [Test]
        public void IsRepresentable_detects_the_boundary()
        {
            Assert.That(Latin1.IsRepresentable(null), Is.True);
            Assert.That(Latin1.IsRepresentable("pure ascii"), Is.True);
            Assert.That(Latin1.IsRepresentable("\u00E9\u00FF"), Is.True);
            Assert.That(Latin1.IsRepresentable("\u0100"), Is.False);
        }

        [Test]
        public void AsciiUpper_only_touches_a_to_z()
        {
            // Pascal's UpperCase is ASCII-only and keeps the length: accented
            // letters and sharp s must pass through untouched, unlike .NET's casing.
            Assert.That(Latin1.AsciiUpper("aBc \u00E9\u00DF\u00F1"), Is.EqualTo("ABC \u00E9\u00DF\u00F1"));
        }

        [Test]
        public void AsciiUpper_does_not_change_the_length()
        {
            string text = "stra\u00DFe";

            Assert.That(Latin1.AsciiUpper(text).Length, Is.EqualTo(text.Length));
        }

        [Test]
        public void AsciiLower_only_touches_a_to_z()
        {
            Assert.That(Latin1.AsciiLower("AbC \u00C9\u00DE"), Is.EqualTo("abc \u00C9\u00DE"));
        }

        [Test]
        public void AsciiEqualsIgnoreCase_is_ascii_only_and_length_sensitive()
        {
            Assert.That(Latin1.AsciiEqualsIgnoreCase("FindItem", "finditem"), Is.True);
            Assert.That(Latin1.AsciiEqualsIgnoreCase("\u00E9", "\u00C9"), Is.False);
            Assert.That(Latin1.AsciiEqualsIgnoreCase("abc", "abcd"), Is.False);
            Assert.That(Latin1.AsciiEqualsIgnoreCase(null, null), Is.True);
        }

        [Test]
        public void FromUtf8Text_keeps_the_utf8_bytes()
        {
            // A script file is UTF-8, and the interpreter must see those bytes:
            // "é" is two bytes, so Length is 2, exactly as in the Pascal build.
            string bytes = Latin1.FromUtf8Text("\u00E9");

            Assert.That(bytes.Length, Is.EqualTo(2));
            Assert.That((int)bytes[0], Is.EqualTo(0xC3));
            Assert.That((int)bytes[1], Is.EqualTo(0xA9));
        }

        [Test]
        public void ToDisplayText_decodes_utf8_bytes()
        {
            string bytes = Latin1.FromUtf8Text("caf\u00E9");

            Assert.That(Latin1.ToDisplayText(bytes), Is.EqualTo("caf\u00E9"));
        }

        [Test]
        public void ToDisplayText_replaces_a_lone_high_byte()
        {
            // Journal text is the low byte of each UTF-16 character, so a western
            // accent arrives as a bare 0xE9. That is not UTF-8, and the Pascal build
            // shows a replacement character too (see the class remarks).
            Assert.That(Latin1.ToDisplayText("\u00E9"), Is.EqualTo("\uFFFD"));
        }

        private static byte[] AllByteValues()
        {
            byte[] bytes = new byte[256];
            for (int i = 0; i < bytes.Length; i++)
            {
                bytes[i] = (byte)i;
            }

            return bytes;
        }
    }
}
