// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using EasyUO.Common.Collections;
using EasyUO.Common.Text;
using EasyUO.Engine.ClientData;

namespace EasyUO.Engine.Client
{
    /// <summary>One item FindItem reports on.</summary>
    public struct ItemRes
    {
        public uint ItemID;
        public uint ItemType;
        public int ItemKind;
        public uint ContID;
        public int ItemX;
        public int ItemY;
        public int ItemZ;
        public uint ItemStack;
        public uint ItemRep;
        public uint ItemCol;

        /// <summary>Port addition (<c>#FindLayer</c>): the equip layer, -1 = not equipped.</summary>
        public int ItemLayer;
    }

    /// <summary>
    /// Port of <c>uo/uocommands.pas</c>'s item side: the scan of the client's object list that
    /// <c>FindItem</c> reads, the ignore list, the filters, and the mount lookup.
    ///
    /// The item list is the client's own chain of object records, starting at <c>CHARPTR</c> with
    /// the next pointer at <c>BITEMID+$0C</c>. An object of kind 0 is inside a container: its
    /// coordinates are relative to the container gump, so the scan adds the gump's position, and an
    /// item whose container has no gump is only reported when the caller asks for hidden items.
    /// The scan also reads the equip layer byte (a port addition, see <c>#FindLayer</c>) and the
    /// mount layer, which is the only way to find the character's mount -- the client has no field
    /// for it.
    ///
    /// The ignore list is the original's pair of sorted lists: the ids as text, and the named
    /// groups they belong to, both kept in ordinal order and searched by binary search. Adding an
    /// id that is already there removes it, which is the script-visible behaviour of
    /// <c>ignoreitem</c>.
    /// </summary>
    public sealed class ItemScanner
    {
        public const uint AllValues = 0xFFFFFFFF;

        /// <summary>What <c>FindItem</c>'s filter parameter selects.</summary>
        public const uint FilterClear = 0;
        public const uint FilterItemId = 1;
        public const uint FilterItemType = 2;
        public const uint FilterContainer = 3;
        public const uint FilterGround = 4;

        private const uint MountLayer = 0x19;
        private const int MaxMountObjects = 20000;
        private const int ObjectRecordSize = 0x400;

        private readonly ClientMemory memory;
        private readonly ClientVariables variables;

        /// <summary>Every item of the last scan, newest id first.</summary>
        public readonly List<ItemRes> Items = new List<ItemRes>();

        /// <summary>The items the current filters let through.</summary>
        public readonly List<ItemRes> Filtered = new List<ItemRes>();

        /// <summary>The item <see cref="Get"/> selected.</summary>
        public ItemRes Result;

        private readonly List<string> ignoreIds = new List<string>();
        private readonly List<string> ignoreLists = new List<string>();
        private readonly List<uint> ignoreGroups = new List<uint>();

        private readonly List<uint> filterId = new List<uint>();
        private readonly List<uint> filterType = new List<uint>();
        private readonly List<uint> filterCont = new List<uint>();

        /// <summary>How many ignore groups were created; each gets an id the ids point at.</summary>
        public uint IgnoreCount;

        public uint GroundRadius = AllValues;
        public bool FilterAllContainers;
        public bool FilterAllGround;

        public ItemScanner(ClientMemory memory, ClientVariables variables)
        {
            this.memory = memory;
            this.variables = variables;
        }

        /// <summary>How many items the current filters let through.</summary>
        public uint Count
        {
            get { return (uint)Filtered.Count; }
        }

        /// <summary>The ignore list's ids, for the tests.</summary>
        public IReadOnlyList<string> IgnoreIds
        {
            get { return ignoreIds; }
        }

        /// <summary>The ignore list's group names, for the tests.</summary>
        public IReadOnlyList<string> IgnoreListNames
        {
            get { return ignoreLists; }
        }

