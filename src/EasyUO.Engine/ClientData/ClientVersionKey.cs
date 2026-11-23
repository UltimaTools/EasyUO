// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Text;

namespace EasyUO.Engine.ClientData
{
    /// <summary>
    /// Which client versions the table can resolve, and through which milestone.
    ///
    /// Port of the Pascal unit's <c>TryNormalizeVersion</c>, <c>ExactMatchMilestoneIndex</c>,
    /// <c>FloorMilestoneIndex</c> and <c>CliVerSupported</c>. The two-pass lookup is deliberate and
    /// load-bearing:
    ///
    /// - Pass one matches one of the known version strings exactly (case-insensitively). That is
    ///   what keeps the 223 hand-verified versions resolving bit-identically to the original flat
    ///   table; it never has to reason about the sort key at all.
    /// - Pass two is only for a version string the table has never seen. It normalizes the string
    ///   into a fixed-width sort key and floors: the newest milestone whose key is not newer than
    ///   the target. That is what lets a client build released after this table was last updated
    ///   still resolve against the nearest known milestone instead of being refused.
    ///
    /// Two known versions (<c>5.0.1d1</c>, <c>5.0.1a1</c>) normalize to the same key as their
    /// neighbours, which is exactly why pass one exists: a comparator alone could not tell them
    /// apart, and it never has to.
    /// </summary>
    public static class ClientVersionKey
    {
        /// <summary>
        /// The milestone <paramref name="cliVer"/> resolves through, or -1 when the table does not
        /// cover it. The empty string, a string that is not version-shaped, and a version older
        /// than the oldest milestone all report -1; the caller decides what that means (the
        /// interpreter leaves its previously resolved state alone).
        /// </summary>
        internal static int ResolveMilestone(string cliVer)
        {
            if (string.IsNullOrEmpty(cliVer))
            {
                return -1;
            }

            int exact = ExactMilestone(cliVer.ToLowerInvariant());
            if (exact != -1)
            {
                return exact;
            }

            if (!TryNormalize(cliVer, out string normVer))
            {
                return -1;
            }

            return FloorMilestone(normVer);
        }

        /// <summary>
        /// Port of <c>CliVerSupported</c>: whether the table covers this version at all, without
        /// touching any state. The client picker's window filter uses this instead of the original
        /// flat <c>SupportedCli</c> string, which is why a newer client build is selectable as soon
        /// as it floors to a known milestone.
        /// </summary>
        public static bool IsSupported(string cliVer)
        {
            return ResolveMilestone(cliVer) != -1;
        }

        /// <summary>
        /// Port of <c>TryNormalizeVersion</c>: lowercase, strip one trailing <c>[a-z]</c> suffix,
        /// zero-pad every dot-separated segment to three digits, and re-append the suffix --
        /// <c>5.0.1d1</c> becomes <c>005.000.001.d</c>.
        ///
        /// False for anything that does not even look like a version: the original required a
        /// leading digit rather than relying on the incidental fact that <c>'.' &lt; '0'</c> makes
        /// garbage fall off the end of the floor lookup. A segment longer than three digits keeps
        /// its last three, as the original's <c>Copy</c> did.
        /// </summary>
        public static bool TryNormalize(string cliVer, out string normVer)
        {
            normVer = null;

            if (string.IsNullOrEmpty(cliVer) || cliVer[0] < '0' || cliVer[0] > '9')
            {
                return false;
            }

            string text = cliVer.ToLowerInvariant();
            string suffix = "";

            for (int i = 0; i < text.Length; i++)
            {
                char character = text[i];
                if (character >= 'a' && character <= 'z')
                {
                    suffix = "." + character;
                    text = text.Substring(0, i);
                    break;
                }
            }

            StringBuilder key = new StringBuilder();
            while (text.Length > 0)
            {
                int dot = text.IndexOf('.');
                string part = dot < 0 ? text : text.Substring(0, dot);
                text = dot < 0 ? "" : text.Substring(dot + 1);

                key.Append(Pad(part));
                key.Append('.');
            }

            if (key.Length > 0)
            {
                key.Length--;
            }

            normVer = key.ToString() + suffix;
            return true;
        }

        /// <summary>Pass one: the first known version whose string matches, case-insensitively.</summary>
        private static int ExactMilestone(string lowerCli)
        {
            VersionEntry[] index = CstDbTables.VersionIndex;
            for (int i = 0; i < index.Length; i++)
            {
                if (string.Equals(index[i].Cli.ToLowerInvariant(), lowerCli, StringComparison.Ordinal))
                {
                    return index[i].Milestone;
                }
            }

            return -1;
        }

        /// <summary>
        /// Pass two: the milestones run newest-first, so walk forward while the target is newer and
        /// stop at the first one that is not. -1 when the target is older than all of them.
        /// </summary>
        private static int FloorMilestone(string normVer)
        {
            MilestoneTable[] milestones = CstDbTables.Milestones;
            int last = milestones.Length - 1;

            int i = 0;
            while (i <= last && string.CompareOrdinal(milestones[i].NormVersion, normVer) > 0)
            {
                i++;
            }

            return i > last ? -1 : i;
        }

        /// <summary>The original's <c>Copy('000' + Part, Length('000' + Part) - 2, 3)</c>.</summary>
        private static string Pad(string part)
        {
            string padded = "000" + part;
            return padded.Substring(padded.Length - 3, 3);
        }
    }
}
