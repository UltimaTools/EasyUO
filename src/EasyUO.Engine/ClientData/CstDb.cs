// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using EasyUO.Common.Interop;
using EasyUO.Common.Threading;

namespace EasyUO.Engine.ClientData
{
    /// <summary>
    /// Port of <c>uo/uoclidata.pas</c>'s <c>TCstDB</c>: every address, struct offset and feature
    /// flag the interpreter needs in order to read a running client, resolved for one client
    /// version at a time.
    ///
    /// The design is the Pascal port's own milestone/delta model, not the original flat table: one
    /// small delta per point in version history where the resolved state actually changed, applied
    /// cumulatively from the oldest up to the matched milestone. Adding support for a new client
    /// therefore means writing down what differs from its nearest known neighbour, not restating
    /// eighty-odd constants.
    ///
    /// Three things separate a resolved value from a usable address, and all three live here:
    ///
    /// - <b>Rebasing.</b> Everything in the tables is a link-time address, as if the client were
    ///   loaded at <c>$400000</c>. The getters add the difference to where the image really is, so
    ///   a relocated (ASLR) build resolves correctly and the fixed-base builds are unchanged.
    /// - <b>Modern builds.</b> Some clients of the same version number are linked with DYNAMIC_BASE
    ///   and rebuilt with a newer compiler: different addresses, different object layouts. The PE
    ///   header tells them apart, never the version string, and
    ///   <see cref="ApplyModernBuild"/> swaps in that build family's layout and, when the exact
    ///   binary is known, its address table.
    /// - <b>Runtime scanning.</b> When a process handle is supplied, signature scanning overwrites
    ///   the fields whose address moves on nearly every build. This is a refinement layered on top
    ///   of the milestone data, not a fallback: a pattern that matches wins.
    ///
    /// The property names are the original getter names verbatim (<c>BLOCKINFO</c>,
    /// <c>BTARGPROC</c>, <c>EREDIR</c>). That is deliberate: they are an external identity -- the
    /// golden fixture's field keys, and the row names in the generated tables -- and keeping them
    /// is what lets a value be traced between the two codebases by eye. See PORTING.md.
    ///
    /// All state is read and written under one lock, exactly as the Pascal <c>TEuoLock</c> guard
    /// did: the interpreter reads these while the selector may be re-resolving them.
    /// </summary>
    public sealed class CstDb
    {
        /// <summary>
        /// Where the event layer installs its code cave (<c>uoevents.pas</c>'s <c>BaseAddr</c>).
        /// Mirrored rather than shared so the event unit stays a byte-for-byte port; the scan needs
        /// it to recognise a hook an earlier session already installed.
        /// </summary>
        internal const uint EventCaveBase = 0x00400600;

        /// <summary>
        /// The address space every <c>C_*</c>/<c>E_*</c> value in the tables was linked for. The PE
        /// header's own ImageBase field is no use here -- once the loader relocates an image it
        /// rewrites that field.
        /// </summary>
        internal const uint LinkImageBase = 0x00400000;

        /// <summary>The client's push-imm32 opcode; the event cave starts with one.</summary>
        private const byte OpPushImmediate32 = 0x68;

        /// <summary>The client's call-rel32 opcode the event hook patches over.</summary>
        private const byte OpCallRelative32 = 0xE8;

        private readonly EuoLock sync = new EuoLock();
        private readonly uint[] values = new uint[(int)ClientConstant.LISTEND];

        /// <summary>Actual load address minus <see cref="LinkImageBase"/>; 0 for a fixed-base build.</summary>
        private uint imageDelta;

        /// <summary>The attached client's real load address.</summary>
        private uint imgBase;

        /// <summary>The attached build is a relocatable (DYNAMIC_BASE) exe.</summary>
        private bool modern;

        /// <summary>
        /// In the journal layout detected for 7.0.98.1, the encoding field is a 1-for-Unicode
        /// flag at <c>B_JKIND</c>, not the older <c>$12</c> type code. False until that layout is
        /// proven on the attached client, and false for every layout the tables describe.
        /// </summary>
        private bool journalUnicodeIsFlag;

