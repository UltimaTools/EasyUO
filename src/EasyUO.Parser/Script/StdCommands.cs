// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Runtime.InteropServices;
using EasyUO.Common;
using EasyUO.Common.Interop;
using EasyUO.Common.Text;
using EasyUO.Parser.Text;

namespace EasyUO.Parser.Script
{
    /// <summary>
    /// Port of <c>parser/EuoStdCommands.pas</c>: the client-independent OS commands -- WAIT,
    /// ONHOTKEY, EXECUTE, SHUTDOWN, SOUND, DISPLAY, PIX, and the client title.
    ///
    /// These are the commands that do not need the UO client's memory, which is why the unit has
    /// no engine dependency. <see cref="Display"/>, <see cref="Shutdown"/> and <see cref="SoundProc"/>
    /// are the three that cannot be verified in a test process: one is a modal box, one powers the
    /// machine off, and one is audible. The rest is exercised by <c>StdCommandsTests</c>.
    ///
    /// The Pascal unit duplicated three helpers from units already ported; this port does not.
    /// <see cref="VirtualKeys"/> is the key table shared with <c>KEY</c>,
    /// <see cref="NativeMethods.GetPixelAt"/> is the pixel read shared with <c>PIX</c>, and
    /// <see cref="NativeMethods.GetWindowTextString"/> / <see cref="NativeMethods.SetWindowTextString"/>
    /// are the title accessors shared with <c>#CLITITLE</c>.
    /// </summary>
    public sealed class StdCommands
    {
        /// <summary>
        /// The DISPLAY box's caption. It was 'EUO Message' originally; the Pascal port renamed it
        /// to 'Reforged Message', and <c>EuoExecutor.KillDisplayBox</c> finds a stopped script's
        /// box by this text, so the C# build must use the same one.
        /// </summary>
        public const string DisplayCaption = "Reforged Message";

        private readonly DelayFunc delay;

        public StdCommands(DelayFunc delay)
        {
            this.delay = delay;
            DispRes = string.Empty;
        }

        /// <summary>The answer to the last DISPLAY, as a script reads it.</summary>
        public string DispRes;

        /// <summary>
        /// WAIT: <paramref name="duration"/> ticks plus a random number below
        /// <paramref name="randHi"/>. <c>Random(0)</c> and <c>Random(1)</c> are both zero, so those
        /// two ranges delay exactly the duration.
        ///
        /// The addition is a Cardinal addition in the original and may wrap; it does here too.
        /// </summary>
        public void Wait(uint duration, uint randHi)
        {
            uint extra = unchecked((uint)Random.Shared.NextInt64(randHi));
            delay(unchecked(duration + extra));
        }

        /// <summary>
        /// ONHOTKEY: true when the named key and exactly the requested modifiers are down.
        ///
        /// The modifier test is an XOR in the original -- asking for Ctrl fails when Ctrl is not
        /// down *and* when it is down but was not requested -- so this compares each requested
        /// state with the live state.
        /// </summary>
        public bool OnHotkey(string key, bool ctrl, bool alt, bool shift)
        {
            uint vk = VirtualKeys.FromName(key);
            if (vk == 0)
            {
                return false;
            }

            if (!IsDown((int)vk))
            {
                return false;
            }

            if (ctrl != IsDown(NativeMethods.VK_CONTROL))
            {
                return false;
            }

            if (alt != IsDown(NativeMethods.VK_MENU))
            {
                return false;
            }

            if (shift != IsDown(NativeMethods.VK_SHIFT))
            {
                return false;
            }

            return true;
        }

        /// <summary>
        /// EXECUTE: starts an application through the shell, optionally waiting for it.
        ///
        /// Success is the old shell rule <c>hInstApp &gt; 32</c>, not the call's BOOL result. A
        /// non-zero <paramref name="timeOut"/> is milliseconds (unlike WAIT's ticks) and only a
        /// <c>WAIT_FAILED</c> answer turns success into failure -- a timeout is still success,
        /// which is the original's behaviour and what the EXECUTE command exposes.
        /// </summary>
        public bool Execute(string app, string par, bool show, uint timeOut = 0)
        {
            IntPtr verb = AllocZString("open");
            IntPtr file = AllocZString(app);
            IntPtr parameters = AllocZString(par);
            IntPtr directory = AllocZString(string.Empty);

            try
            {
                NativeMethods.ShellExecuteInfoA info = new NativeMethods.ShellExecuteInfoA();
                info.cbSize = (uint)Marshal.SizeOf(typeof(NativeMethods.ShellExecuteInfoA));
                info.fMask = NativeMethods.SEE_MASK_DOENVSUBST | NativeMethods.SEE_MASK_NOCLOSEPROCESS;
                info.hwnd = IntPtr.Zero;
                info.lpVerb = verb;
                info.lpFile = file;
                info.lpParameters = parameters;
                info.lpDirectory = directory;
                info.nShow = show ? NativeMethods.SW_SHOW : NativeMethods.SW_HIDE;

                NativeMethods.ShellExecuteEx(ref info);

                bool result = info.hInstApp.ToInt64() > 32;
                if (!result)
                {
                    return false;
                }

                if (timeOut > 0)
                {
                    result = NativeMethods.WaitForSingleObject(info.hProcess, timeOut) != NativeMethods.WAIT_FAILED;
                }

                NativeMethods.CloseHandle(info.hProcess);
                return result;
            }
            finally
            {
                Marshal.FreeHGlobal(verb);
                Marshal.FreeHGlobal(file);
                Marshal.FreeHGlobal(parameters);
                Marshal.FreeHGlobal(directory);
            }
        }