        /// <summary>
        /// Reads the client's object list. <paramref name="visibleOnly"/> leaves out an item whose
        /// container has no gump: the client is not showing it.
        /// </summary>
        public void Scan(bool visibleOnly = true)
        {
            Items.Clear();

            CstDb cst = memory.Cst;

            // Port addition (#FindLayer): the read also covers the equip layer byte (see CharMount).
            uint length = cst.BITEMID + cst.BFINDREP + 1;
            if (length < cst.BITEMID + cst.BCHARSTATUS + 2)
            {
                length = cst.BITEMID + cst.BCHARSTATUS + 2;
            }

            byte[] buffer = new byte[length];
            uint next = memory.ReadU32(cst.CHARPTR);

            while (next != 0)
            {
                memory.Read(next, buffer, buffer.Length);
                uint following = BitConverter.ToUInt32(buffer, (int)(cst.BITEMID + 0x0C));
                int layer = buffer[cst.BITEMID + cst.BCHARSTATUS + 1];

                ItemRes item = default(ItemRes);
                item.ItemLayer = -1;
                item.ItemID = BitConverter.ToUInt32(buffer, (int)cst.BITEMID);

                // The 7.0.119 character object keeps its serial eight bytes after the shared
                // item-header offset; an item with a real id at the old offset is unaffected.
                if (item.ItemID == 0)
                {
                    item.ItemID = BitConverter.ToUInt32(buffer, (int)cst.BITEMID + 8);
                }
                item.ItemType = BitConverter.ToUInt16(buffer, (int)cst.BITEMTYPE);
                item.ItemKind = buffer[cst.BPOS - 4];
                item.ItemX = BitConverter.ToInt16(buffer, (int)cst.BPOS);
                item.ItemY = BitConverter.ToInt16(buffer, (int)(cst.BPOS + 2));
                item.ItemZ = BitConverter.ToInt16(buffer, (int)(cst.BPOS + 4));
                item.ItemStack = BitConverter.ToUInt16(buffer, (int)cst.BITEMSTACK);
                item.ItemRep = buffer[cst.BITEMID + cst.BFINDREP];
                item.ItemCol = BitConverter.ToUInt16(buffer, (int)(cst.BITEMSTACK + 2));

                next = following;

                int position;
                if (SortedSearch.FindSortedPos(ignoreIds, NumberText.IntToStr(item.ItemID), out position))
                {
                    continue;
                }

                if (SortedSearch.FindSortedPos(ignoreIds, NumberText.IntToStr(item.ItemType), out position))
                {
                    continue;
                }

                item.ContID = 0;
                if (item.ItemKind == 0)
                {
                    item.ItemZ = 0;

                    uint container = BitConverter.ToUInt32(buffer, (int)(cst.BITEMID + 0x04));
                    if (container == 0)
                    {
                        continue;
                    }

                    // A separate buffer, not the record buffer: the Pascal code read into its
                    // fixed 1 KB array, so a container with no gump could `continue` without
                    // shrinking what the next object record is read into.
                    byte[] containerBuffer = new byte[cst.BITEMID + cst.BGUMPPTR + 4];
                    memory.Read(container, containerBuffer, containerBuffer.Length);

                    item.ContID = BitConverter.ToUInt32(containerBuffer, (int)cst.BITEMID);
                    container = BitConverter.ToUInt32(containerBuffer, (int)(cst.BITEMID + cst.BGUMPPTR));

                    // Port addition (#FindLayer): worn by a mobile (serials below $40000000).
                    if (item.ContID != 0 && item.ContID < 0x40000000)
                    {
                        item.ItemLayer = layer;
                    }

                    if (container != 0)
                    {
                        byte[] gump = new byte[8];
                        memory.Read(container + cst.BCONTX, gump, gump.Length);
                        item.ItemX += BitConverter.ToInt32(gump, 0);
                        item.ItemY += BitConverter.ToInt32(gump, 4);
                    }
                    else
                    {
                        if (visibleOnly)
                        {
                            continue;
                        }

                        item.ItemX = 0;
                        item.ItemY = 0;
                    }
                }

                Items.Add(item);
            }

            Items.Sort(CompareByItemIdDescending);
            ClearFilter();
            RefreshFilter();
        }

        /// <summary>Selects filtered item <paramref name="index"/>; past the end the result is "not found".</summary>
        public void Get(uint index)
        {
            if (index >= (uint)Filtered.Count)
            {
                Result = default(ItemRes);
                Result.ItemKind = -1;
                return;
            }

            Result = Filtered[(int)index];
        }

