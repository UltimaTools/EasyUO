// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using EasyUO.Parser.Script;
using NUnit.Framework;

namespace EasyUO.Parser.Tests
{
    /// <summary>
    /// The client-independent command pass after control flow: STR, WAIT/WAITFOR, SLEEP,
    /// LINESPERCYCLE, and the no-client paths of ONHOTKEY/SOUND.
    /// </summary>
    [TestFixture]
    public class InterpreterCommandTests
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
            foreach (string line in script.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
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
        public void The_basic_string_operations()
        {
            PlayScript(
                "STR LEN Hello\r\nSET %len #StrRes\r\n"
                + "STR UPPER Hello\r\nSET %up #StrRes\r\n"
                + "STR LOWER Hello\r\nSET %low #StrRes\r\n"
                + "STR LEFT Hello 3\r\nSET %left #StrRes\r\n"
                + "STR RIGHT Hello 3\r\nSET %right #StrRes\r\n"
                + "STR MID Hello 2 3\r\nSET %mid #StrRes\r\n"
                + "HALT");

            Assert.That(interpreter.GetVar("%len"), Is.EqualTo("5"));
            Assert.That(interpreter.GetVar("%up"), Is.EqualTo("HELLO"));
            Assert.That(interpreter.GetVar("%low"), Is.EqualTo("hello"));
            Assert.That(interpreter.GetVar("%left"), Is.EqualTo("Hel"));
            Assert.That(interpreter.GetVar("%right"), Is.EqualTo("llo"));
            Assert.That(interpreter.GetVar("%mid"), Is.EqualTo("ell"));
        }

        [Test]
        public void Pos_count_insert_and_delete()
        {
            PlayScript(
                "STR POS Hello LL\r\nSET %pos #StrRes\r\n"
                + "STR POS Hello z\r\nSET %none #StrRes\r\n"
                + "STR POS _a_b_ _ 3\r\nSET %nth #StrRes\r\n"
                + "STR COUNT _a_b_ _\r\nSET %count #StrRes\r\n"
                + "STR COUNT aaa aa\r\nSET %overlap #StrRes\r\n"
                + "STR INS Hello I 3\r\nSET %ins #StrRes\r\n"
                + "STR DEL Hello 3 2\r\nSET %del #StrRes\r\n"
                + "HALT");

            Assert.That(interpreter.GetVar("%pos"), Is.EqualTo("3"));
            Assert.That(interpreter.GetVar("%none"), Is.EqualTo("0"));
            Assert.That(interpreter.GetVar("%nth"), Is.EqualTo("5"));
            Assert.That(interpreter.GetVar("%count"), Is.EqualTo("3"));
            Assert.That(interpreter.GetVar("%overlap"), Is.EqualTo("1"));
            Assert.That(interpreter.GetVar("%ins"), Is.EqualTo("HeIllo"));
            Assert.That(interpreter.GetVar("%del"), Is.EqualTo("Heo"));
        }

        [Test]
        public void Replace_is_case_insensitive_and_keeps_the_original_case()
        {
            PlayScript(
                "STR REPLACE a_b_c _ -\r\nSET %all #StrRes\r\n"
                + "STR REPLACE Hello_WORLD_hello HELLO Bye\r\nSET %case #StrRes\r\n"
                + "STR REPLACE abc X Y\r\nSET %absent #StrRes\r\n"
                + "STR REPLACE a_b_c _\r\nSET %missing #StrRes\r\n"
                + "STR LEFT Hello 0\r\nSET %empty #StrRes\r\n"
                + "STR REPLACE Hello %empty x\r\nSET %emptySearch #StrRes\r\n"
                + "STR REPLACE %empty a x\r\nSET %emptyText #StrRes\r\n"
                + "HALT");

            Assert.That(interpreter.GetVar("%all"), Is.EqualTo("a-b-c"));
            Assert.That(interpreter.GetVar("%case"), Is.EqualTo("Bye_WORLD_Bye"));
            Assert.That(interpreter.GetVar("%absent"), Is.EqualTo("abc"));
            Assert.That(interpreter.GetVar("%missing"), Is.EqualTo("abc"));
            Assert.That(interpreter.GetVar("%emptySearch"), Is.EqualTo("Hello"));
            Assert.That(interpreter.GetVar("%emptyText"), Is.EqualTo(""));
        }

        [Test]
        public void Part_trim_join_and_concat()
        {
            PlayScript(
                "SET %s one_Two_three\r\n"
                + "STR PART %s _ 1\r\nSET %f1 #StrRes\r\n"
                + "STR PART %s _ 2\r\nSET %f2 #StrRes\r\n"
                + "STR PART %s _ 3\r\nSET %f3 #StrRes\r\n"
                + "STR PART a_b _ 3\r\nSET %past #StrRes\r\n"
                + "STR TRIM __hello__\r\nSET %trim #StrRes\r\n"
                + "STR JOIN - a b c\r\nSET %join #StrRes\r\n"
                + "STR CONCAT a b c\r\nSET %concat #StrRes\r\n"
                + "HALT");

            Assert.That(interpreter.GetVar("%f1"), Is.EqualTo("one"));
            Assert.That(interpreter.GetVar("%f2"), Is.EqualTo("Two"));
            Assert.That(interpreter.GetVar("%f3"), Is.EqualTo("three"));
            Assert.That(interpreter.GetVar("%past"), Is.EqualTo("N/A"));
            Assert.That(interpreter.GetVar("%trim"), Is.EqualTo("hello"));
            Assert.That(interpreter.GetVar("%join"), Is.EqualTo("a-b-c"));
            Assert.That(interpreter.GetVar("%concat"), Is.EqualTo("abc"));
        }

        [Test]
        public void A_bare_or_incomplete_str_leaves_strres_at_NA()
        {
            PlayScript(
                "STR\r\nSET %noOp #StrRes\r\n"
                + "STR LEN\r\nSET %noText #StrRes\r\n"
                + "STR LEFT Hello\r\nSET %noCount #StrRes\r\n"
                + "STR FOO a b c\r\nSET %unknown #StrRes\r\n"
                + "HALT");

            Assert.That(interpreter.GetVar("%noOp"), Is.EqualTo("N/A"));
            Assert.That(interpreter.GetVar("%noText"), Is.EqualTo("N/A"));
            Assert.That(interpreter.GetVar("%noCount"), Is.EqualTo("N/A"));
            Assert.That(interpreter.GetVar("%unknown"), Is.EqualTo("N/A"));
        }

        [Test]
        public void Waitfor_already_true_returns_at_once()
        {
            PlayScript("WAITFOR #true\r\nHALT");

            Assert.That(interpreter.GetVar("#WaitRes"), Is.EqualTo("-1"));
        }

        [Test]
        public void Waitfor_with_a_zero_timeout_checks_once()
        {
            PlayScript("WAITFOR #false 0\r\nHALT");

            Assert.That(interpreter.GetVar("#WaitRes"), Is.EqualTo("0"));
        }

        [Test]
        public void Waitfor_with_a_tick_timeout_times_out()
        {
            PlayScript("WAITFOR #false 1\r\nHALT");

            Assert.That(interpreter.GetVar("#WaitRes"), Is.EqualTo("0"));
        }

        [Test]
        public void Waitfor_leaves_result_alone()
        {
            PlayScript("SET #Result keep\r\nWAITFOR #true\r\nHALT");

            Assert.That(interpreter.GetVar("#Result"), Is.EqualTo("keep"));
        }

        [Test]
        public void Linespercycle_writes_the_script_visible_counter()
        {
            PlayScript("LINESPERCYCLE 3\r\nHALT");

            Assert.That(interpreter.GetVar("#LPC"), Is.EqualTo("3"));
        }

        /// <summary>
        /// A hotkey that is not down skips its body, exactly as a false IF does: the next line is
        /// the conditional block, not an unconditional continuation.
        /// </summary>
        [Test]
        public void An_unknown_hotkey_skips_its_body()
        {
            PlayScript("ONHOTKEY NOKEY\r\nSET %after yes\r\nHALT");

            Assert.That(interpreter.GetVar("%after"), Is.EqualTo("N/A"));
        }

        [Test]
        public void Terminate_euo_closes_the_run()
        {
            PlayScript("SET %x before\r\nTERMINATE EUO\r\nSET %x after");

            Assert.That(interpreter.ResInt, Is.EqualTo(Interpreter.RES_CLOSE));
            Assert.That(interpreter.GetVar("%x"), Is.EqualTo("before"));
        }

        [Test]
        public void Break_leaves_the_innermost_loop()
        {
            PlayScript(
                "SET %i 0\r\n"
                + "WHILE #true\r\n"
                + "{\r\n"
                + "  SET %i %i +\r\n"
                + "  IF %i = 2\r\n"
                + "  {\r\n"
                + "    BREAK\r\n"
                + "  }\r\n"
                + "}\r\n"
                + "SET %done yes\r\n"
                + "HALT");

            Assert.That(interpreter.GetVar("%i"), Is.EqualTo("2"));
            Assert.That(interpreter.GetVar("%done"), Is.EqualTo("yes"));
        }

        /// <summary>GETUOTITLE is client-gated, so with no client it does not touch #StrRes.</summary>
        [Test]
        public void Getuotitle_with_no_client_is_not_run()
        {
            PlayScript("GETUOTITLE\r\nSET %title #StrRes\r\nHALT");

            Assert.That(interpreter.GetVar("%title"), Is.EqualTo("N/A"));
        }

        /// <summary>
        /// SEND's response body becomes a CALL frame named "send", so the server's answer runs as
        /// script lines. The poster itself is tested with the same loopback shape in
        /// HttpPosterTests; this pins the interpreter's frame handling.
        /// </summary>
        [Test]
        public void Send_runs_the_response_as_a_script_frame()
        {
            using (SendServer server = new SendServer(
                "HTTP/1.0 200 OK\r\n\r\nSET %sent yes\r\n"))
            {
                PlayScript(
                    "SEND HTTPPOST" + server.Port + " 127.0.0.1 / payload\r\nHALT");
            }

            Assert.That(interpreter.GetVar("%sent"), Is.EqualTo("yes"));
        }

        /// <summary>A one-shot HTTP listener: read the request, answer, close.</summary>
        private sealed class SendServer : IDisposable
        {
            private readonly TcpListener listener;
            private readonly Thread thread;
            private readonly string response;

            public SendServer(string response)
            {
                this.response = response;
                listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start();
                Port = ((IPEndPoint)listener.LocalEndpoint).Port;

                thread = new Thread(Serve);
                thread.IsBackground = true;
                thread.Start();
            }

            public int Port { get; private set; }

            private void Serve()
            {
                try
                {
                    using (TcpClient client = listener.AcceptTcpClient())
                    using (NetworkStream stream = client.GetStream())
                    {
                        byte[] buffer = new byte[4096];
                        while (true)
                        {
                            int read = stream.Read(buffer, 0, buffer.Length);
                            if (read <= 0)
                            {
                                break;
                            }

                            string text = Encoding.Latin1.GetString(buffer, 0, read);
                            if (text.Contains("\r\n\r\n"))
                            {
                                break;
                            }
                        }

                        byte[] answer = Encoding.Latin1.GetBytes(response);
                        stream.Write(answer, 0, answer.Length);
                        stream.Flush();
                    }
                }
                catch (Exception)
                {
                    // The assertion on %sent is the test's answer.
                }
            }

            public void Dispose()
            {
                listener.Stop();
                thread.Join(2000);
            }
        }
    }
}
