// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using EasyUO.Common.Collections;
using EasyUO.Parser.Script;
using NUnit.Framework;

namespace EasyUO.Parser.Tests
{
    /// <summary>
    /// Port of the Pascal <c>EuoScriptStackTests.pas</c>: <c>parser/EuoScriptStack.pas</c>'s
    /// <c>TScriptList</c> -- the frame state, on its own, with no interpreter involved.
    ///
    /// Two of these cases exist for quirks: the GOSUB cap is 1001 (not 1000) because the check runs
    /// before the level is bumped, and frame 0's return line is 0 and meaningless by design.
    /// </summary>
    [TestFixture]
    public class ScriptStackTests
    {
        [Test]
        public void A_new_list_is_the_main_frame_at_level_zero()
        {
            ScriptList list = new ScriptList();

            Assert.That(list.CallLevel, Is.Zero);
            Assert.That(list.ScrName, Is.EqualTo("main"));
        }

        [Test]
        public void A_call_pushes_a_frame()
        {
            ScriptList list = new ScriptList();
            list.AddCall(5, "sub.txt");

            Assert.That(list.CallLevel, Is.EqualTo(1));
            Assert.That(list.ScrName, Is.EqualTo("sub.txt"));
        }

        [Test]
        public void A_call_pop_answers_its_return_line()
        {
            ScriptList list = new ScriptList();
            list.AddCall(42, "sub.txt");

            Assert.That(list.DelCall(), Is.EqualTo(42));
            Assert.That(list.CallLevel, Is.Zero);
            Assert.That(list.ScrName, Is.EqualTo("main"));
        }

        [Test]
        public void A_call_pop_at_the_base_frame_does_nothing()
        {
            ScriptList list = new ScriptList();

            Assert.That(
                list.DelCall(),
                Is.Zero,
                "the restart path relies on CallLevel staying 0 rather than DelCall acting");
            Assert.That(list.CallLevel, Is.Zero);
        }

        [Test]
        public void Each_frame_has_its_own_script_lines()
        {
            ScriptList list = new ScriptList();
            list.Scr.Add("main line");

            list.AddCall(0, "sub");
            Assert.That(list.Scr.Count, Is.Zero, "a new frame starts with an empty script list");
            list.Scr.Add("sub line");

            list.DelCall();
            Assert.That(list.Scr.Count, Is.EqualTo(1), "popping restores the caller's own lines");
            Assert.That(list.Scr[0], Is.EqualTo("main line"));
        }

        [Test]
        public void A_gosub_push_and_pop_round_trips()
        {
            ScriptList list = new ScriptList();
            list.AddSub(10, "MySub");

            Assert.That(list.SubLevel, Is.EqualTo(1));
            Assert.That(list.DelSub(), Is.EqualTo(10));
            Assert.That(list.SubLevel, Is.Zero);
        }

        [Test]
        public void A_new_call_frame_starts_with_an_empty_gosub_stack()
        {
            ScriptList list = new ScriptList();
            list.AddSub(1, "A");
            list.AddSub(2, "B");
            Assert.That(list.SubLevel, Is.EqualTo(2));

            list.AddCall(0, "sub");
            Assert.That(list.SubLevel, Is.Zero);
        }

        /// <summary>
        /// The original's own quirk: the cap check runs before the level is incremented, so the
        /// 1001st add still goes through and only the 1002nd starts trimming the oldest.
        /// Steady-state cap is 1001, not a round 1000.
        /// </summary>
        [Test]
        public void The_gosub_stack_caps_at_1001()
        {
            ScriptList list = new ScriptList();

            for (int i = 1; i <= 1001; i++)
            {
                list.AddSub((uint)i, "F" + i);
            }

            Assert.That(list.SubLevel, Is.EqualTo(1001), "1001 adds, none capped yet");

            list.AddSub(1002, "F1002");
            Assert.That(list.SubLevel, Is.EqualTo(1001), "the 1002nd add trims the oldest");

            Assert.That(list.SubCount(0), Is.EqualTo(1001));
            Assert.That(list.SubName(0, 0), Is.EqualTo("F2"), "the oldest entry was the one dropped");
            Assert.That(list.SubLine(0, 0), Is.EqualTo(2u));
            Assert.That(list.DelSub(), Is.EqualTo(1002u), "newest first");
        }

        [Test]
        public void Clearing_drops_every_frame_above_the_base()
        {
            ScriptList list = new ScriptList();
            list.AddCall(0, "a");
            list.AddCall(0, "b");
            Assert.That(list.CallLevel, Is.EqualTo(2));

            list.Clear();

            Assert.That(list.CallLevel, Is.Zero);
            Assert.That(list.ScrName, Is.EqualTo("main"));
        }

        /// <summary>
        /// The info list is searched by lower bound with <c>FindSortedPos</c>, never by an exact
        /// match: the interpreter looks for a numeric prefix ("5 "), which is never equal to the
        /// full entry ("5 FOR X 10 + 6"), and uses only the returned position.
        /// </summary>
        [Test]
        public void The_info_list_supports_the_lower_bound_pattern()
        {
            ScriptList list = new ScriptList();
            list.Info.InsertObject(0, "5 FOR X 10 + 6", 5);

            Assert.That(
                SortedSearch.FindSortedPos(list.Info.Keys, "5 ", out int position),
                Is.False,
                "a bare prefix is never an exact match against the full entry");
            Assert.That(position, Is.Zero, "but the position is still the right lower bound");
            Assert.That(list.Info.ObjectAt(position), Is.EqualTo(5u));
        }

        [Test]
        public void Call_lines_are_stored_per_frame()
        {
            ScriptList list = new ScriptList();

            Assert.That(list.CallLines(0), Is.Zero, "frame 0 has no caller, but must not raise");

            list.AddCall(7, "a.txt");
            Assert.That(list.CallLines(1), Is.EqualTo(7u));
            list.AddCall(20, "b.txt");
            Assert.That(list.CallLines(2), Is.EqualTo(20u));
            Assert.That(list.CallLines(1), Is.EqualTo(7u), "per-index storage, not a single last line");

            list.DelCall();
            Assert.That(list.CallLevel, Is.EqualTo(1));
            Assert.That(list.CallLines(1), Is.EqualTo(7u), "popping frame 2 leaves frame 1's line alone");
        }

        [Test]
        public void The_gosub_accessors_enumerate_a_levels_stack_oldest_first()
        {
            ScriptList list = new ScriptList();
            list.AddSub(3, "First");
            list.AddSub(9, "Second");

            Assert.That(list.SubCount(0), Is.EqualTo(2));
            Assert.That(list.SubName(0, 0), Is.EqualTo("First"));
            Assert.That(list.SubLine(0, 0), Is.EqualTo(3u));
            Assert.That(list.SubName(0, 1), Is.EqualTo("Second"));
            Assert.That(list.SubLine(0, 1), Is.EqualTo(9u));
        }

        [Test]
        public void Each_call_level_keeps_its_own_gosub_stack()
        {
            ScriptList list = new ScriptList();
            list.AddSub(1, "A");

            list.AddCall(0, "sub.txt");
            list.AddSub(5, "B");

            Assert.That(list.SubCount(0), Is.EqualTo(1), "level 0's stack is untouched");
            Assert.That(list.SubName(0, 0), Is.EqualTo("A"));
            Assert.That(list.SubCount(1), Is.EqualTo(1));
            Assert.That(list.SubName(1, 0), Is.EqualTo("B"));
        }
    }
}
