// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.IO;

namespace EasyUO.TestSupport
{
    /// <summary>
    /// Finds files in the repository from inside a test run. The fixtures are shared
    /// by several test projects, so they are read in place rather than copied into
    /// every build output.
    /// </summary>
    public static class RepoPaths
    {
        /// <summary>The repository root: the first ancestor holding EasyUO.sln.</summary>
        public static string Root { get; } = FindRoot();

        public static string Fixtures => Path.Combine(Root, "tests", "fixtures");

        public static string Fixture(params string[] parts)
        {
            string path = Fixtures;
            foreach (string part in parts)
            {
                path = Path.Combine(path, part);
            }

            return path;
        }

        /// <summary>A fixture that must exist; a missing one is a test failure, not a skip.</summary>
        public static string ExistingFixture(params string[] parts)
        {
            string path = Fixture(parts);
            if (!File.Exists(path))
            {
                throw new FileNotFoundException(
                    "Fixture missing: " + path + ". Fixtures are copied from the Pascal reference " +
                    "repository into tests/fixtures and are part of the working tree.",
                    path);
            }

            return path;
        }

        /// <summary>
        /// A fixture folder that must exist. The map tests take a folder, not a file, because the
        /// unit under test opens a family of files next to one another.
        /// </summary>
        public static string ExistingFixtureDirectory(params string[] parts)
        {
            string path = Fixture(parts);
            if (!Directory.Exists(path))
            {
                throw new DirectoryNotFoundException(
                    "Fixture folder missing: " + path + ". Fixtures are copied from the Pascal " +
                    "reference repository into tests/fixtures and are part of the working tree.");
            }

            return path;
        }

        private static string FindRoot()
        {
            DirectoryInfo directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "EasyUO.sln")))
                {
                    return directory.FullName;
                }

                directory = directory.Parent;
            }

            throw new InvalidOperationException(
                "EasyUO.sln not found above " + AppContext.BaseDirectory +
                "; tests must run from inside the repository.");
        }
    }
}
