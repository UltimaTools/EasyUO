// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using EasyUO.Parser.Script;
using NUnit.Framework;

namespace EasyUO.Parser.Tests
{
    /// <summary>
    /// The PATH command as a script sees it, from the cases in
    /// <c>tests/EuoInterpreterTests.pas</c>. The planner and walker are covered by the engine
    /// suite; these pin the command parsing, the no-client answers and #PathState.
    /// </summary>
    [TestFixture]
    public class InterpreterPathTests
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
            foreach (string line in script.Split(new[] { "\r\n", "\n" }, System.StringSplitOptions.None))
            {
                interpreter.ScrList.Scr.Add(line);
            }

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
        public void The_path_variables_start_at_their_defaults()
        {
            Assert.That(interpreter.GetVar("#PathState"), Is.EqualTo("N/A"));
            Assert.That(interpreter.GetVar("#PathCnt"), Is.EqualTo("0"));
            Assert.That(interpreter.GetVar("#PathX"), Is.EqualTo("0"));
            Assert.That(interpreter.GetVar("#PathDir"), Is.EqualTo("-1"));
        }

        [Test]
        public void Find_needs_a_client_or_a_from_point()
        {
            PlayScript(
                "path find 1434 1699\r\nset %a #PathState\r\nset %n #PathCnt\r\n"
                + "path from 1434 1699 0\r\nset %b #PathState\r\n"
                + "path find 1440 1699\r\nset %c #PathState\r\nHALT");

            Assert.That(interpreter.GetVar("%a"), Is.EqualTo("noclient"));
            Assert.That(interpreter.GetVar("%n"), Is.EqualTo("0"));
            Assert.That(interpreter.GetVar("%b"), Is.EqualTo("ok"));
            Assert.That(interpreter.GetVar("%c"), Is.EqualTo("nomap"));
        }

        [Test]
        public void Rules_and_options_work_without_a_client()
        {
            PlayScript(
                "path set accuracy 2\r\nset %a #PathState\r\n"
                + "path set timeout 3s\r\nset %b #PathState\r\n"
                + "path block 10 10\r\nset %c #PathState\r\n"
                + "path block 10 10 20 20 1\r\nset %d #PathState\r\n"
                + "path unblock 15 15\r\nset %e #PathState\r\n"
                + "path avoid 1 2 3 4 500\r\nset %f #PathState\r\n"
                + "path link 1 2 0 3 4 0\r\nset %g #PathState\r\n"
                + "path clear links\r\nset %h #PathState\r\n"
                + "path set difs on\r\nset %i #PathState\r\n"
                + "HALT");

            Assert.That(interpreter.GetVar("%a"), Is.EqualTo("ok"));
            Assert.That(interpreter.GetVar("%b"), Is.EqualTo("ok"));
            Assert.That(interpreter.GetVar("%c"), Is.EqualTo("ok"));
            Assert.That(interpreter.GetVar("%d"), Is.EqualTo("ok"));
            Assert.That(interpreter.GetVar("%e"), Is.EqualTo("ok"));
            Assert.That(interpreter.GetVar("%f"), Is.EqualTo("ok"));
            Assert.That(interpreter.GetVar("%g"), Is.EqualTo("ok"));
            Assert.That(interpreter.GetVar("%h"), Is.EqualTo("ok"));
            Assert.That(interpreter.GetVar("%i"), Is.EqualTo("ok"));
        }

        [Test]
        public void Bad_arguments_land_in_pathstate_and_the_script_goes_on()
        {
            PlayScript(
                "path set bogus 1\r\nset %a #PathState\r\n"
                + "path set accuracy -1\r\nset %b #PathState\r\n"
                + "path link 1 2 3\r\nset %c #PathState\r\n"
                + "path get 1\r\nset %d #PathState\r\n"
                + "path frobnicate\r\nset %e #PathState\r\n"
                + "path find abc 10\r\nset %f #PathState\r\n"
                + "set %x reached\r\nHALT");

            Assert.That(interpreter.GetVar("%a"), Is.EqualTo("error: unknown path option: bogus"));
            Assert.That(interpreter.GetVar("%b"), Does.StartWith("error:"));
            Assert.That(interpreter.GetVar("%c"), Does.StartWith("error:"));
            Assert.That(interpreter.GetVar("%d"), Is.EqualTo("error: no step 1 (1..0)"));
            Assert.That(interpreter.GetVar("%e"), Is.EqualTo("error: unknown path command: frobnicate"));
            Assert.That(interpreter.GetVar("%f"), Does.StartWith("error:"));
            Assert.That(interpreter.GetVar("%x"), Is.EqualTo("reached"));
        }

        [Test]
        public void Walking_without_a_client_says_noclient()
        {
            PlayScript(
                "path go 1434 1699\r\nset %a #PathState\r\n"
                + "path walk\r\nset %b #PathState\r\n"
                + "path step\r\nset %c #PathState\r\n"
                + "path stop\r\nset %d #PathState\r\n"
                + "path go abc 10\r\nset %e #PathState\r\n"
                + "path go 10 10 0 -1\r\nset %f #PathState\r\n"
                + "set %x reached\r\nHALT");

            Assert.That(interpreter.GetVar("%a"), Is.EqualTo("noclient"));
            Assert.That(interpreter.GetVar("%b"), Is.EqualTo("noclient"));
            Assert.That(interpreter.GetVar("%c"), Is.EqualTo("noclient"));
            Assert.That(interpreter.GetVar("%d"), Is.EqualTo("stopped"));
            Assert.That(interpreter.GetVar("%e"), Is.EqualTo("error: path go {x} {y} [z] [accuracy] [timeout]"));
            Assert.That(interpreter.GetVar("%f"), Is.EqualTo("error: path go {x} {y} [z] [accuracy] [timeout]"));
            Assert.That(interpreter.GetVar("%x"), Is.EqualTo("reached"));
        }

