// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using EasyUO.Parser.Script;
using NUnit.Framework;

namespace EasyUO.Parser.Tests
{
    /// <summary>
    /// Control-flow cases lifted from <c>tests/EuoInterpreterTests.pas</c>. They run the same
    /// small literal scripts through the ported interpreter.
    /// </summary>
    [TestFixture]
    public class InterpreterFlowTests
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
        public void If_true_runs_its_body_and_skips_the_else()
        {
            PlayScript(
                "SET %x before\r\n"
                + "IF #true\r\n"
                + "  SET %x yes\r\n"
                + "ELSE\r\n"
                + "  SET %x no\r\n"
                + "HALT");

            Assert.That(interpreter.GetVar("%x"), Is.EqualTo("yes"));
        }

        [Test]
        public void If_false_skips_its_body_and_runs_the_else()
        {
            PlayScript(
                "SET %x before\r\n"
                + "IF #false\r\n"
                + "  SET %x yes\r\n"
                + "ELSE\r\n"
                + "  SET %x no\r\n"
                + "HALT");

            Assert.That(interpreter.GetVar("%x"), Is.EqualTo("no"));
        }

        [Test]
        public void If_block_braces()
        {
            PlayScript(
                "SET %x before\r\n"
                + "IF #true\r\n"
                + "{\r\n"
                + "  SET %x yes\r\n"
                + "}\r\n"
                + "HALT");

            Assert.That(interpreter.GetVar("%x"), Is.EqualTo("yes"));
        }

        [Test]
        public void For_loop_counts_up()
        {
            PlayScript(
                "FOR %i 1 3\r\n"
                + "SET %last %i\r\n"
                + "NEXT\r\n"
                + "HALT");

            Assert.That(interpreter.GetVar("%last"), Is.EqualTo("3"));
        }

        [Test]
        public void For_loop_counts_down()
        {
            PlayScript(
                "FOR %i 3 1\r\n"
                + "SET %last %i\r\n"
                + "NEXT\r\n"
                + "HALT");

            Assert.That(interpreter.GetVar("%last"), Is.EqualTo("1"));
        }

        [Test]
        public void While_until_loop()
        {
            PlayScript(
                "SET %i 0\r\n"
                + "REPEAT\r\n"
                + "SET %i %i +\r\n"
                + "UNTIL ( %i = 3 )\r\n"
                + "HALT");

            Assert.That(interpreter.GetVar("%i"), Is.EqualTo("3"));
        }

        [Test]
        public void Goto_searches_forward()
        {
            PlayScript(
                "GOTO skip:\r\n"
                + "SET %x wrong\r\n"
                + "skip:\r\n"
                + "SET %x right\r\n"
                + "HALT");

            Assert.That(interpreter.GetVar("%x"), Is.EqualTo("right"));
        }

        [Test]
        public void Goto_searches_backward()
        {
            PlayScript(
                "SET %x 0\r\n"
                + "again:\r\n"
                + "SET %x %x +\r\n"
                + "IF %x < 3\r\n"
                + "  GOTO again:\r\n"
                + "HALT");

            Assert.That(interpreter.GetVar("%x"), Is.EqualTo("3"));
        }

        [Test]
        public void Gosub_return_with_args()
        {
            PlayScript(
                "GOSUB greet hello world\r\n"
                + "HALT\r\n"
                + "SUB greet\r\n"
                + "SET %0 %0\r\n"
                + "SET %1 %1\r\n"
                + "SET %2 %2\r\n"
                + "RETURN");

            Assert.That(interpreter.GetVar("%0"), Is.EqualTo("2"));
            Assert.That(interpreter.GetVar("%1"), Is.EqualTo("hello"));
            Assert.That(interpreter.GetVar("%2"), Is.EqualTo("world"));
        }

        [Test]
        public void Gosub_duplicate_name_resolves_to_the_last_match()
        {
            PlayScript(
                "GOSUB twice\r\n"
                + "HALT\r\n"
                + "SUB twice\r\n"
                + "SET %x first\r\n"
                + "RETURN\r\n"
                + "SUB twice\r\n"
                + "SET %x second\r\n"
                + "RETURN");

            Assert.That(interpreter.GetVar("%x"), Is.EqualTo("second"));
        }

        [Test]
        public void Return_with_no_active_gosub_is_a_no_op()
        {
            PlayScript(
                "SET %x before\r\n"
                + "RETURN\r\n"
                + "SET %x after\r\n"
                + "HALT");

            Assert.That(interpreter.GetVar("%x"), Is.EqualTo("after"));
        }

        [Test]
        public void Exit_at_the_outermost_frame_restarts_from_line_zero()
        {
            interpreter.SetVar("%n", "0");

            PlayScript(
                "SET %n %n +\r\n"
                + "IF ( %n = 5 )\r\n"
                + "HALT\r\n"
                + "EXIT",
                50);

            Assert.That(interpreter.GetVar("%n"), Is.EqualTo("5"));
        }

        [Test]
        public void Implicit_eof_is_implicit_exit()
        {
            interpreter.SetVar("%n", "0");

            PlayScript(
                "SET %n %n +\r\n"
                + "IF ( %n = 3 )\r\n"
                + "HALT",
                50);

            Assert.That(interpreter.GetVar("%n"), Is.EqualTo("3"));
        }

        [Test]
        public void Deletevar_removes_one_user_variable()
        {
            PlayScript(
                "SET %x gone\r\n"
                + "DELETEVAR x\r\n"
                + "HALT");

            Assert.That(interpreter.GetVar("%x"), Is.EqualTo("N/A"));
        }

        [Test]
        public void A_local_namespace_isolates_its_bang_variables()
        {
            PlayScript(
                "SET !v std\r\n"
                + "NAMESPACE LOCAL other\r\n"
                + "SET !v other\r\n"
                + "NAMESPACE LOCAL std\r\n"
                + "SET %backToStd !v\r\n"
                + "HALT");

            Assert.That(interpreter.GetVar("%backToStd"), Is.EqualTo("std"));
        }

        [Test]
        public void A_global_namespace_is_shared_by_interpreter_instances()
        {
            PlayScript(
                "NAMESPACE GLOBAL shared\r\n"
                + "SET !v fromFirst\r\n"
                + "HALT");

            using (Interpreter second = new Interpreter(0))
            {
                second.Clear();
                second.ScrList.Scr.Clear();
                second.ScrList.Scr.Add("NAMESPACE GLOBAL shared");
                second.ScrList.Scr.Add("SET %seen !v");
                second.ScrList.Scr.Add("HALT");
                second.NextLine = 0;
                second.ResInt = Interpreter.RES_OK;

                while (second.ResInt != Interpreter.RES_STOP
                    && second.ResInt != Interpreter.RES_CLOSE)
                {
                    second.PlayLine();
                }

                Assert.That(second.GetVar("%seen"), Is.EqualTo("fromFirst"));
            }
        }

        [Test]
        public void Call_loads_a_file_and_passes_its_arguments()
        {
            string path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "euo_call_" + System.Guid.NewGuid().ToString("N") + ".euo");

            try
            {
                System.IO.File.WriteAllText(path, "SET %called %1\r\n");

                PlayScript("CALL " + path + " hello\r\nHALT");

                Assert.That(interpreter.GetVar("%called"), Is.EqualTo("hello"));
                Assert.That(interpreter.GetVar("%1"), Is.EqualTo("hello"));
            }
            finally
            {
                System.IO.File.Delete(path);
            }
        }
    }
}