        /// <summary>Creates the table in its empty state, exactly as <c>TCstDB.Create</c> did.</summary>
        public CstDb()
        {
            Update("");
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Resolving
        ////////////////////////////////////////////////////////////////////////////////

        /// <summary>
        /// Resolves the table for one client version, without a live process: the milestone data
        /// only. An empty string resets everything to zero.
        /// </summary>
        public void Update(string cliVer)
        {
            Update(cliVer, 0);
        }

        /// <summary>
        /// Resolves the table for one client version, and -- when a process handle is supplied --
        /// layers a live signature scan on top of the milestone data.
        ///
        /// Three of the original's four behaviours are preserved exactly:
        ///
        /// - <c>""</c> resets every slot to zero and returns to the fixed-base assumption.
        /// - A known version string (case-insensitively) resolves through its own milestone and is
        ///   bit-identical to the original flat table, which the golden fixture still proves.
        /// - A non-empty string that is neither known, nor version-shaped, nor at least as new as
        ///   the oldest milestone resolves <b>nothing</b>: whatever was already resolved stays
        ///   there. That is the original's own <c>Exit</c> before its assignments, and it is
        ///   reproduced rather than tidied away.
        ///
        /// The fourth is the capability the milestone redesign added: an unknown string that does
        /// floor to a real milestone (a client released after this table was written) resolves
        /// against the nearest applicable one instead of being treated as unrecognised.
        /// </summary>
        public void Update(string cliVer, uint processHandle)
        {
            sync.BeginWrite();
            try
            {
                if (string.IsNullOrEmpty(cliVer))
                {
                    Array.Clear(values, 0, values.Length);
                    imageDelta = 0;
                    imgBase = LinkImageBase;
                    modern = false;
                    journalUnicodeIsFlag = false;
                    return;
                }

                int milestone = ClientVersionKey.ResolveMilestone(cliVer);
                if (milestone == -1)
                {
                    return;
                }

                Array.Clear(values, 0, values.Length);
                journalUnicodeIsFlag = false;

                // Oldest first, so a newer delta overwrites an older value for the same field.
                for (int i = CstDbTables.Milestones.Length - 1; i >= milestone; i--)
                {
                    ConstantValue[] delta = CstDbTables.Milestones[i].Values;
                    for (int j = 0; j < delta.Length; j++)
                    {
                        values[(int)delta[j].Field] = delta[j].Value;
                    }
                }

                imageDelta = 0;
                imgBase = LinkImageBase;
                modern = false;

                if (processHandle == 0)
                {
                    return;
                }

                PeImage.ImageInfo info = default(PeImage.ImageInfo);
                if (PeImage.ReadImageInfo(processHandle, out info))
                {
                    imgBase = info.Base;
                    imageDelta = unchecked(info.Base - LinkImageBase);
                    modern = (info.DllChars & PeImage.DynamicBaseFlag) != 0;
                    if (modern)
                    {
                        ApplyModernBuild(info);
                    }
                }

                ScanMemory(processHandle, CstDbTables.Milestones[milestone].NormVersion, info);
                DetectJournalLayout(processHandle);
            }
            finally
            {
                sync.EndWrite();
            }
        }

        /// <summary>
        /// The 7.0.98.1 client walks an inline-text journal even though no table row says so, and
        /// its fields are not the 7.0.108.0 ones either: colour at +$800, an encoding flag at
        /// +$80C (1 means UTF-16), and the next node at +$818. The old layout would read the
        /// pointer at +0 as text and stop at the first node.
        ///
        /// Rather than trust a version string, look at the newest node: inline text starts with a
        /// printable byte, while the old record starts with a text pointer and keeps its next
        /// node at +$1C. The candidate next node must also point back through its own +$814
        /// link, which an unrelated dword at +$818 on an old record will not do.
        /// </summary>
        private void DetectJournalLayout(uint processHandle)
        {
            if (values[(int)ClientConstant.F_JOURNALDIRECT] == 1)
            {
                return;
            }

            uint journalPointer = Rebased(ClientConstant.C_JOURNALPTR);
            if (journalPointer == 0)
            {
                return;
            }

            uint node = ReadDword(processHandle, journalPointer);
            if (node == 0)
            {
                return;
            }

            byte[] head = new byte[2];
            if (!ProcessMemory.ReadMem(processHandle, node, head))
            {
                return;
            }

            bool inlineText = (head[0] >= 0x20 && head[0] <= 0x7E)
                || (head[0] != 0 && head[1] == 0);
            if (!inlineText)
            {
                return;
            }

            // The old record's next node is at +$1C. A non-zero pointer there is decisive:
            // this is the layout every milestone table describes.
            if (ReadDword(processHandle, unchecked(node + 0x1C)) != 0)
            {
                return;
            }

            uint next = ReadDword(processHandle, unchecked(node + 0x818));
            if (next == 0 || ReadDword(processHandle, unchecked(next + 0x814)) != node)
            {
                return;
            }

            uint colour = ReadDword(processHandle, unchecked(node + 0x800));
            uint kind = ReadDword(processHandle, unchecked(node + 0x80C));
            if (colour > 0xFFFF || kind > 1)
            {
                return;
            }

            values[(int)ClientConstant.B_JCOL] = 0x800;
            values[(int)ClientConstant.B_JKIND] = 0x80C;
            values[(int)ClientConstant.B_JNEXTPTR] = 0x818;
            values[(int)ClientConstant.F_JOURNALDIRECT] = 1;
            journalUnicodeIsFlag = true;
        }

        /// <summary>Load address of the attached client's exe; the event cave lives near it.</summary>
        public uint IMAGEBASE
        {
            get
            {
                sync.BeginRead();
                try
                {
                    return imgBase;
                }
                finally
                {
                    sync.EndRead();
                }
            }
        }

        /// <summary>Whether the attached build is a relocatable one (see the class summary).</summary>
        public bool ISMODERN
        {
            get
            {
                sync.BeginRead();
                try
                {
                    return modern;
                }
                finally
                {
                    sync.EndRead();
                }
            }
        }

        /// <summary>
        /// Swaps the resolved state for a relocatable build's. No fixed-base address is meaningful
        /// for such an exe, so every <c>C_*</c>/<c>E_*</c> slot is cleared first: a stale code
        /// address would be patched by the event layer, which is far worse than a zero.
        ///
        /// The layout applies to the whole build family (object layouts survive a rebuild); the
        /// addresses only to the exact binary whose PE stamp matches, because they do not survive
        /// one. For any other modern build, everything else must come from the runtime scan.
        /// </summary>
        private void ApplyModernBuild(PeImage.ImageInfo info)
        {
            for (int i = (int)ClientConstant.C_BLOCKINFO; i <= (int)ClientConstant.C_STATICVT; i++)
            {
                values[i] = 0;
            }

            for (int i = (int)ClientConstant.E_REDIR; i <= (int)ClientConstant.E_PATHFINDMID; i++)
            {
                values[i] = 0;
            }

            Apply(CstDbTables.ModernBuilds[0].Layout);

            for (int i = 0; i < CstDbTables.ModernBuilds.Length; i++)
            {
                if (CstDbTables.ModernBuilds[i].Stamp == info.TimeDateStamp)
                {
                    Apply(CstDbTables.ModernBuilds[i].Addrs);
                }
            }
        }

        /// <summary>Applies one delta table. Caller holds the write lock.</summary>
        private void Apply(ConstantValue[] delta)
        {
            for (int i = 0; i < delta.Length; i++)
            {
                values[(int)delta[i].Field] = delta[i].Value;
            }
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Runtime scanning
        ////////////////////////////////////////////////////////////////////////////////

        /// <summary>
        /// Signature-scans the attached client for the fields whose absolute address moves on
        /// nearly every build, overwriting what the milestones resolved. Caller holds the write
        /// lock; this deliberately does not re-enter it.
        ///
        /// The fixed-base builds are scanned in the original's <c>$400000</c>-<c>$650000</c>
        /// window, which is correct for them; a modern build's code is larger and sits wherever the
        /// loader put it, so its own code section is scanned instead. A pattern that matches
        /// decides the field -- later entries in a table win over earlier ones, which is how a
        /// fallback pattern for another build is ordered.
        /// </summary>
        private void ScanMemory(uint processHandle, string normVer, PeImage.ImageInfo info)
        {
            if (processHandle == 0)
            {
                return;
            }

            ScanEntry[] table;
            if (modern)
            {
                table = CstDbTables.ScannerTable_Modern;
            }
            else if (string.CompareOrdinal(normVer, CstDbTables.Threshold6062) < 0)
            {
                table = CstDbTables.ScannerTable_Pre6062;
            }
            else
            {
                table = CstDbTables.ScannerTable_Post6062;
            }

            for (int i = 0; i < table.Length; i++)
            {
                ScanEntry entry = table[i];
                byte[] pattern = entry.Decode();

                uint found = modern && info.CodeEnd > info.CodeStart
                    ? PeImage.SearchMemRange(processHandle, pattern, entry.Joker, info.CodeStart, info.CodeEnd)
                    : PeImage.SearchMemRange(processHandle, pattern, entry.Joker, PeImage.LegacyScanStart, PeImage.LegacyScanEnd);

                if (found == 0)
                {
                    continue;
                }

                uint target = unchecked(found + (uint)entry.AddOffset1);

                if (entry.Mode == ScanMode.Distance)
                {
                    // A distance, not an address: both operands moved by the same image delta, so
                    // the difference is already a link-time value and must not be rebased.
                    uint first = ReadDword(processHandle, unchecked(found + (uint)entry.AddOffset1));
                    uint second = ReadDword(processHandle, unchecked(found + (uint)entry.AddOffset2));
                    values[(int)entry.Field] = unchecked((uint)((long)first - (long)second));
                    continue;
                }

                switch (entry.Mode)
                {
                    case ScanMode.RelativeDisplacement:
                        target = unchecked(target + ReadDword(processHandle, target) + 4);
                        break;

                    case ScanMode.Dereference:
                        target = ReadDword(processHandle, target);
                        break;
                }

                // The scan found a live address; the table holds link-time ones.
                values[(int)entry.Field] = unchecked(target + (uint)entry.AddOffset2 - imageDelta);
            }

            RecoverPatchedEventHook(processHandle);
        }

        /// <summary>
        /// Repairs <c>E_OLDDIR</c> when it was scanned out of an already-hooked client.
        ///
        /// The original resolves <c>E_OLDDIR</c> as the target of the client's own <c>call</c> at
        /// <c>E_REDIR</c>. But the event layer rewrites that call to point at its code cave, so a
        /// second session attaching to an already-hooked client resolves <c>E_OLDDIR</c> to the
        /// cave itself -- and installing the cave again then makes it jump to its own first
        /// instruction forever, freezing the client. The cave's own <c>push imm32</c> still holds
        /// the genuine target, so read it back from there.
        ///
        /// The port adds a guard the original lacked: the event layer overwrites five bytes at
        /// <c>E_REDIR</c>, so a match that is not a <c>call rel32</c> would have it patch the
        /// middle of some other instruction. Refusing the hook instead leaves events timing out,
        /// which is recoverable; a corrupted instruction stream is not.
        /// </summary>
        private void RecoverPatchedEventHook(uint processHandle)
        {
            if (values[(int)ClientConstant.E_REDIR] != 0)
            {
                byte[] opcode = new byte[1];
                ProcessMemory.ReadMem(processHandle, unchecked(values[(int)ClientConstant.E_REDIR] + imageDelta), opcode);
                if (opcode[0] != OpCallRelative32)
                {
                    values[(int)ClientConstant.E_REDIR] = 0;
                    values[(int)ClientConstant.E_OLDDIR] = 0;
                }
            }

            if (values[(int)ClientConstant.E_REDIR] == 0 ||
                values[(int)ClientConstant.E_OLDDIR] != EventCaveBase)
            {
                return;
            }

            uint original = 0;
            byte[] cave = new byte[5];
            uint caveAddress = unchecked(EventCaveBase + imageDelta);
            if (ProcessMemory.ReadMem(processHandle, caveAddress, cave) && cave[0] == OpPushImmediate32)
            {
                original = BitConverter.ToUInt32(cave, 1);
                if (original == caveAddress)
                {
                    // Points at itself: nothing usable to recover.
                    original = 0;
                }
                else
                {
                    original = unchecked(original - imageDelta);
                }
            }

            if (original != 0)
            {
                values[(int)ClientConstant.E_OLDDIR] = original;
            }
            else
            {
                values[(int)ClientConstant.E_REDIR] = 0;
                values[(int)ClientConstant.E_OLDDIR] = 0;
            }
        }

        /// <summary>One dword at a live address, zero when it cannot be read (as <c>ReadMem</c> leaves it).</summary>
        private static uint ReadDword(uint processHandle, uint address)
        {
            byte[] buffer = new byte[4];
            ProcessMemory.ReadMem(processHandle, address, buffer);
            return BitConverter.ToUInt32(buffer, 0);
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Accessors
        ////////////////////////////////////////////////////////////////////////////////

        /// <summary>A <c>C_*</c>/<c>E_*</c> slot, rebased to where the image really is.</summary>
        private uint Rebased(ClientConstant field)
        {
            uint value = values[(int)field];
            return value == 0 ? 0 : unchecked(value + imageDelta);
        }

        /// <summary>A <c>B_*</c>/<c>F_*</c> slot as stored.</summary>
        private uint Raw(ClientConstant field)
        {
            return values[(int)field];
        }

        /// <summary>A <c>B_*</c> slot whose zero means "the legacy layout": the caller's fallback.</summary>
        private uint RawOr(ClientConstant field, uint fallback)
        {
            uint value = values[(int)field];
            return value == 0 ? fallback : value;
        }

        // VARIABLES: globals in the client's data segment.

        public uint BLOCKINFO
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.C_BLOCKINFO); } finally { sync.EndRead(); } }
        }

