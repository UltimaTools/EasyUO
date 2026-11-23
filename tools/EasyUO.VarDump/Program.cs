// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using EasyUO.Parser.Script;

namespace EasyUO.VarDump
{
    /// <summary>
    /// Prints every built-in EasyUO variable of one attached client as JSON, and can run a
    /// script first.
    ///
    /// The dump comes from <see cref="Interpreter.GetVarDump"/>, the same call the editor's
    /// variable pane uses, so the names and values here are what a script reads -- not a
    /// second, parallel view of the client.
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            uint client = 1;
            bool pretty = false;
            bool rawStat = false;
            string runFile = null;

            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--client" && i + 1 < args.Length)
                {
                    uint.TryParse(args[++i], NumberStyles.None, CultureInfo.InvariantCulture, out client);
                }
                else if (args[i] == "--pretty")
                {
                    pretty = true;
                }
                else if (args[i] == "--rawstat")
                {
                    rawStat = true;
                }
                else if (args[i] == "--run" && i + 1 < args.Length)
                {
                    runFile = args[++i];
                }
                else
                {
                    Console.Error.WriteLine("usage: EUOVarDump [--client N] [--pretty] [--rawstat] [--run script.euo]");
                    return 2;
                }
            }

            return runFile == null
                ? Dump(client, pretty, rawStat)
                : Run(client, pretty, rawStat, runFile);
        }

        /// <summary>Attaches, reads every variable and writes the report.</summary>
        private static int Dump(uint client, bool pretty, bool rawStat)
        {
            Interpreter interpreter = new Interpreter(0);
            try
            {
                if (!Attach(interpreter, client))
                {
                    return 1;
                }

                WriteReport(interpreter, client, pretty, rawStat);
                return 0;
            }
            finally
            {
                interpreter.UOSel.Dispose();
            }
        }

        /// <summary>Runs one script in the client, then reads every variable.</summary>
        private static int Run(uint client, bool pretty, bool rawStat, string runFile)
        {
            string script;
            try
            {
                script = File.ReadAllText(runFile, Encoding.Latin1);
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error.Message);
                return 1;
            }

            Executor executor = new Executor(0);
            try
            {
                if (!Attach(executor.Parser, client))
                {
                    return 1;
                }

                // The worker publishes its first pause after construction; LoadScript only
                // applies then, which is the same handshake the editor does.
                long start = Environment.TickCount64;
                while (!executor.Paused
                    && Environment.TickCount64 - start < 2000
                    && executor.State == Executor.StopState)
                {
                    Thread.Sleep(5);
                }

                executor.LoadScript(script);
                executor.State = Executor.PlayState;

                start = Environment.TickCount64;
                while (executor.State != Executor.StopState
                    && Environment.TickCount64 - start < 30000)
                {
                    Thread.Sleep(20);
                }

                if (executor.State != Executor.StopState)
                {
                    executor.State = Executor.StopState;
                }

                if (!string.IsNullOrEmpty(executor.LastError))
                {
                    Console.Error.WriteLine("script: " + executor.LastError);
                }

                if (!string.IsNullOrEmpty(executor.LastErrorDetail))
                {
                    Console.Error.WriteLine(executor.LastErrorDetail);
                }

                WriteReport(executor.Parser, client, pretty, rawStat);
                return 0;
            }
            finally
            {
                executor.Dispose();
            }
        }

        private static bool Attach(Interpreter interpreter, uint client)
        {
            if (client == 0 || client > interpreter.UOSel.Cnt)
            {
                Console.Error.WriteLine(
                    "No client " + client.ToString(CultureInfo.InvariantCulture)
                    + " (found " + interpreter.UOSel.Cnt.ToString(CultureInfo.InvariantCulture) + ").");
                return false;
            }

            if (!interpreter.UOSel.SelectClient(client))
            {
                Console.Error.WriteLine("Could not attach to client " + client.ToString(CultureInfo.InvariantCulture) + ".");
                return false;
            }

            return true;
        }

        private static void WriteReport(Interpreter interpreter, uint client, bool pretty, bool rawStat)
        {
            Dictionary<string, string> values = ParseDump(interpreter.GetVarDump());

            Dictionary<string, object> report = new Dictionary<string, object>
            {
                { "client", client },
                { "version", interpreter.UOSel.Ver },
                { "title", interpreter.UOSel.GetTitle(client) },
                { "vars", values },
            };

            if (rawStat)
            {
                report["rawstat"] = RawStat(interpreter);
            }

            Console.OutputEncoding = Encoding.UTF8;
            Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions
            {
                WriteIndented = pretty,
            }));
        }

        /// <summary>
        /// The character object and the words around the status block, for diagnosing a
        /// layout that no table row describes. Offsets are relative to
        /// <c>B_STATNAME</c>, which is what every stat accessor adds.
        /// </summary>
        private static Dictionary<string, object> RawStat(Interpreter interpreter)
        {
            Dictionary<string, object> report = new Dictionary<string, object>();

            memory = new EasyUO.Engine.Client.ClientMemory(interpreter.UOSel);

            uint character = ReadDword(interpreter.UOSel.CstDb.CHARPTR);
            report["character"] = "0x" + character.ToString("X8");

            uint stat = ReadDword(unchecked(character + interpreter.UOSel.CstDb.BITEMID + 0x10));
            report["stat"] = "0x" + stat.ToString("X8");
            report["BSTATNAME"] = "0x" + interpreter.UOSel.CstDb.BSTATNAME.ToString("X");
            report["BSTATWEIGHT"] = "0x" + interpreter.UOSel.CstDb.BSTATWEIGHT.ToString("X");
            report["BSTATAR"] = "0x" + interpreter.UOSel.CstDb.BSTATAR.ToString("X");
            report["BSTATML"] = "0x" + interpreter.UOSel.CstDb.BSTATML.ToString("X");
            report["BSTAT1"] = "0x" + interpreter.UOSel.CstDb.BSTAT1.ToString("X");
            report["BTITHE"] = "0x" + interpreter.UOSel.CstDb.BTITHE.ToString("X");
            report["BLANG"] = "0x" + interpreter.UOSel.CstDb.BLANG.ToString("X");
            report["CLHANDID"] = "0x" + interpreter.UOSel.CstDb.LHANDID.ToString("X");
            report["FEXTSTAT"] = interpreter.UOSel.CstDb.FEXTSTAT;
            report["EMACROADDR"] = "0x" + interpreter.UOSel.CstDb.EMACROADDR.ToString("X8");
            report["EMACROTAB"] = "0x" + interpreter.UOSel.CstDb.EMACROTAB.ToString("X8");
            report["FMACROMAP"] = interpreter.UOSel.CstDb.FMACROMAP;
            report["macrobytes"] = Encoding.Latin1.GetString(
                ReadBytes(interpreter.UOSel.CstDb.EMACROADDR, 32));
            report["E_PATHFINDADDR"] = "0x" + interpreter.UOSel.CstDb.EPATHFINDADDR.ToString("X8");
            report["ESYSMSGADDR"] = "0x" + interpreter.UOSel.CstDb.ESYSMSGADDR.ToString("X8");

            Dictionary<string, int> words = new Dictionary<string, int>();
            for (int offset = -0x20; offset <= 0xA0; offset += 2)
            {
                uint address = unchecked(stat + interpreter.UOSel.CstDb.BSTATNAME + (uint)offset);
                words["+0x" + offset.ToString("X")] = unchecked((short)ReadWord(address));
            }

            report["words"] = words;

            Dictionary<string, int> characterBytes = new Dictionary<string, int>();
            for (int offset = 0; offset <= 0x80; offset++)
            {
                characterBytes["+0x" + offset.ToString("X")] =
                    unchecked((sbyte)ReadByte(unchecked(character + (uint)offset)));
            }

            report["characterbytes"] = characterBytes;

            uint charDir = interpreter.UOSel.CstDb.CHARDIR;
            report["CHARDIR"] = "0x" + charDir.ToString("X8");
            report["chardirvalue"] = unchecked((sbyte)ReadByte(charDir));

            Dictionary<string, object> next = new Dictionary<string, object>();
            uint nextCPos = interpreter.UOSel.CstDb.NEXTCPOS;
            next["address"] = "0x" + nextCPos.ToString("X8");
            Dictionary<string, uint> dwords = new Dictionary<string, uint>();
            for (int offset = -0x20; offset <= 0x200; offset += 4)
            {
                dwords["+0x" + offset.ToString("X")] = ReadDword(unchecked(nextCPos + (uint)offset));
            }

            next["dwords"] = dwords;
            report["nextcpos"] = next;

            Dictionary<string, object> journal = new Dictionary<string, object>();
            uint journalPtr = interpreter.UOSel.CstDb.JOURNALPTR;
            journal["pointer"] = "0x" + journalPtr.ToString("X8");
            journal["FJOURNALDIRECT"] = interpreter.UOSel.CstDb.FJOURNALDIRECT;
            journal["BJCOL"] = "0x" + interpreter.UOSel.CstDb.BJCOL.ToString("X");
            journal["BJKIND"] = "0x" + interpreter.UOSel.CstDb.BJKIND.ToString("X");
            journal["BJNEXTPTR"] = "0x" + interpreter.UOSel.CstDb.BJNEXTPTR.ToString("X");

            List<string> chain = new List<string>();
            uint node = ReadDword(journalPtr);
            for (int i = 0; i < 6 && node != 0; i++)
            {
                Dictionary<string, object> entry = new Dictionary<string, object>();
                entry["node"] = "0x" + node.ToString("X8");
                entry["text"] = "0x" + ReadDword(node).ToString("X8");
                entry["colour"] = "0x" + ReadDword(unchecked(node + 4)).ToString("X8");
                entry["kind"] = ReadDword(unchecked(node + 8));
                entry["next"] = "0x" + ReadDword(unchecked(node + 28)).ToString("X8");
                Dictionary<string, int> bytes = new Dictionary<string, int>();
                for (int offset = 0; offset < 32; offset++)
                {
                    bytes["+0x" + offset.ToString("X")] =
                        unchecked((sbyte)ReadByte(unchecked(node + (uint)offset)));
                }

                entry["bytes"] = bytes;

                if (i == 0)
                {
                    Dictionary<string, uint> tail = new Dictionary<string, uint>();
                    for (int offset = 0x7C0; offset <= 0x840; offset += 4)
                    {
                        tail["+0x" + offset.ToString("X")] = ReadDword(unchecked(node + (uint)offset));
                    }

                    entry["tail"] = tail;
                }

                chain.Add(JsonSerializer.Serialize(entry));
                node = ReadDword(unchecked(node + 28));
            }

            journal["chain"] = chain;

            List<string> direct = new List<string>();
            uint directNode = ReadDword(journalPtr);
            for (int i = 0; i < 8 && directNode != 0; i++)
            {
                Dictionary<string, object> entry = new Dictionary<string, object>();
                entry["node"] = "0x" + directNode.ToString("X8");
                entry["text32"] = Encoding.Latin1.GetString(ReadBytes(directNode, 32));
                entry["length"] = ReadDword(unchecked(directNode + 0x804));
                entry["field808"] = ReadDword(unchecked(directNode + 0x808));
                entry["kind80C"] = ReadDword(unchecked(directNode + 0x80C));
                entry["next818"] = "0x" + ReadDword(unchecked(directNode + 0x818)).ToString("X8");

                Dictionary<string, uint> tail = new Dictionary<string, uint>();
                for (int offset = 0x800; offset <= 0x81C; offset += 4)
                {
                    tail["+0x" + offset.ToString("X")] = ReadDword(unchecked(directNode + (uint)offset));
                }

                entry["tail"] = tail;
                direct.Add(JsonSerializer.Serialize(entry));
                directNode = ReadDword(unchecked(directNode + 0x818));
            }

            journal["direct"] = direct;
            report["journal"] = journal;

            Dictionary<string, object> system = new Dictionary<string, object>();
            uint sysMsg = interpreter.UOSel.CstDb.SYSMSG;
            system["pointer"] = "0x" + sysMsg.ToString("X8");
            system["object"] = "0x" + ReadDword(sysMsg).ToString("X8");
            system["FSYSMSGDIRECT"] = interpreter.UOSel.CstDb.FSYSMSGDIRECT;
            system["BSYSMSGSTR"] = "0x" + interpreter.UOSel.CstDb.BSYSMSGSTR.ToString("X");
            uint sysObj = ReadDword(sysMsg);
            if (sysObj != 0)
            {
                Dictionary<string, object> fields = new Dictionary<string, object>();
                for (int offset = 0; offset <= 0x20; offset += 4)
                {
                    fields["+0x" + offset.ToString("X")] = "0x" + ReadDword(unchecked(sysObj + (uint)offset)).ToString("X8");
                }

                system["fields"] = fields;
                system["bytes"] = Encoding.Latin1.GetString(ReadBytes(sysObj, 64));
            }

            report["sysmsg"] = system;

            Dictionary<string, object> items = new Dictionary<string, object>();
            uint charPtr = interpreter.UOSel.CstDb.CHARPTR;
            uint itemIdOffset = interpreter.UOSel.CstDb.BITEMID;
            uint itemTypeOffset = interpreter.UOSel.CstDb.BITEMTYPE;
            uint itemStackOffset = interpreter.UOSel.CstDb.BITEMSTACK;
            uint posOffset = interpreter.UOSel.CstDb.BPOS;
            items["CHARPTR"] = "0x" + charPtr.ToString("X8");
            items["BITEMID"] = "0x" + itemIdOffset.ToString("X");
            items["BITEMTYPE"] = "0x" + itemTypeOffset.ToString("X");
            items["BITEMSTACK"] = "0x" + itemStackOffset.ToString("X");
            items["BPOS"] = "0x" + posOffset.ToString("X");
            items["BGUMPPTR"] = "0x" + interpreter.UOSel.CstDb.BGUMPPTR.ToString("X");
            items["BCHARSTATUS"] = "0x" + interpreter.UOSel.CstDb.BCHARSTATUS.ToString("X");
            items["BFINDREP"] = "0x" + interpreter.UOSel.CstDb.BFINDREP.ToString("X");
            items["B_CONTITEM"] = "0x" + interpreter.UOSel.CstDb.BCONTITEM.ToString("X");
            items["B_CONTNEXT"] = "0x" + interpreter.UOSel.CstDb.BCONTNEXT.ToString("X");
            items["B_CONTX"] = "0x" + interpreter.UOSel.CstDb.BCONTX.ToString("X");
            items["B_CONTSIZEX"] = "0x" + interpreter.UOSel.CstDb.BCONTSIZEX.ToString("X");
            List<string> objects = new List<string>();
            uint objectNode = ReadDword(charPtr);
            for (int i = 0; i < 80 && objectNode != 0; i++)
            {
                Dictionary<string, object> obj = new Dictionary<string, object>();
                obj["node"] = "0x" + objectNode.ToString("X8");
                obj["id"] = "0x" + ReadDword(unchecked(objectNode + itemIdOffset)).ToString("X8");
                obj["type"] = "0x" + ReadWord(unchecked(objectNode + itemTypeOffset)).ToString("X");
                obj["kind"] = unchecked((sbyte)ReadByte(unchecked(objectNode + posOffset - 4)));
                obj["x"] = unchecked((short)ReadWord(unchecked(objectNode + posOffset)));
                obj["y"] = unchecked((short)ReadWord(unchecked(objectNode + posOffset + 2)));
                obj["z"] = unchecked((short)ReadWord(unchecked(objectNode + posOffset + 4)));
                obj["stack"] = "0x" + ReadWord(unchecked(objectNode + itemStackOffset)).ToString("X");
                obj["next"] = "0x" + ReadDword(unchecked(objectNode + itemIdOffset + 0x0C)).ToString("X8");
                obj["contptr"] = "0x" + ReadDword(unchecked(objectNode + itemIdOffset + 0x04)).ToString("X8");
                obj["gump"] = "0x" + ReadDword(unchecked(objectNode + itemIdOffset + interpreter.UOSel.CstDb.BGUMPPTR)).ToString("X8");
                obj["layer"] = unchecked((sbyte)ReadByte(unchecked(objectNode + itemIdOffset + interpreter.UOSel.CstDb.BCHARSTATUS + 1)));
                objects.Add(JsonSerializer.Serialize(obj));
                objectNode = ReadDword(unchecked(objectNode + itemIdOffset + 0x0C));
            }

            items["chain"] = objects;

            uint backpack = 0;
            uint walkNode = ReadDword(charPtr);
            while (walkNode != 0)
            {
                if (ReadDword(unchecked(walkNode + itemIdOffset)) == 0x42292AC0)
                {
                    backpack = walkNode;
                    break;
                }

                walkNode = ReadDword(unchecked(walkNode + itemIdOffset + 0x0C));
            }

            if (backpack != 0)
            {
                items["backpack"] = "0x" + backpack.ToString("X8");
                items["backpackgump"] = "0x" + ReadDword(unchecked(backpack + itemIdOffset + interpreter.UOSel.CstDb.BGUMPPTR)).ToString("X8");
                uint gump = ReadDword(unchecked(backpack + itemIdOffset + interpreter.UOSel.CstDb.BGUMPPTR));
                if (gump != 0)
                {
                    List<string> cont = new List<string>();
                    uint contNode = ReadDword(unchecked(gump + interpreter.UOSel.CstDb.BCONTITEM));
                    for (int i = 0; i < 20 && contNode != 0; i++)
                    {
                        cont.Add(
                            "0x" + contNode.ToString("X8") + " id=0x"
                            + ReadDword(unchecked(contNode + itemIdOffset)).ToString("X8") + " next=0x"
                            + ReadDword(unchecked(contNode + interpreter.UOSel.CstDb.BCONTNEXT)).ToString("X8"));
                        contNode = ReadDword(unchecked(contNode + interpreter.UOSel.CstDb.BCONTNEXT));
                    }

                    items["contlist"] = cont;
                }
            }

            report["items"] = items;
            return report;
        }

        private static EasyUO.Engine.Client.ClientMemory memory;
        private static readonly byte[] readBuffer = new byte[8];

        private static uint ReadDword(uint address)
        {
            return unchecked((uint)Read(address, 4));
        }

        private static ushort ReadWord(uint address)
        {
            return (ushort)Read(address, 2);
        }

        private static byte ReadByte(uint address)
        {
            return (byte)Read(address, 1);
        }

        private static byte[] ReadBytes(uint address, int count)
        {
            byte[] bytes = new byte[count];
            memory.RWV(false, address, bytes, 0, count);
            return bytes;
        }

        private static ulong Read(uint address, int count)
        {
            memory.RWV(false, address, readBuffer, 0, count);

            ulong value = 0;
            for (int i = 0; i < count; i++)
            {
                value |= (ulong)readBuffer[i] << (8 * i);
            }

            return value;
        }

        /// <summary>
        /// Turns <c>#NAME: value</c> lines back into a map. The dump is one line per
        /// variable and a value may itself contain spaces, so only the first
        /// <c>": "</c> separates the two.
        /// </summary>
        private static Dictionary<string, string> ParseDump(string dump)
        {
            Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (string line in dump.Split(new[] { "\r\n" }, StringSplitOptions.None))
            {
                int colon = line.IndexOf(": ", StringComparison.Ordinal);
                if (!line.StartsWith("#", StringComparison.Ordinal) || colon < 0)
                {
                    continue;
                }

                values[line.Substring(1, colon - 1)] = line.Substring(colon + 2);
            }

            return values;
        }
    }
}
