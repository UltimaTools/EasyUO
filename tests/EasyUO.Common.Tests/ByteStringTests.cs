// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using EasyUO.Common.Text;
using NUnit.Framework;

namespace EasyUO.Common.Tests
{
    /// <summary>
    /// The Pascal string operations the interpreter is written against. Each case here is a
    /// behaviour some ported call site depends on, so a failure means scripts would see
    /// different text, not just a differently-shaped API.
    /// </summary>
    [TestFixture]
    public class ByteStringTests
    {
        [Test]
        public void Trim_strips_every_character_up_to_space_from_both_ends()
        {
            // Pascal's Trim is "while S[i] <= ' '", not .NET's whitespace set: tabs, CR, LF and
            // NUL go with the spaces. Getting this wrong shows up in item names and journal text.
            Assert.That(ByteString.Trim("  \t\r\n abc \0 "), Is.EqualTo("abc"));
        }

        [Test]
        public void Trim_keeps_interior_whitespace_and_high_bytes()
        {
            // 0xA0 is above space, so it survives -- as it does in the Pascal build.
            Assert.That(ByteString.Trim(" a b\u00A0"), Is.EqualTo("a b\u00A0"));
        }

        [Test]
        public void Trim_of_blank_text_is_empty()
        {
            Assert.That(ByteString.Trim(null), Is.EqualTo(string.Empty));
            Assert.That(ByteString.Trim(string.Empty), Is.EqualTo(string.Empty));
            Assert.That(ByteString.Trim("   "), Is.EqualTo(string.Empty));
        }

        [Test]
        public void TrimLeft_and_TrimRight_are_the_two_halves()
        {
            Assert.That(ByteString.TrimLeft("  a  "), Is.EqualTo("a  "));
            Assert.That(ByteString.TrimRight("  a  "), Is.EqualTo("  a"));
        }

        [Test]
        public void Pos_is_one_based_and_zero_when_absent()
        {
            Assert.That(ByteString.Pos("b", "abc"), Is.EqualTo(2));
            Assert.That(ByteString.Pos("abc", "abc"), Is.EqualTo(1));
            Assert.That(ByteString.Pos("z", "abc"), Is.EqualTo(0));
            Assert.That(ByteString.Pos("abc", string.Empty), Is.EqualTo(0));
        }

        [Test]
        public void Pos_finds_the_first_of_several_occurrences()
        {
            Assert.That(ByteString.Pos("ab", "abab"), Is.EqualTo(1));
            Assert.That(ByteString.LastPos("ab", "abab"), Is.EqualTo(3));
        }

        [Test]
        public void Pos_of_an_empty_search_is_one()
        {
            // Documented Delphi behaviour ("matches at the start"). No ported call site passes an
            // empty needle, but the callers that could must not disagree with each other.
            Assert.That(ByteString.Pos(string.Empty, "abc"), Is.EqualTo(1));
        }

        [Test]
        public void LastPos_of_an_empty_search_is_the_end_position()
        {
            // The mirror of the case above: the last match of nothing is after the last
            // character, so the answer is Length + 1.
            Assert.That(ByteString.LastPos(string.Empty, "abc"), Is.EqualTo(4));
        }

        [Test]
        public void Pos_counts_bytes_not_utf16_units()
        {
            // Byte-string invariant: one char per byte, so an accented byte is one position wide
            // and the position after it is what the Pascal build would compute.
            string text = Latin1.FromBytes(new byte[] { 0xE9, (byte)'a', (byte)'b' });

            Assert.That(text.Length, Is.EqualTo(3));
            Assert.That(ByteString.Pos("a", text), Is.EqualTo(2));
        }

        [Test]
        public void Copy_is_one_based_and_clamps_to_the_end()
        {
            Assert.That(ByteString.Copy("abcdef", 2, 3), Is.EqualTo("bcd"));
            Assert.That(ByteString.Copy("abcdef", 5, 99), Is.EqualTo("ef"));
            Assert.That(ByteString.Copy("abcdef", 1, 0), Is.EqualTo(string.Empty));
            Assert.That(ByteString.Copy("abcdef", 7, 2), Is.EqualTo(string.Empty));
        }

        [Test]
        public void Copy_below_index_one_shifts_the_count()
        {
            // Preserved FPC quirk: the count is reduced by the overshoot rather than the index
            // being clamped. Ported expressions rely on the shape, so it comes along.
            Assert.That(ByteString.Copy("abc", 0, 2), Is.EqualTo("a"));
            Assert.That(ByteString.Copy("abc", 0, 3), Is.EqualTo("ab"));
            Assert.That(ByteString.Copy("abc", -1, 3), Is.EqualTo("a"));
            Assert.That(ByteString.Copy("abc", -1, 2), Is.EqualTo(string.Empty));
        }

