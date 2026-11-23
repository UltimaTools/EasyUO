// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Globalization;
using EasyUO.Common.Text;
using NUnit.Framework;

namespace EasyUO.Common.Tests
{
    /// <summary>
    /// Text to number and back. Fruitful ground for silent parity bugs: a culture-sensitive
    /// format or a different hex prefix rule changes what a script reads and writes, and nothing
    /// about it looks wrong until a user's saved value comes back different.
    /// </summary>
    [TestFixture]
    public class NumberTextTests
    {
        [Test]
        public void IntToStr_is_invariant_regardless_of_the_current_culture()
        {
            CultureInfo previous = CultureInfo.CurrentCulture;
            try
            {
                // A culture whose negative sign and digit grouping differ from the invariant one.
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");

                Assert.That(NumberText.IntToStr(-1234), Is.EqualTo("-1234"));
                Assert.That(NumberText.IntToStr(1234L), Is.EqualTo("1234"));
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }
        }

        [Test]
        public void IntToStr_of_a_cardinal_prints_the_unsigned_value()
        {
            // Pascal has a Cardinal overload; if this went through int it would print -1.
            Assert.That(NumberText.IntToStr(4294967295u), Is.EqualTo("4294967295"));
        }

        [Test]
        public void Reads_plain_decimal()
        {
            Assert.That(NumberText.ParseInt64("42"), Is.EqualTo(42));
            Assert.That(NumberText.ParseInt64("-5"), Is.EqualTo(-5));
            Assert.That(NumberText.ParseInt64("+7"), Is.EqualTo(7));
            Assert.That(NumberText.ParseInt64("0"), Is.EqualTo(0));
        }

        [Test]
        public void Reads_hexadecimal_with_a_dollar_or_0x_prefix()
        {
            // 'cl' colour values and client offsets both arrive this way.
            Assert.That(NumberText.ParseInt64("$1F4"), Is.EqualTo(500));
            Assert.That(NumberText.ParseInt64("$ff"), Is.EqualTo(255));
            Assert.That(NumberText.ParseInt64("0xFF"), Is.EqualTo(255));
        }

        [Test]
        public void Accepts_leading_spaces_but_not_trailing_ones()
        {
            // FPC's Val skips leading blanks and stops at the end of the number.
            Assert.That(NumberText.TryParseInt64("  42", out long value), Is.True);
            Assert.That(value, Is.EqualTo(42));
            Assert.That(NumberText.TryParseInt64("42  ", out value), Is.False);
        }

        [Test]
        public void Rejects_everything_that_is_not_a_number()
        {
            foreach (string text in new[] { null, string.Empty, "   ", "-", "+", "$", "1.5", "12a", "abc", "1 2", "0x" })
            {
                Assert.That(NumberText.TryParseInt64(text, out long _), Is.False, text ?? "null");
            }
        }

        [Test]
        public void Handles_the_extremes_of_the_range()
        {
            Assert.That(NumberText.ParseInt64(long.MaxValue.ToString(CultureInfo.InvariantCulture)), Is.EqualTo(long.MaxValue));
            Assert.That(NumberText.ParseInt64(long.MinValue.ToString(CultureInfo.InvariantCulture)), Is.EqualTo(long.MinValue));
        }

        [Test]
        public void Rejects_values_that_do_not_fit_in_64_bits()
        {
            Assert.That(NumberText.TryParseInt64("99999999999999999999", out long _), Is.False);
            Assert.That(NumberText.TryParseInt64("$FFFFFFFFFFFFFFFFF", out _), Is.False);
            Assert.That(NumberText.TryParseInt64("-9999999999999999999", out _), Is.False);
        }

        [Test]
        public void ParseInt64_throws_on_unreadable_text()
        {
            Assert.Throws<FormatException>(() => NumberText.ParseInt64("notanumber"));
        }

        [Test]
        public void ParseInt64Def_returns_the_default_instead_of_throwing()
        {
            Assert.That(NumberText.ParseInt64Def("-5", 0), Is.EqualTo(-5));
            Assert.That(NumberText.ParseInt64Def("notanumber", 11), Is.EqualTo(11));
            Assert.That(NumberText.ParseInt64Def(null, 11), Is.EqualTo(11));
        }

        [Test]
        public void ParseIntDef_treats_a_32_bit_overflow_as_a_failure()
        {
            // StrToIntDef's target is Integer: an out-of-range value reports the same error code
            // as unreadable text, so the default comes back rather than a truncated value.
            Assert.That(NumberText.ParseIntDef("42", 0), Is.EqualTo(42));
            Assert.That(NumberText.ParseIntDef("4294967295", -1), Is.EqualTo(-1));
            Assert.That(NumberText.ParseIntDef("-2147483648", 0), Is.EqualTo(int.MinValue));
            Assert.That(NumberText.ParseIntDef("2147483648", -1), Is.EqualTo(-1));
        }
    }
}
