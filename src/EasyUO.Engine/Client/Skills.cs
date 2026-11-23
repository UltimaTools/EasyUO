// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

namespace EasyUO.Engine.Client
{
    /// <summary>One skill of the client's skill array: its four-letter name and code.</summary>
    public struct SkillEntry
    {
        public string Name;
        public int Code;

        public SkillEntry(string name, int code)
        {
            Name = name;
            Code = code;
        }
    }

    /// <summary>
    /// The client's skill names, in the original's own order: sorted by the four-letter name, which
    /// is the invariant <see cref="Find"/>'s binary search depends on and the reason the table may
    /// not be "tidied". The codes are the client's skill-array indices, not alphabetical.
    ///
    /// Emitted from <c>uo/uocommands.pas</c>'s <c>SkillList</c> rather than retyped: a wrong code
    /// would read another skill's numbers and look perfectly plausible.
    /// </summary>
    public static class Skills
    {
        public static readonly SkillEntry[] List =
        {
            new SkillEntry("ALCH", 0),
            new SkillEntry("ANAT", 1),
            new SkillEntry("ANIL", 2),
            new SkillEntry("ANIM", 35),
            new SkillEntry("ARCH", 31),
            new SkillEntry("ARMS", 4),
            new SkillEntry("BEGG", 6),
            new SkillEntry("BLAC", 7),
            new SkillEntry("BOWC", 8),
            new SkillEntry("BUSH", 52),
            new SkillEntry("CAMP", 10),
            new SkillEntry("CARP", 11),
            new SkillEntry("CART", 12),
            new SkillEntry("CHIV", 51),
            new SkillEntry("COOK", 13),
            new SkillEntry("DETE", 14),
            new SkillEntry("DISC", 15),
            new SkillEntry("EVAL", 16),
            new SkillEntry("FENC", 42),
            new SkillEntry("FISH", 18),
            new SkillEntry("FOCU", 50),
            new SkillEntry("FORE", 19),
            new SkillEntry("HEAL", 17),
            new SkillEntry("HERD", 20),
            new SkillEntry("HIDI", 21),
            new SkillEntry("IMBU", 56),
            new SkillEntry("INSC", 23),
            new SkillEntry("ITEM", 3),
            new SkillEntry("LOCK", 24),
            new SkillEntry("LUMB", 44),
            new SkillEntry("MACE", 41),
            new SkillEntry("MAGE", 25),
            new SkillEntry("MEDI", 46),
            new SkillEntry("MINI", 45),
            new SkillEntry("MUSI", 29),
            new SkillEntry("MYST", 55),
            new SkillEntry("NECR", 49),
            new SkillEntry("NINJ", 53),
            new SkillEntry("PARR", 5),
            new SkillEntry("PEAC", 9),
            new SkillEntry("POIS", 30),
            new SkillEntry("PROV", 22),
            new SkillEntry("REMO", 48),
            new SkillEntry("RESI", 26),
            new SkillEntry("SNOO", 28),
            new SkillEntry("SPEL", 54),
            new SkillEntry("SPIR", 32),
            new SkillEntry("STEA", 33),
            new SkillEntry("STLT", 47),
            new SkillEntry("SWOR", 40),
            new SkillEntry("TACT", 27),
            new SkillEntry("TAIL", 34),
            new SkillEntry("TAST", 36),
            new SkillEntry("THRO", 57),
            new SkillEntry("TINK", 37),
            new SkillEntry("TRAC", 38),
            new SkillEntry("VETE", 39),
            new SkillEntry("WRES", 43),
        };

        /// <summary>
        /// The index of <paramref name="name"/> in <paramref name="table"/>'s range
        /// <c>[a..z]</c>, or -1. The original's recursive binary search with an ordinal compare,
        /// kept as it is: a name shorter than four letters never matches, which is why callers
        /// take the first four characters of what the script wrote.
        /// </summary>
        public static int Find(int a, int z, string name, SkillEntry[] table)
        {
            if (z < a)
            {
                return -1;
            }

            int middle = a + ((z - a) >> 1);
            int order = string.CompareOrdinal(table[middle].Name, name);

            if (order > 0)
            {
                return Find(a, middle - 1, name, table);
            }

            if (order < 0)
            {
                return Find(middle + 1, z, name, table);
            }

            return middle;
        }
    }
}