        /// <summary>
        /// <c>FindItem</c>'s filter parameter: clear, or add one item id / type / container / ground
        /// radius. <see cref="AllValues"/> means "all" for the container and ground cases.
        /// </summary>
        public void Filter(uint filter, uint value = AllValues)
        {
            switch (filter)
            {
                case FilterClear:
                    ClearFilter();
                    break;

                case FilterItemId:
                    if (value < AllValues)
                    {
                        filterId.Add(value);
                    }

                    break;

                case FilterItemType:
                    if (value < AllValues)
                    {
                        filterType.Add(value);
                    }

                    break;

                case FilterContainer:
                    if (value < AllValues)
                    {
                        filterCont.Add(value);
                    }
                    else
                    {
                        FilterAllContainers = true;
                    }

                    break;

                case FilterGround:
                    if (value < AllValues)
                    {
                        GroundRadius = value;
                    }
                    else
                    {
                        FilterAllGround = true;
                    }

                    break;
            }

            RefreshFilter();
        }

        public void ClearFilter()
        {
            filterId.Clear();
            filterType.Clear();
            filterCont.Clear();
            GroundRadius = AllValues;
            FilterAllContainers = false;
            FilterAllGround = false;
        }

        /// <summary>Rebuilds the filtered list; the selected item is cleared and the count updated.</summary>
        public void RefreshFilter()
        {
            uint x = unchecked((uint)variables.CharPosX);
            uint y = unchecked((uint)variables.CharPosY);
            Filtered.Clear();

            for (int i = 0; i < Items.Count; i++)
            {
                ItemRes item = Items[i];

                bool byIdentity = true;
                if (filterId.Count > 0 || filterType.Count > 0)
                {
                    byIdentity = false;
                    if (filterId.Contains(item.ItemID))
                    {
                        byIdentity = true;
                    }

                    if (filterType.Contains(item.ItemType))
                    {
                        byIdentity = true;
                    }
                }

                bool byPlace = true;
                if (filterCont.Count > 0 || GroundRadius < AllValues
                    || FilterAllContainers || FilterAllGround)
                {
                    byPlace = false;

                    if (item.ItemKind == 0)
                    {
                        if (FilterAllContainers)
                        {
                            byPlace = true;
                        }
                        else if (filterCont.Contains(item.ContID))
                        {
                            byPlace = true;
                        }
                    }

                    if (item.ItemKind == 1)
                    {
                        if (GroundRadius < AllValues)
                        {
                            // The original's Integer-minus-Cardinal is an Int64 difference.
                            uint a = (uint)Math.Abs((long)item.ItemX - x);
                            uint b = (uint)Math.Abs((long)item.ItemY - y);
                            if (b > a)
                            {
                                a = b;
                            }

                            if (a <= GroundRadius)
                            {
                                byPlace = true;
                            }
                        }

                        if (FilterAllGround)
                        {
                            byPlace = true;
                        }
                    }
                }

                if (byIdentity && byPlace)
                {
                    Filtered.Add(item);
                }
            }

            Result = default(ItemRes);
        }

        /// <summary>
        /// Adds the id (or type) to a named ignore group; adding one that is already ignored removes
        /// it again and answers false, which is the toggle the script sees.
        /// </summary>
        public bool Ignore(uint idType, string list = "")
        {
            string id = NumberText.IntToStr(idType);
            list = (list ?? string.Empty).ToUpperInvariant();

            int position;
            bool added = !SortedSearch.FindSortedPos(ignoreIds, id, out position);

            if (added)
            {
                int group;
                if (!SortedSearch.FindSortedPos(ignoreLists, list, out group))
                {
                    IgnoreCount++;
                    ignoreLists.Insert(group, list);
                    ignoreGroups.Insert(group, IgnoreCount);
                }

                ignoreIds.Insert(position, id);
                groupOf.Insert(position, ignoreGroups[group]);
            }
            else
            {
                ignoreIds.RemoveAt(position);
                groupOf.RemoveAt(position);
            }

            return added;
        }

