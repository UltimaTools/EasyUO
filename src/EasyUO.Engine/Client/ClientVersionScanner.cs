// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using EasyUO.Common.Interop;
using EasyUO.Common.Text;

namespace EasyUO.Engine.Client
{
    /// <summary>
    /// Port of <c>uo/uoscanver.pas</c>: names the build of an attached UO client, so the client data
    /// table knows which offsets it is addressing.
    ///
    /// Two fingerprints cover the old client generations, and the exe's own version resource covers
    /// everything else:
    ///
    /// - <c>ScanStr2</c> fits 3.0.x-5.0.6e. The match sits inside the code that reports the client
    ///   version, and the patch-level characters live in the ten bytes just before it, with the
    ///   build text in a string that a dword at the match points at.
    /// - <c>ScanStr1</c> fits 1.26.x-2.0.x, and reads the version text from a pointer four bytes
    ///   past the target of an instruction the match lands in.
    /// - Anything else falls back to the <c>VS_FIXEDFILEINFO</c> block of the client's exe, which
    ///   gives the modern four-part version numbers (<c>7.0.108.0</c>).
    ///
    /// The scan is tried in that order, and the winning method and address are cached so a periodic
    /// re-check costs one comparison instead of a fresh scan. The cache belongs to the scanner
    /// instance rather than the type (the Pascal unit's were module globals); the client selector
    /// owns exactly one scanner, which is what keeps the behaviour identical.
    ///
    /// Both fingerprints contain wildcards, which is what makes them survive a rebuild: the pattern
    /// matches opcodes and structure, not addresses. The joker is a byte VALUE -- <c>$02</c> for
    /// <c>ScanStr2</c> and <c>$01</c> for <c>ScanStr1</c> -- because that is how
    /// <c>access.FindPos</c> takes it.
    /// </summary>
    public sealed class ClientVersionScanner
    {
        /// <summary>The window class every UO client's game window uses.</summary>
        private const string ClientWindowClass = "Ultima Online";

        /// <summary>Longest file name Windows will return for a module; the original used 4096.</summary>
        private const int MaxExePath = 4096;

        private const byte Joker2 = 0x02;
        private const byte Joker1 = 0x01;

        /// <summary>Size of <c>VS_FIXEDFILEINFO</c>, which is what <c>VerQueryValue('\')</c> answers.</summary>
        private const uint FixedFileInfoSize = 52;

        /// <summary>Clients 3.0.x - 5.0.6e.</summary>
        private static readonly byte[] ScanStr2 =
        {
            0x68, 0x02, 0x02, 0x02, 0x02, 0xE8, 0x02, 0x02, 0x02, 0x02, 0x83,
            0xC4, 0x18, 0xC6, 0x05, 0x02, 0x02, 0x02, 0x02, 0x01, 0xB8,
        };

        /// <summary>Clients 1.26.x - 2.0.x.</summary>
        private static readonly byte[] ScanStr1 =
        {
            0xC7, 0x86, 0x98, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xA1,
            0x01, 0x01, 0x01, 0x01, 0x50, 0x8D, 0x4C, 0x24, 0x24, 0x68,
        };

        private int lastScan;
        private uint lastAddress;

        /// <summary>
        /// The client's version string, or <c>""</c> when the window is not a client, cannot be
        /// opened, or matches nothing. The empty answer is why
        /// <see cref="ClientAccessDenied"/> exists: "denied" and "unknown build" would otherwise be
        /// indistinguishable to the caller.
        /// </summary>
        public string ScanVer(uint window)
        {
            uint processHandle = OpenClient(window);
            if (processHandle == 0)
            {
                return "";
            }

            try
            {
                // A previous call already found where the fingerprint is: confirm it still matches
                // rather than scan the whole image again.
                string result = "";
                switch (lastScan)
                {
                    case 2:
                        if (VerifyBase(processHandle, lastAddress, ScanStr2, Joker2))
                        {
                            result = ReadScan2(processHandle, lastAddress);
                        }

                        break;

                    case 1:
                        if (VerifyBase(processHandle, lastAddress, ScanStr1, Joker1))
                        {
                            result = ReadScan1(processHandle, lastAddress);
                        }

                        break;
                }

                if (result.Length != 0)
                {
                    return result;
                }

                lastScan = 0;

                lastAddress = SearchMem(processHandle, ScanStr2, Joker2);
                if (lastAddress > 0)
                {
                    result = ReadScan2(processHandle, lastAddress);
                    lastScan = 2;
                    return result;
                }

                // The exe's own resource block is tried before the older fingerprint, because a
                // modern client's binary can contain the bytes the old patterns look for.
                result = GetFileVer(processHandle);
                if (result.Length != 0)
                {
                    return result;
                }

                lastAddress = SearchMem(processHandle, ScanStr1, Joker1);
                if (lastAddress > 0)
                {
                    result = ReadScan1(processHandle, lastAddress);
                    lastScan = 1;
                    return result;
                }

                return "";
            }
            finally
            {
                NativeMethods.CloseHandle(NativeMethods.ToHandle(processHandle));
            }
        }

