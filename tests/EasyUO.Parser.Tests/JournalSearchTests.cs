// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System.Collections.Generic;
using EasyUO.Parser.Journal;
using NUnit.Framework;

namespace EasyUO.Parser.Tests
{
    /// <summary>
    /// Port of the Pascal <c>EuoJournalSearchTests.pas</c>: <c>parser/EuoJournalSearch.pas</c>,
    /// FINDJOURNAL's window and match rules.
    ///
    /// The lines come from a list here instead of a client. Index 0 is the newest line, as the
    /// commands layer numbers them, and the fixture numbers lines so that the newest is #JIndex.
    /// </summary>
    [TestFixture]
    public class JournalSearchTests
    {
        private readonly List<(string Text, uint Colour)> lines = new List<(string, uint)>();

        private bool Entry(uint index, out string text, out uint colour)
        {
            text = string.Empty;
            colour = 0;
            if (index >= lines.Count)
            {
                return false;
            }

            text = lines[(int)index].Text;
            colour = lines[(int)index].Colour;
            return true;
        }

        /// <summary>The newest line goes first, as the scan fills its list.</summary>
        private void Say(string line, uint colour = 0)
        {
            lines.Insert(0, (line, colour));
        }

        private uint Find(long since, uint jIndex, params string[] texts)
        {
            return JournalSearch.Search(since, jIndex, 0, Entry, true, 0, texts);
        }

        [SetUp]
        public void SetUp()
        {
            lines.Clear();
        }

        [Test]
        public void A_window_from_the_newest_line_is_empty()
        {
            Assert.That(JournalSearch.Window(1000, 1000, 0), Is.Zero);
        }

        [Test]
        public void A_window_counts_the_new_lines()
        {
            Assert.That(JournalSearch.Window(1000, 1003, 0), Is.EqualTo(3));
        }

        [Test]
        public void A_window_counts_back_up_to_500()
        {
            Assert.That(JournalSearch.Window(1, 1003, 0), Is.EqualTo(1));
            Assert.That(JournalSearch.Window(100, 1003, 0), Is.EqualTo(100));
            Assert.That(JournalSearch.Window(500, 1003, 0), Is.EqualTo(100), "500 still counts back, capped");
            Assert.That(JournalSearch.Window(501, 1003, 0), Is.EqualTo(100), "501 is a running number");
            Assert.That(JournalSearch.Window(501, 503, 0), Is.EqualTo(2), "501 is a running number");
        }

        [Test]
        public void A_window_is_capped_at_100_lines()
        {
            Assert.That(JournalSearch.Window(1000, 1500, 0), Is.EqualTo(100));
            Assert.That(JournalSearch.Window(1000, 1100, 0), Is.EqualTo(100));
            Assert.That(JournalSearch.Window(1000, 1099, 0), Is.EqualTo(99));
        }

        [Test]
        public void A_window_after_a_numbering_restart_takes_all_held_lines()
        {
            Assert.That(JournalSearch.Window(1300, 1000, 0), Is.EqualTo(100));
        }

        [Test]
        public void A_window_of_zero_or_less_is_empty()
        {
            Assert.That(JournalSearch.Window(0, 1003, 0), Is.Zero);
            Assert.That(JournalSearch.Window(-5, 1003, 0), Is.Zero);
        }

        [Test]
        public void A_window_leaves_out_hidden_lines()
        {
            Assert.That(JournalSearch.Window(1000, 1003, 1001), Is.EqualTo(2));
            Assert.That(JournalSearch.Window(1000, 1003, 1000), Is.EqualTo(3));
            Assert.That(JournalSearch.Window(100, 1003, 1001), Is.EqualTo(2), "count-back too");
        }

        [Test]
        public void A_window_of_all_hidden_lines_is_empty()
        {
            Assert.That(JournalSearch.Window(1000, 1003, 1003), Is.Zero);
            Assert.That(JournalSearch.Window(1300, 1000, 1300), Is.Zero, "as SCANJOURNAL, after a restart");
        }

        [Test]
        public void Asking_for_more_lines_than_are_held_finds_the_one_held()
        {
            Say("fizzles");

            Assert.That(Find(100, 1000, "fizzles"), Is.EqualTo(1000));
            Assert.That(Find(1300, 1000, "fizzles"), Is.EqualTo(1000), "a restart with few lines held");
            Assert.That(Find(100, 1000, "other"), Is.Zero);
        }

        [Test]
        public void The_oldest_match_wins()
        {
            Say("fizzles one");   // 1001
            Say("other");         // 1002
            Say("fizzles two");   // 1003

            Assert.That(Find(1000, 1003, "fizzles"), Is.EqualTo(1001));
        }

        [Test]
        public void The_order_of_the_texts_does_not_matter()
        {
            Say("You must wait");       // 1001
            Say("The spell fizzles");   // 1002

            Assert.That(Find(1000, 1002, "fizzles", "you_must_wait"), Is.EqualTo(1001));
            Assert.That(Find(1000, 1002, "you_must_wait", "fizzles"), Is.EqualTo(1001));
        }

        [Test]
        public void A_second_text_on_an_older_line_wins()
        {
            Say("beta");    // 1001
            Say("alpha");   // 1002

            Assert.That(Find(1000, 1002, "alpha", "beta"), Is.EqualTo(1001));
        }

        [Test]
        public void Nothing_matching_answers_zero()
        {
            Say("other");
            Assert.That(Find(999, 1000, "fizzles", "you_must_wait"), Is.Zero);
        }

        [Test]
        public void Lines_before_the_bookmark_are_not_searched()
        {
            Say("fizzles");   // 1001
            Say("other");     // 1002

            Assert.That(Find(1001, 1002, "fizzles"), Is.Zero);
            Assert.That(Find(1000, 1002, "fizzles"), Is.EqualTo(1001));
        }

