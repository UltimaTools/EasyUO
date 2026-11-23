// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using EasyUO.Common.Interop;
using EasyUO.Common.Text;
using EasyUO.Parser.Menu;

namespace EasyUO.Parser.Script
{
    /// <summary>
    /// Port of <c>parser/EuoExecutor.pas</c>: one interpreter on a background thread with
    /// Play/Pause/Stop/Step control and the editor's breakpoints.
    ///
    /// The worker is the Pascal <c>TExeThread</c>: a 50 ms tick, then up to <c>#LPC</c> lines,
    /// with the freeze-prevention sleep every 1024 lines. A command that raises is caught, stops
    /// the run and leaves the message in <see cref="LastError"/>; the original added that catch
    /// because an uncaught exception silently killed the thread while the state still said Play.
    ///
    /// STOP still sets the interpreter's break flag, which unwinds Delay/WAITFOR and aborts a
    /// running SQLite statement. The Pascal also fell back to <c>TerminateThread</c> after three
    /// seconds; .NET has no safe equivalent, so this port waits and leaves the background worker
    /// to process exit if it still has not returned. That is recorded in PORTING.md.
    /// </summary>
    public sealed class Executor : IDisposable
    {
        public const int StopState = 0;
        public const int PlayState = 1;
        public const int PauseState = 2;
        public const int StepInto = 3;
        public const int StepOver = 4;
        public const int StepOut = 5;

        private readonly Interpreter parser;
        private readonly uint parWnd;
        private readonly Thread thread;
        private readonly object breakLock = new object();
        private readonly List<Breakpoint> breaks = new List<Breakpoint>();

        private volatile int state = StopState;
        private volatile bool terminating;
        private uint workerThreadId;
        private uint oldCall;
        private uint oldSub;
        private int breakLine = -1;
        private string lastError = string.Empty;
        private string lastErrorDetail = string.Empty;

        public Executor(uint wnd) : this(wnd, null, null)
        {
        }

        public Executor(uint wnd, IMenuEngine menu15, IMenuEngine menu16)
        {
            parWnd = wnd;
            parser = new Interpreter(wnd, menu15, menu16);

            thread = new Thread(Run);
            thread.IsBackground = true;
            thread.Start();
        }

        public Interpreter Parser
        {
            get { return parser; }
        }

        public int State
        {
            get { return state; }
            set { SetState(value); }
        }

        public string LastError
        {
            get { return lastError; }
            set { lastError = value ?? string.Empty; }
        }

        /// <summary>The full exception text of the last failure, for live diagnosis.</summary>
        public string LastErrorDetail
        {
            get { return lastErrorDetail; }
            set { lastErrorDetail = value ?? string.Empty; }
        }

        public int BreakLine
        {
            get { return breakLine; }
        }

        /// <summary>The user's breakpoint lines, 1-based, without a pending run-to-cursor.</summary>
        public List<int> BreakpointLines
        {
            get
            {
                lock (breakLock)
                {
                    List<int> lines = new List<int>();
                    for (int i = 0; i < breaks.Count; i++)
                    {
                        if (!breaks[i].OneShot)
                        {
                            lines.Add(breaks[i].Line);
                        }
                    }

                    return lines;
                }
            }
        }

        public bool Paused
        {
            get { return parser.Paused; }
        }

        public void LoadScript(string script)
        {
            if (state == StopState && parser.Paused)
            {
                SetLines(parser.ScrList.Scrs(0), script);
                parser.Clear();
                SetLines(parser.ScrList.Scr, script);
            }
        }

        public string GetVar(string name)
        {
            return parser.GetVar(name);
        }

        public void SetVar(string name, string value)
        {
            parser.SetVar(name, value);
        }

        public string GetVarDump()
        {
            return parser.GetVarDump();
        }

        /// <summary>A dump only if the interpreter is free within the timeout; never stalls the UI.</summary>
        public bool TryGetVarDump(int millisecondsTimeout, out string dump)
        {
            return parser.TryGetVarDump(millisecondsTimeout, out dump);
        }

