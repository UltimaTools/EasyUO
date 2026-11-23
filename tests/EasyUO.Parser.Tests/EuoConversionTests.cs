// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using EasyUO.Common.Graphics;
using EasyUO.Parser.Text;
using NUnit.Framework;

namespace EasyUO.Parser.Tests
{
    /// <summary>
    /// Port of tests/EuoConversionTests.pas, case for case, plus the two quirks that the Pascal
    /// suite leaves to comments: the Cardinal truncation in <c>SToCDef</c> and the self-replacing
    /// loop in <c>ReplaceStr</c>.
    /// </summary>
    [TestFixture]
    public class EuoConversionTests
    {
        [Test]
        public void IsNumber_accepts_plain_decimal()
        {
            Assert.That(EuoConversion.IsNumber("12345"), Is.True);

            // "Allows sloppy format": surrounding whitespace is trimmed first.
            Assert.That(EuoConversion.IsNumber("  42  "), Is.True);
        }

        [Test]
        public void IsNumber_accepts_hexadecimal()
        {
            Assert.That(EuoConversion.IsNumber("$1F4"), Is.True);
            Assert.That(EuoConversion.IsNumber("$abc"), Is.True);
        }

        [Test]
        public void IsNumber_accepts_a_signed_decimal()
        {
            Assert.That(EuoConversion.IsNumber("-123"), Is.True);
            Assert.That(EuoConversion.IsNumber("+123"), Is.True);
        }

        [Test]
        public void IsNumber_rejects_empty_text()
        {
            Assert.That(EuoConversion.IsNumber(string.Empty), Is.False);
            Assert.That(EuoConversion.IsNumber("   "), Is.False);
            Assert.That(EuoConversion.IsNumber(null), Is.False);
        }

        [Test]
        public void IsNumber_rejects_a_lone_sign()
        {
            Assert.That(EuoConversion.IsNumber("-"), Is.False);
            Assert.That(EuoConversion.IsNumber("+"), Is.False);
            Assert.That(EuoConversion.IsNumber("$"), Is.False);
        }

        [Test]
        public void IsNumber_rejects_bad_characters()
        {
            Assert.That(EuoConversion.IsNumber("12a"), Is.False);
            Assert.That(EuoConversion.IsNumber("1.5"), Is.False);
            Assert.That(EuoConversion.IsNumber("$1G"), Is.False);
        }

        [Test]
        public void IsNumber_caps_length_per_spelling()
        {
            // The caps count characters, not value: 18 plain digits always fit an Int64, and a
            // signed literal gets one more for its sign.
            Assert.That(EuoConversion.IsNumber("1234567890123456789"), Is.False,
                "19-digit plain decimal exceeds the 18-digit cap");
            Assert.That(EuoConversion.IsNumber("+123456789012345678"), Is.True,
                "19-character signed decimal is within its own 19-character cap");
            Assert.That(EuoConversion.IsNumber("$12345678901234567"), Is.False,
                "18 characters ($ plus 17 hex digits) exceeds the 16-character cap");
        }

        [Test]
        public void ReplaceStr_replaces_a_single_occurrence()
        {
            Assert.That(EuoConversion.ReplaceStr("hello $ world", "$", "CRLF"), Is.EqualTo("hello CRLF world"));
        }

        [Test]
        public void ReplaceStr_replaces_every_occurrence()
        {
            Assert.That(EuoConversion.ReplaceStr("a b c", " ", "-"), Is.EqualTo("a-b-c"));
        }

        [Test]
        public void ReplaceStr_leaves_text_without_a_match_alone()
        {
            Assert.That(EuoConversion.ReplaceStr("unchanged", "$", "X"), Is.EqualTo("unchanged"));
        }

        [Test]
        public void SToCDef_reads_a_number()
        {
            Assert.That(EuoConversion.SToCDef("42", 0), Is.EqualTo(42u));
        }

        [Test]
        public void SToCDef_rejects_negative_values()
        {
            // A Cardinal cannot hold a negative, so the default comes back.
            Assert.That(EuoConversion.SToCDef("-5", 99), Is.EqualTo(99u));
        }

