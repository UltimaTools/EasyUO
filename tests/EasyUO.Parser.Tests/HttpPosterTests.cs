// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using EasyUO.Parser.Net;
using NUnit.Framework;

namespace EasyUO.Parser.Tests
{
    /// <summary>
    /// Tests for <c>parser/EuoComm.pas</c>'s HTTP POST, against a listener in this process rather
    /// than the internet: the request bytes and the response handling are what matter, and both can
    /// be checked exactly.
    ///
    /// The Pascal package has no test file for this unit. These cases pin the wire format the SEND
    /// command depends on: the hand-built request, the '$' line-break spelling, and the response
    /// crop.
    /// </summary>
    [TestFixture]
    public class HttpPosterTests
    {
        [Test]
        public void The_request_is_the_hand_built_http_10_form()
        {
            using (LoopbackServer server = new LoopbackServer(
                "HTTP/1.0 200 OK\r\n\r\nbody"))
            {
                HttpPoster poster = new HttpPoster();
                poster.SendHeader = "X-Test: yes";

                poster.Post("127.0.0.1", "/path", "payload", (ushort)server.Port);

                string request = server.Request;
                Assert.That(request, Does.StartWith("POST /path HTTP/1.0\r\n"));
                Assert.That(request, Does.Contain("Host: 127.0.0.1\r\n"));
                Assert.That(request, Does.Contain("Content-Length: 7\r\n"));
                Assert.That(request, Does.Contain("X-Test: yes\r\n"));
                Assert.That(request, Does.EndWith("\r\n\r\npayload"));
            }
        }

        /// <summary>SEND spells a line break as '$': each becomes CRLF before the header is built.</summary>
        [Test]
        public void A_dollar_becomes_a_line_break_in_the_extra_header()
        {
            using (LoopbackServer server = new LoopbackServer("HTTP/1.0 200 OK\r\n\r\n"))
            {
                HttpPoster poster = new HttpPoster();
                poster.SendHeader = "A: 1$B: 2";

                poster.Post("127.0.0.1", "/", "x", (ushort)server.Port);

                Assert.That(server.Request, Does.Contain("A: 1\r\nB: 2\r\n"));
            }
        }

        [Test]
        public void The_response_is_read_until_the_server_closes()
        {
            const string response = "HTTP/1.0 200 OK\r\nX-Test: yes\r\n\r\nhello";
            using (LoopbackServer server = new LoopbackServer(response))
            {
                HttpPoster poster = new HttpPoster();
                poster.Post("127.0.0.1", "/", string.Empty, (ushort)server.Port);

                Assert.That(poster.StrRes, Is.EqualTo(response));
            }
        }

        [Test]
        public void Cropping_removes_the_headers_and_the_blank_line()
        {
            HttpPoster poster = new HttpPoster();
            poster.StrRes = "HTTP/1.0 200 OK\r\nX-Test: yes\r\n\r\nhello";

            poster.CropHeader();

            Assert.That(poster.StrRes, Is.EqualTo("hello"));
        }

        /// <summary>
        /// With no blank line the original deleted three characters anyway, because Pos answered 0
        /// and it removed 1..3. Kept rather than tidied: a malformed response is where it shows.
        /// </summary>
        [Test]
        public void Cropping_a_malformed_response_still_removes_three_characters()
        {
            HttpPoster poster = new HttpPoster();
            poster.StrRes = "abcdef";

            poster.CropHeader();

            Assert.That(poster.StrRes, Is.EqualTo("def"));
        }

        [Test]
        public void A_refused_connection_sends_nothing_and_leaves_no_response()
        {
            // A port nothing listens on: bind one, note it, close it.
            TcpListener probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();

            HttpPoster poster = new HttpPoster();
            poster.Post("127.0.0.1", "/", "x", (ushort)port);

            Assert.That(poster.StrRes, Is.Empty);
            Assert.That(poster.SentHeader, Does.Contain("POST / HTTP/1.0"), "the request was still built");
        }

        [Test]
        public void An_unresolvable_host_sends_nothing()
        {
            HttpPoster poster = new HttpPoster();
            poster.Post("no-such-host.invalid", "/", "x");

            Assert.That(poster.StrRes, Is.Empty);
            Assert.That(poster.SentHeader, Does.Contain("Host: no-such-host.invalid"));
        }

        /// <summary>A one-shot TCP listener: accepts one connection, reads the request, answers, closes.</summary>
        private sealed class LoopbackServer : IDisposable
        {
            private readonly TcpListener listener;
            private readonly Thread thread;
            private readonly string response;
            private string request = string.Empty;

            public LoopbackServer(string response)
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

            /// <summary>The request bytes as text; set once the connection has been served.</summary>
            public string Request
            {
                get
                {
                    thread.Join(5000);
                    return request;
                }
            }

            private void Serve()
            {
                try
                {
                    using (TcpClient client = listener.AcceptTcpClient())
                    using (NetworkStream stream = client.GetStream())
                    {
                        byte[] buffer = new byte[4096];
                        StringBuilder received = new StringBuilder();

                        // Read the headers, then the body the Content-Length names.
                        int length = -1;
                        while (true)
                        {
                            int read = stream.Read(buffer, 0, buffer.Length);
                            if (read <= 0)
                            {
                                break;
                            }

                            received.Append(Encoding.Latin1.GetString(buffer, 0, read));
                            string text = received.ToString();

                            int headerEnd = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                            if (headerEnd >= 0 && length < 0)
                            {
                                int at = text.IndexOf("Content-Length: ", StringComparison.OrdinalIgnoreCase);
                                length = at < 0
                                    ? 0
                                    : int.Parse(text.Substring(at + 16, text.IndexOf("\r\n", at, StringComparison.Ordinal) - at - 16));

                                if (text.Length >= headerEnd + 4 + length)
                                {
                                    break;
                                }
                            }
                        }

                        request = received.ToString();

                        byte[] answer = Encoding.Latin1.GetBytes(response);
                        stream.Write(answer, 0, answer.Length);
                        stream.Flush();
                    }
                }
                catch (Exception)
                {
                    // The test asserts on what arrived; a failed serve shows up there.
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
