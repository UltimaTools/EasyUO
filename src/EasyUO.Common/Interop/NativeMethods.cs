using System;
using System.Runtime.InteropServices;

namespace EasyUO.Common.Interop
{
    /// <summary>
    /// The Win32 boundary. Everything that touches another process goes through here.
    ///
    /// Handles are <see cref="uint"/> for the same reason target addresses are: the Pascal API
    /// passes handles as Cardinal, and a Windows handle value fits in 32 bits even in a 64-bit
    /// process. Widen with a zero-extending cast at the call, never a sign-extending one.
    /// </summary>
    public static class NativeMethods
    {
        public const uint PROCESS_ALL_ACCESS = 0x001F0FFF;

        public const uint MEM_COMMIT = 0x00001000;
        public const uint MEM_RESERVE = 0x00002000;
        public const uint MEM_RELEASE = 0x00008000;
        public const uint PAGE_READWRITE = 0x04;

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern unsafe bool ReadProcessMemory(
            IntPtr hProcess,
            IntPtr lpBaseAddress,
            byte* lpBuffer,
            UIntPtr nSize,
            out UIntPtr lpNumberOfBytesRead);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern unsafe bool WriteProcessMemory(
            IntPtr hProcess,
            IntPtr lpBaseAddress,
            byte* lpBuffer,
            UIntPtr nSize,
            out UIntPtr lpNumberOfBytesWritten);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(uint dwDesiredAccess, [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle, uint dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr VirtualAlloc(IntPtr lpAddress, UIntPtr dwSize, uint flAllocationType, uint flProtect);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool VirtualFree(IntPtr lpAddress, UIntPtr dwSize, uint dwFreeType);

        /// <summary>
        /// <c>NtQueryInformationProcess</c>, used only for <c>ProcessWow64Information</c> (26) to
        /// find a 32-bit client's PEB in a 64-bit host. Declared with the NTSTATUS return that the
        /// Pascal code checks against zero.
        /// </summary>
        [DllImport("ntdll.dll")]
        public static extern int NtQueryInformationProcess(
            IntPtr processHandle,
            uint processInformationClass,
            out UIntPtr processInformation,
            uint processInformationLength,
            IntPtr returnLength);

        /// <summary>A Cardinal handle as the API wants it: zero-extended, never sign-extended.</summary>
        public static IntPtr ToHandle(uint handle)
        {
            return (IntPtr)(nint)handle;
        }

        /// <summary>A 32-bit target address as a base pointer.</summary>
        public static IntPtr ToAddress(uint address)
        {
            return (IntPtr)(nint)address;
        }
    }
}
