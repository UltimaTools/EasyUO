// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Runtime.InteropServices;

namespace EasyUO.Engine.Tests
{
    /// <summary>
    /// Creates a real, invisible, top-level window with a chosen class name, so window discovery
    /// can be tested end to end instead of assumed.
    ///
    /// The Pascal suite's <c>UoScanVerTests</c> did the same thing for the same reason: the client
    /// picker decides what a client is by window class name, and the only way to test that
    /// decision is to put a window with the right class in front of it. Everything here is test
    /// scaffolding, so it lives with the tests and not in the Win32 boundary the product uses.
    /// </summary>
    internal sealed class TestWindow : IDisposable
    {
        /// <summary>The class name a running client's game window uses.</summary>
        internal const string ClientClass = "Ultima Online";

        private static readonly WindowProc DefaultWindowProc = DefWindowProc;

        // The class keeps the procedure's address for the life of the process, and the strings the
        // class was registered with must outlive the call that read them.
        private static readonly IntPtr DefaultWindowProcPointer =
            Marshal.GetFunctionPointerForDelegate(DefaultWindowProc);

        private static readonly IntPtr Instance = GetModuleHandle(null);

        private TestWindow(IntPtr handle)
        {
            Handle = handle;
        }

        internal IntPtr Handle { get; }

        internal uint HandleValue
        {
            get { return unchecked((uint)Handle.ToInt64()); }
        }

        /// <summary>Creates a hidden window of <paramref name="className"/>; asserts the OS agreed.</summary>
        internal static TestWindow Create(string className, string title)
        {
            RegisterClass(className);

            IntPtr handle = CreateWindowEx(
                0, className, title, 0, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, Instance, IntPtr.Zero);

            if (handle == IntPtr.Zero)
            {
                throw new InvalidOperationException(
                    "CreateWindowEx failed for class '" + className + "': " + Marshal.GetLastWin32Error());
            }

            return new TestWindow(handle);
        }

        public void Dispose()
        {
            DestroyWindow(Handle);
        }

        /// <summary>Registers the class once per process; a repeat registration is not an error here.</summary>
        private static void RegisterClass(string className)
        {
            IntPtr name = Marshal.StringToHGlobalAnsi(className);
            try
            {
                WindowClass definition = new WindowClass
                {
                    WindowProc = DefaultWindowProcPointer,
                    Instance = Instance,
                    ClassName = name,
                };

                RegisterClassStruct(ref definition);
            }
            finally
            {
                // The class table keeps its own copy of the name once registered.
                Marshal.FreeHGlobal(name);
            }
        }

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate IntPtr WindowProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct WindowClass
        {
            public uint Style;
            public IntPtr WindowProc;
            public int ClassExtra;
            public int WindowExtra;
            public IntPtr Instance;
            public IntPtr Icon;
            public IntPtr Cursor;
            public IntPtr Background;
            public IntPtr MenuName;
            public IntPtr ClassName;
        }

        [DllImport("user32.dll", EntryPoint = "DefWindowProcA", SetLastError = true)]
        private static extern IntPtr DefWindowProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", EntryPoint = "RegisterClassA", SetLastError = true)]
        private static extern ushort RegisterClassStruct(ref WindowClass definition);

        [DllImport("user32.dll", EntryPoint = "CreateWindowExA", CharSet = CharSet.Ansi, SetLastError = true)]
        private static extern IntPtr CreateWindowEx(
            uint extendedStyle,
            string className,
            string windowName,
            uint style,
            int x,
            int y,
            int width,
            int height,
            IntPtr parent,
            IntPtr menu,
            IntPtr instance,
            IntPtr parameter);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DestroyWindow(IntPtr window);

        [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string moduleName);
    }
}
