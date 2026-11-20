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

        // The window messages and virtual keys the command layer posts. The values are Win32's,
        // spelled out here rather than pulled from a UI framework so the engine stays UI-free.

        public const uint WM_CLOSE = 0x0010;
        public const uint WM_KEYDOWN = 0x0100;
        public const uint WM_CHAR = 0x0102;
        public const uint WM_LBUTTONDOWN = 0x0201;
        public const uint WM_RBUTTONDOWN = 0x0204;

        public const int SW_SHOW = 5;
        public const uint KEYEVENTF_KEYUP = 0x0002;

        public const int VK_BACK = 0x08;
        public const int VK_TAB = 0x09;
        public const int VK_RETURN = 0x0D;
        public const int VK_SHIFT = 0x10;
        public const int VK_CONTROL = 0x11;
        public const int VK_MENU = 0x12;
        public const int VK_PAUSE = 0x13;
        public const int VK_CAPITAL = 0x14;
        public const int VK_ESCAPE = 0x1B;
        public const int VK_SPACE = 0x20;
        public const int VK_PRIOR = 0x21;
        public const int VK_NEXT = 0x22;
        public const int VK_END = 0x23;
        public const int VK_HOME = 0x24;
        public const int VK_LEFT = 0x25;
        public const int VK_UP = 0x26;
        public const int VK_RIGHT = 0x27;
        public const int VK_DOWN = 0x28;
        public const int VK_SNAPSHOT = 0x2C;
        public const int VK_INSERT = 0x2D;
        public const int VK_DELETE = 0x2E;
        public const int VK_F1 = 0x70;
        public const int VK_F10 = 0x79;
        public const int VK_F11 = 0x7A;
        public const int VK_F12 = 0x7B;
        public const int VK_NUMLOCK = 0x90;
        public const int VK_SCROLL = 0x91;

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll", SetLastError = true)]
        public static extern uint GetPixel(IntPtr hDC, int x, int y);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetCursorPos(int x, int y);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool ClientToScreen(IntPtr hWnd, ref Point point);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool ShowWindow(IntPtr hWnd, int command);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern short GetAsyncKeyState(int virtualKey);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern void keybd_event(int virtualKey, byte scanCode, uint flags, UIntPtr extraInfo);

        /// <summary><c>STARTUPINFO</c>, the parts <see cref="CreateProcessSuspended"/> sets.</summary>
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct StartupInfo
        {
            public int cb;
            public string lpReserved;
            public string lpDesktop;
            public string lpTitle;
            public int dwX;
            public int dwY;
            public int dwXSize;
            public int dwYSize;
            public int dwXCountChars;
            public int dwYCountChars;
            public int dwFillAttribute;
            public int dwFlags;
            public short wShowWindow;
            public short cbReserved2;
            public IntPtr lpReserved2;
            public IntPtr hStdInput;
            public IntPtr hStdOutput;
            public IntPtr hStdError;
        }

        /// <summary><c>PROCESS_INFORMATION</c>.</summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct ProcessInformation
        {
            public IntPtr hProcess;
            public IntPtr hThread;
            public int dwProcessId;
            public int dwThreadId;
        }

        public const uint STARTF_USESHOWWINDOW = 0x00000001;
        public const uint CREATE_SUSPENDED = 0x00000004;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool CreateProcess(
            string applicationName,
            string commandLine,
            IntPtr processAttributes,
            IntPtr threadAttributes,
            [MarshalAs(UnmanagedType.Bool)] bool inheritHandles,
            uint creationFlags,
            IntPtr environment,
            string currentDirectory,
            ref StartupInfo startupInfo,
            out ProcessInformation processInformation);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern uint ResumeThread(IntPtr thread);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr VirtualAllocEx(
            IntPtr process, IntPtr address, UIntPtr size, uint allocationType, uint protect);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool VirtualFreeEx(IntPtr process, IntPtr address, UIntPtr size, uint freeType);

        /// <summary>
        /// Starts <paramref name="path"/> suspended, in its own folder, shown normally -- the shape
        /// <c>OpenClient</c> needs to patch the process before it runs.
        /// </summary>
        public static bool CreateProcessSuspended(
            string path, string directory, out IntPtr process, out IntPtr thread, out uint processId)
        {
            StartupInfo startup = new StartupInfo();
            startup.cb = Marshal.SizeOf(typeof(StartupInfo));
            startup.dwFlags = (int)STARTF_USESHOWWINDOW;
            startup.wShowWindow = SW_SHOW;

            ProcessInformation information;
            bool started = CreateProcess(
                path,
                null,
                IntPtr.Zero,
                IntPtr.Zero,
                false,
                CREATE_SUSPENDED,
                IntPtr.Zero,
                directory,
                ref startup,
                out information);

            process = information.hProcess;
            thread = information.hThread;
            processId = (uint)information.dwProcessId;
            return started;
        }
    }
}