        /// <summary>
        /// True when the client behind <paramref name="window"/> cannot be opened because it runs
        /// with higher privileges than this process (<c>ERROR_ACCESS_DENIED</c>).
        ///
        /// Port addition, kept from the Pascal port because the failure is otherwise invisible: an
        /// elevated client and an unknown client build both make <see cref="ScanVer"/> answer
        /// <c>""</c>, and only one of them is worth telling the user to fix by re-running elevated.
        /// </summary>
        public static bool ClientAccessDenied(uint window)
        {
            uint processHandle = OpenClient(window);
            if (processHandle != 0)
            {
                NativeMethods.CloseHandle(NativeMethods.ToHandle(processHandle));
                return false;
            }

            return (uint)Marshal.GetLastWin32Error() == NativeMethods.ERROR_ACCESS_DENIED;
        }

        /// <summary>
        /// The client's exe path, as the ANSI <c>GetModuleFileNameEx</c> answers it; <c>""</c> when
        /// the handle is unusable or the API is unavailable.
        /// </summary>
        public static string GetExePath(uint processHandle)
        {
            if (processHandle == 0)
            {
                return "";
            }

            StringBuilder fileName = new StringBuilder(MaxExePath);
            try
            {
                NativeMethods.GetModuleFileNameEx(
                    NativeMethods.ToHandle(processHandle), IntPtr.Zero, fileName, (uint)fileName.Capacity);
            }
            catch (DllNotFoundException)
            {
                return "";
            }
            catch (EntryPointNotFoundException)
            {
                return "";
            }

            return TruncateAtNul(fileName.ToString());
        }

        /// <summary>The <c>PChar</c> rule the original applied to the API's buffer.</summary>
        private static string TruncateAtNul(string text)
        {
            int end = text.IndexOf('\0');
            return end < 0 ? text : text.Substring(0, end);
        }

        /// <summary>
        /// The window handles of every running client, top-level, in the order the shell enumerates
        /// them. Port of <c>EnumCliWnd</c> and the list its callers filled: the Pascal callback
        /// appended to a <c>TStringList</c> because it was an <c>EnumWindows</c> callback, which a
        /// C# caller has no reason to see.
        /// </summary>
        public static IReadOnlyList<uint> ClientWindows()
        {
            List<uint> windows = new List<uint>();

            NativeMethods.EnumWindowsProc callback = delegate (IntPtr window, IntPtr parameter)
            {
                if (IsClientWindow(window))
                {
                    windows.Add(NativeMethods.ToHandleValue(window));
                }

                return true;
            };

            NativeMethods.EnumWindows(callback, IntPtr.Zero);

            // The delegate must outlive the call: nothing else references it, and the GC is allowed
            // to collect it while the shell still holds the function pointer.
            GC.KeepAlive(callback);

            return windows;
        }

        /// <summary>Whether a window belongs to a client, by its class name.</summary>
        private static bool IsClientWindow(IntPtr window)
        {
            // The original asked for 14 characters, which means 13 plus the terminator.
            StringBuilder className = new StringBuilder(14);
            NativeMethods.GetClassName(window, className, className.Capacity);

            return string.Equals(className.ToString(), ClientWindowClass, StringComparison.Ordinal);
        }

        /// <summary>Opens the client behind a window, or reports 0.</summary>
        private static uint OpenClient(uint window)
        {
            NativeMethods.GetWindowThreadProcessId(NativeMethods.ToHandle(window), out uint processId);

            return NativeMethods.ToHandleValue(
                NativeMethods.OpenProcess(NativeMethods.PROCESS_ALL_ACCESS, false, processId));
        }

        /// <summary>The original's scan: the fixed <c>$400000</c>-<c>$650000</c> window.</summary>
        private static uint SearchMem(uint processHandle, byte[] pattern, byte joker)
        {
            return PeImage.SearchMemRange(
                processHandle, pattern, joker, PeImage.LegacyScanStart, PeImage.LegacyScanEnd);
        }

