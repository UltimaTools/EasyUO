// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;

namespace EasyUO.Common.Collections
{
    /// <summary>
    /// Port of common/EuoSortedList.pas.
    ///
    /// The Pascal original keeps several lists in sorted order MANUALLY -- binary
    /// search for the insertion point, then Insert at exactly that index -- while the
    /// container's own "sorted" mode stays off, because FPC forbids inserting at an
    /// arbitrary index once Sorted is True. The same shape is needed here, and the
    /// same rule applies: these helpers search a list that is sorted by construction,
    /// not by any mode of the container.
    ///
    /// Comparison is ordinal (<c>CompareStr</c> on bytes). With byte strings, ordinal
    /// comparison of chars is comparison of bytes, so the ordering is identical to the
    /// Pascal build's.
    /// </summary>
    public static class SortedSearch
    {
        /// <summary>
        /// Binary search over a list known to be in ascending order.
        /// <paramref name="index"/> receives the position of an exact match, or the
        /// position a new entry must be inserted at to keep the order. On duplicates
        /// this lands on the FIRST matching index, as <c>TStringList.Find</c> does.
        /// </summary>
        public static bool FindSortedPos(IReadOnlyList<string> list, string value, out int index)
        {
            if (list == null)
            {
                throw new ArgumentNullException(nameof(list));
            }

            if (value == null)
            {
                throw new ArgumentNullException(nameof(value));
            }

            int low = 0;
            int high = list.Count - 1;
            bool found = false;
            index = 0;

            while (low <= high)
            {
                int middle = (low + high) >> 1;
                int compare = string.CompareOrdinal(list[middle], value);

                if (compare < 0)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle - 1;
                    if (compare == 0)
                    {
                        found = true;
                        low = middle;
                    }
                }
            }

            index = low;
            return found;
        }
    }
}
