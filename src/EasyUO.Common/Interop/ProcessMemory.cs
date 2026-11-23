// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;

namespace EasyUO.Common.Interop
{
    /// <summary>
    /// Port of <c>access.ReadMem</c> and <c>access.WriteMem</c>: the only two primitives every
    /// client read goes through.
    ///
    /// <see cref="ReadMem"/> looks like ceremony around a single API call, and it is not. Reading
    /// a fixed block at the end of a mapped region fails as a whole even when its first bytes are
    /// readable, so the original bisects: read the full length, and on failure shrink towards the
    /// largest prefix that works, discarding the API's own boolean and trusting only the
    /// bytes-transferred count. The bytes that did arrive stay in the buffer -- the zero-fill first
    /// is what makes a partly-readable block deterministic instead of holding the previous read's
    /// contents.
    ///
    /// Both quirks are preserved because callers were written around them: the return value is
    /// "some bytes arrived", not "the whole request arrived", and a failed read leaves the buffer
    /// zeroed rather than untouched.
    /// </summary>
    public static class ProcessMemory
    {
        /// <summary>
        /// Reads up to <paramref name="count"/> bytes from <paramref name="address"/> into
        /// <paramref name="buffer"/> at <paramref name="offset"/>, shortening the request rather
        /// than failing when the region ends early. True if any bytes were read.
        /// </summary>
        public static unsafe bool ReadMem(uint handle, uint address, byte[] buffer, int offset, int count)
        {
            if (buffer == null)
            {
                throw new ArgumentNullException(nameof(buffer));
            }

            if (offset < 0 || count < 0 || offset + count > buffer.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(count), "the range does not fit the buffer");
            }

            if (count == 0)
            {
                return false;
            }

            Array.Clear(buffer, offset, count);

            IntPtr process = NativeMethods.ToHandle(handle);
            IntPtr baseAddress = NativeMethods.ToAddress(address);

            bool result = false;
            uint high = (uint)count;
            uint low = 0;
            uint current = (uint)count;

            fixed (byte* target = &buffer[offset])
            {
                while (true)
                {
                    // The API's boolean is ignored on purpose: a partial read still transfers the
                    // bytes that are there, and that is exactly what the caller wants.
                    NativeMethods.ReadProcessMemory(process, baseAddress, target, (UIntPtr)current, out UIntPtr transferred);

                    if (transferred == UIntPtr.Zero)
                    {
                        high = current;
                    }
                    else
                    {
                        low = current;
                        result = true;
                    }

                    if (high - low < 2)
                    {
                        return result;
                    }

                    current = low + ((high - low) / 2);
                }
            }
        }

        /// <summary>Reads into the whole of <paramref name="buffer"/>.</summary>
        public static bool ReadMem(uint handle, uint address, byte[] buffer)
        {
            if (buffer == null)
            {
                throw new ArgumentNullException(nameof(buffer));
            }

            return ReadMem(handle, address, buffer, 0, buffer.Length);
        }

        /// <summary>
        /// Writes bytes into the target process. Unlike <see cref="ReadMem"/> this reports the
        /// API's own answer; the original had no retry here, and the call sites that matter (code
        /// caves, stack patches) must fail loudly if the write did not land.
        /// </summary>
        public static unsafe bool WriteMem(uint handle, uint address, byte[] buffer, int offset, int count)
        {
            if (buffer == null)
            {
                throw new ArgumentNullException(nameof(buffer));
            }

            if (offset < 0 || count < 0 || offset + count > buffer.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(count), "the range does not fit the buffer");
            }

            if (count == 0)
            {
                return false;
            }

            fixed (byte* source = &buffer[offset])
            {
                return NativeMethods.WriteProcessMemory(
                    NativeMethods.ToHandle(handle),
                    NativeMethods.ToAddress(address),
                    source,
                    (UIntPtr)count,
                    out UIntPtr _);
            }
        }

        public static bool WriteMem(uint handle, uint address, byte[] buffer)
        {
            if (buffer == null)
            {
                throw new ArgumentNullException(nameof(buffer));
            }

            return WriteMem(handle, address, buffer, 0, buffer.Length);
        }
    }
}
