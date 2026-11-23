// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using EasyUO.Common.Graphics;
using NUnit.Framework;

namespace EasyUO.Common.Tests
{
    /// <summary>
    /// The three colour encodings the scripting layer straddles: plain VCL colours, LCL system
    /// colours, and the Delphi 7 numbers scripts read and write. A mistake here changes the colour
    /// a script saves and later restores, not just a value in memory.
    /// </summary>
    [TestFixture]
    public class VclColorTests
    {
        [Test]
        public void Plain_colours_are_blue_green_red_bytes()
        {
            Assert.That(VclColor.Red, Is.EqualTo(0x0000FF));
            Assert.That(VclColor.Blue, Is.EqualTo(0xFF0000));
            Assert.That(VclColor.Green, Is.EqualTo(0x008000));
            Assert.That(VclColor.White, Is.EqualTo(0xFFFFFF));
        }

        [Test]
        public void Names_resolve_without_the_cl_prefix()
        {
            // The original prepends 'cl' before calling StringToColor; callers here pass the bare
            // name, so a script's "color Red" and a designer's "clRed" reach the same table.
            Assert.That(VclColor.TryParseName("Red", out int red), Is.True);
            Assert.That(red, Is.EqualTo(VclColor.Red));

            Assert.That(VclColor.TryParseName("  rEd ", out int trimmed), Is.True);
            Assert.That(trimmed, Is.EqualTo(VclColor.Red));

            Assert.That(VclColor.TryParseName("NotAColorName123", out _), Is.False);
            Assert.That(VclColor.TryParseName(string.Empty, out _), Is.False);
            Assert.That(VclColor.TryParseName(null, out _), Is.False);
        }

        [Test]
        public void System_colours_use_the_win32_index()
        {
            // clBtnFace is COLOR_BTNFACE (15) with the system flag set.
            Assert.That(VclColor.TryParseName("BtnFace", out int btnFace), Is.True);
            Assert.That(btnFace, Is.EqualTo(unchecked((int)0x8000000F)));
            Assert.That(VclColor.IsSystemColor(btnFace), Is.True);
            Assert.That(VclColor.SystemIndex(btnFace), Is.EqualTo(15));
        }

        [Test]
        public void A_plain_colour_is_not_a_system_colour()
        {
            Assert.That(VclColor.IsSystemColor(VclColor.Red), Is.False);
        }

        [Test]
        public void ColorToVcl_moves_the_system_flag_to_ff()
        {
            // Delphi 7 wrote system colours as $FF00000F where LCL uses $8000000F; this is the
            // value a script sees in #color.
            Assert.That(VclColor.ColorToVcl(unchecked((int)0x8000000F)), Is.EqualTo(unchecked((int)0xFF00000F)));
        }

        [Test]
        public void ColorToVcl_leaves_plain_colours_untouched()
        {
            Assert.That(VclColor.ColorToVcl(VclColor.Red), Is.EqualTo(VclColor.Red));
        }

        [Test]
        public void ColorFromVcl_restores_the_lcl_flag()
        {
            Assert.That(VclColor.ColorFromVcl(unchecked((int)0xFF00000F)), Is.EqualTo(unchecked((int)0x8000000F)));
            Assert.That(VclColor.ColorFromVcl(VclColor.Red), Is.EqualTo(VclColor.Red));
        }

        [Test]
        public void The_two_conversions_round_trip()
        {
            // ColorFromVcl undoes ColorToVcl for every value a menu can hold: plain colours and
            // LCL system colours in the full 0..30 index range.
            int[] lclValues =
            {
                VclColor.Red,
                VclColor.White,
                unchecked((int)0x80000000),
                unchecked((int)0x8000000F),
                unchecked((int)0x8000001E),
            };

            foreach (int value in lclValues)
            {
                Assert.That(VclColor.ColorFromVcl(VclColor.ColorToVcl(value)), Is.EqualTo(value),
                    value.ToString("X8"));
            }
        }
    }
}
