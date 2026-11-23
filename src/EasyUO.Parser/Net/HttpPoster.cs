// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Net;
using System.Net.Sockets;
using EasyUO.Common.Text;

namespace EasyUO.Parser.Net
{
    /// <summary>
    /// Port of <c>parser/EuoComm.pas</c>'s <c>TCommObj</c>: the hand-built HTTP/1.0 POST behind the
    /// SEND command. Synchronous and blocking, no TLS, no headers beyond the three it writes, and
    /// the response is read until the server closes -- exactly as the original did.
    ///
    /// The original used raw WinSock; this uses <see cref="Socket"/> directly, which is the same
    /// calls at the same level (no HTTP library, no redirects, no chunked decoding). The observable
    /// behaviour a script can see is the same: <see cref="SentHeader"/> is what went on the wire,
    /// and <see cref="StrRes"/> is everything that came back.
    ///
    /// <see cref="SendHeader"/> is the script's extra header text, in which '$' means a line break
    /// -- a script cannot type a CRLF into a command argument, so SEND spells it with '$'. Each
    /// one becomes CRLF before the header is built.
    /// </summary>
    public sealed class HttpPoster
    {
        /// <summary>Extra header lines, '$' for a line break. Set before <see cref="Post"/>.</summary>
        public string SendHeader = string.Empty;

        /// <summary>The request exactly as it was sent, for the SEND command's result.</summary>
        public string SentHeader = string.Empty;

        /// <summary>Everything the server sent, headers included; <see cref="CropHeader"/> trims them.</summary>
        public string StrRes = string.Empty;

        /// <summary>How long the read loop may take, as the original's GetTickCount check said.</summary>
        private const int ReadTimeoutMs = 300000;

        public void Post(string server, string path, string data, ushort port = 80)
        {
            StrRes = string.Empty;

            string extra = SendHeader ?? string.Empty;
            while (true)
            {
                int at = extra.IndexOf('$');
                if (at < 0)
                {
                    break;
                }

                extra = extra.Substring(0, at) + "\r\n" + extra.Substring(at + 1);
            }

            extra = extra.Trim();

            byte[] body = Latin1.ToBytes(data ?? string.Empty);
            string header = "POST " + path + " HTTP/1.0\r\n"
                + "Host: " + server + "\r\n"
                + "Content-Length: " + body.Length + "\r\n"
                + extra + "\r\n"
                + "\r\n"
                + (data ?? string.Empty);

            SentHeader = header;

            IPAddress address = Resolve(server);
            if (address == null)
            {
                return;
            }

            using (Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
            {
                try
                {
                    socket.Connect(address, port);
                }
                catch (SocketException)
                {
                    return;
                }

                byte[] request = Latin1.ToBytes(header);
                try
                {
                    int sent = 0;
                    while (sent < request.Length)
                    {
                        int chunk = socket.Send(request, sent, request.Length - sent, SocketFlags.None);
                        if (chunk <= 0)
                        {
                            return;
                        }

                        sent += chunk;
                    }
                }
                catch (SocketException)
                {
                    return;
                }

                // Read until the server closes, giving up after the original's five minutes.
                long started = Environment.TickCount64;
                byte[] buffer = new byte[4096];
                System.Text.StringBuilder response = new System.Text.StringBuilder();

                while (true)
                {
                    if (Environment.TickCount64 - started > ReadTimeoutMs)
                    {
                        return;
                    }

                    int read;
                    try
                    {
                        read = socket.Receive(buffer);
                    }
                    catch (SocketException)
                    {
                        return;
                    }

                    if (read <= 0)
                    {
                        break;
                    }

                    response.Append(Latin1.FromBytes(buffer, 0, read));
                }

                StrRes = response.ToString();
            }
        }

        /// <summary>
        /// Drops the response headers, including the blank line. When there is no blank line the
        /// original deleted three characters anyway (<c>Pos</c> answered 0, so it removed 1..3);
        /// that quirk is kept, since a malformed response is the only place it shows.
        /// </summary>
        public void CropHeader()
        {
            int at = StrRes.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            int remove = at < 0 ? 3 : at + 4;

            StrRes = remove >= StrRes.Length ? string.Empty : StrRes.Substring(remove);
        }

        /// <summary>The first IPv4 address the name resolves to, as <c>gethostbyname</c> gave; null when it does not resolve.</summary>
        private static IPAddress Resolve(string server)
        {
            try
            {
                IPAddress[] addresses = Dns.GetHostAddresses(server);
                foreach (IPAddress address in addresses)
                {
                    if (address.AddressFamily == AddressFamily.InterNetwork)
                    {
                        return address;
                    }
                }
            }
            catch (Exception)
            {
                // An unresolvable name is "nothing was sent", as the original's nil Host was.
            }

            return null;
        }
    }
}