        /// <summary>
        /// Confirms a cached match still sits where it did. The wildcard positions match anything,
        /// as they do in the scan itself.
        /// </summary>
        private static bool VerifyBase(uint processHandle, uint baseAddress, byte[] scanString, byte joker)
        {
            byte[] buffer = new byte[scanString.Length];
            ProcessMemory.ReadMem(processHandle, baseAddress, buffer);

            for (int i = 0; i < buffer.Length; i++)
            {
                if (scanString[i] != joker && scanString[i] != buffer[i])
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Reads a 3.0.x-5.0.6e version: <c>major.minor.revision</c> from three bytes ten to fifteen
        /// bytes before the match, then the build text from the string a dword at the match points
        /// at.
        /// </summary>
        private static string ReadScan2(uint processHandle, uint baseAddress)
        {
            // One spare byte: the appended text is a C string, and the read fills only ten.
            byte[] buffer = new byte[11];
            ProcessMemory.ReadMem(processHandle, unchecked(baseAddress - 15), buffer, 0, 10);

            string result = NumberText.IntToStr(buffer[9]) + "." +
                            NumberText.IntToStr(buffer[7]) + "." +
                            NumberText.IntToStr(buffer[5]);

            uint textAddress = BitConverter.ToUInt32(buffer, 0);
            ProcessMemory.ReadMem(processHandle, textAddress, buffer, 0, 10);

            return result + Latin1.FromZString(buffer);
        }

        /// <summary>
        /// Reads a 1.26.x-2.0.x version: the match is inside an instruction that loads a string
        /// pointer, and the text begins four bytes past that pointer.
        /// </summary>
        private static string ReadScan1(uint processHandle, uint baseAddress)
        {
            byte[] pointer = new byte[4];
            ProcessMemory.ReadMem(processHandle, unchecked(baseAddress + 11), pointer);

            uint textAddress = BitConverter.ToUInt32(pointer, 0);

            byte[] buffer = new byte[11];
            ProcessMemory.ReadMem(processHandle, unchecked(textAddress + 4), buffer, 0, 10);

            return Latin1.FromZString(buffer);
        }

        /// <summary>
        /// The version resource of the client's exe, as four dot-separated 16-bit numbers. Empty when
        /// the path or the resource cannot be read, which is what makes this a fallback rather than
        /// an answer.
        /// </summary>
        private string GetFileVer(uint processHandle)
        {
            string fileName = GetExePath(processHandle);
            if (fileName.Length == 0)
            {
                return "";
            }

            uint ignored;
            uint size = NativeMethods.GetFileVersionInfoSize(fileName, out ignored);
            if (size < 1)
            {
                return "";
            }

            byte[] block = new byte[size];
            if (!NativeMethods.GetFileVersionInfo(fileName, 0, size, block))
            {
                return "";
            }

            return ReadFixedFileVersion(block);
        }

        /// <summary>
        /// Pulls the four version words out of a version-resource block. Split out from
        /// <see cref="GetFileVer"/> so it can be exercised against a crafted block: everything else
        /// in this file needs a live client.
        /// </summary>
        internal static string ReadFixedFileVersion(byte[] block)
        {
            if (block == null)
            {
                throw new ArgumentNullException(nameof(block));
            }

            // VerQueryValue answers a pointer into the block, so it must stay pinned while read.
            // The Pascal compared Length against SizeOf(info) -- the pointer, not the struct -- and
            // never tripped over it because a successful query always answers the full struct.
            IntPtr fixedInfo = IntPtr.Zero;
            uint length = 0;
            bool found;

            unsafe
            {
                fixed (byte* pinned = block)
                {
                    found = NativeMethods.VerQueryValue((IntPtr)pinned, @"\", out fixedInfo, out length);
                    if (!found || length < FixedFileInfoSize)
                    {
                        return "";
                    }

                    uint versionMS = (uint)Marshal.ReadInt32(fixedInfo, 8);
                    uint versionLS = (uint)Marshal.ReadInt32(fixedInfo, 12);

                    return NumberText.IntToStr(versionMS >> 16) + "." +
                           NumberText.IntToStr(versionMS & 0xFFFF) + "." +
                           NumberText.IntToStr(versionLS >> 16) + "." +
                           NumberText.IntToStr(versionLS & 0xFFFF);
                }
            }
        }
    }
}
