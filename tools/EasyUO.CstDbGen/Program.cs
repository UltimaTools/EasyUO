// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Globalization;
using System.IO;

namespace EasyUO.CstDbGen
{
    /// <summary>
    /// Generates <c>src/EasyUO.Engine/ClientData/Generated/*.g.cs</c> from the Pascal
    /// <c>uo/uoclidata.pas</c>.
    ///
    /// Why a generator instead of a transcription: the file is six thousand lines of hand-verified
    /// client offsets, deltas and byte signatures. Typing it into C# would put every one of those
    /// values through a human hand a second time, and the whole point of the port is that the
    /// values are identical. The generator reads the tables out of the Pascal, writes them as data
    /// and nothing else, and refuses to run on a source whose declared array bounds disagree with
    /// the rows it found.
    ///
    /// Usage:
    ///   dotnet run --project tools/EasyUO.CstDbGen -- \
    ///       ../../EasyUOReforged/uo/uoclidata.pas [output directory]
    ///
    /// The output directory defaults to the engine's generated folder relative to the repository
    /// root. The Pascal repository is a sibling checkout; it is a build-time input only, and the
    /// generated files are committed so the C# tree builds without it.
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            if (args.Length < 1 || args.Length > 2)
            {
                Console.Error.WriteLine("usage: EasyUO.CstDbGen <path to uo/uoclidata.pas> [output directory]");
                return 2;
            }

            try
            {
                string sourcePath = Path.GetFullPath(args[0]);
                string outputDirectory = args.Length == 2
                    ? Path.GetFullPath(args[1])
                    : DefaultOutputDirectory();

                string unitText = PascalUnit.Read(sourcePath);
                CstDbModel model = CstDbModel.Load(unitText);

                new Emitter(model, "uo/uoclidata.pas", SourceWriter.Hash(File.ReadAllBytes(sourcePath)))
                    .Write(outputDirectory);

                Console.WriteLine(Format(model) + " -> " + outputDirectory);
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("EasyUO.CstDbGen: " + error.Message);
                return 1;
            }
        }

        /// <summary>
        /// <c>src/EasyUO.Engine/ClientData/Generated</c> under the repository root, found by
        /// walking up from the tool's own binary to the solution file.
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
                    "no EasyUO.sln above " + AppContext.BaseDirectory + "; pass the output directory explicitly");
            }

            return Path.Combine(directory.FullName, "src", "EasyUO.Engine", "ClientData", "Generated");
        }

        private static string Format(CstDbModel model)
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0} constants, {1} milestone deltas, {2} milestones, {3} versions, {4}+{5}+{6} scan entries, {7} modern builds",
                model.ConstantNames.Count,
                model.MilestoneValues.Count,
                model.Milestones.Count,
                model.VersionIndex.Count,
                model.ScannerPre6062.Count,
                model.ScannerPost6062.Count,
                model.ScannerModern.Count,
                model.ModernBuilds.Count);
        }
    }
}
