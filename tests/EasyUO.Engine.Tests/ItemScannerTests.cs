// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System.Collections.Generic;
using EasyUO.Engine.Client;
using EasyUO.Engine.ClientData;
using NUnit.Framework;

namespace EasyUO.Engine.Tests
{
    /// <summary>
    /// The item scan against a stand-in for the client's memory. The case worth pinning is the
    /// container with no gump: the old code read that container into the same array it used for
    /// the next object record, then `continue`d before restoring the size, so the following
    /// record's reputation byte was outside the array.
    /// </summary>
    [TestFixture]
    public class ItemScannerTests
    {
        private sealed class FakeMemory : ClientMemory
        {
            private readonly Dictionary<uint, byte> bytes = new Dictionary<uint, byte>();

            public FakeMemory(ClientSelector selector, CstDb clientData)
                : base(selector, clientData)
            {
            }

            public override bool ClientAttached
            {
                get { return true; }
            }

            protected override void ReadProcess(
                uint process, uint address, byte[] buffer, int offset, int count)
            {
                for (int i = 0; i < count; i++)
                {
                    bytes.TryGetValue(address + (uint)i, out buffer[offset + i]);
                }
            }

            protected override void WriteProcess(
                uint process, uint address, byte[] buffer, int offset, int count)
            {
                for (int i = 0; i < count; i++)
                {
                    bytes[address + (uint)i] = buffer[offset + i];
                }
            }

            public void Put(uint address, params byte[] values)
            {
                for (int i = 0; i < values.Length; i++)
                {
                    bytes[address + (uint)i] = values[i];
                }
            }

            public void PutU32(uint address, uint value)
            {
                Put(address, (byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24));
            }

            public void PutU16(uint address, ushort value)
            {
                Put(address, (byte)value, (byte)(value >> 8));
            }
        }

        private ClientSelector selector;
        private CstDb cst;
        private FakeMemory memory;
        private ClientVariables variables;
        private ItemScanner scanner;

        [SetUp]
        public void SetUp()
        {
            selector = new ClientSelector();
            cst = new CstDb();
            cst.Update("7.0.47.0");
            memory = new FakeMemory(selector, cst);
            variables = new ClientVariables(selector);
            scanner = new ItemScanner(memory, variables);
        }

        [TearDown]
        public void TearDown()
        {
            selector.Dispose();
        }

        /// <summary>
        /// A hidden container item followed by a normal ground item must not shrink the record
        /// buffer the next object is read into.
        /// </summary>
        [Test]
        public void A_container_without_a_gump_does_not_break_the_next_record()
        {
            uint hiddenItem = 0x01000000;
            uint groundItem = 0x01000100;
            uint container = 0x02000000;

            memory.PutU32(cst.CHARPTR, hiddenItem);

            memory.PutU32(hiddenItem + cst.BITEMID, 0x40000001);
            memory.PutU16(hiddenItem + cst.BITEMTYPE, 0x0E75);
            memory.Put(hiddenItem + cst.BPOS - 4, 0);                 // inside a container
            memory.PutU32(hiddenItem + cst.BITEMID + 0x04, container);
            memory.PutU32(hiddenItem + cst.BITEMID + 0x0C, groundItem);

            // The container has no gump, which is what makes the scan skip this item.
            memory.PutU32(container + cst.BITEMID, 0x40000002);
            memory.PutU32(container + cst.BITEMID + cst.BGUMPPTR, 0);

            memory.PutU32(groundItem + cst.BITEMID, 0x40000003);
            memory.PutU16(groundItem + cst.BITEMTYPE, 0x1234);
            memory.Put(groundItem + cst.BPOS - 4, 1);                 // on the ground
            memory.PutU32(groundItem + cst.BITEMID + 0x0C, 0);

            scanner.Scan(true);

            Assert.That(scanner.Items.Count, Is.EqualTo(1));
            Assert.That(scanner.Items[0].ItemID, Is.EqualTo(0x40000003u));
        }
    }
}
