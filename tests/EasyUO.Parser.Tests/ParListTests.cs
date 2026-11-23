// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using EasyUO.Parser.Script;
using NUnit.Framework;

namespace EasyUO.Parser.Tests
{
    /// <summary>
    /// Port of the Pascal <c>EuoTokensTests.pas</c>: <c>parser/EuoTokens.pas</c>'s token list.
    ///
    /// The list's reason to exist is the out-of-range answer: a command handler reads optional
    /// trailing arguments without a bounds check, so index 5 of a one-token line must answer an
    /// empty record rather than raise. That behaviour is the subject of half these cases.
    /// </summary>
    [TestFixture]
    public class ParListTests
    {
        [Test]
        public void A_new_list_is_empty()
        {
            ParList list = new ParList();
            Assert.That(list.Count, Is.Zero);
        }

        [Test]
        public void Added_tokens_are_readable()
        {
            ParList list = new ParList();
            list.AddNew();
            list[0].Str = "SET";
            list[0].StrU = "SET";
            list[0].Int = -1;
            list[0].IntValid = false;

            Assert.That(list.Count, Is.EqualTo(1));
            Assert.That(list[0].Str, Is.EqualTo("SET"));
        }

        [Test]
        public void An_index_past_the_end_answers_a_fresh_empty_record()
        {
            ParList list = new ParList();
            list.AddNew();
            list[0].Str = "X";

            // Index 5 is out of range on a one-element list: the shared empty record, not a crash.
            Assert.That(list[5].Str, Is.Empty);
            Assert.That(list[5].Int, Is.EqualTo(-1));
            Assert.That(list[5].IntValid, Is.False);
            Assert.That(list[5].CardValid, Is.False);
        }

        /// <summary>
        /// The record is reset on every out-of-range access, not just the first: a handler that
        /// writes to it (the Pascal read a pointer) must not see its last value next time.
        /// </summary>
        [Test]
        public void The_empty_record_is_reset_before_it_is_answered_again()
        {
            ParList list = new ParList();
            list.AddNew();

            list[3].Str = "left over";
            list[3].Int = 99;
            list[3].IntValid = true;

            Assert.That(list[4].Str, Is.Empty);
            Assert.That(list[4].Int, Is.EqualTo(-1));
            Assert.That(list[4].IntValid, Is.False);
            Assert.That(list[4].CardValid, Is.False);
        }

        /// <summary>
        /// A negative index raises, as the Pascal's own TList did before Get's bounds test could
        /// answer the empty record. No interpreter caller passes one; the case is documented rather
        /// than asserted away.
        /// </summary>
        [Test]
        public void A_negative_index_raises()
        {
            ParList list = new ParList();
            list.AddNew();

            Assert.That(
                () => { string ignored = list[-1].Str; },
                Throws.InstanceOf<ArgumentOutOfRangeException>());
        }

        [Test]
        public void The_last_token_is_the_last_added()
        {
            ParList list = new ParList();
            list.AddNew();
            list[0].Str = "A";
            list.AddNew();
            list[1].Str = "B";

            Assert.That(list.Last.Str, Is.EqualTo("B"));
        }

        [Test]
        public void Deleting_a_token_moves_the_rest_down()
        {
            ParList list = new ParList();
            list.AddNew();
            list[0].Str = "A";
            list.AddNew();
            list[1].Str = "B";

            list.Delete(0);

            Assert.That(list.Count, Is.EqualTo(1));
            Assert.That(list[0].Str, Is.EqualTo("B"));
        }

        [Test]
        public void Clearing_removes_every_token()
        {
            ParList list = new ParList();
            list.AddNew();
            list.AddNew();

            list.Clear();

            Assert.That(list.Count, Is.Zero);
        }

        [Test]
        public void Inserting_a_token_moves_the_rest_up()
        {
            ParList list = new ParList();
            list.AddNew();
            list[0].Str = "A";
            list.AddNew();
            list[1].Str = "C";

            list.InsertNew(1);
            list[1].Str = "B";

            Assert.That(list.Count, Is.EqualTo(3));
            Assert.That(list[0].Str, Is.EqualTo("A"));
            Assert.That(list[1].Str, Is.EqualTo("B"));
            Assert.That(list[2].Str, Is.EqualTo("C"));
        }
    }
}
