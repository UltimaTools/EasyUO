// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace EasyUO.CstDbGen
{
    /// <summary>One <c>(Expr: field; Val: value)</c> row.</summary>
    internal sealed class ConstantRow
    {
        public ConstantRow(string field, uint value)
        {
            Field = field;
            Value = value;
        }

        public string Field { get; }

        public uint Value { get; }
    }

    /// <summary>One <c>(NormVer: '...'; List: @SysVarMSn)</c> row of the milestone directory.</summary>
    internal sealed class MilestoneRow
    {
        public MilestoneRow(string normVersion, string values)
        {
            NormVersion = normVersion;
            Values = values;
        }

        public string NormVersion { get; }

        /// <summary>Name of the delta table this milestone applies.</summary>
        public string Values { get; }
    }

    /// <summary>One <c>(Cli: '...'; Milestone: n)</c> row of the known-version index.</summary>
    internal sealed class VersionRow
    {
        public VersionRow(string cli, int milestone)
        {
            Cli = cli;
            Milestone = milestone;
        }

        public string Cli { get; }

        public int Milestone { get; }
    }

    /// <summary>One signature-scan row. <see cref="Mode"/> keeps the source's own numbering.</summary>
    internal sealed class ScanRow
    {
        public ScanRow(byte joker, int addOffset1, int mode, int addOffset2, string field, string pattern)
        {
            Joker = joker;
            AddOffset1 = addOffset1;
            Mode = mode;
            AddOffset2 = addOffset2;
            Field = field;
            Pattern = pattern;
        }

        public byte Joker { get; }

        public int AddOffset1 { get; }

        public int Mode { get; }

        public int AddOffset2 { get; }

        public string Field { get; }

        /// <summary>Hex-encoded signature, exactly as the source spells it.</summary>
        public string Pattern { get; }
    }

    /// <summary>One <c>(Stamp: $...; Layout: @...; Addrs: @...)</c> row.</summary>
    internal sealed class ModernBuildRow
    {
        public ModernBuildRow(uint stamp, string layout, string addrs)
        {
            Stamp = stamp;
            Layout = layout;
            Addrs = addrs;
        }

        public uint Stamp { get; }

        public string Layout { get; }

        public string Addrs { get; }
    }

    /// <summary>One constant-name member, with the comment the source attached to it.</summary>
    internal sealed class ConstantNameRow
    {
        public ConstantNameRow(string name, IReadOnlyList<string> comment)
        {
            Name = name;
            Comment = comment;
        }

        public string Name { get; }

        public IReadOnlyList<string> Comment { get; }
    }

    /// <summary>
    /// The client data tables read out of <c>uo/uoclidata.pas</c>.
    ///
    /// Every array the unit keeps as data appears here once, under the Pascal name, and every
    /// table is checked against its own declared bounds -- a row the reader failed to see shows
    /// up as a count mismatch instead of a quietly shorter table.
    /// </summary>
    internal sealed class CstDbModel
    {
        public const string ConstantNameType = "TConstantNames";
        public const string ValueRecord = "TSysVarList";

        private CstDbModel()
        {
            ConstantNames = new List<ConstantNameRow>();
            MilestoneValues = new List<NumberedTable>();
            Milestones = new List<MilestoneRow>();
            VersionIndex = new List<VersionRow>();
            ScannerPre6062 = new List<ScanRow>();
            ScannerPost6062 = new List<ScanRow>();
            ScannerModern = new List<ScanRow>();
            ModernBuilds = new List<ModernBuildRow>();
        }

        public List<ConstantNameRow> ConstantNames { get; }

        /// <summary>The <c>SysVarMSn</c> delta tables, in source order.</summary>
        public List<NumberedTable> MilestoneValues { get; }

        public List<MilestoneRow> Milestones { get; }

        public List<VersionRow> VersionIndex { get; }

        public List<ScanRow> ScannerPre6062 { get; }

        public List<ScanRow> ScannerPost6062 { get; }

        public List<ScanRow> ScannerModern { get; }

        public NumberedTable ModernLayout { get; private set; }

        public NumberedTable ModernAddrs { get; private set; }

        public NumberedTable ModernAddrsAlt { get; private set; }

        public List<ModernBuildRow> ModernBuilds { get; }

        public string Threshold6062 { get; private set; }

        public static CstDbModel Load(string unitText)
        {
            CstDbModel model = new CstDbModel();

            model.ReadConstantNames(unitText);
            model.ReadMilestoneValues(unitText);
            model.ReadMilestones(unitText);
            model.ReadVersionIndex(unitText);
            model.ReadScannerTables(unitText);
            model.ReadModernTables(unitText);
            model.ReadThreshold(unitText);

            return model;
        }

        private void ReadConstantNames(string unitText)
        {
            string body = PascalUnit.TypeBody(unitText, ConstantNameType);
            List<string> pending = new List<string>();

            foreach (string rawLine in body.Split('\n'))
            {
                string line = rawLine.Trim();
                if (line.Length == 0)
                {
                    continue;
                }

                if (line.StartsWith("//", StringComparison.Ordinal))
                {
                    pending.Add(Comment(line));
                    continue;
                }

                // A member line may list several names; any trailing comment belongs to the last.
                int commentAt = line.IndexOf("//", StringComparison.Ordinal);
                if (commentAt >= 0)
                {
                    pending.Add(Comment(line.Substring(commentAt)));
                    line = line.Substring(0, commentAt);
                }

                foreach (string token in line.Split(','))
                {
                    string name = token.Trim();
                    if (name.Length == 0)
                    {
                        continue;
                    }

                    ConstantNames.Add(new ConstantNameRow(name, pending));
                    pending = new List<string>();
                }
            }

            if (ConstantNames.Count == 0)
            {
                throw new InvalidDataException(ConstantNameType + ": no members");
            }

            if (ConstantNames[ConstantNames.Count - 1].Name != "LISTEND")
            {
                throw new InvalidDataException(ConstantNameType + ": the last member is not LISTEND");
            }
        }

        /// <summary>Strips the slash run from a comment line, keeping the text after it.</summary>
        private static string Comment(string line)
        {
            string text = line.TrimStart('/');
            return text.StartsWith(" ", StringComparison.Ordinal) ? text.Substring(1) : text;
        }

        private void ReadMilestoneValues(string unitText)
        {
            MilestoneValues.AddRange(PascalUnit.NumberedTables(unitText, "SysVarMS", ValueRecord));
            if (MilestoneValues.Count == 0)
            {
                throw new InvalidDataException("no SysVarMSn milestone tables in the source");
            }
        }

        private void ReadMilestones(string unitText)
        {
            string body = PascalUnit.TableBody(unitText, "Milestones", "TMilestoneEntry", out int declaredHigh);

            MatchCollection rows = Regex.Matches(
                body, @"\(NormVer\s*:\s*'([^']*)'\s*;\s*List\s*:\s*@(\w+)\)");

            foreach (Match row in rows)
            {
                Milestones.Add(new MilestoneRow(row.Groups[1].Value, row.Groups[2].Value));
            }

            Expect("Milestones", declaredHigh, Milestones.Count);
        }

        private void ReadVersionIndex(string unitText)
        {
            string body = PascalUnit.TableBody(unitText, "VersionIndex", "TVersionIndexEntry", out int declaredHigh);

            MatchCollection rows = Regex.Matches(
                body, @"\(Cli\s*:\s*'([^']*)'\s*;\s*Milestone\s*:\s*(-?\d+)\)");

            foreach (Match row in rows)
            {
                VersionIndex.Add(new VersionRow(
                    row.Groups[1].Value,
                    int.Parse(row.Groups[2].Value, CultureInfo.InvariantCulture)));
            }

            Expect("VersionIndex", declaredHigh, VersionIndex.Count);
        }

        private void ReadScannerTables(string unitText)
        {
            ReadScannerTable(unitText, "ScannerTable_Pre6062", ScannerPre6062);
            ReadScannerTable(unitText, "ScannerTable_Post6062", ScannerPost6062);
            ReadScannerTable(unitText, "ScannerTable_Modern", ScannerModern);
        }

        private void ReadScannerTable(string unitText, string name, List<ScanRow> into)
        {
            string body = PascalUnit.TableBody(unitText, name, "TScannerEntry", out int declaredHigh);

            // Rows open with `(Joker:`, so the next row's opening is this one's end. The final
            // row's chunk runs on into the body's trailing text, which carries no fields we read
            // beyond its own Pattern literal.
            MatchCollection rows = Regex.Matches(body, @"\(Joker\s*:([\s\S]*?)(?=\(Joker\s*:|\z)");
            foreach (Match row in rows)
            {
                string text = "(Joker:" + row.Groups[1].Value;

                string field = PascalUnit.RequiredField(text, "Expr", name);
                if (field == "LISTEND")
                {
                    continue;
                }

                into.Add(new ScanRow(
                    (byte)PascalUnit.Cardinal(PascalUnit.RequiredField(text, "Joker", name)),
                    PascalUnit.Integer(PascalUnit.RequiredField(text, "AddOffset1", name)),
                    PascalUnit.Integer(PascalUnit.RequiredField(text, "Mode", name)),
                    PascalUnit.Integer(PascalUnit.RequiredField(text, "AddOffset2", name)),
                    field,
                    PatternOf(text, name)));
            }

            // The Pascal table ends with a LISTEND row that is not carried over.
            Expect(name, declaredHigh, into.Count + 1);
        }

        /// <summary>Concatenates the hex literals of a row's <c>Pattern</c>, rejecting <c>nil</c>.</summary>
        private static string PatternOf(string row, string name)
        {
            // RequiredField stops at the row's closing parenthesis, which is what keeps the
            // comment blocks between rows -- full of quoted words -- out of the pattern.
            string value = PascalUnit.RequiredField(row, "Pattern", name);

            string pattern = PascalUnit.ConcatenatedLiterals(value);
            if (pattern.Length == 0)
            {
                throw new InvalidDataException("table " + name + ": Pattern is empty or nil: " + row.Trim());
            }

            // The scanner decodes these two characters at a time and treats a bad pair as a zero
            // byte, which would turn a typo into a pattern that silently matches the wrong place.
            // Rejecting it here keeps that failure at generation time.
            if (pattern.Length % 2 != 0)
            {
                throw new InvalidDataException("table " + name + ": odd-length hex pattern '" + pattern + "'");
            }

            foreach (char character in pattern)
            {
                if (!Uri.IsHexDigit(character))
                {
                    throw new InvalidDataException("table " + name + ": non-hex pattern character in '" + pattern + "'");
                }
            }

            return pattern;
        }

        private void ReadModernTables(string unitText)
        {
            ModernLayout = ReadValueTable(unitText, "SysVarModernLayout");
            ModernAddrs = ReadValueTable(unitText, "SysVarModernAddrs");
            ModernAddrsAlt = ReadValueTable(unitText, "SysVarModernAddrs_6AD6CEB3");

            string body = PascalUnit.TableBody(unitText, "ModernBuilds", "TModernBuild", out int declaredHigh);
            MatchCollection rows = Regex.Matches(
                body, @"\(Stamp\s*:\s*(\$[0-9A-Fa-f]+)\s*;\s*Layout\s*:\s*@(\w+)\s*;\s*Addrs\s*:\s*@(\w+)\)");

            foreach (Match row in rows)
            {
                ModernBuilds.Add(new ModernBuildRow(
                    PascalUnit.Cardinal(row.Groups[1].Value),
                    row.Groups[2].Value,
                    row.Groups[3].Value));
            }

            Expect("ModernBuilds", declaredHigh, ModernBuilds.Count);

            foreach (ModernBuildRow build in ModernBuilds)
            {
                if (build.Layout != ModernLayout.Name ||
                    (build.Addrs != ModernAddrs.Name && build.Addrs != ModernAddrsAlt.Name))
                {
                    throw new InvalidDataException("ModernBuilds: unexpected table reference in " + build.Stamp.ToString("X8"));
                }
            }
        }

        private NumberedTable ReadValueTable(string unitText, string name)
        {
            string body = PascalUnit.TableBody(unitText, name, ValueRecord, out int declaredHigh);

            MatchCollection rows = Regex.Matches(
                body, @"\(Expr\s*:\s*(\w+)\s*;\s*Val\s*:\s*([^;)]+)\)");

            int values = 0;
            foreach (Match row in rows)
            {
                if (row.Groups[1].Value != "LISTEND")
                {
                    values++;
                }
            }

            // As with the scanner tables, the LISTEND row is the terminator, not data.
            Expect(name, declaredHigh, values + 1);
            return new NumberedTable(name, declaredHigh, body);
        }

        private void ReadThreshold(string unitText)
        {
            Match match = Regex.Match(unitText, @"Threshold_6062\s*=\s*'([^']*)'");
            if (!match.Success)
            {
                throw new InvalidDataException("no Threshold_6062 constant in the source");
            }

            Threshold6062 = match.Groups[1].Value;
        }

        /// <summary>The rows of a value table, dropping the <c>LISTEND</c> terminator.</summary>
        public static List<ConstantRow> Values(NumberedTable table)
        {
            List<ConstantRow> values = new List<ConstantRow>();

            MatchCollection rows = Regex.Matches(
                table.Body, @"\(Expr\s*:\s*(\w+)\s*;\s*Val\s*:\s*([^;)]+)\)");

            foreach (Match row in rows)
            {
                if (row.Groups[1].Value == "LISTEND")
                {
                    continue;
                }

                values.Add(new ConstantRow(row.Groups[1].Value, PascalUnit.Cardinal(row.Groups[2].Value)));
            }

            return values;
        }

        private static void Expect(string name, int declaredHigh, int rows)
        {
            if (rows != declaredHigh + 1)
            {
                throw new InvalidDataException(
                    name + ": declared array[0.." + declaredHigh + "] holds " + (declaredHigh + 1) +
                    " rows, but " + rows + " were read");
            }
        }
    }
}
