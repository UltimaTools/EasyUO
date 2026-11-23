// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;

namespace EasyUO.TestSupport
{
    /// <summary>
    /// One row of tests/fixtures/uoclidata_golden.json: a client version and the 49..79
    /// constant values the original Delphi 7 build resolved for it.
    /// </summary>
    public sealed class CstDbGoldenVersion
    {
        public CstDbGoldenVersion(string cli, IReadOnlyDictionary<string, uint> fields)
        {
            Cli = cli;
            Fields = fields;
        }

        /// <summary>For example "7.0.47.0".</summary>
        public string Cli { get; }

        /// <summary>Identifier as it appears in the original source's data tables, e.g. "C_BLOCKINFO".</summary>
        public IReadOnlyDictionary<string, uint> Fields { get; }
    }

    /// <summary>
    /// Reader for tests/fixtures/uoclidata_golden.json.
    ///
    /// The fixture was extracted from the ORIGINAL Delphi 7 uoclidata.pas data tables by
    /// the Pascal repository's tests/tools/VerifyCstDbData.ps1, so it is independent of
    /// anything written in this rewrite. That makes it the reference the ported client
    /// data table must reproduce value for value -- see the notes in the fixture test.
    /// </summary>
    public static class CstDbGolden
    {
        public const string FileName = "uoclidata_golden.json";

        /// <summary>Number of client versions in the fixture.</summary>
        public const int VersionCount = 220;

        /// <summary>Distinct field identifiers across every version.</summary>
        public const int FieldCount = 81;

        public static IReadOnlyList<CstDbGoldenVersion> Load()
        {
            return Load(RepoPaths.ExistingFixture(FileName));
        }

        public static IReadOnlyList<CstDbGoldenVersion> Load(string path)
        {
            using (FileStream stream = File.OpenRead(path))
            using (JsonDocument document = JsonDocument.Parse(stream))
            {
                JsonElement root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Array)
                {
                    throw new InvalidDataException(path + ": expected a JSON array of client versions.");
                }

                List<CstDbGoldenVersion> versions = new List<CstDbGoldenVersion>(root.GetArrayLength());
                foreach (JsonElement entry in root.EnumerateArray())
                {
                    versions.Add(ReadVersion(path, entry));
                }

                return versions;
            }
        }

        /// <summary>
        /// Parses one of the fixture's hexadecimal values: eight hex digits holding a
        /// 32-bit address, offset or flag word.
        /// </summary>
        public static uint ParseValue(string hex, string context)
        {
            if (hex == null || hex.Length == 0)
            {
                throw new InvalidDataException(context + ": empty constant value.");
            }

            if (!uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint value))
            {
                throw new InvalidDataException(context + ": '" + hex + "' is not a 32-bit hexadecimal value.");
            }

            return value;
        }

        private static CstDbGoldenVersion ReadVersion(string path, JsonElement entry)
        {
            JsonElement cliElement;
            JsonElement fieldsElement;
            if (!entry.TryGetProperty("Cli", out cliElement) ||
                !entry.TryGetProperty("Fields", out fieldsElement))
            {
                throw new InvalidDataException(path + ": a version entry is missing Cli or Fields.");
            }

            string cli = cliElement.GetString();
            if (string.IsNullOrEmpty(cli))
            {
                throw new InvalidDataException(path + ": a version entry has an empty Cli.");
            }

            Dictionary<string, uint> fields = new Dictionary<string, uint>(
                fieldsElement.GetPropertyCount(), StringComparer.Ordinal);

            foreach (JsonProperty field in fieldsElement.EnumerateObject())
            {
                fields[field.Name] = ParseValue(field.Value.GetString(), path + " (" + cli + "): " + field.Name);
            }

            return new CstDbGoldenVersion(cli, fields);
        }
    }
}
