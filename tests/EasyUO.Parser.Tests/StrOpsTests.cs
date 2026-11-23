// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using EasyUO.Parser.Text;
using NUnit.Framework;

namespace EasyUO.Parser.Tests
{
    /// <summary>
    /// Tests for <c>parser/EuoStrOps.pas</c>: STR REPLACE, STR PART and STR TRIM's text work.
    ///
    /// The Pascal package has no test file for this unit; the cases below are derived from its
    /// documented contract -- case-insensitive matching that returns the text's own case, ASCII
    /// upper-casing that keeps positions, '_' distinct from a real space, and the field arithmetic
    /// (edge and doubled separators make empty fields).
    /// </summary>
    [TestFixture]
    public class StrOpsTests
    {
        [Test]
        public void Replace_all_is_case_insensitive_and_keeps_the_texts_case()
        {
            Assert.That(StrOps.ReplaceAll("The Spell Fizzles", "SPELL", "potion"), Is.EqualTo("The potion Fizzles"));
            Assert.That(StrOps.ReplaceAll("aAa", "a", "b"), Is.EqualTo("bbb"));
        }

        [Test]
        public void Replace_all_does_not_overlap()
        {
            Assert.That(StrOps.ReplaceAll("aaaa", "aa", "b"), Is.EqualTo("bb"));
        }

        [Test]
        public void The_replacement_is_never_rescanned()
        {
            Assert.That(StrOps.ReplaceAll("a", "a", "aa"), Is.EqualTo("aa"));
            Assert.That(StrOps.ReplaceAll("x", "x", "xyx"), Is.EqualTo("xyx"));
        }

        [Test]
        public void An_empty_search_replaces_nothing()
        {
            Assert.That(StrOps.ReplaceAll("abc", string.Empty, "z"), Is.EqualTo("abc"));
        }

        [Test]
        public void A_missing_search_leaves_the_text_alone()
        {
            Assert.That(StrOps.ReplaceAll("abc", "z", "q"), Is.EqualTo("abc"));
        }

        [Test]
        public void Fields_are_counted_from_one()
        {
            Assert.That(StrOps.Field("a,b,c", ",", 1), Is.EqualTo("a"));
            Assert.That(StrOps.Field("a,b,c", ",", 2), Is.EqualTo("b"));
            Assert.That(StrOps.Field("a,b,c", ",", 3), Is.EqualTo("c"));
            Assert.That(StrOps.Field("a,b,c", ",", 4), Is.EqualTo(StrOps.NoField));
        }

        [Test]
        public void Edge_and_doubled_separators_make_empty_fields()
        {
            Assert.That(StrOps.Field(",a", ",", 1), Is.EqualTo(string.Empty));
            Assert.That(StrOps.Field("a,", ",", 2), Is.EqualTo(string.Empty));
            Assert.That(StrOps.Field("a,,b", ",", 2), Is.EqualTo(string.Empty));
            Assert.That(StrOps.Field("a,,b", ",", 3), Is.EqualTo("b"));
        }

        [Test]
        public void A_field_number_below_one_is_not_a_field()
        {
            Assert.That(StrOps.Field("a,b", ",", 0), Is.EqualTo(StrOps.NoField));
            Assert.That(StrOps.Field("a,b", ",", -3), Is.EqualTo(StrOps.NoField));
        }

        [Test]
        public void Fields_match_without_regard_to_case()
        {
            Assert.That(StrOps.Field("a-B-c", "-B-", 2), Is.EqualTo("c"));
        }

        [Test]
        public void An_empty_separator_makes_the_text_its_only_field()
        {
            Assert.That(StrOps.Field("abc", string.Empty, 1), Is.EqualTo("abc"));
            Assert.That(StrOps.Field("abc", string.Empty, 2), Is.EqualTo(StrOps.NoField));
        }

        [Test]
        public void Trimming_removes_the_set_from_both_ends()
        {
            Assert.That(StrOps.TrimChars("  _text_  ", StrOps.DefaultTrim), Is.EqualTo("text"));
            Assert.That(StrOps.TrimChars("__a_b__", "_"), Is.EqualTo("a_b"));
        }

        [Test]
        public void Trimming_ignores_case()
        {
            Assert.That(StrOps.TrimChars("xTextX", "x"), Is.EqualTo("Text"));
        }

        [Test]
        public void An_empty_trim_set_strips_nothing()
        {
            Assert.That(StrOps.TrimChars("  text  ", string.Empty), Is.EqualTo("  text  "));
        }

        [Test]
        public void A_text_of_only_trim_characters_becomes_empty()
        {
            Assert.That(StrOps.TrimChars("___", "_"), Is.EqualTo(string.Empty));
        }

        [Test]
        public void An_underscore_does_not_match_a_real_space()
        {
            Assert.That(StrOps.TrimChars(" a ", "_"), Is.EqualTo(" a "));
            Assert.That(StrOps.TrimChars("_a_", " "), Is.EqualTo("_a_"));
        }
    }
}