        public uint CLILOGGED
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.C_CLILOGGED); } finally { sync.EndRead(); } }
        }

        public uint CLIXRES
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.C_CLIXRES); } finally { sync.EndRead(); } }
        }

        public uint ENEMYID
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.C_ENEMYID); } finally { sync.EndRead(); } }
        }

        public uint SHARDPOS
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.C_SHARDPOS); } finally { sync.EndRead(); } }
        }

        public uint NEXTCPOS
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.C_NEXTCPOS); } finally { sync.EndRead(); } }
        }

        public uint SYSMSG
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.C_SYSMSG); } finally { sync.EndRead(); } }
        }

        public uint CONTPOS
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.C_CONTPOS); } finally { sync.EndRead(); } }
        }

        public uint ENEMYHITS
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.C_ENEMYHITS); } finally { sync.EndRead(); } }
        }

        public uint LHANDID
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.C_LHANDID); } finally { sync.EndRead(); } }
        }

        public uint CHARDIR
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.C_CHARDIR); } finally { sync.EndRead(); } }
        }

        public uint TARGETCNT
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.C_TARGETCNT); } finally { sync.EndRead(); } }
        }

        public uint CURSORKIND
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.C_CURSORKIND); } finally { sync.EndRead(); } }
        }

        public uint TARGETCURS
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.C_TARGETCURS); } finally { sync.EndRead(); } }
        }

        public uint CLILEFT
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.C_CLILEFT); } finally { sync.EndRead(); } }
        }

        public uint CHARPTR
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.C_CHARPTR); } finally { sync.EndRead(); } }
        }

        public uint LLIFTEDID
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.C_LLIFTEDID); } finally { sync.EndRead(); } }
        }

        public uint LSHARD
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.C_LSHARD); } finally { sync.EndRead(); } }
        }

        public uint POPUPID
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.C_POPUPID); } finally { sync.EndRead(); } }
        }

        public uint JOURNALPTR
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.C_JOURNALPTR); } finally { sync.EndRead(); } }
        }

        public uint SKILLCAPS
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.C_SKILLCAPS); } finally { sync.EndRead(); } }
        }

        public uint SKILLLOCK
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.C_SKILLLOCK); } finally { sync.EndRead(); } }
        }

        public uint SKILLSPOS
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.C_SKILLSPOS); } finally { sync.EndRead(); } }
        }

        public uint CLILOC
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.C_CLILOC); } finally { sync.EndRead(); } }
        }

        public uint BUFFTIMERS
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.C_BUFFTIMERS); } finally { sync.EndRead(); } }
        }

        public uint MULTILIST
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.C_MULTILIST); } finally { sync.EndRead(); } }
        }

        public uint WORLDGRID
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.C_WORLDGRID); } finally { sync.EndRead(); } }
        }

        public uint STATICVT
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.C_STATICVT); } finally { sync.EndRead(); } }
        }

        // BASE CONSTANTS: offsets inside an object.

        public uint BTARGPROC
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_TARGPROC); } finally { sync.EndRead(); } }
        }

        public uint BCHARSTATUS
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_CHARSTATUS); } finally { sync.EndRead(); } }
        }

        public uint BITEMID
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_ITEMID); } finally { sync.EndRead(); } }
        }

        public uint BITEMTYPE
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_ITEMTYPE); } finally { sync.EndRead(); } }
        }

        public uint BITEMSTACK
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_ITEMSTACK); } finally { sync.EndRead(); } }
        }

        public uint BSTATNAME
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_STATNAME); } finally { sync.EndRead(); } }
        }

        public uint BSTATWEIGHT
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_STATWEIGHT); } finally { sync.EndRead(); } }
        }

        public uint BSTATAR
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_STATAR); } finally { sync.EndRead(); } }
        }

        public uint BSTATML
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_STATML); } finally { sync.EndRead(); } }
        }

        public uint BCONTSIZEX
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_CONTSIZEX); } finally { sync.EndRead(); } }
        }

        public uint BCONTX
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_CONTX); } finally { sync.EndRead(); } }
        }

        public uint BCONTITEM
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_CONTITEM); } finally { sync.EndRead(); } }
        }

        public uint BCONTNEXT
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_CONTNEXT); } finally { sync.EndRead(); } }
        }

        public uint BENEMYHPVAL
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_ENEMYHPVAL); } finally { sync.EndRead(); } }
        }

        public uint BSHOPCURRENT
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_SHOPCURRENT); } finally { sync.EndRead(); } }
        }

        public uint BSHOPNEXT
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_SHOPNEXT); } finally { sync.EndRead(); } }
        }

        public uint BBILLFIRST
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_BILLFIRST); } finally { sync.EndRead(); } }
        }

        public uint BSKILLDIST
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_SKILLDIST); } finally { sync.EndRead(); } }
        }

        public uint BSYSMSGSTR
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_SYSMSGSTR); } finally { sync.EndRead(); } }
        }

        public uint BEVSKILLPAR
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_EVSKILLPAR); } finally { sync.EndRead(); } }
        }

        public uint BLLIFTEDTYPE
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_LLIFTEDTYPE); } finally { sync.EndRead(); } }
        }

        public uint BLLIFTEDKIND
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_LLIFTEDKIND); } finally { sync.EndRead(); } }
        }

        public uint BLANG
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_LANG); } finally { sync.EndRead(); } }
        }

        public uint BTITHE
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_TITHE); } finally { sync.EndRead(); } }
        }

        public uint BFINDREP
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_FINDREP); } finally { sync.EndRead(); } }
        }

        public uint BSHOPPRICE
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_SHOPPRICE); } finally { sync.EndRead(); } }
        }

        public uint BGUMPPTR
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_GUMPPTR); } finally { sync.EndRead(); } }
        }

        public uint BITEMSLOT
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_ITEMSLOT); } finally { sync.EndRead(); } }
        }

        public uint BMEMBASE
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_MEMBASE); } finally { sync.EndRead(); } }
        }

        public uint BPACKETVER
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_PACKETVER); } finally { sync.EndRead(); } }
        }

        public uint BLTARGTILE
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_LTARGTILE); } finally { sync.EndRead(); } }
        }

        public uint BLTARGX
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_LTARGX); } finally { sync.EndRead(); } }
        }

        public uint BSTAT1
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_STAT1); } finally { sync.EndRead(); } }
        }

        public uint BJCOL
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_JCOL); } finally { sync.EndRead(); } }
        }

        public uint BJKIND
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_JKIND); } finally { sync.EndRead(); } }
        }

        public uint BJNEXTPTR
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_JNEXTPTR); } finally { sync.EndRead(); } }
        }

        public uint BPATHPROLOGUE
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_PATHPROLOGUE); } finally { sync.EndRead(); } }
        }

        public uint BBUFFVEC
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_BUFFVEC); } finally { sync.EndRead(); } }
        }

        public uint BBUFFSIZE
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_BUFFSIZE); } finally { sync.EndRead(); } }
        }

        public uint BSTLHEAD
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_STLHEAD); } finally { sync.EndRead(); } }
        }

        public uint BCLILOCKEY
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_CLILOCKEY); } finally { sync.EndRead(); } }
        }

        public uint BMULTINEXT
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.B_MULTINEXT); } finally { sync.EndRead(); } }
        }

        /// <summary>Position block inside a world object; the legacy layout's <c>$24</c> when unset.</summary>
        public uint BPOS
        {
            get { sync.BeginRead(); try { return RawOr(ClientConstant.B_POS, 0x24); } finally { sync.EndRead(); } }
        }

        /// <summary>Next container position's X relative to <see cref="NEXTCPOS"/>; legacy <c>+4</c>.</summary>
        public uint BNEXTCX
        {
            get { sync.BeginRead(); try { return RawOr(ClientConstant.B_NEXTCX, 4); } finally { sync.EndRead(); } }
        }

        /// <summary>Client window's top relative to <see cref="CLILEFT"/>; legacy <c>+4</c>.</summary>
        public uint BCLITOP
        {
            get { sync.BeginRead(); try { return RawOr(ClientConstant.B_CLITOP, 4); } finally { sync.EndRead(); } }
        }

        /// <summary>Last target's id, from <see cref="LHANDID"/>; legacy <c>$18</c>.</summary>
        public uint BLTARGID
        {
            get { sync.BeginRead(); try { return RawOr(ClientConstant.B_LTARGID, 0x18); } finally { sync.EndRead(); } }
        }

        /// <summary>
        /// Last target's kind, from <see cref="LHANDID"/>; the legacy distance is measured from the
        /// tile rather than fixed, so its fallback reads another slot.
        /// </summary>
        public uint BLTARGKIND
        {
            get
            {
                sync.BeginRead();
                try
                {
                    return RawOr(ClientConstant.B_LTARGKIND, values[(int)ClientConstant.B_LTARGTILE] + 4);
                }
                finally
                {
                    sync.EndRead();
                }
            }
        }

        /// <summary>Last spell cast, from <see cref="LHANDID"/>; legacy <c>$10</c>.</summary>
        public uint BLSPELL
        {
            get { sync.BeginRead(); try { return RawOr(ClientConstant.B_LSPELL, 0x10); } finally { sync.EndRead(); } }
        }

        /// <summary>Last skill used, from <see cref="LHANDID"/>; legacy <c>$14</c>.</summary>
        public uint BLSKILL
        {
            get { sync.BeginRead(); try { return RawOr(ClientConstant.B_LSKILL, 0x14); } finally { sync.EndRead(); } }
        }

        /// <summary>Item id the arm macro equips, from <see cref="LHANDID"/>; legacy <c>+0</c>.</summary>
        public uint BLHAND
        {
            get { sync.BeginRead(); try { return RawOr(ClientConstant.B_LHAND, 0); } finally { sync.EndRead(); } }
        }

        /// <summary>Item id the disarm macro equips, from <see cref="LHANDID"/>; legacy <c>+4</c>.</summary>
        public uint BRHAND
        {
            get { sync.BeginRead(); try { return RawOr(ClientConstant.B_RHAND, 4); } finally { sync.EndRead(); } }
        }

        /// <summary>The property function's scratch dword; legacy <c>$CC</c>.</summary>
        public uint BPROPFLAG
        {
            get { sync.BeginRead(); try { return RawOr(ClientConstant.B_PROPFLAG, 0xCC); } finally { sync.EndRead(); } }
        }

        /// <summary>Next pointer in a world grid cell; the fixed layout's <c>$18</c> when unset.</summary>
        public uint BGRIDNEXT
        {
            get { sync.BeginRead(); try { return RawOr(ClientConstant.B_GRIDNEXT, 0x18); } finally { sync.EndRead(); } }
        }

        /// <summary>World grid side length; the fixed layout's 64 when unset.</summary>
        public uint BGRIDSIZE
        {
            get { sync.BeginRead(); try { return RawOr(ClientConstant.B_GRIDSIZE, 64); } finally { sync.EndRead(); } }
        }

        /// <summary>A static object's owning house; the fixed layout's <c>$A4</c> when unset.</summary>
        public uint BMULTIOWNER
        {
            get { sync.BeginRead(); try { return RawOr(ClientConstant.B_MULTIOWNER, 0xA4); } finally { sync.EndRead(); } }
        }

        // EVENTS: code addresses the event layer patches.

        public uint EREDIR
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.E_REDIR); } finally { sync.EndRead(); } }
        }

        public uint EOLDDIR
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.E_OLDDIR); } finally { sync.EndRead(); } }
        }

        public uint EEXMSGADDR
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.E_EXMSGADDR); } finally { sync.EndRead(); } }
        }

        public uint EITEMPROPID
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.E_ITEMPROPID); } finally { sync.EndRead(); } }
        }

        public uint EITEMNAMEADDR
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.E_ITEMNAMEADDR); } finally { sync.EndRead(); } }
        }

        public uint EITEMPROPADDR
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.E_ITEMPROPADDR); } finally { sync.EndRead(); } }
        }

        public uint EITEMCHECKADDR
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.E_ITEMCHECKADDR); } finally { sync.EndRead(); } }
        }

        public uint EITEMREQADDR
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.E_ITEMREQADDR); } finally { sync.EndRead(); } }
        }

        public uint EPATHFINDADDR
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.E_PATHFINDADDR); } finally { sync.EndRead(); } }
        }

        public uint EPATHFINDMID
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.E_PATHFINDMID); } finally { sync.EndRead(); } }
        }

        public uint ESLEEPADDR
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.E_SLEEPADDR); } finally { sync.EndRead(); } }
        }

        public uint EDRAGADDR
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.E_DRAGADDR); } finally { sync.EndRead(); } }
        }

        public uint ESYSMSGADDR
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.E_SYSMSGADDR); } finally { sync.EndRead(); } }
        }

        public uint EMACROADDR
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.E_MACROADDR); } finally { sync.EndRead(); } }
        }

        public uint EMACROTAB
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.E_MACROTAB); } finally { sync.EndRead(); } }
        }

        public uint ESKILLLOCKADDR
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.E_SKILLLOCKADDR); } finally { sync.EndRead(); } }
        }

        public uint ESENDPACKET
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.E_SENDPACKET); } finally { sync.EndRead(); } }
        }

        public uint ESENDLEN
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.E_SENDLEN); } finally { sync.EndRead(); } }
        }

        public uint ESENDECX
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.E_SENDECX); } finally { sync.EndRead(); } }
        }

        public uint ECONTTOP
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.E_CONTTOP); } finally { sync.EndRead(); } }
        }

        public uint ESTATBAR
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.E_STATBAR); } finally { sync.EndRead(); } }
        }

        public uint ENEWOBJ
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.E_NEWOBJ); } finally { sync.EndRead(); } }
        }

        public uint EMSGGATE
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.E_MSGGATE); } finally { sync.EndRead(); } }
        }

        public uint EMSGFLAGA
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.E_MSGFLAGA); } finally { sync.EndRead(); } }
        }

        public uint EMSGFLAGB
        {
            get { sync.BeginRead(); try { return Rebased(ClientConstant.E_MSGFLAGB); } finally { sync.EndRead(); } }
        }

        // FEATURES: calling conventions and layouts a build changed.

        public uint FEXTSTAT
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.F_EXTSTAT); } finally { sync.EndRead(); } }
        }

        public uint FEVPROPERTY
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.F_EVPROPERTY); } finally { sync.EndRead(); } }
        }

        public uint FMACROMAP
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.F_MACROMAP); } finally { sync.EndRead(); } }
        }

        public uint FEXCHARSTATC
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.F_EXCHARSTATC); } finally { sync.EndRead(); } }
        }

        public uint FPACKETVER
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.F_PACKETVER); } finally { sync.EndRead(); } }
        }

        public uint FPATHFINDVER
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.F_PATHFINDVER); } finally { sync.EndRead(); } }
        }

        public uint FFLAGS
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.F_FLAGS); } finally { sync.EndRead(); } }
        }

        public uint FSYSMSGDIRECT
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.F_SYSMSGDIRECT); } finally { sync.EndRead(); } }
        }

        public uint FJOURNALDIRECT
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.F_JOURNALDIRECT); } finally { sync.EndRead(); } }
        }

        /// <summary>
        /// True when a detected inline journal stores Unicode as the value 1 in <c>B_JKIND</c>
        /// rather than the older <c>$12</c> type code. See <see cref="DetectJournalLayout"/>.
        /// </summary>
        public bool JOURNALUNICODEISFLAG
        {
            get { sync.BeginRead(); try { return journalUnicodeIsFlag; } finally { sync.EndRead(); } }
        }

        public uint FSENDTHISCALL
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.F_SENDTHISCALL); } finally { sync.EndRead(); } }
        }

        public uint FDRAGFASTCALL
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.F_DRAGFASTCALL); } finally { sync.EndRead(); } }
        }

        public uint FBLOCKINFOFAST
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.F_BLOCKINFOFAST); } finally { sync.EndRead(); } }
        }

        public uint FPROPFAST
        {
            get { sync.BeginRead(); try { return Raw(ClientConstant.F_PROPFAST); } finally { sync.EndRead(); } }
        }
    }
}
