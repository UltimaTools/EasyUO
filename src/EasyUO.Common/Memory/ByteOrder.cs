// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using EasyUO.Common.Text;

namespace EasyUO.Common.Memory
{
    /// <summary>
    /// Port of <c>access.NumStr</c>: a 32-bit value as a byte string in either byte order.
    ///
    /// The interpreter and the events layer build x86 machine code and scan signatures out of
    /// these, so both orders matter: <c>intel: true</c> is little-endian (how a dword sits in
    /// memory, and how an immediate must be written into a code cave), <c>false</c> is big-endian
    /// (how a value is compared as text).
    ///
    /// The result is a byte string -- one char per byte, see <see cref="Latin1"/> -- because the
    /// callers concatenate it with machine-code bytes, some of which are not printable and some of
    /// which are above <c>0x7F</c>.
    /// </summary>
    public static class ByteOrder
    {
        /// <summary>
        /// <c>NumStr(DW, Size, Intel)</c>: the low <paramref name="size"/> bytes of
        /// <paramref name="value"/>, least significant first when
        /// <paramref name="intel"/> is true.
        ///
        /// <paramref name="size"/> is 1, 2 or 4 at every call site (the interpreter writes a
        /// 4-byte immediate, a 2-byte length, and a 1-byte count). The Pascal version used
        /// <c>Move</c> from the 4-byte parameter, so a size above 4 would have read past it;
        /// that is not reachable and is rejected here rather than reproduced.
        /// </summary>
        public static string NumStr(uint value, int size, bool intel)
        {
            if (size < 1 || size > 4)
            {
                throw new ArgumentOutOfRangeException(nameof(size), size, "size must be 1..4");
            }

            byte[] bytes = new byte[size];
            for (int i = 0; i < size; i++)
            {
                int shift = intel ? 8 * i : 8 * (size - 1 - i);
                bytes[i] = (byte)(value >> shift);
            }

            return Latin1.FromBytes(bytes);
        }
    }
}
