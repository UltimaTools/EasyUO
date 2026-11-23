// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;

namespace EasyUO.Engine.ClientData
{
    /// <summary>
    /// The table shapes the generated client data is written in: one row of a milestone delta, one
    /// milestone, one known version, one signature-scan pattern, one relocatable build.
    ///
    /// They are structure, not behaviour -- the Pascal unit's <c>TSysVarList</c>,
    /// <c>TMilestoneEntry</c>, <c>TVersionIndexEntry</c>, <c>TScannerEntry</c> and
    /// <c>TModernBuild</c> records, in the same order, with the same fields. The generated files
    /// fill them and <see cref="CstDb"/> reads them; nothing else touches them.
    /// </summary>
    internal readonly struct ConstantValue
    {
        public ConstantValue(ClientConstant field, uint value)
        {
            Field = field;
            Value = value;
        }

        /// <summary>Which constant this row sets.</summary>
        public readonly ClientConstant Field;

        public readonly uint Value;
    }

    /// <summary>One point in version history where the resolved state changed.</summary>
    internal readonly struct MilestoneTable
    {
        public MilestoneTable(string normVersion, ConstantValue[] values)
        {
            NormVersion = normVersion;
            Values = values;
        }

        /// <summary>Zero-padded sort key, e.g. <c>007.000.108.000</c>; never shown or compared raw.</summary>
        public readonly string NormVersion;

        /// <summary>Only the fields that changed at this milestone, relative to every older one.</summary>
        public readonly ConstantValue[] Values;
    }

    /// <summary>One client version string, as the client's own version resource spells it.</summary>
    internal readonly struct VersionEntry
    {
        public VersionEntry(string cli, int milestone)
        {
            Cli = cli;
            Milestone = milestone;
        }

        public readonly string Cli;

        /// <summary>Index into <see cref="CstDbTables.Milestones"/>.</summary>
        public readonly int Milestone;
    }

    /// <summary>
    /// What a scan match turns into. The numbers are the scan-string file's own column letters,
    /// read out of the updater's <c>GetAddr</c>: <c>X</c> is <see cref="Direct"/>, <c>C</c> is
    /// <see cref="Dereference"/>, <c>CB</c> is <see cref="RelativeDisplacement"/>.
    /// </summary>
    internal enum ScanMode
    {
        /// <summary>The match address is the address.</summary>
        Direct = 1,

        /// <summary><c>call</c>/<c>jmp</c> displacement: target + dword(target) + 4.</summary>
        RelativeDisplacement = 2,

        /// <summary>The match address holds a pointer to the address.</summary>
        Dereference = 3,

        /// <summary>
        /// A distance between two addresses in the same match (<c>[match+AddOffset1]</c> minus
        /// <c>[match+AddOffset2]</c>) -- the port's own addition, for a <c>B_*</c> offset that sits
        /// between two globals.
        /// </summary>
        Distance = 4,
    }

    /// <summary>One signature-scan row.</summary>
    internal readonly struct ScanEntry
    {
        public ScanEntry(byte joker, int addOffset1, ScanMode mode, int addOffset2, ClientConstant field, string pattern)
        {
            Joker = joker;
            AddOffset1 = addOffset1;
            Mode = mode;
            AddOffset2 = addOffset2;
            Field = field;
            Pattern = pattern;
        }

        /// <summary>The byte value the pattern ignores; always <c>$11</c> in the shipped tables.</summary>
        public readonly byte Joker;

        /// <summary>Applied to the match address before <see cref="Mode"/>.</summary>
        public readonly int AddOffset1;

        public readonly ScanMode Mode;

        /// <summary>Applied after <see cref="Mode"/>. For <see cref="ScanMode.Distance"/>, the second operand's offset.</summary>
        public readonly int AddOffset2;

        public readonly ClientConstant Field;

        /// <summary>Hex-encoded signature, in the updater's own scan-string spelling.</summary>
        public readonly string Pattern;

        /// <summary>
        /// The pattern bytes, two hex characters per byte. A pair that is not hex reads as zero,
        /// which is what <c>StrToIntDef</c> did with it -- the generator rejects such a pattern, so
        /// this only matters for a table edited by hand.
        /// </summary>
        public byte[] Decode()
        {
            int count = Pattern.Length / 2;
            byte[] bytes = new byte[count];

            for (int i = 0; i < count; i++)
            {
                int high = HexDigit(Pattern[i * 2]);
                int low = HexDigit(Pattern[(i * 2) + 1]);
                bytes[i] = high < 0 || low < 0 ? (byte)0 : (byte)((high << 4) | low);
            }

            return bytes;
        }

        private static int HexDigit(char character)
        {
            if (character >= '0' && character <= '9')
            {
                return character - '0';
            }

            if (character >= 'a' && character <= 'f')
            {
                return character - 'a' + 10;
            }

            if (character >= 'A' && character <= 'F')
            {
                return character - 'A' + 10;
            }

            return -1;
        }
    }

    /// <summary>
    /// One relocatable ("modern") client build: a layout that is assumed to survive a rebuild, and
    /// the addresses of the one binary the stamp identifies.
    /// </summary>
    internal readonly struct ModernBuild
    {
        public ModernBuild(uint stamp, ConstantValue[] layout, ConstantValue[] addrs)
        {
            Stamp = stamp;
            Layout = layout;
            Addrs = addrs;
        }

        /// <summary>The PE <c>TimeDateStamp</c> of the build the addresses were read from.</summary>
        public readonly uint Stamp;

        public readonly ConstantValue[] Layout;

        public readonly ConstantValue[] Addrs;
    }
}