        [Test]
        public void SToCDef_returns_the_default_for_unreadable_text()
        {
            Assert.That(EuoConversion.SToCDef("notanumber", 7), Is.EqualTo(7u));
        }

        [Test]
        public void SToCDef_truncates_a_value_wider_than_32_bits()
        {
            // Preserved quirk: the original assigns an Int64 to a Cardinal with range checking
            // off, so 2^32 becomes 0 and 2^32+1 becomes 1. Scripts that pass huge numbers get the
            // wrapped value, and that is the behaviour being ported.
            Assert.That(EuoConversion.SToCDef("4294967296", 5), Is.EqualTo(0u));
            Assert.That(EuoConversion.SToCDef("4294967297", 5), Is.EqualTo(1u));
            Assert.That(EuoConversion.SToCDef("$FFFFFFFF", 5), Is.EqualTo(4294967295u));
        }

        [Test]
        public void SToCDef_reports_conversion_success()
        {
            Assert.That(EuoConversion.SToCDef("42", 0, out bool ok), Is.EqualTo(42u));
            Assert.That(ok, Is.True);

            EuoConversion.SToCDef("", 0, out ok);
            Assert.That(ok, Is.False);
        }

        [Test]
        public void SToI64Def_keeps_a_negative_value()
        {
            Assert.That(EuoConversion.SToI64Def("-5", 0), Is.EqualTo(-5L));
        }

        [Test]
        public void Sys26_zero_is_YC()
        {
            // Self-confirming against the interpreter's own #EnemyID getter, which special-cases
            // exactly 'YC' back to 'N/A'.
            Assert.That(EuoConversion.CardToSys26(0), Is.EqualTo("YC"));
            Assert.That(EuoConversion.Sys26ToCard("YC"), Is.EqualTo(0u));
        }

        [Test]
        public void Sys26_one_is_XC()
        {
            Assert.That(EuoConversion.CardToSys26(1), Is.EqualTo("XC"));
            Assert.That(EuoConversion.Sys26ToCard("XC"), Is.EqualTo(1u));
        }

        [Test]
        public void Sys26_round_trips()
        {
            uint[] values = { 12345, 1, 0xFFFFFFFF, 1000000, 42 };
            foreach (uint value in values)
            {
                Assert.That(EuoConversion.Sys26ToCard(EuoConversion.CardToSys26(value)), Is.EqualTo(value), value.ToString());
            }
        }

        [Test]
        public void Sys26_is_case_insensitive()
        {
            Assert.That(EuoConversion.Sys26ToCard("yc"), Is.EqualTo(EuoConversion.Sys26ToCard("YC")));
        }

        [Test]
        public void Sys26_rejects_characters_outside_the_alphabet()
        {
            EuoConversion.Sys26ToCard("1", out bool converted);

            Assert.That(converted, Is.False);
        }

        [Test]
        public void Sys26ToStr_formats_the_decoded_number()
        {
            Assert.That(EuoConversion.Sys26ToStr("YC"), Is.EqualTo("0"));
            Assert.That(EuoConversion.Sys26ToStr("not a number"), Is.EqualTo(string.Empty));
        }

        [Test]
        public void StrToSys26_rejects_out_of_range_numbers()
        {
            Assert.That(EuoConversion.StrToSys26("-1"), Is.EqualTo(string.Empty));
            Assert.That(EuoConversion.StrToSys26("4294967296"), Is.EqualTo(string.Empty));
            Assert.That(EuoConversion.StrToSys26("0"), Is.EqualTo("YC"));
        }

        [Test]
        public void SToCol_reads_a_number()
        {
            Assert.That(EuoConversion.SToCol("255"), Is.EqualTo(255));
        }

        [Test]
        public void SToCol_resolves_a_colour_name()
        {
            Assert.That(EuoConversion.SToCol("Red", out bool converted), Is.EqualTo(VclColor.Red));
            Assert.That(converted, Is.True);
        }

        [Test]
        public void SToCol_rejects_an_unknown_name()
        {
            EuoConversion.SToCol("NotAColorName123", out bool converted);

            Assert.That(converted, Is.False);
        }
    }
}