        /// <summary>
        /// The group each ignored id belongs to, parallel to <see cref="ignoreIds"/>. Kept beside the
        /// id list because the original stored the pointer in the string list's Objects array.
        /// </summary>
        private readonly List<uint> groupOf = new List<uint>();

        /// <summary>Removes a named group and all its ids; with no name, clears everything.</summary>
        public bool IgnoreReset(string list = "")
        {
            if (string.IsNullOrEmpty(list))
            {
                ignoreIds.Clear();
                ignoreLists.Clear();
                ignoreGroups.Clear();
                groupOf.Clear();
                return true;
            }

            list = list.ToUpperInvariant();

            int position;
            if (!SortedSearch.FindSortedPos(ignoreLists, list, out position))
            {
                return false;
            }

            uint group = ignoreGroups[position];
            for (int j = ignoreIds.Count - 1; j >= 0; j--)
            {
                if (groupOf[j] == group)
                {
                    ignoreIds.RemoveAt(j);
                    groupOf.RemoveAt(j);
                }
            }

            ignoreLists.RemoveAt(position);
            ignoreGroups.RemoveAt(position);
            return true;
        }

        /// <summary>
        /// Hides an item the client is showing by zeroing its screen position, which is how the
        /// original made it disappear from <c>finditem</c> and the client's own view.
        /// </summary>
        public bool Hide(uint id)
        {
            CstDb cst = memory.Cst;
            uint address = cst.CHARPTR - cst.BITEMID - 0x0C;
            byte[] record = new byte[16];

            while (true)
            {
                uint previous = address;
                memory.Read(address + cst.BITEMID, record, record.Length);
                if (BitConverter.ToUInt32(record, 0) == id)
                {
                    memory.Write(previous + cst.BPOS, new byte[4], 4);
                    return true;
                }

                address = BitConverter.ToUInt32(record, 12);
                if (address == 0)
                {
                    return false;
                }
            }
        }

        /// <summary>
        /// The character's mount: the item worn in layer <c>$19</c> whose wearer is the character.
        /// False, with 0/0, when the character rides nothing.
        /// </summary>
        public bool CharMount(out uint id, out uint type)
        {
            id = 0;
            type = 0;
            if (!memory.ClientAttached)
            {
                return false;
            }

            CstDb cst = memory.Cst;

            uint length = cst.BITEMID + cst.BCHARSTATUS + 2;
            if (length < cst.BITEMID + 0x10)
            {
                length = cst.BITEMID + 0x10;
            }

            if (length < cst.BITEMTYPE + 2)
            {
                length = cst.BITEMTYPE + 2;
            }

            if (length < cst.BPOS)
            {
                length = cst.BPOS;
            }

            if (length > ObjectRecordSize)
            {
                return false;
            }

            byte[] buffer = new byte[length];
            uint me = memory.ReadU32(cst.CHARPTR);
            uint next = me;
            int n = 0;

            while (next != 0 && n < MaxMountObjects)
            {
                n++;
                memory.Read(next, buffer, buffer.Length);

                if (buffer[cst.BPOS - 4] == 0
                    && BitConverter.ToUInt32(buffer, (int)(cst.BITEMID + 4)) == me
                    && buffer[cst.BITEMID + cst.BCHARSTATUS + 1] == MountLayer)
                {
                    id = BitConverter.ToUInt32(buffer, (int)cst.BITEMID);
                    type = BitConverter.ToUInt16(buffer, (int)cst.BITEMTYPE);
                    return true;
                }

                next = BitConverter.ToUInt32(buffer, (int)(cst.BITEMID + 0x0C));
            }

            return false;
        }

        public uint MountID()
        {
            uint id;
            uint type;
            CharMount(out id, out type);
            return id;
        }

        public uint MountType()
        {
            uint id;
            uint type;
            CharMount(out id, out type);
            return type;
        }

        /// <summary>Newest id first, as the original's <c>ItemListCompare</c>.</summary>
        private static int CompareByItemIdDescending(ItemRes first, ItemRes second)
        {
            if (first.ItemID < second.ItemID)
            {
                return 1;
            }

            if (first.ItemID > second.ItemID)
            {
                return -1;
            }

            return 0;
        }
    }
}
