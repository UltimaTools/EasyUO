// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Threading;
using EasyUO.Parser.Menu;
using EasyUO.Parser.Script;
using NUnit.Framework;

namespace EasyUO.Parser.Tests
{
    /// <summary>
    /// The executor's thread/state wiring, ported from <c>tests/EuoExecutorTests.pas</c>. These
    /// are timing-sensitive smoke tests, deliberately a small subset: the interpreter itself has
    /// the deterministic behaviour tests.
    /// </summary>
    [TestFixture]
    public class ExecutorTests
    {
        private Executor executor;

        [SetUp]
        public void SetUp()
        {
            executor = new Executor(0);
            Assert.That(WaitForPaused(), Is.True, "the worker did not reach its first pause");
        }

        [TearDown]
        public void TearDown()
        {
            executor.Dispose();
        }

        private bool WaitForPaused(int timeoutMs = 2000)
        {
            long start = Environment.TickCount64;
            while (!executor.Paused)
            {
                if (Environment.TickCount64 - start > timeoutMs)
                {
                    return false;
                }

                Thread.Sleep(5);
            }

            return true;
        }

        private bool WaitForVar(string name, string expected, int timeoutMs = 5000)
        {
            long start = Environment.TickCount64;

            while (true)
            {
                if (executor.GetVar(name) == expected)
                {
                    return true;
                }

                if (Environment.TickCount64 - start > timeoutMs)
                {
                    return false;
                }

                Thread.Sleep(10);
            }
        }

        [Test]
        public void The_initial_state_is_stop()
        {
            Assert.That(executor.State, Is.EqualTo(Executor.StopState));
        }

        [Test]
        public void Play_runs_the_script_to_completion()
        {
            executor.LoadScript("SET %x done\r\nHALT");
            executor.State = Executor.PlayState;

            Assert.That(WaitForVar("%x", "done"), Is.True);
        }

        [Test]
        public void Stop_then_replay_clears_and_restarts()
        {
            executor.LoadScript("SET %x first\r\nHALT");
            executor.State = Executor.PlayState;
            Assert.That(WaitForVar("%x", "first"), Is.True);
            Assert.That(WaitForPaused(), Is.True);

            executor.LoadScript("SET %x second\r\nHALT");
            executor.State = Executor.PlayState;
            Assert.That(WaitForVar("%x", "second"), Is.True);
        }

        [Test]
        public void A_pause_reports_the_original_next_line_mark()
        {
            executor.LoadScript("SET %a 1\r\nPAUSE\r\nHALT");
            executor.State = Executor.PlayState;

            Thread.Sleep(300);

            Assert.That(executor.State, Is.EqualTo(Executor.PauseState));
            Assert.That(executor.GetVar("%a"), Is.EqualTo("1"));

            // PlayLine stores NextLine in CurLine, so a pause marks the line after the PAUSE.
            // The Pascal main window's MarkLine is CurLine+1 for the same reason.
            Assert.That(executor.CurLine, Is.EqualTo(2));
        }

        [Test]
        public void A_pause_on_the_last_line_keeps_the_pascal_mark()
        {
            executor.LoadScript("SET %a 1\r\nPAUSE");
            executor.State = Executor.PlayState;

            Thread.Sleep(300);

            Assert.That(executor.State, Is.EqualTo(Executor.PauseState));
            Assert.That(executor.GetVar("%a"), Is.EqualTo("1"));

            // PlayLine runs its end-of-script ExitProc before storing CurLine, so a PAUSE on
            // the final line pauses with CurLine 0 -- exactly the Pascal original's ordering.
            Assert.That(executor.CurLine, Is.Zero);
        }

        [Test]
        public void The_call_stack_reports_the_paused_frames()
        {
            executor.LoadScript(
                "GOSUB sub1\r\nHALT\r\n\r\nSUB sub1\r\nSET %a 1\r\nPAUSE\r\nHALT");
            executor.State = Executor.PlayState;

            Assert.That(WaitForVar("%a", "1"), Is.True);
            Thread.Sleep(300);

            Assert.That(executor.State, Is.EqualTo(Executor.PauseState));
            Assert.That(
                executor.TryGetCallStack(200, out var frames, out int navigable), Is.True);
            Assert.That(navigable, Is.EqualTo(2));
            Assert.That(frames.Count, Is.EqualTo(2));
            Assert.That(frames[0].Text, Does.Contain("sub1"));
            Assert.That(frames[0].Line, Is.EqualTo(7));   // the line after PAUSE
            Assert.That(frames[1].Text, Does.Contain("main"));
            Assert.That(frames[1].Line, Is.EqualTo(1));   // the GOSUB line
        }

        [Test]
        public void Step_into_runs_one_line_and_pauses()
        {
            executor.LoadScript("SET %a 1\r\nSET %b 2\r\nHALT");
            executor.State = Executor.StepInto;

            Assert.That(WaitForVar("%a", "1"), Is.True);
            Thread.Sleep(150);

            Assert.That(executor.GetVar("%b"), Is.EqualTo("N/A"));
            Assert.That(executor.State, Is.EqualTo(Executor.PauseState));
        }

        [Test]
        public void Breakpoint_lines_are_listed_and_cleared()
        {
            executor.ToggleBreakpoint(2);
            executor.ToggleBreakpoint(4);

            Assert.That(executor.BreakpointLines, Is.EquivalentTo(new[] { 2, 4 }));

            executor.ToggleBreakpoint(2);
            Assert.That(executor.BreakpointLines, Is.EquivalentTo(new[] { 4 }));

            executor.ClearAllBreakpoints();
            Assert.That(executor.BreakpointLines, Is.Empty);
        }

