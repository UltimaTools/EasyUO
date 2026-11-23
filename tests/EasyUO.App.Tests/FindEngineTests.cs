// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using EasyUO.App.Find;
using NUnit.Framework;

namespace EasyUO.App.Tests
{
    /// <summary>
    /// The Find/Replace engine: literal and regex search, case, whole word, direction, empty
    /// regex matches and group-aware replacement. Headless, so it runs without a tab.
    /// </summary>
    [TestFixture]
    public class FindEngineTests
    {
        private static FindSettings Literal(string text)
        {
            return new FindSettings { FindText = text, MatchCase = true };
        }

        [Test]
        public void A_literal_search_finds_the_next_and_the_previous_match()
        {
            string text = "alpha beta alpha";
            FindSettings settings = Literal("alpha");

            Assert.That(
                FindEngine.TryFind(text, 0, text.Length, settings, false, out FindMatch next),
                Is.True);
            Assert.That(next.Start, Is.EqualTo(0));

            Assert.That(
                FindEngine.TryFind(text, 1, text.Length, settings, false, out next),
                Is.True);
            Assert.That(next.Start, Is.EqualTo(11));

            Assert.That(
                FindEngine.TryFind(text, 0, text.Length, settings, true, out FindMatch previous),
                Is.True);
            Assert.That(previous.Start, Is.EqualTo(11));
        }

        [Test]
        public void Overlapping_matches_are_reachable()
        {
            string text = "aaa";
            FindSettings settings = Literal("aa");

            Assert.That(FindEngine.TryFind(text, 0, text.Length, settings, false, out FindMatch first), Is.True);
            Assert.That(first.Start, Is.EqualTo(0));

            Assert.That(FindEngine.TryFind(text, 1, text.Length, settings, false, out FindMatch second), Is.True);
            Assert.That(second.Start, Is.EqualTo(1));
        }

        [Test]
        public void Case_sensitivity_is_optional()
        {
            string text = "Alpha alpha";
            FindSettings sensitive = Literal("alpha");
            FindSettings insensitive = Literal("alpha");
            insensitive.MatchCase = false;

            Assert.That(FindEngine.TryFind(text, 0, text.Length, sensitive, false, out FindMatch match), Is.True);
            Assert.That(match.Start, Is.EqualTo(6));

            Assert.That(FindEngine.TryFind(text, 0, text.Length, insensitive, false, out match), Is.True);
            Assert.That(match.Start, Is.EqualTo(0));
        }

        [Test]
        public void Whole_word_skips_a_longer_word()
        {
            string text = "find finding";
            FindSettings settings = Literal("find");
            settings.WholeWord = true;

            Assert.That(FindEngine.TryFind(text, 0, text.Length, settings, false, out FindMatch match), Is.True);
            Assert.That(match.Start, Is.EqualTo(0));

            Assert.That(FindEngine.TryFind(text, 1, text.Length, settings, false, out match), Is.False);
        }

        [Test]
        public void A_regex_replacement_expands_its_groups()
        {
            string text = "Credzba@Eventine";
            FindSettings settings = new FindSettings
            {
                FindText = @"(\w+)@(\w+)",
                ReplaceText = "$2/$1",
                RegularExpression = true,
                MatchCase = true,
            };

            Assert.That(FindEngine.TryFind(text, 0, text.Length, settings, false, out FindMatch match), Is.True);
            Assert.That(FindEngine.ReplacementFor(settings, match), Is.EqualTo("Eventine/Credzba"));
        }

        [Test]
        public void Replace_all_reports_how_many_it_changed()
        {
            FindSettings settings = Literal("a");
            settings.ReplaceText = "b";

            string replaced = FindEngine.ReplaceAll("a b a", 0, 5, settings, out int count);

            Assert.That(replaced, Is.EqualTo("b b b"));
            Assert.That(count, Is.EqualTo(2));
        }

        [Test]
        public void Replace_all_respects_the_selected_range()
        {
            FindSettings settings = Literal("a");

            string replaced = FindEngine.ReplaceAll("a b a", 0, 1, settings, out int count);

            Assert.That(replaced, Is.EqualTo(" b a"));
            Assert.That(count, Is.EqualTo(1));
        }

        [Test]
        public void An_empty_regex_match_is_never_returned()
        {
            FindSettings settings = new FindSettings
            {
                FindText = "^",
                RegularExpression = true,
            };

            Assert.That(FindEngine.TryFind("one\ntwo", 0, 7, settings, false, out _), Is.False);
        }

        [Test]
        public void A_bad_regex_is_reported_and_not_thrown()
        {
            FindSettings settings = new FindSettings
            {
                FindText = "(",
                RegularExpression = true,
            };

            Assert.That(FindEngine.Validate(settings, out string error), Is.False);
            Assert.That(error, Is.Not.Empty);
        }

        [Test]
        public void Count_matches_in_a_range()
        {
            FindSettings settings = Literal("a");

            Assert.That(FindEngine.Count("a b a", 0, 5, settings), Is.EqualTo(2));
            Assert.That(FindEngine.Count("a b a", 0, 1, settings), Is.EqualTo(1));
        }
    }
}