        /// <summary>
        /// The paused call stack, innermost first, plus how many entries belong to the innermost
        /// call level. Only those line numbers can safely navigate the editor tab; an outer
        /// frame's lines belong to its own script. Answers false rather than blocking when a
        /// script line holds the lock and is itself waiting for the UI thread.
        /// </summary>
        public bool TryGetCallStack(
            int millisecondsTimeout, out List<CallStackEntry> frames, out int navigableCount)
        {
            frames = null;
            navigableCount = 0;

            if (!parser.CS.TryBeginWrite(millisecondsTimeout))
            {
                return false;
            }

            try
            {
                // A breakpoint pauses before the breakpointed line runs, so CurLine is still
                // the previous line; BreakLine is the mark the Pascal main window uses there.
                int line = breakLine >= 0 ? breakLine : parser.CurLine + 1;
                if (line < 1)
                {
                    line = 1;
                }

                frames = CallStackFormat.Format(parser.ScrList, (uint)line);
                navigableCount =
                    parser.ScrList.SubCount((int)parser.ScrList.CallLevel) + 1;
                return true;
            }
            finally
            {
                parser.CS.EndWrite();
            }
        }

        public int CurLine
        {
            get { return parser.CurLine; }
        }

        public int NextLine
        {
            get { return parser.NextLine; }
        }

        public void ToggleBreakpoint(int line)
        {
            lock (breakLock)
            {
                Breakpoint existing = FindBreakpoint(line);
                if (existing != null)
                {
                    breaks.Remove(existing);
                }
                else
                {
                    Breakpoint added = new Breakpoint();
                    added.Line = line;
                    added.Condition = string.Empty;
                    breaks.Add(added);
                }
            }
        }

        public void SetBreakpointCondition(int line, string condition)
        {
            lock (breakLock)
            {
                Breakpoint existing = FindBreakpoint(line);
                if (existing == null)
                {
                    existing = new Breakpoint();
                    existing.Line = line;
                    existing.OneShot = false;
                    breaks.Add(existing);
                }

                existing.Condition = ByteString.Trim(condition);
            }
        }

        public bool HasBreakpoint(int line)
        {
            lock (breakLock)
            {
                return FindBreakpoint(line) != null;
            }
        }

        public string BreakpointCondition(int line)
        {
            lock (breakLock)
            {
                Breakpoint existing = FindBreakpoint(line);
                return existing == null ? string.Empty : existing.Condition;
            }
        }

        public void ClearAllBreakpoints()
        {
            lock (breakLock)
            {
                breaks.Clear();
            }
        }

        public void RunToLine(int line)
        {
            lock (breakLock)
            {
                if (FindBreakpoint(line) == null)
                {
                    Breakpoint oneShot = new Breakpoint();
                    oneShot.Line = line;
                    oneShot.Condition = string.Empty;
                    oneShot.OneShot = true;
                    breaks.Add(oneShot);
                }
            }

            State = PlayState;
        }

        public void Dispose()
        {
            KillDisplayBoxes();

            terminating = true;
            state = StopState;
            parser.Brk = true;

            bool stopped = thread.Join(3000);

            lock (breakLock)
            {
                breaks.Clear();
            }

            // Only dispose the interpreter once its worker has actually stopped. If a native
            // call is still blocked, the background thread is left to process exit rather than
            // pulling the object out from under it.
            if (stopped)
            {
                parser.Dispose();
            }
        }

        private void SetState(int value)
        {
            if (value == state)
            {
                return;
            }

            if (value == PlayState || value == StepInto || value == StepOver || value == StepOut)
            {
                if (parser.ScrList.Scrs(0).Count == 0)
                {
                    return;
                }

                if (state == StopState && parser.Paused)
                {
                    parser.Clear();
                }

                parser.Brk = false;
                parser.Slp = false;
                oldCall = parser.ScrList.CallLevel;
                oldSub = parser.ScrList.SubLevel;

                if (oldCall == 0 && oldSub == 0 && value == StepOut)
                {
                    value = StepOver;
                }

                breakLine = -1;
            }

            if (value == PauseState)
            {
                if (state == StopState)
                {
                    return;
                }

                parser.Slp = true;
            }

            if (value == StopState)
            {
                // Publish the stop before closing dialogs: the worker can otherwise run one
                // more line while EnumWindows walks the window list.
                parser.Brk = true;
                state = StopState;
                KillDisplayBoxes();
                return;
            }

            state = value;
        }

