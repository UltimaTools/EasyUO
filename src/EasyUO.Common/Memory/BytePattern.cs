// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;

namespace EasyUO.Common.Memory
{
    /// <summary>
    /// Port of <c>access.FindPos</c>: the byte-pattern search behind signature scanning.
    ///
    /// The Pascal original is the one genuine inline-assembly block in the codebase -- a naive
    /// sliding-window scan with a caller-chosen wildcard byte, written in x86 and later rewritten
    /// for x86-64 registers. The algorithm is what matters and it is small: try each candidate
    /// offset from the start of the buffer, compare byte by byte, treat the wildcard as a match
    /// for anything, and on a mismatch resume one byte after the candidate that failed.
    ///
    /// Two properties of the original are kept because callers depend on them:
    ///
    /// - The wildcard is a byte VALUE, not a position: a pattern containing the wildcard value
    ///   matches anything there. The updater's scan strings use <c>?</c> as the wildcard, but any
    ///   byte works, and a pattern with no wildcard simply never takes that branch.
    /// - A pattern longer than the buffer reports not-found rather than reading past the end. In
    ///   the assembly that falls out of comparing the candidate pointer against
    ///   <c>buffer + length - patternLength</c>, which lands before the buffer; here it falls out
    ///   of the loop bound. Both mean "not found".
    /// </summary>
    public static class BytePattern
    {
        /// <summary>
        /// The offset of the first match, or -1. <paramref name="joker"/> is the byte that matches
        /// anything. An empty pattern reports -1: the assembly had no well-defined answer (it would
        /// have read one byte past the pattern and looped), and no caller passes one.
        /// </summary>
        public static int FindPos(ReadOnlySpan<byte> buffer, ReadOnlySpan<byte> pattern, byte joker)
        {
            if (pattern.Length == 0 || buffer.Length < pattern.Length)
            {
                return -1;
            }

            int lastCandidate = buffer.Length - pattern.Length;
            for (int start = 0; start <= lastCandidate; start++)
            {
                int position = 0;
                while (position < pattern.Length)
                {
                    byte expected = pattern[position];
                    if (expected != joker && buffer[start + position] != expected)
                    {
                        break;
                    }

                    position++;
                }

                if (position == pattern.Length)
                {
                    return start;
                }
            }

            return -1;
        }
    }
}
