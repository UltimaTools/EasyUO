// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace EasyUO.CstDbGen
{
    /// <summary>
    /// Writes the model out as the two C# files the engine compiles: the constant enumeration and
    /// the tables.
    ///
    /// Formatting goals, in order: one row per line (so a diff against the Pascal is line-shaped),
    /// the Pascal's own identifiers and hex spelling untouched, and no logic whatsoever -- the
    /// generated files hold data only, which is what keeps "regenerate" a safe answer to any data
    /// question.
    /// </summary>
    internal sealed class Emitter
    {
        private const string Namespace = "EasyUO.Engine.ClientData";

        private readonly CstDbModel model;
        private readonly string sourceName;
        private readonly string sourceHash;

        public Emitter(CstDbModel model, string sourceName, string sourceHash)
        {
            this.model = model;
            this.sourceName = sourceName;
            this.sourceHash = sourceHash;
        }

        public void Write(string directory)
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "ClientConstant.g.cs"), ConstantNames(), Encoding.UTF8);
            File.WriteAllText(Path.Combine(directory, "CstDbTables.g.cs"), Tables(), Encoding.UTF8);
        }

        private string ConstantNames()
        {
            SourceWriter output = new SourceWriter(sourceName, sourceHash);

            output.Line("namespace " + Namespace);
            output.Line("{");
            output.Line("    /// <summary>");
            output.Line("    /// The constants the client data table resolves: one <c>Values</c> slot each, in the");
            output.Line("    /// order the original enumerated them. The names are the original identifiers verbatim");
            output.Line("    /// so a data row can be traced back to <c>uo/uoclidata.pas</c> by eye. Code uses the");
            output.Line("    /// accessors on <see cref=\"CstDb\"/>; nothing else refers to this type.");
            output.Line("    /// </summary>");
            output.Line("    internal enum ClientConstant");
            output.Line("    {");

            foreach (ConstantNameRow constant in model.ConstantNames)
            {
                if (constant.Comment.Count > 0)
                {
                    output.Line("");
                    foreach (string line in constant.Comment)
                    {
                        output.Line(line.Length == 0 ? "        //" : "        // " + line);
                    }
                }

                output.Line("        " + constant.Name + ",");
            }

            output.Line("    }");
            output.Line("}");

            return output.ToString();
        }

        private string Tables()
        {
            SourceWriter output = new SourceWriter(sourceName, sourceHash);

            output.Line("using System;");
            output.Line("");
            output.Line("namespace " + Namespace);
            output.Line("{");
            output.Line("    internal static partial class CstDbTables");
            output.Line("    {");
            output.Line("        /// <summary>At or above this version the post-6062 scan set applies.</summary>");
            output.Line("        internal const string Threshold6062 = \"" + model.Threshold6062 + "\";");

            foreach (NumberedTable table in model.MilestoneValues)
            {
                output.Line("");
                output.Line("        /// <summary>Milestone delta: the fields that changed at <c>" + table.Name + "</c>.</summary>");
                EmitValues(output, table.Name, CstDbModel.Values(table));
            }

            output.Line("");
            output.Line("        /// <summary>");
            output.Line("        /// The milestones, newest first. A version resolves by applying every delta from the");
            output.Line("        /// oldest one up to and including its own, so a later value wins over an earlier one.");
            output.Line("        /// </summary>");
            output.Line("        internal static readonly MilestoneTable[] Milestones =");
            output.Line("        {");
            foreach (MilestoneRow milestone in model.Milestones)
            {
                output.Line("            new MilestoneTable(\"" + milestone.NormVersion + "\", " + milestone.Values + "),");
            }

            output.Line("        };");

            output.Line("");
            output.Line("        /// <summary>");
            output.Line("        /// Every client version string the table knows, each pointing at the milestone it");
            output.Line("        /// resolves through. Newest first, in the original's own curated order.");
            output.Line("        /// </summary>");
            output.Line("        internal static readonly VersionEntry[] VersionIndex =");
            output.Line("        {");
            foreach (VersionRow version in model.VersionIndex)
            {
                output.Line("            new VersionEntry(\"" + version.Cli + "\", " + version.Milestone + "),");
            }

            output.Line("        };");

            EmitScannerTable(output, "ScannerTable_Pre6062", "Clients older than Threshold6062. Empty in the original:", model.ScannerPre6062, true);
            EmitScannerTable(output, "ScannerTable_Post6062", "Clients at or newer than Threshold6062.", model.ScannerPost6062, false);
            EmitScannerTable(output, "ScannerTable_Modern", "Relocatable builds, scanned in their own code section.", model.ScannerModern, false);

            output.Line("");
            output.Line("        /// <summary>The object layout every relocatable build is assumed to keep.</summary>");
            EmitValues(output, "SysVarModernLayout", CstDbModel.Values(model.ModernLayout));

            output.Line("");
            output.Line("        /// <summary>Link-time addresses for the beta stamped 6AC94360.</summary>");
            EmitValues(output, "SysVarModernAddrs", CstDbModel.Values(model.ModernAddrs));

            output.Line("");
            output.Line("        /// <summary>Overrides for the beta stamped 6AD6CEB3.</summary>");
            EmitValues(output, "SysVarModernAddrs_6AD6CEB3", CstDbModel.Values(model.ModernAddrsAlt));

            output.Line("");
            output.Line("        /// <summary>");
            output.Line("        /// Exact builds of the relocatable lineage, keyed by PE time/date stamp. The layout");
            output.Line("        /// applies to any of them; the addresses only to the build they were read from.");
            output.Line("        /// </summary>");
            output.Line("        internal static readonly ModernBuild[] ModernBuilds =");
            output.Line("        {");
            foreach (ModernBuildRow build in model.ModernBuilds)
            {
                output.Line("            new ModernBuild(" + Hex(build.Stamp) + ", " + build.Layout + ", " + build.Addrs + "),");
            }

            output.Line("        };");

            output.Line("    }");
            output.Line("}");

            return output.ToString();
        }

        private static void EmitValues(SourceWriter output, string name, List<ConstantRow> values)
        {
            output.Line("        internal static readonly ConstantValue[] " + name + " =");
            output.Line("        {");
            foreach (ConstantRow value in values)
            {
                output.Line("            new ConstantValue(ClientConstant." + value.Field + ", " + Hex(value.Value) + "),");
            }

            output.Line("        };");
        }

        private static void EmitScannerTable(
            SourceWriter output, string name, string summary, List<ScanRow> entries, bool empty)
        {
            output.Line("");
            output.Line("        /// <summary>" + summary + "</summary>");
            if (empty)
            {
                output.Line("        internal static readonly ScanEntry[] " + name + " = new ScanEntry[0];");
                return;
            }

            output.Line("        internal static readonly ScanEntry[] " + name + " =");
            output.Line("        {");
            foreach (ScanRow entry in entries)
            {
                output.Line("            new ScanEntry(" +
                    Hex(entry.Joker) + ", " +
                    entry.AddOffset1.ToString(CultureInfo.InvariantCulture) + ", " +
                    ModeName(entry.Mode) + ", " +
                    entry.AddOffset2.ToString(CultureInfo.InvariantCulture) + ", " +
                    "ClientConstant." + entry.Field + ", " +
                    "\"" + entry.Pattern + "\"),");
            }

            output.Line("        };");
        }

        private static string ModeName(int mode)
        {
            switch (mode)
            {
                case 1: return "ScanMode.Direct";
                case 2: return "ScanMode.RelativeDisplacement";
                case 3: return "ScanMode.Dereference";
                case 4: return "ScanMode.Distance";
                default: throw new InvalidDataException("unknown scanner mode " + mode);
            }
        }

        private static string Hex(uint value)
        {
            return "0x" + value.ToString("X8", CultureInfo.InvariantCulture) + "u";
        }

        private static string Hex(byte value)
        {
            return "0x" + value.ToString("X2", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// An indented line writer that opens every file with the same provenance header: which source
    /// it came from, its content hash, and the command that regenerates it.
    /// </summary>
    internal sealed class SourceWriter
    {
        private readonly StringBuilder text = new StringBuilder();
        private readonly string sourceName;
        private readonly string sourceHash;

        public SourceWriter(string sourceName, string sourceHash)
        {
            this.sourceName = sourceName;
            this.sourceHash = sourceHash;
        }

        public void Line(string line)
        {
            text.Append(line);
            text.Append('\n');
        }

        public override string ToString()
        {
            StringBuilder header = new StringBuilder();
            header.Append("// Copyright (c) 2026 credzba.\n");
            header.Append("// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.\n");
            header.Append("// <auto-generated>\n");
            header.Append("//     Generated by tools/EasyUO.CstDbGen from " + sourceName + ".\n");
            header.Append("//     Source SHA-256: " + sourceHash + "\n");
            header.Append("//     Regenerate: dotnet run --project tools/EasyUO.CstDbGen -- <path to " + sourceName + ">\n");
            header.Append("//     Edits are lost; fix the source or the generator instead.\n");
            header.Append("// </auto-generated>\n");
            header.Append('\n');
            header.Append(text);

            return header.ToString();
        }

        public static string Hash(byte[] bytes)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] digest = sha.ComputeHash(bytes);
                StringBuilder hex = new StringBuilder(digest.Length * 2);
                foreach (byte value in digest)
                {
                    hex.Append(value.ToString("x2", CultureInfo.InvariantCulture));
                }

                return hex.ToString();
            }
        }
    }
}
