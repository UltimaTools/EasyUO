// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System.Collections.Generic;
using EasyUO.Parser.Script;
using NUnit.Framework;

namespace EasyUO.Parser.Tests
{
    /// <summary>
    /// Port of the Pascal <c>EuoCallStackFormatTests.pas</c>: <c>parser/EuoCallStackFormat.pas</c>,
    /// the pure formatter behind the call-stack panel.
    ///
    /// Every case is about the *unwinding* order: which line a frame resumes at once the frame above
    /// it is listed. Getting it wrong shows a plausible listing with the wrong numbers, which a
    /// human cannot spot by eye.
    /// </summary>
    [TestFixture]
    public class CallStackFormatTests
    {
        private static string Text(IReadOnlyList<CallStackEntry> entries, int index)
        {
            return entries[index].Text;
        }

        [Test]
        public void The_base_frame_alone_is_one_entry()
        {
            ScriptList scripts = new ScriptList();
            List<CallStackEntry> entries = CallStackFormat.Format(scripts, 5);

            Assert.That(entries.Count, Is.EqualTo(1));
            Assert.That(Text(entries, 0), Is.EqualTo("#0  main  (line 5)"));
            Assert.That(entries[0].Line, Is.EqualTo(5u));
        }

        [Test]
        public void Gosub_frames_unwind_innermost_first()
        {
            ScriptList scripts = new ScriptList();
            scripts.AddSub(10, "Sub1");
            scripts.AddSub(20, "Sub2");

            List<CallStackEntry> entries = CallStackFormat.Format(scripts, 42);   // the live line in Sub2

            Assert.That(entries.Count, Is.EqualTo(3));
            Assert.That(Text(entries, 0), Is.EqualTo("#0  Sub2  (line 42)"));
            Assert.That(Text(entries, 1), Is.EqualTo("#1  Sub1  (line 20)"));
            Assert.That(Text(entries, 2), Is.EqualTo("#2  main  (line 10)"));
        }

        [Test]
        public void Call_frames_unwind_innermost_first()
        {
            ScriptList scripts = new ScriptList();
            scripts.AddCall(3, "a.txt");
            scripts.AddCall(8, "b.txt");

            List<CallStackEntry> entries = CallStackFormat.Format(scripts, 99);

            Assert.That(entries.Count, Is.EqualTo(3));
            Assert.That(Text(entries, 0), Is.EqualTo("#0  b.txt  (line 99)"));
            Assert.That(Text(entries, 1), Is.EqualTo("#1  a.txt  (line 8)"));
            Assert.That(Text(entries, 2), Is.EqualTo("#2  main  (line 3)"));
        }

        [Test]
        public void Mixed_call_and_gosub_nesting_unwinds_in_order()
        {
            ScriptList scripts = new ScriptList();
            scripts.AddSub(1, "L0Sub");
            scripts.AddCall(15, "a.txt");   // a fresh frame: L0Sub's own entry is unaffected
            scripts.AddSub(4, "L1Sub");

            List<CallStackEntry> entries = CallStackFormat.Format(scripts, 77);

            Assert.That(entries.Count, Is.EqualTo(4));
            Assert.That(Text(entries, 0), Is.EqualTo("#0  L1Sub  (line 77)"));
            Assert.That(Text(entries, 1), Is.EqualTo("#1  a.txt  (line 4)"));
            Assert.That(Text(entries, 2), Is.EqualTo("#2  L0Sub  (line 15)"));
            Assert.That(Text(entries, 3), Is.EqualTo("#3  main  (line 1)"));
        }

        /// <summary>
        /// The line numbers travel beside the text, not inside it: a panel navigates by the number,
        /// so an edit to the format string must not leave them behind.
        /// </summary>
        [Test]
        public void Every_entry_carries_its_own_line_number()
        {
            ScriptList scripts = new ScriptList();
            scripts.AddSub(1, "L0Sub");
            scripts.AddCall(15, "a.txt");
            scripts.AddSub(4, "L1Sub");

            List<CallStackEntry> entries = CallStackFormat.Format(scripts, 77);

            Assert.That(entries[0].Line, Is.EqualTo(77u));
            Assert.That(entries[1].Line, Is.EqualTo(4u));
            Assert.That(entries[2].Line, Is.EqualTo(15u));
            Assert.That(entries[3].Line, Is.EqualTo(1u));
        }

        /// <summary>Each call builds its own list; a second one does not disturb the first.</summary>
        [Test]
        public void Each_call_builds_a_fresh_list()
        {
            ScriptList scripts = new ScriptList();

            List<CallStackEntry> first = CallStackFormat.Format(scripts, 1);
            List<CallStackEntry> second = CallStackFormat.Format(scripts, 2);

            Assert.That(ReferenceEquals(first, second), Is.False);
            Assert.That(first.Count, Is.EqualTo(1));
            Assert.That(first[0].Line, Is.EqualTo(1u));
            Assert.That(second[0].Line, Is.EqualTo(2u));
        }
    }
}
