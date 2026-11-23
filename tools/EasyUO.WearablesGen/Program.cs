// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace EasyUO.WearablesGen
{
    /// <summary>
    /// Generates <c>src/EasyUO.Engine/Generated/Wearables.g.cs</c> from the Pascal
    /// <c>uo/wearables.pas</c>.
    ///
    /// The table is 771 item types in one flat array, and its meaning is positional: every zero is
    /// a layer delimiter, and an item's layer is the number of delimiters before it. A single
    /// missed or mistyped number shifts every later item to the wrong equipment layer, which is
    /// the kind of failure that drags a held weapon onto the wrong slot and is nearly impossible
    /// to see in a diff. So it is read out of the Pascal rather than typed again.
    ///
    /// Usage:
    ///   dotnet run --project tools/EasyUO.WearablesGen -- \
    ///       ../../EasyUOReforged/uo/wearables.pas [output directory]
    ///
    /// The output directory defaults to the engine's generated folder relative to the repository
    /// root. The Pascal repository is a sibling checkout; it is a build-time input only, and the
    /// generated file is committed so the C# tree builds without it.
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            if (args.Length < 1 || args.Length > 2)
            {
                Console.Error.WriteLine(
                    "usage: EasyUO.WearablesGen <path to uo/wearables.pas> [output directory]");
                return 2;
            }

            try
            {
                string sourcePath = Path.GetFullPath(args[0]);
                string outputDirectory = args.Length == 2
                    ? Path.GetFullPath(args[1])
                    : DefaultOutputDirectory();

                byte[] sourceBytes = File.ReadAllBytes(sourcePath);
                ushort[] values = ReadTable(Encoding.Latin1.GetString(sourceBytes));

                Directory.CreateDirectory(outputDirectory);
                File.WriteAllText(
                    Path.Combine(outputDirectory, "Wearables.g.cs"),
                    Emit(values, "uo/wearables.pas", Hash(sourceBytes)),
                    new UTF8Encoding(false));

                Console.WriteLine(
                    values.Length + " item types -> " + outputDirectory);
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("EasyUO.WearablesGen: " + error.Message);
                return 1;
            }
        }

        /// <summary>
        /// The values of <c>Wearables : array[0..n] of Word = (...)</c>, with the line comments
        /// around them ignored, and the count checked against the declared bounds so a source
        /// change fails the generation instead of quietly producing a short table.
        /// </summary>
        private static ushort[] ReadTable(string unitText)
        {
            const string marker = "Wearables : array[";
            int start = unitText.IndexOf(marker, StringComparison.Ordinal);
            if (start < 0)
            {
                throw new InvalidDataException("no 'Wearables : array[' declaration found");
            }

            int boundsStart = start + marker.Length;
            int boundsEnd = unitText.IndexOf(']', boundsStart);
            string bounds = unitText.Substring(boundsStart, boundsEnd - boundsStart);
            string[] limits = bounds.Split(new[] { ".." }, StringSplitOptions.None);
            if (limits.Length != 2 || !int.TryParse(limits[1], NumberStyles.Integer,
                CultureInfo.InvariantCulture, out int declaredLast))
            {
                throw new InvalidDataException("unreadable array bounds '" + bounds + "'");
            }

            int open = unitText.IndexOf('(', boundsEnd);
            int close = unitText.IndexOf(");", open, StringComparison.Ordinal);
            if (open < 0 || close < 0)
            {
                throw new InvalidDataException("the Wearables array does not end with ');'");
            }

            string body = StripLineComments(unitText.Substring(open + 1, close - open - 1));
            string[] entries = body.Split(',');
            ushort[] values = new ushort[entries.Length];

            for (int i = 0; i < entries.Length; i++)
            {
                string entry = entries[i].Trim();
                if (!ushort.TryParse(entry, NumberStyles.Integer, CultureInfo.InvariantCulture,
                    out values[i]))
                {
                    throw new InvalidDataException(
                        "entry " + i + " is not a word: '" + entry + "'");
                }
            }

            if (values.Length != declaredLast + 1)
            {
                throw new InvalidDataException(
                    "declared array[0.." + declaredLast + "] but read " + values.Length + " values");
            }

            return values;
        }

        private static string StripLineComments(string text)
        {
            StringBuilder result = new StringBuilder(text.Length);
            int position = 0;

            while (position < text.Length)
            {
                int comment = text.IndexOf("//", position, StringComparison.Ordinal);
                if (comment < 0)
                {
                    result.Append(text, position, text.Length - position);
                    break;
                }

                int lineEnd = text.IndexOf('\n', comment);
                if (lineEnd < 0)
                {
                    result.Append(text, position, comment - position);
                    break;
                }

                result.Append(text, position, comment - position);
                position = lineEnd;
            }

            return result.ToString();
        }

        private static string Emit(ushort[] values, string sourceName, string sourceHash)
        {
            StringBuilder output = new StringBuilder(values.Length * 8 + 1024);

            output.Append("// Copyright (c) 2026 credzba.\n");
            output.Append("// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.\n");
            output.Append("// <auto-generated>\n");
            output.Append("//     Generated by tools/EasyUO.WearablesGen from ").Append(sourceName).Append(".\n");
            output.Append("//     Source SHA-256: ").Append(sourceHash).Append('\n');
            output.Append(
                "//     Regenerate: dotnet run --project tools/EasyUO.WearablesGen -- <path to uo/wearables.pas>\n");
            output.Append("//     Edits are lost; fix the source or the generator instead.\n");
            output.Append("// </auto-generated>\n");
            output.Append('\n');
            output.Append("namespace EasyUO.Engine\n");
            output.Append("{\n");
            output.Append("    /// <summary>\n");
            output.Append("    /// The item types of <see cref=\"Wearables\"/>, in the original's own order: one\n");
            output.Append("    /// flat array in which every zero starts the next equipment layer. One value per\n");
            output.Append("    /// line so a line here is a line of <c>uo/wearables.pas</c>.\n");
            output.Append("    /// </summary>\n");
            output.Append("    internal static class WearableTable\n");
            output.Append("    {\n");
            output.Append("        internal static readonly ushort[] Values =\n");
            output.Append("        {\n");

            for (int i = 0; i < values.Length; i++)
            {
                output.Append("            ")
                    .Append(values[i].ToString(CultureInfo.InvariantCulture));

                if (i + 1 < values.Length)
                {
                    output.Append(',');
                }

                output.Append('\n');
            }

            output.Append("        };\n");
            output.Append("    }\n");
            output.Append("}\n");

            return output.ToString();
        }

        /// <summary>
        /// <c>src/EasyUO.Engine/Generated</c> under the repository root, found by walking up from
        /// the tool's own binary to the solution file.
        /// </summary>
        private static string DefaultOutputDirectory()
        {
            DirectoryInfo directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null && !File.Exists(Path.Combine(directory.FullName, "EasyUO.sln")))
            {
                directory = directory.Parent;
            }

            if (directory == null)
            {
                throw new DirectoryNotFoundException(
                    "no EasyUO.sln above " + AppContext.BaseDirectory +
                    "; pass the output directory explicitly");
            }

            return Path.Combine(directory.FullName, "src", "EasyUO.Engine", "Generated");
        }

        private static string Hash(byte[] bytes)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] digest = sha.ComputeHash(bytes);
                StringBuilder text = new StringBuilder(digest.Length * 2);
                foreach (byte value in digest)
                {
                    text.Append(value.ToString("x2", CultureInfo.InvariantCulture));
                }

                return text.ToString();
            }
        }
    }
}