        [Test]
        public void A_breakpoint_pause_uses_the_breakpoint_line_in_the_call_stack()
        {
            executor.LoadScript("SET %a 1\r\nSET %b 2\r\nHALT");
            executor.ToggleBreakpoint(2);
            executor.State = Executor.PlayState;

            Assert.That(WaitForVar("%a", "1"), Is.True);
            Thread.Sleep(300);

            Assert.That(executor.State, Is.EqualTo(Executor.PauseState));
            Assert.That(executor.BreakLine, Is.EqualTo(2));
            Assert.That(executor.GetVar("%b"), Is.EqualTo("N/A"));
            Assert.That(
                executor.TryGetCallStack(200, out var frames, out int navigable), Is.True);
            Assert.That(navigable, Is.EqualTo(1));
            Assert.That(frames[0].Line, Is.EqualTo(2));
        }

        [Test]
        public void A_breakpoint_pauses_before_its_line_runs()
        {
            executor.LoadScript("SET %a 1\r\nSET %b 2\r\nSET %c 3\r\nHALT");
            executor.ToggleBreakpoint(2);
            executor.State = Executor.PlayState;

            Assert.That(WaitForVar("%a", "1"), Is.True);
            Thread.Sleep(150);

            Assert.That(executor.State, Is.EqualTo(Executor.PauseState));
            Assert.That(executor.GetVar("%b"), Is.EqualTo("N/A"));
            Assert.That(executor.GetVar("%c"), Is.EqualTo("N/A"));
            Assert.That(executor.BreakLine, Is.EqualTo(2));

            executor.ToggleBreakpoint(2);
            executor.State = Executor.PlayState;

            Assert.That(WaitForVar("%c", "3"), Is.True);
            Assert.That(executor.BreakLine, Is.EqualTo(-1));
        }

        [Test]
        public void Run_to_cursor_is_one_shot()
        {
            executor.LoadScript("SET %x 1\r\nSET %y 2\r\nSET %z 3\r\nHALT");
            executor.RunToLine(3);

            Assert.That(WaitForVar("%y", "2"), Is.True);
            Thread.Sleep(150);

            Assert.That(executor.State, Is.EqualTo(Executor.PauseState));
            Assert.That(executor.GetVar("%z"), Is.EqualTo("N/A"));
            Assert.That(executor.HasBreakpoint(3), Is.False);

            executor.State = Executor.PlayState;
            Assert.That(WaitForVar("%z", "3"), Is.True);
        }

        [Test]
        public void A_conditional_breakpoint_only_pauses_when_true()
        {
            executor.LoadScript(
                "SET %i 1\r\nSET %i 2\r\nSET %i 3\r\nSET %i 4\r\nHALT");
            executor.SetBreakpointCondition(4, "%i = 3");
            executor.State = Executor.PlayState;

            Assert.That(WaitForVar("%i", "3"), Is.True);
            Thread.Sleep(150);

            Assert.That(executor.State, Is.EqualTo(Executor.PauseState));
            Assert.That(executor.BreakLine, Is.EqualTo(4));

            executor.ClearAllBreakpoints();
            executor.State = Executor.PlayState;

            Assert.That(WaitForVar("%i", "4"), Is.True);
        }

        [Test]
        public void The_loaded_script_chooses_the_menu_logic()
        {
            executor.LoadScript("menu reforge mode 1.6\r\nSET %x one\r\nHALT");
            executor.State = Executor.PlayState;

            Assert.That(executor.Parser.MenuLogic, Is.EqualTo(MenuLogic.Menu16));
            Assert.That(WaitForVar("%x", "one"), Is.True);
            Assert.That(WaitForPaused(), Is.True);

            executor.LoadScript("menu reforge mode 1.5\r\nSET %x two\r\nHALT");
            executor.State = Executor.PlayState;

            Assert.That(executor.Parser.MenuLogic, Is.EqualTo(MenuLogic.Menu15));
            Assert.That(WaitForVar("%x", "two"), Is.True);
        }

        [Test]
        public void Stop_ends_a_waitfor_at_once()
        {
            executor.LoadScript("SET %a 1\r\nwaitfor 1 = 2 30s\r\nSET %after 1\r\nHALT");
            executor.State = Executor.PlayState;

            Assert.That(WaitForVar("%a", "1"), Is.True);
            Thread.Sleep(150);

            executor.State = Executor.StopState;
            Assert.That(WaitForPaused(5000), Is.True);

            Assert.That(executor.GetVar("%after"), Is.EqualTo("N/A"));
            Assert.That(executor.GetVar("#WaitRes"), Is.EqualTo("N/A"));
        }

        [Test]
        public void Waitfor_sees_a_variable_set_from_another_thread()
        {
            executor.LoadScript("SET %a 1\r\nwaitfor %go = 1 30s\r\nSET %after 1\r\nHALT");
            executor.State = Executor.PlayState;

            Assert.That(WaitForVar("%a", "1"), Is.True);
            Thread.Sleep(150);
            Assert.That(executor.GetVar("#WaitRes"), Is.EqualTo("N/A"));

            executor.SetVar("%go", "1");

            Assert.That(WaitForVar("#WaitRes", "-1"), Is.True);
            Assert.That(WaitForVar("%after", "1"), Is.True);
        }

        [Test]
        public void Waitfor_is_one_step()
        {
            executor.LoadScript("waitfor 1 = 2 4\r\nSET %b 2\r\nHALT");
            executor.State = Executor.StepInto;

            Assert.That(WaitForVar("#WaitRes", "0", 5000), Is.True);
            Thread.Sleep(150);

            Assert.That(executor.GetVar("%b"), Is.EqualTo("N/A"));
            Assert.That(executor.State, Is.EqualTo(Executor.PauseState));
        }
    }
}
