// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System.Collections.Generic;
using EasyUO.Engine.Client;
using EasyUO.Engine.ClientData;
using EasyUO.Engine.Pathfinding;
using NUnit.Framework;

namespace EasyUO.Engine.Tests
{
    /// <summary>
    /// Tests for <c>ClientEvents</c> that need no game client: the text passes, the answers of a
    /// build whose addresses are unknown, and -- through a stand-in for the client's memory -- the
    /// packets the ExEvents build. The packet bytes are the part worth pinning: the wire is
    /// big-endian while every cave immediate is little-endian, and mixing the two is a silent
    /// malformed packet.
    ///
    /// The stand-in is the same seam the Pascal suite used (its <c>TFakeClientCmd</c> overrode
    /// <c>RWV</c> and <c>ClientAttached</c>); here it overrides the two process reads/writes and
    /// keeps a sparse page table.
    /// </summary>
    [TestFixture]
    public class ClientEventsTests
    {
        private sealed class FakeMemory : ClientMemory
        {
            private readonly Dictionary<uint, byte> bytes = new Dictionary<uint, byte>();

            public FakeMemory(ClientSelector selector, CstDb clientData = null)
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

        }

        private ClientSelector selector;
        private ClientVariables variables;
        private CstDb cst;
        private FakeMemory memory;
        private ClientEvents events;

        [SetUp]
        public void SetUp()
        {
            selector = new ClientSelector();
            variables = new ClientVariables(selector);
            cst = new CstDb();
            cst.Update("7.0.117.1");
            memory = new FakeMemory(selector, cst);
            events = new ClientEvents(selector, variables, duration => true, memory);
        }

        [TearDown]
        public void TearDown()
        {
            events.Dispose();
            selector.Dispose();
        }

        [Test]
        public void A_replaced_text_keeps_its_surroundings()
        {
            Assert.That(ClientEvents.ReplaceStr("a<BR>b<BR>c", "<BR>", "\n"), Is.EqualTo("a\nb\nc"));
            Assert.That(ClientEvents.ReplaceStr("nothing", "x", "y"), Is.EqualTo("nothing"));
            Assert.That(ClientEvents.ReplaceStr("aaa", "aa", "b"), Is.EqualTo("ba"));
        }

        [Test]
        public void A_form_string_keeps_low_bytes_and_losses_markup()
        {
            // "a<BR>b<i>c" as UTF-16, with a control character, then a terminator.
            string wide = "a<BR>b<i>c\u0001d";
            List<byte> raw = new List<byte>();
            foreach (char c in wide)
            {
                raw.Add((byte)c);
                raw.Add((byte)(c >> 8));
            }

            memory.Put(0x01000000, raw.ToArray());

            string text = events.GetFormStr(0x01000000);

            Assert.That(text, Is.EqualTo("a\r\nbc d"), "the control character became a space");
        }

        [Test]
        public void Blockinfo_refuses_a_block_bigger_than_32_by_32()
        {
            events.BlockInfo(0, 0, 0, 33, 32);
            Assert.That(events.BlockStr, Is.Empty);
        }

        [Test]
        public void Blockinfo_answers_zeroes_when_the_build_has_no_address()
        {
            // An unresolved table is what a client outside the data table looks like: every address
            // is 0, and the reader must answer an unreadable block rather than push 0 and return.
            FakeMemory noAddress = new FakeMemory(selector, new CstDb());
            ClientEvents noCave = new ClientEvents(selector, variables, duration => true, noAddress);

            noCave.BlockInfo(0, 0, 0, 3, 2);

            Assert.That(noCave.BlockStr.Length, Is.EqualTo(3 * 2 * 2));
            foreach (byte value in noCave.BlockStr)
            {
                Assert.That(value, Is.Zero);
            }
        }

        [Test]
        public void Stepinfo_without_a_tile_query_answers_false()
        {
            StepCheck[] checks = new StepCheck[2];
            Assert.That(events.StepInfo(checks), Is.False);
            Assert.That(events.StepInfo(new StepCheck[WalkRules.STEP_CHECK_MAX + 1]), Is.False);
        }

        [Test]
        public void The_drag_packet_is_big_endian()
        {
            // An object list with one node, the one FindID walks to.
            uint node = 0x01000000;
            uint id = 0x40000001;
            memory.PutU32(cst.CHARPTR, node);
            memory.PutU32(node + cst.BITEMID, id);
            memory.PutU32(node + cst.BITEMID + 0xC, 0);
            memory.Put(node + cst.BITEMTYPE, (byte)0x1B, 0x00);

            if (cst.ESENDECX != 0)
            {
                memory.PutU32(cst.ESENDECX, 0x02000000);   // a connected client
            }

            events.ExEv_Drag(id, 1);

            Assert.That(cst.ESENDPACKET, Is.Not.Zero, "the fixed-base table has a sender");
            byte[] packet = new byte[7];
            memory.Read(0x20 + 20, packet, packet.Length);

            Assert.That(
                packet,
                Is.EqualTo(new byte[] { 0x07, 0x40, 0x00, 0x00, 0x01, 0x00, 0x01 }),
                "cmd 7, the id big-endian, the amount big-endian (base " + events.BaseAddr +
                ", send " + cst.ESENDPACKET + ", ecx " + cst.ESENDECX + ", redirect " + cst.EREDIR +
                ", charptr " + cst.CHARPTR + ")");
        }

        /// <summary>
        /// The macro executor reads Par1 at table+$18; a one-byte-short header puts a zero there
        /// and every macro silently does nothing. The header is the Pascal magic string exactly.
        /// </summary>
        [Test]
        public void The_macro_table_puts_par1_at_the_executor_offset()
        {
            cst.Update("7.0.47.0");
            events.Macro(6, 7);

            byte[] table = new byte[32];
            memory.Read(0x70, table, table.Length);

            Assert.That(
                table[0..24],
                Is.EqualTo(new byte[]
                {
                    0x50, 0x00, 0x00, 0x00, 0x00, 0x00, 0x25, 0x00,
                    0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00,
                    0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00,
                }),
                "table header");

            Assert.That(table[0x18], Is.EqualTo(6), "Par1");
            Assert.That(table[0x19], Is.Zero);
            Assert.That(table[0x1C], Is.EqualTo(7), "Par2");
            Assert.That(table[0x1D], Is.Zero);
        }

        [Test]
        public void A_custom_packet_is_sent_as_written()
        {
            if (cst.ESENDECX != 0)
            {
                memory.PutU32(cst.ESENDECX, 0x02000000);
            }

            events.ExEv_Custom(new byte[] { 0xBF, 0x00, 0x06, 0x00, 0x26 });

            // The cave's code starts at +$20; with no optional prefixes the packet follows the
            // push/push/push/ret/cleanup/ret prefix, at +$34.
            byte[] packet = new byte[5];
            memory.Read(0x20 + 20, packet, packet.Length);
            Assert.That(packet, Is.EqualTo(new byte[] { 0xBF, 0x00, 0x06, 0x00, 0x26 }));
        }
    }
}
