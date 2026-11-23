// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using NUnit.Framework;

namespace EasyUO.Engine.Tests
{
    /// <summary>
    /// Port of the Pascal <c>WearablesTests.pas</c>: <c>uo/wearables.pas</c>'s
    /// <see cref="Wearables.GetWearableLayer"/>.
    ///
    /// The expected layers are the Pascal suite's, which were computed by a script over the data
    /// table rather than by hand -- counting delimiters in a 771-entry array by eye is how the
    /// first draft of a similar smoke test got two expectations wrong. The table itself is
    /// generated, so these tests are as much about the generator having read the right array as
    /// about the scan.
    /// </summary>
    [TestFixture]
    public class WearablesTests
    {
        [Test]
        public void The_first_item_of_the_first_layer_answers_layer_1()
        {
            Assert.That(Wearables.GetWearableLayer(10148), Is.EqualTo(1));
        }

        [Test]
        public void A_second_item_of_the_same_layer_answers_the_same_layer()
        {
            Assert.That(Wearables.GetWearableLayer(10152), Is.EqualTo(1));
        }

        [Test]
        public void Items_of_various_layers_answer_their_own()
        {
            Assert.That(Wearables.GetWearableLayer(9584), Is.EqualTo(2));
            Assert.That(Wearables.GetWearableLayer(4234), Is.EqualTo(8));
            Assert.That(Wearables.GetWearableLayer(7945), Is.EqualTo(8));
            Assert.That(Wearables.GetWearableLayer(12120), Is.EqualTo(9));
            Assert.That(Wearables.GetWearableLayer(8251), Is.EqualTo(11));
        }

        [Test]
        public void The_last_item_answers_the_highest_layer()
        {
            Assert.That(Wearables.GetWearableLayer(9715), Is.EqualTo(23));
        }

        [Test]
        public void An_item_type_that_is_not_in_the_table_answers_zero()
        {
            Assert.That(Wearables.GetWearableLayer(1), Is.Zero);
            Assert.That(Wearables.GetWearableLayer(65535), Is.Zero);
        }

        /// <summary>
        /// The original's own quirk: the table's first entry is a delimiter and is also the value
        /// searched for, so type 0 counts that delimiter and matches it. Not a real item type, but
        /// a stale read can produce one, and the answer is preserved rather than tidied.
        /// </summary>
        [Test]
        public void Item_type_zero_answers_the_delimiter_it_matches()
        {
            Assert.That(Wearables.GetWearableLayer(0), Is.EqualTo(1));
        }

        /// <summary>
        /// The whole table, not a sample: every item type answers a layer, and no layer is beyond
        /// the number of delimiters. A truncated generated table fails here.
        /// </summary>
        [Test]
        public void Every_item_in_the_table_answers_a_layer()
        {
            Assert.That(WearableTable.Values.Length, Is.EqualTo(771), "the generated table's size");

            int delimiters = 0;
            foreach (ushort value in WearableTable.Values)
            {
                if (value == 0)
                {
                    delimiters++;
                }

                uint layer = Wearables.GetWearableLayer(value);
                Assert.That(layer, Is.InRange(1u, (uint)delimiters), "item type " + value);
            }

            Assert.That(delimiters, Is.EqualTo(24));
        }
    }
}