        private void Run()
        {
            workerThreadId = NativeMethods.GetCurrentThreadId();
            int freeze = 0;

            while (!terminating)
            {
                Thread.Sleep(50);

                for (int i = 1; i <= (int)parser.LPC; i++)
                {
                    if (state == StopState || state == PauseState)
                    {
                        break;
                    }

                    parser.Paused = false;

                    // Prevent a freeze even with an extremely high #LPC.
                    freeze = (freeze + 1) & 0x3FF;
                    if (freeze == 0)
                    {
                        Thread.Sleep(1);
                    }

                    try
                    {
                        parser.PlayLine();
                    }
                    catch (Exception exception)
                    {
                        if (terminating)
                        {
                            break;
                        }

                        lastError = exception.Message;
                        lastErrorDetail = exception.ToString();
                        state = StopState;
                        break;
                    }

                    switch (parser.ResInt)
                    {
                        case Interpreter.RES_PAUSE:
                            state = PauseState;
                            break;

                        case Interpreter.RES_STOP:
                            state = StopState;
                            break;

                        case Interpreter.RES_CLOSE:
                            NativeMethods.PostMessage(
                                NativeMethods.ToHandle(parWnd),
                                NativeMethods.WM_CLOSE,
                                IntPtr.Zero,
                                IntPtr.Zero);
                            state = StopState;
                            break;
                    }

                    if (state == StepOver)
                    {
                        if (parser.ScrList.CallLevel < oldCall)
                        {
                            state = PauseState;
                        }

                        if (parser.ScrList.CallLevel == oldCall
                            && parser.ScrList.SubLevel <= oldSub)
                        {
                            state = PauseState;
                        }
                    }

                    if (state == StepOut)
                    {
                        if (parser.ScrList.CallLevel < oldCall)
                        {
                            state = PauseState;
                        }

                        if (parser.ScrList.CallLevel == oldCall
                            && parser.ScrList.SubLevel < oldSub)
                        {
                            state = PauseState;
                        }
                    }

                    if (state == StepInto)
                    {
                        state = PauseState;
                    }

                    // Breakpoints only apply during a plain Play run; Step* has its own
                    // more specific pause condition above.
                    if (state == PlayState)
                    {
                        CheckBreakpoints();
                    }
                }

                parser.Paused = true;
            }
        }

        private void CheckBreakpoints()
        {
            int line = parser.NextLine + 1;

            lock (breakLock)
            {
                Breakpoint breakpoint = FindBreakpoint(line);
                if (breakpoint == null)
                {
                    return;
                }

                if (breakpoint.Condition.Length > 0
                    && !BreakCondition.Eval(parser.GetVar, breakpoint.Condition))
                {
                    return;
                }

                breakLine = line;
                state = PauseState;

                if (breakpoint.OneShot)
                {
                    breaks.Remove(breakpoint);
                }
            }
        }

        /// <summary>Caller holds <see cref="breakLock"/>.</summary>
        private Breakpoint FindBreakpoint(int line)
        {
            for (int i = 0; i < breaks.Count; i++)
            {
                if (breaks[i].Line == line)
                {
                    return breaks[i];
                }
            }

            return null;
        }

        private void KillDisplayBoxes()
        {
            NativeMethods.EnumWindows(KillDisplayBox, IntPtr.Zero);
        }

        /// <summary>
        /// Closes a pending DISPLAY box owned by this worker: dialog class #32770 and the
        /// <see cref="StdCommands.DisplayCaption"/> caption. A different thread's dialog is left
        /// alone, which is why the worker's OS thread id is captured.
        /// </summary>
        private bool KillDisplayBox(IntPtr window, IntPtr parameter)
        {
            if (NativeMethods.GetWindowThreadProcessId(window, out _) != workerThreadId)
            {
                return true;
            }

            StringBuilder className = new StringBuilder(64);
            NativeMethods.GetClassName(window, className, 64);

            if (className.ToString() != "#32770")
            {
                return true;
            }

            byte[] text = new byte[64];
            NativeMethods.GetWindowText(window, text, 64);

            if (Latin1.FromZString(text) != StdCommands.DisplayCaption)
            {
                return true;
            }

            NativeMethods.PostMessage(
                window, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            return false;
        }

        private static void SetLines(List<string> target, string script)
        {
            target.Clear();
            target.AddRange(script.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None));
        }

        private sealed class Breakpoint
        {
            public int Line;
            public string Condition;
            public bool OneShot;
        }
    }
}
