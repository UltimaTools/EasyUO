// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using EasyUO.Parser.Menu;
using EasyUO.Parser.Script;
using NUnit.Framework;

namespace EasyUO.Parser.Tests
{
    /// <summary>
    /// The first interpreter slice: the line engine, SET/HALT and the variable lookup. The Pascal
    /// suite's other command families arrive with their handlers; these cases are the ones the
    /// slice can honestly run.
    /// </summary>
    [TestFixture]
    public class InterpreterCoreTests
    {
        private Interpreter interpreter;

        [SetUp]
        public void SetUp()
        {
            interpreter = new Interpreter(0);
            interpreter.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            interpreter.Dispose();
        }

        private void PlayScript(string script, int maxSteps = 500)
        {
            interpreter.ScrList.Scr.Clear();
            interpreter.ScrList.Scr.AddRange(
                script.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None));

            interpreter.NextLine = 0;
            interpreter.ResInt = Interpreter.RES_OK;

            int steps = 0;
            while (interpreter.ResInt != Interpreter.RES_STOP
                && interpreter.ResInt != Interpreter.RES_CLOSE
                && steps < maxSteps)
            {
                interpreter.PlayLine();
                steps++;
            }
        }

        [Test]
        public void Set_stores_a_literal()
        {
            PlayScript("SET %x hello\r\nHALT");

            Assert.That(interpreter.GetVar("%x"), Is.EqualTo("hello"));
        }

        /// <summary>SET's trailing - / + / ABS is a shorthand, not expression arithmetic.</summary>
        [Test]
        public void Set_arithmetic_shorthand()
        {
            PlayScript("SET %x 5 -\r\nHALT");
            Assert.That(interpreter.GetVar("%x"), Is.EqualTo("4"));

            PlayScript("SET %x 5 +\r\nHALT");
            Assert.That(interpreter.GetVar("%x"), Is.EqualTo("6"));

            PlayScript("SET %x -5 ABS\r\nHALT");
            Assert.That(interpreter.GetVar("%x"), Is.EqualTo("5"));
        }

        [Test]
        public void Boolean_results_are_minus_one_and_zero()
        {
            PlayScript("SET %t ( 1 = 1 )\r\nSET %f ( 1 = 2 )\r\nHALT");

            Assert.That(interpreter.GetVar("%t"), Is.EqualTo("-1"));
            Assert.That(interpreter.GetVar("%f"), Is.EqualTo("0"));
        }

        [Test]
        public void Halt_stops_the_run()
        {
            PlayScript("SET %x one\r\nHALT\r\nSET %x two");

            Assert.That(interpreter.ResInt, Is.EqualTo(Interpreter.RES_STOP));
            Assert.That(interpreter.GetVar("%x"), Is.EqualTo("one"));
        }

        [Test]
        public void An_unknown_command_is_a_silent_no_op()
        {
            PlayScript("BOGUS %x\r\nSET %x ok\r\nHALT");

            Assert.That(interpreter.GetVar("%x"), Is.EqualTo("ok"));
        }

        [Test]
        public void A_continuation_line_is_joined_without_its_plus()
        {
            PlayScript("SET %x hello\r\n+world\r\nHALT");

            Assert.That(interpreter.GetVar("%x"), Is.EqualTo("helloworld"));
        }

        [Test]
        public void A_comment_ends_the_line()
        {
            PlayScript("SET %x hello ; this is ignored\r\nHALT");

            Assert.That(interpreter.GetVar("%x"), Is.EqualTo("hello"));
        }