        [Test]
        public void Walker_options_validate_and_accept_their_spellings()
        {
            PlayScript(
                "path set mode steps\r\nset %a #PathState\r\n"
                + "path set mode client\r\nset %b #PathState\r\n"
                + "path set mode auto\r\nset %c #PathState\r\n"
                + "path set mode fly\r\nset %d #PathState\r\n"
                + "path set mobiles ignore\r\nset %e #PathState\r\n"
                + "path set mobiles maybe\r\nset %f #PathState\r\n"
                + "path set doors off\r\nset %g #PathState\r\n"
                + "path set doors all\r\nset %p #PathState\r\n"
                + "path set doors maybe\r\nset %q #PathState\r\n"
                + "path set doorcost 80\r\nset %h #PathState\r\n"
                + "path set lead 12\r\nset %i #PathState\r\n"
                + "path set lead 0\r\nset %j #PathState\r\n"
                + "path set blocktime 30s\r\nset %k #PathState\r\n"
                + "path clear learned\r\nset %l #PathState\r\n"
                + "path set log walk.log\r\nset %m #PathState\r\n"
                + "path set log off\r\nset %n #PathState\r\n"
                + "path set log\r\nset %o #PathState\r\n"
                + "path set check 8\r\nset %r #PathState\r\n"
                + "path set check 0\r\nset %s #PathState\r\n"
                + "path set check -1\r\nset %t #PathState\r\n"
                + "HALT");

            Assert.That(interpreter.GetVar("%a"), Is.EqualTo("ok"));
            Assert.That(interpreter.GetVar("%b"), Is.EqualTo("ok"));
            Assert.That(interpreter.GetVar("%c"), Is.EqualTo("ok"));
            Assert.That(interpreter.GetVar("%d"), Is.EqualTo("error: path set mode auto|client|steps"));
            Assert.That(interpreter.GetVar("%e"), Is.EqualTo("ok"));
            Assert.That(interpreter.GetVar("%f"), Is.EqualTo("error: path set mobiles block|ignore"));
            Assert.That(interpreter.GetVar("%g"), Is.EqualTo("ok"));
            Assert.That(interpreter.GetVar("%p"), Is.EqualTo("ok"));
            Assert.That(interpreter.GetVar("%q"), Is.EqualTo("error: path set doors on|off|all"));
            Assert.That(interpreter.GetVar("%h"), Is.EqualTo("ok"));
            Assert.That(interpreter.GetVar("%i"), Is.EqualTo("ok"));
            Assert.That(interpreter.GetVar("%j"), Is.EqualTo("error: path set lead needs a number of 1 or more"));
            Assert.That(interpreter.GetVar("%k"), Is.EqualTo("ok"));
            Assert.That(interpreter.GetVar("%l"), Is.EqualTo("ok"));
            Assert.That(interpreter.GetVar("%m"), Is.EqualTo("ok"));
            Assert.That(interpreter.GetVar("%n"), Is.EqualTo("ok"));
            Assert.That(interpreter.GetVar("%o"), Is.EqualTo("error: path set log {file}|off"));
            Assert.That(interpreter.GetVar("%r"), Is.EqualTo("ok"));
            Assert.That(interpreter.GetVar("%s"), Is.EqualTo("ok"));
            Assert.That(interpreter.GetVar("%t"), Is.EqualTo("error: path set check needs a number of 0 or more"));
        }

        [Test]
        public void Check_asks_the_client_only_after_its_arguments_are_valid()
        {
            PlayScript(
                "path check 10 10\r\nset %a #PathState\r\n"
                + "path check 10 10 5 3\r\nset %b #PathState\r\n"
                + "path check 1\r\nset %c #PathState\r\n"
                + "path check\r\nset %d #PathState\r\n"
                + "path check 10 10 5 8\r\nset %e #PathState\r\n"
                + "path check 10 x\r\nset %f #PathState\r\n"
                + "path check 10 10 5 3 9\r\nset %g #PathState\r\n"
                + "set %h #PathCnt\r\nHALT");

            Assert.That(interpreter.GetVar("%a"), Is.EqualTo("noclient"));
            Assert.That(interpreter.GetVar("%b"), Is.EqualTo("noclient"));
            Assert.That(interpreter.GetVar("%c"), Is.EqualTo("error: no step 1 (1..0)"));
            Assert.That(interpreter.GetVar("%d"), Is.EqualTo("error: path check {n} | {x} {y} [z] [dir]"));
            Assert.That(interpreter.GetVar("%e"), Is.EqualTo("error: path check {n} | {x} {y} [z] [dir]"));
            Assert.That(interpreter.GetVar("%f"), Is.EqualTo("error: path check {n} | {x} {y} [z] [dir]"));
            Assert.That(interpreter.GetVar("%g"), Is.EqualTo("error: path check {n} | {x} {y} [z] [dir]"));
            Assert.That(interpreter.GetVar("%h"), Is.EqualTo("0"));
        }
    }
}
