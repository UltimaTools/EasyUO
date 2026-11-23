// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using EasyUO.Common.Collections;
using NUnit.Framework;

namespace EasyUO.Common.Tests
{
    [TestFixture]
    public class SortedSearchTests
    {
        [Test]
        public void Finds_every_element_of_a_sorted_list()
        {
            List<string> list = new List<string> { "alpha", "beta", "gamma", "omega" };

            for (int i = 0; i < list.Count; i++)
            {
                bool found = SortedSearch.FindSortedPos(list, list[i], out int index);

                Assert.That(found, Is.True, list[i]);
                Assert.That(index, Is.EqualTo(i), list[i]);
            }
        }

        [Test]
        public void Reports_the_insertion_point_for_a_missing_value()
        {
            List<string> list = new List<string> { "b", "d", "f" };

            Assert.That(Position(list, "a"), Is.EqualTo(0));
            Assert.That(Position(list, "c"), Is.EqualTo(1));
            Assert.That(Position(list, "e"), Is.EqualTo(2));
            Assert.That(Position(list, "g"), Is.EqualTo(3));
        }

        [Test]
        public void An_empty_list_reports_position_zero()
        {
            Assert.That(SortedSearch.FindSortedPos(new List<string>(), "x", out int index), Is.False);
            Assert.That(index, Is.EqualTo(0));
        }

        [Test]
        public void Duplicates_land_where_the_binary_search_lands()
        {
            // Deliberate quirk preserved from common/EuoSortedList.pas: the loop stops
            // at the match it hit rather than walking to the first of the run (the
            // Pascal comment claims otherwise; the code does this). Every caller keeps
            // unique keys, so this is recorded rather than "fixed".
            List<string> list = new List<string> { "a", "a", "a" };

            Assert.That(SortedSearch.FindSortedPos(list, "a", out int index), Is.True);
            Assert.That(index, Is.EqualTo(1));
        }

        [Test]
        public void Compares_bytes_ordinally_not_by_culture()
        {
            // 'Z' < 'a' in ordinal order, as CompareStr does on bytes.
            List<string> list = new List<string> { "Z", "a" };

            Assert.That(SortedSearch.FindSortedPos(list, "a", out int index), Is.True);
            Assert.That(index, Is.EqualTo(1));
        }

        private static int Position(List<string> list, string value)
        {
            Assert.That(SortedSearch.FindSortedPos(list, value, out int index), Is.False, value);
            return index;
        }
    }
}