        [Test]
        public void Case_is_ignored()
        {
            Say("The Spell Fizzles");

            Assert.That(Find(999, 1000, "FIZZLES"), Is.EqualTo(1000));
            Assert.That(Find(999, 1000, "fizzles"), Is.EqualTo(1000));
        }

        [Test]
        public void Spaces_in_a_line_read_as_underscores()
        {
            Say("You must wait");
            Assert.That(Find(999, 1000, "you_must_wait"), Is.EqualTo(1000));
        }

        [Test]
        public void A_real_space_never_matches()
        {
            Say("You must wait");
            Assert.That(Find(999, 1000, "you must"), Is.Zero);
        }

        [Test]
        public void An_empty_text_never_matches()
        {
            Say("anything");
            Assert.That(Find(999, 1000, string.Empty), Is.Zero);
        }

        [Test]
        public void No_texts_match_nothing()
        {
            Say("anything");
            Assert.That(JournalSearch.Search(999, 1000, 0, Entry, true, 0), Is.Zero);
        }

        [Test]
        public void Walking_finds_each_match_once()
        {
            Say("fizzles a");   // 1001
            Say("other");       // 1002
            Say("fizzles b");   // 1003
            Say("fizzles c");   // 1004

            long mark = 1000;
            string got = string.Empty;
            uint hit;
            do
            {
                hit = Find(mark, 1004, "fizzles");
                if (hit > 0)
                {
                    got += hit + " ";
                    mark = hit;
                }
            }
            while (hit != 0);

            Assert.That(got, Is.EqualTo("1001 1003 1004 "));
        }

        [Test]
        public void Hidden_lines_are_not_found()
        {
            Say("fizzles a");   // 1001
            Say("fizzles b");   // 1002

            Assert.That(JournalSearch.Search(1000, 1002, 1001, Entry, true, 0, "fizzles"), Is.EqualTo(1002));
            Assert.That(JournalSearch.Search(1000, 1002, 1002, Entry, true, 0, "fizzles"), Is.Zero);
        }

        [Test]
        public void A_colour_alone_can_select_the_line()
        {
            Say("first", 33);    // 1001
            Say("second", 946);  // 1002

            Assert.That(JournalSearch.Search(1000, 1002, 0, Entry, false, 946, "*"), Is.EqualTo(1002));
            Assert.That(JournalSearch.Search(1000, 1002, 0, Entry, false, 33, "*"), Is.EqualTo(1001));
            Assert.That(JournalSearch.Search(1000, 1002, 0, Entry, false, 5, "*"), Is.Zero);
        }

        [Test]
        public void Text_and_colour_must_hold_on_the_same_line()
        {
            Say("fizzles", 33);  // 1001
            Say("other", 946);   // 1002
            Say("fizzles", 946); // 1003

            Assert.That(JournalSearch.Search(1000, 1003, 0, Entry, false, 946, "fizzles"), Is.EqualTo(1003));
        }

        [Test]
        public void The_right_text_with_the_wrong_colour_does_not_match()
        {
            Say("fizzles", 33);
            Assert.That(JournalSearch.Search(999, 1000, 0, Entry, false, 946, "fizzles"), Is.Zero);
        }

        [Test]
        public void Colour_zero_is_a_real_value()
        {
            Say("first", 33);   // 1001
            Say("second", 0);   // 1002

            Assert.That(JournalSearch.Search(1000, 1002, 0, Entry, false, 0, "*"), Is.EqualTo(1002));
        }

        [Test]
        public void An_unreadable_colour_matches_nothing()
        {
            Say("fizzles", 0);

            // The interpreter hands -1 for a colour it can't read.
            Assert.That(JournalSearch.Search(999, 1000, 0, Entry, false, -1, "fizzles"), Is.Zero);
            Assert.That(JournalSearch.Search(999, 1000, 0, Entry, false, -1, "*"), Is.Zero);
        }

        [Test]
        public void A_star_text_matches_any_line()
        {
            Say("first");    // 1001
            Say("second");   // 1002

            Assert.That(Find(1000, 1002, "*"), Is.EqualTo(1001));
            Assert.That(Find(1001, 1002, "*"), Is.EqualTo(1002));
            Assert.That(Find(1002, 1002, "*"), Is.Zero);
        }

        [Test]
        public void A_star_among_other_texts_matches_any_line()
        {
            Say("first");

            Assert.That(Find(999, 1000, "fizzles", "*"), Is.EqualTo(1000));
            Assert.That(Find(999, 1000, "*", "fizzles"), Is.EqualTo(1000));
        }

        [Test]
        public void A_star_matches_a_held_empty_line()
        {
            Say(string.Empty);
            Assert.That(Find(999, 1000, "*"), Is.EqualTo(1000));
        }

        [Test]
        public void A_star_never_matches_past_the_last_line()
        {
            Assert.That(Find(100, 1000, "*"), Is.Zero, "nothing held");

            Say("only");   // 1000, the one line held
            Assert.That(Find(100, 1000, "*"), Is.EqualTo(1000));
            Assert.That(Find(1000, 1000, "*"), Is.Zero);
        }

        [Test]
        public void A_star_inside_a_text_is_literal()
        {
            Say("You must wait");   // 1001
            Say("*sighs*");         // 1002

            Assert.That(Find(1000, 1002, "you_*_wait"), Is.Zero);
            Assert.That(Find(1000, 1002, "*sighs*"), Is.EqualTo(1002));
            Assert.That(Find(1000, 1002, "*sigh"), Is.EqualTo(1002), "those characters, anywhere in the line");
            Assert.That(Find(1000, 1002, "*yawns*"), Is.Zero);
        }
    }
}