        [Test]
        public void Clear_resets_the_run_and_the_user_variables()
        {
            PlayScript("SET %x hello\r\nSET #Result yes\r\nHALT");
            Assert.That(interpreter.GetVar("%x"), Is.EqualTo("hello"));

            interpreter.Clear();

            Assert.That(interpreter.GetVar("%x"), Is.EqualTo("N/A"));

            // Clear deliberately does not touch #Result/#StrRes: the original reset user and
            // namespace variables, not the two last-result fields.
            Assert.That(interpreter.GetVar("#Result"), Is.EqualTo("yes"));

            Assert.That(interpreter.ResInt, Is.EqualTo(Interpreter.RES_OK));
            Assert.That(interpreter.CurLine, Is.Zero);
            Assert.That(interpreter.NextLine, Is.Zero);
            Assert.That(interpreter.LPC, Is.EqualTo(10u));
            Assert.That(interpreter.Brk, Is.False);
        }

        [Test]
        public void The_constant_system_variables_are_their_expected_spellings()
        {
            Assert.That(interpreter.GetVar("#True"), Is.EqualTo("-1"));
            Assert.That(interpreter.GetVar("#False"), Is.EqualTo("0"));
            Assert.That(interpreter.GetVar("#SPC"), Is.EqualTo(" "));
            Assert.That(interpreter.GetVar("#SMC"), Is.EqualTo(";"));
            Assert.That(interpreter.GetVar("#DOT"), Is.EqualTo("."));
            Assert.That(interpreter.GetVar("#EUOVer"), Is.EqualTo("1_50_00"));
            Assert.That(interpreter.GetVar("#LPC"), Is.EqualTo("10"));
        }

        [Test]
        public void An_unknown_system_variable_is_NA()
        {
            Assert.That(interpreter.GetVar("#NoSuchVariable"), Is.EqualTo("N/A"));
        }

        /// <summary>
        /// #Opts is the app setting's other face: Tools &gt; Don't Move Cursor checked means
        /// SYS_DMC_EXEC_SEND, unchecked means SYS_EXEC_SEND.
        /// </summary>
        [Test]
        public void The_opts_variable_follows_the_move_cursor_setting()
        {
            bool saved = Interpreter.MCDefault;
            try
            {
                Interpreter.MCDefault = true;
                Assert.That(interpreter.GetVar("#Opts"), Is.EqualTo("SYS_EXEC_SEND"));

                Interpreter.MCDefault = false;
                Assert.That(interpreter.GetVar("#Opts"), Is.EqualTo("SYS_DMC_EXEC_SEND"));
            }
            finally
            {
                Interpreter.MCDefault = saved;
            }
        }

        /// <summary>
        /// The port-addition and state variables are in the same sorted table as the original
        /// names; a missing entry would answer N/A here.
        /// </summary>
        [Test]
        public void The_state_and_port_addition_variables_are_present()
        {
            Assert.That(interpreter.GetVar("#NSName"), Is.EqualTo("std"));
            Assert.That(interpreter.GetVar("#NSType"), Is.EqualTo("local"));
            Assert.That(interpreter.GetVar("#Opts"), Is.EqualTo("SYS_DMC_EXEC_SEND"));
            Assert.That(interpreter.GetVar("#ReforgedVer"), Is.EqualTo(EasyUO.Common.ReforgedVersion.Value));
            Assert.That(interpreter.GetVar("#NeoEzVer"), Is.EqualTo(EasyUO.Common.ReforgedVersion.Value));

            Assert.That(interpreter.GetVar("#SqlCnt"), Is.EqualTo("0"));
            Assert.That(interpreter.GetVar("#SqlChanges"), Is.EqualTo("0"));
            Assert.That(interpreter.GetVar("#SqlLastID"), Is.EqualTo("0"));
            Assert.That(interpreter.GetVar("#SqlRes"), Is.EqualTo("N/A"));

            Assert.That(interpreter.GetVar("#PathCnt"), Is.EqualTo("0"));
            Assert.That(interpreter.GetVar("#PathState"), Is.EqualTo("N/A"));
            Assert.That(interpreter.GetVar("#PathX"), Is.EqualTo("0"));
            Assert.That(interpreter.GetVar("#PathY"), Is.EqualTo("0"));
            Assert.That(interpreter.GetVar("#PathZ"), Is.EqualTo("0"));
            Assert.That(interpreter.GetVar("#PathDir"), Is.EqualTo("-1"));

            Assert.That(interpreter.GetVar("#WaitRes"), Is.EqualTo("N/A"));
            Assert.That(interpreter.GetVar("#JFound"), Is.EqualTo("N/A"));
            Assert.That(interpreter.GetVar("#PixCol"), Is.EqualTo("0"));

            // Client-backed names stay N/A without a selected client, as the original's
            // "if UOSel.Nr>0" gate did.
            Assert.That(interpreter.GetVar("#CharPosX"), Is.EqualTo("N/A"));
            Assert.That(interpreter.GetVar("#CharName"), Is.EqualTo("N/A"));
            Assert.That(interpreter.GetVar("#FindID"), Is.EqualTo("N/A"));
            Assert.That(interpreter.GetVar("#Journal"), Is.EqualTo("N/A"));
            Assert.That(interpreter.GetVar("#JIndex"), Is.EqualTo("N/A"));
            Assert.That(interpreter.GetVar("#TileCnt"), Is.EqualTo("N/A"));
            Assert.That(interpreter.GetVar("#ShopCurPos"), Is.EqualTo("N/A"));
            Assert.That(interpreter.GetVar("#BuffCnt"), Is.EqualTo("N/A"));
            Assert.That(interpreter.GetVar("#MountID"), Is.EqualTo("N/A"));
            Assert.That(interpreter.GetVar("#FindLayer"), Is.EqualTo("N/A"));
        }

