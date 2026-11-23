// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Runtime.InteropServices;
using EasyUO.Common.Interop;
using EasyUO.Parser.Script;
using NUnit.Framework;

namespace EasyUO.Parser.Tests
{
    /// <summary>
    /// Tests for <c>parser/EuoStdCommands.pas</c>.
    ///
    /// The Pascal package ships no test file for this unit. The cases below cover what can be
    /// observed without a modal box, a powered-off machine or a speaker: the WAIT duration and
    /// its range, the shared key names, EXECUTE against a harmless process, SOUND with a missing
    /// file, PIX against no window, and both title accessors against a real window. DISPLAY and
    /// SHUTDOWN are deliberately left to the live client.
    /// </summary>
    [TestFixture]
    public class StdCommandsTests
    {
        private StdCommands commands;
        private uint delayDuration;
        private int delayCalls;

        [SetUp]
        public void SetUp()
        {
            delayDuration = 0;
            delayCalls = 0;
            commands = new StdCommands(
                delegate(uint duration)
                {
                    delayDuration = duration;
                    delayCalls++;
                    return true;
                });
        }

        [Test]
        public void Wait_delays_for_the_duration_plus_a_value_below_the_range()
        {
            commands.Wait(100, 10);

            Assert.That(delayCalls, Is.EqualTo(1));
            Assert.That(delayDuration, Is.InRange(100u, 109u));
        }

        /// <summary><c>Random(0)</c> and <c>Random(1)</c> are both zero, so those ranges add nothing.</summary>
        [Test]
        public void Wait_with_a_range_of_zero_or_one_adds_nothing()
        {
            commands.Wait(250, 0);
            Assert.That(delayDuration, Is.EqualTo(250));

            commands.Wait(250, 1);
            Assert.That(delayDuration, Is.EqualTo(250));
        }

        /// <summary>The original added into a Cardinal, so the top of the range wraps.</summary>
        [Test]
        public void Wait_wraps_like_a_cardinal()
        {
            commands.Wait(uint.MaxValue, 1);

            Assert.That(delayDuration, Is.EqualTo(uint.MaxValue));
        }

        [Test]
        public void Wait_calls_the_delay_exactly_once()
        {
            commands.Wait(10, 100);

            Assert.That(delayCalls, Is.EqualTo(1));
        }

        /// <summary>
        /// The key grammar itself is covered by <c>VirtualKeysTests</c>; this is the ONHOTKEY
        /// entry point's "not a key" path, which returns before reading live keyboard state.
        /// </summary>
        [Test]
        public void An_unknown_hotkey_is_false()
        {
            Assert.That(commands.OnHotkey("NOTAKEY", false, false, false), Is.False);
            Assert.That(commands.OnHotkey(string.Empty, false, false, false), Is.False);
        }

        [Test]
        public void Execute_runs_a_harmless_process_and_waits_for_it()
        {
            string command = Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe";

            Assert.That(commands.Execute(command, "/C exit 0", false, 10000), Is.True);
        }

        [Test]
        public void Execute_with_no_timeout_still_reports_the_shell_success()
        {
            string command = Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe";

            Assert.That(commands.Execute(command, "/C exit 0", false), Is.True);
        }

        [Test]
        public void Sound_with_a_missing_file_does_not_raise()
        {
            string missing = "Z:\\missing-" + Guid.NewGuid().ToString("N") + ".wav";

            Assert.DoesNotThrow(delegate { commands.SoundProc(missing); });
        }

        [Test]
        public void Getpix_with_no_window_does_not_raise()
        {
            // GetDC(0) is the screen DC, so this is a real call with a degenerate window.
            commands.GetPix(0, 0, 0);
        }

        [Test]
        public void The_title_round_trips_through_a_real_window()
        {
            using (TitleWindow window = TitleWindow.Create("Original"))
            {
                Assert.That(commands.GetCliTitle(window.HandleValue), Is.EqualTo("Original"));

                commands.SetCliTitle(window.HandleValue, "Changed");

                Assert.That(commands.GetCliTitle(window.HandleValue), Is.EqualTo("Changed"));
            }
        }

        /// <summary>
        /// The read buffer is 255 bytes, so a longer title is truncated to 254 characters. That
        /// cap is the original's, not an implementation detail.
        /// </summary>
        [Test]
        public void The_title_read_is_capped_at_254_characters()
        {
            using (TitleWindow window = TitleWindow.Create(string.Empty))
            {
                commands.SetCliTitle(window.HandleValue, new string('x', 300));

                Assert.That(commands.GetCliTitle(window.HandleValue), Is.EqualTo(new string('x', 254)));
            }
        }

        /// <summary>
        /// <c>SetWindowText</c> receives a <c>PChar</c>, so an embedded NUL ends the title. The C#
        /// setter NUL-terminates the same way.
        /// </summary>
        [Test]
        public void An_embedded_nul_truncates_the_title()
        {
            using (TitleWindow window = TitleWindow.Create(string.Empty))
            {
                commands.SetCliTitle(window.HandleValue, "before\0after");

                Assert.That(commands.GetCliTitle(window.HandleValue), Is.EqualTo("before"));
            }
        }

        /// <summary>
        /// <c>cbSize</c> is how the shell knows which structure it was handed, so a layout slip
        /// would make every EXECUTE fail. 112 is the x64 size of SHELLEXECUTEINFOA.
        /// </summary>
        [Test]
        public void The_shell_execute_structure_has_the_x64_layout()
        {
            Assert.That(Marshal.SizeOf(typeof(NativeMethods.ShellExecuteInfoA)), Is.EqualTo(112));
        }

        /// <summary>The privilege structure is a DWORD plus one LUID_AND_ATTRIBUTES: 16 bytes.</summary>
        [Test]
        public void The_token_privileges_structure_has_the_win32_layout()
        {
            Assert.That(Marshal.SizeOf(typeof(NativeMethods.TokenPrivileges)), Is.EqualTo(16));
        }

        /// <summary>A real, invisible window of the predefined STATIC class, for the title tests.</summary>
        private sealed class TitleWindow : IDisposable
        {
            private static readonly IntPtr Instance = GetModuleHandle(null);

            private TitleWindow(IntPtr handle)
            {
                Handle = handle;
            }

            private IntPtr Handle { get; }

            public uint HandleValue
            {
                get { return unchecked((uint)Handle.ToInt64()); }
            }

            public static TitleWindow Create(string title)
            {
                IntPtr handle = CreateWindowEx(
                    0,
                    "STATIC",
                    title,
                    0,
                    0,
                    0,
                    0,
                    0,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    Instance,
                    IntPtr.Zero);

                if (handle == IntPtr.Zero)
                {
                    throw new InvalidOperationException(
                        "CreateWindowEx failed: " + Marshal.GetLastWin32Error());
                }

                return new TitleWindow(handle);
            }

            public void Dispose()
            {
                DestroyWindow(Handle);
            }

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
}
