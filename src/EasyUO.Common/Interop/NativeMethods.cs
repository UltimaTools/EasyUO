using System;
using System.Runtime.InteropServices;
using System.Text;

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

        /// <summary>
        /// The reverse: a handle the API returned, as the <see cref="uint"/> the Pascal code (and
        /// therefore this port) passes around. Windows guarantees every handle value fits in 32
        /// bits, so nothing is lost. A module handle -- <see cref="LoadLibrary"/>'s answer, which
        /// is a base address in this process -- is the one kind that does not, and is kept as an
        /// <see cref="IntPtr"/> here.
        /// </summary>
        public static uint ToHandleValue(IntPtr handle)
        {
            return (uint)handle.ToInt64();
        }

        /// <summary>A 32-bit target address as a base pointer.</summary>
        public static IntPtr ToAddress(uint address)
        {
            return (IntPtr)(nint)address;
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Windows: which windows exist (the client picker's list)
        ////////////////////////////////////////////////////////////////////////////////

        /// <summary><c>ERROR_ACCESS_DENIED</c>: the client runs with more privilege than we do.</summary>
        public const uint ERROR_ACCESS_DENIED = 5;

        /// <summary>The <c>EnumWindows</c> callback shape; <see cref="EnumWindowsProc"/> returns true to continue.</summary>
        public delegate bool EnumWindowsProc(IntPtr window, IntPtr parameter);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool EnumWindows(EnumWindowsProc callback, IntPtr parameter);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        [DllImport("user32.dll", EntryPoint = "GetClassNameA", CharSet = CharSet.Ansi, SetLastError = true)]
        public static extern int GetClassName(IntPtr window, StringBuilder className, int maxCount);

        /// <summary>
        /// <c>GetWindowTextA</c> into a byte buffer: a window title is arbitrary client text, and
        /// the engine's strings are one char per byte, so it is read as bytes and never through an
        /// ANSI-to-UTF-16 conversion (see PORTING.md §3).
        /// </summary>
        [DllImport("user32.dll", EntryPoint = "GetWindowTextA", SetLastError = true)]
        public static extern int GetWindowText(IntPtr window, byte[] text, int maxCount);

        /// <summary>
        /// <c>SetWindowTextA</c>. The buffer must be NUL-terminated, as the original's <c>PChar</c>
        /// argument was.
        /// </summary>
        [DllImport("user32.dll", EntryPoint = "SetWindowTextA", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetWindowText(IntPtr window, byte[] text);

        /// <summary>A screen point, as <c>GetCursorPos</c> fills it and <c>ScreenToClient</c> maps it.</summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct Point
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetCursorPos(out Point point);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool ScreenToClient(IntPtr window, ref Point point);

        ////////////////////////////////////////////////////////////////////////////////
        // Windows: patching a running client's code
        ////////////////////////////////////////////////////////////////////////////////

        /// <summary><c>PAGE_EXECUTE_READWRITE</c>: what a code cave is written through.</summary>
        public const uint PAGE_EXECUTE_READWRITE = 0x40;

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool VirtualProtectEx(
            IntPtr process, IntPtr address, UIntPtr size, uint newProtect, out uint oldProtect);

        ////////////////////////////////////////////////////////////////////////////////
        // Windows: where a client's exe is, and what version its resource block says
        ////////////////////////////////////////////////////////////////////////////////

        /// <summary>
        /// <c>GetModuleFileNameExA</c>. The ANSI entry point on purpose: the original loaded exactly
        /// that symbol, and the port compares its answer with the byte strings the rest of the
        /// engine builds.
        /// </summary>
        [DllImport("psapi.dll", EntryPoint = "GetModuleFileNameExA", CharSet = CharSet.Ansi, SetLastError = true)]
        public static extern uint GetModuleFileNameEx(IntPtr process, IntPtr module, StringBuilder fileName, uint size);

        [DllImport("version.dll", EntryPoint = "GetFileVersionInfoSizeA", CharSet = CharSet.Ansi, SetLastError = true)]
        public static extern uint GetFileVersionInfoSize(string fileName, out uint handle);

        [DllImport("version.dll", EntryPoint = "GetFileVersionInfoA", CharSet = CharSet.Ansi, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetFileVersionInfo(string fileName, uint handle, uint length, byte[] data);

        /// <summary>
        /// <c>VerQueryValueA</c>. The returned pointer points <b>into</b> <paramref name="block"/>,
        /// so the caller must keep that block pinned while it reads -- see
        /// <c>ClientVersionScanner</c>.
        /// </summary>
        [DllImport("version.dll", EntryPoint = "VerQueryValueA", CharSet = CharSet.Ansi, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool VerQueryValue(IntPtr block, string subBlock, out IntPtr buffer, out uint length);
    }
}