        [Test]
        public void Set_writes_result_and_strres()
        {
            PlayScript("SET #Result yes\r\nSET #StrRes no\r\nHALT");

            Assert.That(interpreter.Result, Is.EqualTo("yes"));
            Assert.That(interpreter.StrRes, Is.EqualTo("no"));
            Assert.That(interpreter.GetVar("#Result"), Is.EqualTo("yes"));
            Assert.That(interpreter.GetVar("#StrRes"), Is.EqualTo("no"));
        }

        [Test]
        public void No_client_means_no_client_count()
        {
            // The shared poller sees the real desktop, so this is only a no-client test when
            // no UO client happens to be running on the machine.
            if (interpreter.UOSel.Cnt != 0)
            {
                Assert.Ignore("a live UO client is attached; this test needs the no-client state");
            }

            Assert.That(interpreter.GetVar("#CliCnt"), Is.EqualTo("0"));
            Assert.That(interpreter.GetVar("#CliNr"), Is.EqualTo("0"));
        }

        [Test]
        public void The_current_path_is_the_executable_folder()
        {
            string path = interpreter.GetVar("#CurPath");

            Assert.That(path, Is.Not.Empty);
            Assert.That(path.EndsWith("\\", StringComparison.Ordinal), Is.True);
        }

        [Test]
        public void An_empty_script_chooses_the_15_logic()
        {
            Assert.That(interpreter.MenuLogic, Is.EqualTo(MenuLogic.Menu15));
            Assert.That(interpreter.MenuChosen, Is.False);
        }

        [Test]
        public void A_16_only_menu_line_chooses_the_16_logic()
        {
            interpreter.ScrList.Scr.Clear();
            interpreter.ScrList.Scr.Add("MENU PANEL");
            interpreter.Clear();

            Assert.That(interpreter.MenuLogic, Is.EqualTo(MenuLogic.Menu16));
            Assert.That(interpreter.MenuChosen, Is.True);
        }

        /// <summary>
        /// A STOP request (the executor's Stop sets Brk) aborts a Delay, and Delay clears the flag
        /// before answering false -- the original's handshake.
        /// </summary>
        [Test]
        public void Delay_can_be_interrupted_by_the_break_flag()
        {
            interpreter.Brk = true;

            Assert.That(interpreter.Delay(1000), Is.False);
            Assert.That(interpreter.Brk, Is.False);
        }
    }
}