        /// <summary>
        /// SHUTDOWN: enables <c>SeShutdownPrivilege</c> and asks Windows to power off.
        ///
        /// Every step's result is ignored, as in the original: the final <c>ExitWindowsEx</c> is
        /// called even when the token or the privilege lookup failed. Never called by a test.
        /// </summary>
        public void Shutdown(bool force = false)
        {
            NativeMethods.OpenProcessToken(
                NativeMethods.GetCurrentProcess(),
                NativeMethods.TOKEN_ADJUST_PRIVILEGES | NativeMethods.TOKEN_QUERY,
                out IntPtr token);

            NativeMethods.LookupPrivilegeValue(
                string.Empty, "SeShutdownPrivilege", out NativeMethods.Luid luid);

            NativeMethods.TokenPrivileges privileges = new NativeMethods.TokenPrivileges();
            privileges.PrivilegeCount = 1;
            privileges.Privileges.Luid = luid;
            privileges.Privileges.Attributes = NativeMethods.SE_PRIVILEGE_ENABLED;

            NativeMethods.AdjustTokenPrivileges(
                token,
                false,
                ref privileges,
                (uint)Marshal.SizeOf(typeof(NativeMethods.TokenPrivileges)),
                IntPtr.Zero,
                IntPtr.Zero);

            NativeMethods.CloseHandle(token);

            NativeMethods.ExitWindowsEx(
                (force ? NativeMethods.EWX_FORCE : 0)
                    | NativeMethods.EWX_POWEROFF
                    | NativeMethods.EWX_SHUTDOWN,
                0);
        }

        /// <summary>
        /// SOUND: no file means two system beeps; a file is played asynchronously, without
        /// stopping a sound already playing and without a default sound when the file is missing.
        /// </summary>
        public void SoundProc(string sndFile = "")
        {
            if (string.IsNullOrEmpty(sndFile))
            {
                NativeMethods.MessageBeep(0xFFFFFFFF);
                NativeMethods.MessageBeep(NativeMethods.MB_OK);
                return;
            }

            IntPtr sound = AllocZString(sndFile);
            try
            {
                NativeMethods.SndPlaySound(
                    sound,
                    NativeMethods.SND_ASYNC | NativeMethods.SND_NOSTOP | NativeMethods.SND_NODEFAULT);
            }
            finally
            {
                Marshal.FreeHGlobal(sound);
            }
        }

        /// <summary>PIX: one pixel of a window, at client coordinates.</summary>
        public uint GetPix(uint wnd, uint x, uint y)
        {
            return NativeMethods.GetPixelAt(NativeMethods.ToHandle(wnd), x, y);
        }

        /// <summary>
        /// DISPLAY: a message box and its answer as a word ("Ok", "Yes", "No", or "Cancel").
        ///
        /// <paramref name="dollar"/> makes '$' a line break, the script language's way of putting
        /// a newline into an argument. The caption is fixed; <see cref="DisplayCaption"/> explains
        /// why it matters.
        /// </summary>
        public string Display(uint wnd, string str, string msgType, bool dollar = true)
        {
            string type = Latin1.AsciiUpper(msgType ?? string.Empty);

            uint boxType = NativeMethods.MB_OK;
            if (type == "OKCANCEL")
            {
                boxType = NativeMethods.MB_OKCANCEL;
            }

            if (type == "YESNO")
            {
                boxType = NativeMethods.MB_YESNO;
            }

            if (type == "YESNOCANCEL")
            {
                boxType = NativeMethods.MB_YESNOCANCEL;
            }

            string text = dollar
                ? EuoConversion.ReplaceStr(str ?? string.Empty, "$", "\r\n")
                : (str ?? string.Empty);

            IntPtr message = AllocZString(text);
            int answer;
            try
            {
                answer = NativeMethods.MessageBox(
                    NativeMethods.ToHandle(wnd),
                    message,
                    DisplayCaption,
                    NativeMethods.MB_SETFOREGROUND | boxType);
            }
            finally
            {
                Marshal.FreeHGlobal(message);
            }

            string result = "Cancel";
            if (answer == NativeMethods.IDOK)
            {
                result = "Ok";
            }
            else if (answer == NativeMethods.IDYES)
            {
                result = "Yes";
            }
            else if (answer == NativeMethods.IDNO)
            {
                result = "No";
            }

            DispRes = result;
            return result;
        }

        /// <summary>
        /// The client window's title, read through the original's 255-byte buffer. The cap is
        /// behaviour: a longer title is truncated to 254 bytes, not returned whole.
        /// </summary>
        public string GetCliTitle(uint wnd)
        {
            return NativeMethods.GetWindowTextString(NativeMethods.ToHandle(wnd), 255);
        }

        /// <summary>Sets the client window's title.</summary>
        public void SetCliTitle(uint wnd, string title)
        {
            NativeMethods.SetWindowTextString(NativeMethods.ToHandle(wnd), title);
        }

        /// <summary>
        /// The original's <c>Hi(GetAsyncKeyState(key)) &gt; 127</c>: the key's high byte, which is
        /// set exactly when the key is down. <see cref="short"/> is the same test without the
        /// shift, because the high bit of the 16-bit state is its sign bit.
        /// </summary>
        private static bool IsDown(int virtualKey)
        {
            return NativeMethods.GetAsyncKeyState(virtualKey) < 0;
        }

        /// <summary>A NUL-terminated byte copy of a Latin-1 string, for an ANSI Win32 argument.</summary>
        private static IntPtr AllocZString(string text)
        {
            byte[] bytes = Latin1.ToBytes(text ?? string.Empty);
            IntPtr pointer = Marshal.AllocHGlobal(bytes.Length + 1);

            Marshal.Copy(bytes, 0, pointer, bytes.Length);
            Marshal.WriteByte(pointer, bytes.Length, 0);

            return pointer;
        }
    }
}
