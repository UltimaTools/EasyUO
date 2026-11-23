// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using EasyUO.Common.Interop;
using NUnit.Framework;

namespace EasyUO.Common.Tests
{
    /// <summary>
    /// Tests the key-name table shared by <c>KEY</c> and <c>ONHOTKEY</c>. The Pascal unit
    /// (<c>EuoStdCommands.pas</c>) has no test file, so these cases pin the documented grammar:
    /// one letter or digit, <c>F1</c>..<c>F9</c> arithmetic, <c>F10</c>..<c>F12</c> from the
    /// table, and the named keys.
    /// </summary>
    [TestFixture]
    public class VirtualKeysTests
    {
        [TestCase("A", 'A')]
        [TestCase("F", 'F')]
        [TestCase("z", 'Z')]
        [TestCase("0", '0')]
        [TestCase("9", '9')]
        public void A_single_letter_or_digit_is_its_own_code(string name, char expected)
        {
            Assert.That(VirtualKeys.FromName(name), Is.EqualTo((uint)expected));
        }

        [TestCase("F1", 0x70)]
        [TestCase("F5", 0x74)]
        [TestCase("F9", 0x78)]
        public void F1_to_F9_are_arithmetic(string name, int expected)
        {
            Assert.That(VirtualKeys.FromName(name), Is.EqualTo((uint)expected));
        }

        [TestCase("F10", 0x79)]
        [TestCase("F11", 0x7A)]
        [TestCase("F12", 0x7B)]
        public void F10_to_F12_come_from_the_table(string name, int expected)
        {
            Assert.That(VirtualKeys.FromName(name), Is.EqualTo((uint)expected));
        }

        [TestCase("ESC", 0x1B)]
        [TestCase("BACK", 0x08)]
        [TestCase("TAB", 0x09)]
        [TestCase("ENTER", 0x0D)]
        [TestCase("PAUSE", 0x13)]
        [TestCase("CAPSLOCK", 0x14)]
        [TestCase("SPACE", 0x20)]
        [TestCase("PGUP", 0x21)]
        [TestCase("PGDN", 0x22)]
        [TestCase("END", 0x23)]
        [TestCase("HOME", 0x24)]
        [TestCase("LEFT", 0x25)]
        [TestCase("RIGHT", 0x27)]
        [TestCase("UP", 0x26)]
        [TestCase("DOWN", 0x28)]
        [TestCase("PRNSCR", 0x2C)]
        [TestCase("INSERT", 0x2D)]
        [TestCase("DELETE", 0x2E)]
        [TestCase("NUMLOCK", 0x90)]
        [TestCase("SCROLLLOCK", 0x91)]
        public void The_named_keys_map_to_their_virtual_keys(string name, int expected)
        {
            Assert.That(VirtualKeys.FromName(name), Is.EqualTo((uint)expected));
        }

        [Test]
        public void Names_are_case_insensitive()
        {
            Assert.That(VirtualKeys.FromName("esc"), Is.EqualTo(VirtualKeys.FromName("ESC")));
            Assert.That(VirtualKeys.FromName("PgUp"), Is.EqualTo(VirtualKeys.FromName("PGUP")));
            Assert.That(VirtualKeys.FromName("f12"), Is.EqualTo(VirtualKeys.FromName("F12")));
        }

        /// <summary>
        /// <c>F</c> on its own is the letter, not a function key, and <c>F0</c> is not a name:
        /// the original's arithmetic starts at <c>F1</c> and the table starts at <c>F10</c>.
        /// </summary>
        [TestCase("")]
        [TestCase("F0")]
        [TestCase("F13")]
        [TestCase("F99")]
        [TestCase("AB")]
        [TestCase("ENTERX")]
        [TestCase("!")]
        [TestCase("é")]
        public void Anything_else_is_zero(string name)
        {
            Assert.That(VirtualKeys.FromName(name), Is.Zero);
        }

        [Test]
        public void Null_is_zero()
        {
            Assert.That(VirtualKeys.FromName(null), Is.Zero);
        }
    }
}