        [Test]
        public void Delete_removes_a_range_and_ignores_nonsense()
        {
            Assert.That(ByteString.Delete("abcdef", 2, 3), Is.EqualTo("aef"));
            Assert.That(ByteString.Delete("abcdef", 5, 99), Is.EqualTo("abcd"));
            Assert.That(ByteString.Delete("abcdef", 0, 2), Is.EqualTo("abcdef"));
            Assert.That(ByteString.Delete("abcdef", 8, 2), Is.EqualTo("abcdef"));
            Assert.That(ByteString.Delete("abcdef", 2, 0), Is.EqualTo("abcdef"));
        }

        [Test]
        public void Insert_places_text_before_the_one_based_index()
        {
            Assert.That(ByteString.Insert("XY", "abcdef", 1), Is.EqualTo("XYabcdef"));
            Assert.That(ByteString.Insert("XY", "abcdef", 3), Is.EqualTo("abXYcdef"));
            Assert.That(ByteString.Insert("XY", "abcdef", 7), Is.EqualTo("abcdefXY"));
            Assert.That(ByteString.Insert("XY", "abcdef", 99), Is.EqualTo("abcdefXY"));
            Assert.That(ByteString.Insert("XY", string.Empty, 1), Is.EqualTo("XY"));
        }

        [Test]
        public void ReplaceAll_replaces_every_occurrence()
        {
            // The memo newline escape: the interpreter stores line breaks as '$'.
            Assert.That(ByteString.ReplaceAll("a$b$", "$", "\r\n"), Is.EqualTo("a\r\nb\r\n"));
            Assert.That(ByteString.ReplaceAll("a b c", " ", "-"), Is.EqualTo("a-b-c"));
            Assert.That(ByteString.ReplaceAll("unchanged", "$", "X"), Is.EqualTo("unchanged"));
        }

        [Test]
        public void ReplaceAll_does_not_rescan_what_it_inserted()
        {
            // Deliberate: the Pascal ReplaceStr loop would never finish here. No call site can
            // reach that shape, so the helper is allowed to terminate; the ported ReplaceStr
            // keeps the loop so the difference stays visible instead of being silently repaired.
            Assert.That(ByteString.ReplaceAll("a", "a", "aa"), Is.EqualTo("aa"));
        }

        [Test]
        public void ReplaceAll_with_an_empty_search_is_a_no_op()
        {
            Assert.That(ByteString.ReplaceAll("abc", string.Empty, "X"), Is.EqualTo("abc"));
        }

        [Test]
        public void Casing_is_ascii_only_and_length_preserving()
        {
            Assert.That(ByteString.UpperCase("aBc\u00E9\u00DF"), Is.EqualTo("ABC\u00E9\u00DF"));
            Assert.That(ByteString.LowerCase("AbC\u00C9"), Is.EqualTo("abc\u00C9"));
        }

        [Test]
        public void SameText_and_CompareText_fold_ascii_case_only()
        {
            Assert.That(ByteString.SameText("FindItem", "finditem"), Is.True);
            Assert.That(ByteString.SameText("abc", "abcd"), Is.False);
            Assert.That(ByteString.CompareText("abc", "ABD"), Is.LessThan(0));
            Assert.That(ByteString.CompareText("Abc", "abc"), Is.EqualTo(0));
            Assert.That(ByteString.CompareText("ab", "abc"), Is.LessThan(0));
        }

        [Test]
        public void StartsText_is_a_case_insensitive_prefix_test()
        {
            Assert.That(ByteString.StartsText("cl", "clRed"), Is.True);
            Assert.That(ByteString.StartsText("CL", "clRed"), Is.True);
            Assert.That(ByteString.StartsText("clRed", "cl"), Is.False);
        }

        [Test]
        public void QuotedStr_doubles_inner_quotes()
        {
            Assert.That(ByteString.QuotedStr("it's"), Is.EqualTo("'it''s'"));
            Assert.That(ByteString.QuotedStr(string.Empty), Is.EqualTo("''"));
            Assert.That(ByteString.QuotedStr(null), Is.EqualTo("''"));
        }

        [Test]
        public void StringOfChar_repeats_a_byte()
        {
            Assert.That(ByteString.StringOfChar(' ', 3), Is.EqualTo("   "));
            Assert.That(ByteString.StringOfChar(' ', 0), Is.EqualTo(string.Empty));
            Assert.That(ByteString.StringOfChar(' ', -1), Is.EqualTo(string.Empty));
        }
    }
}
