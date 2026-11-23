// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;

namespace EasyUO.Engine
{
    /// <summary>
    /// Port of <c>uo/wearables.pas</c>: which equipment slot an item type is worn on.
    ///
    /// The events layer needs this to drag an item to the right place: a client accepts a drop
    /// onto an equipment slot only when the item's layer matches, so an item that is dropped
    /// "on the paperdoll" has to be aimed at the slot its type belongs to.
    ///
    /// The table is a single flat array in which every zero begins a new layer, so an item's
    /// layer is the number of zeroes before its first appearance. That encoding -- and the scan
    /// below -- is the original's, kept as it is: the data in <see cref="WearableTable"/> is
    /// generated from the Pascal, so the two stay in step.
    /// </summary>
    public static class Wearables
    {
        /// <summary>
        /// The 1-based equipment layer of <paramref name="itemType"/>, or 0 when the type is not
        /// wearable.
        ///
        /// Two original behaviours are preserved. An item type that appears more than once answers
        /// the layer of its <em>first</em> appearance, because the scan stops at the first match.
        /// And type 0 answers 1 rather than 0: the table's first entry is a delimiter and is also
        /// the value being searched for, so the original counted the delimiter and then matched.
        /// Type 0 is not a real item type; the case is kept because a stale read can produce one.
        /// </summary>
        public static uint GetWearableLayer(ushort itemType)
        {
            uint result = 0;

            for (int i = 0; i < WearableTable.Values.Length; i++)
            {
                if (WearableTable.Values[i] == 0)
                {
                    result++;
                }

                if (WearableTable.Values[i] == itemType)
                {
                    return result;
                }
            }

            return 0;
        }
    }
}
