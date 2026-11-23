// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.IO;
using EasyUO.Parser.Menu;
using NUnit.Framework;

namespace EasyUO.Parser.Tests
{
    /// <summary>
    /// Port of the Pascal <c>EuoMenuSelectTests.pas</c>'s first fixture: which MENU logic a script
    /// runs under, from its text alone.
    ///
    /// The Pascal file has a second fixture that runs the interpreter and a real MENU window; that
    /// one belongs with the interpreter and the MENU engine, and is deferred with them. Everything
    /// here is the pre-run choice itself, which the interpreter only calls once.
    /// </summary>
    [TestFixture]
    public class MenuSelectTests
    {
        /// <summary>Stands in for the interpreter's CALL resolver: names map to files, and every name asked for is recorded.</summary>
        private sealed class FakeCalls
        {
            public readonly Dictionary<string, string> Map = new Dictionary<string, string>();
            public readonly List<string> Asked = new List<string>();

            public string Resolve(string name)
            {
                Asked.Add(name);
                return Map.TryGetValue(name.ToUpperInvariant(), out string path) ? path : string.Empty;
            }
        }

        private string directory;
        private FakeCalls calls;

        [SetUp]
        public void SetUp()
        {
            directory = Path.Combine(
                Path.GetTempPath(), "EuoMenuSelectTests" + Environment.ProcessId) + Path.DirectorySeparatorChar;
            Directory.CreateDirectory(directory);
            calls = new FakeCalls();
        }

        [TearDown]
        public void TearDown()
        {
            try
            {
                Directory.Delete(directory, true);
            }
            catch (IOException)
            {
                // A file still open is not worth a failed test.
            }
        }

        private MenuLogic Choose(string script, out bool forced)
        {
            return MenuSelect.Choose(Lines(script), calls.Resolve, out forced);
        }

        private MenuLogic Choose(string script)
        {
            return Choose(script, out _);
        }

        /// <summary>A file the fake CALL resolver finds under the given name.</summary>
        private string AddFile(string name, string text)
        {
            string path = directory + name;
            File.WriteAllText(path, text);
            calls.Map[name.ToUpperInvariant()] = path;
            return path;
        }

        private static List<string> Lines(string script)
        {
            return new List<string>(script.Replace("\r\n", "\n").Split('\n'));
        }

        private const string CrLf = "\r\n";

        [Test]
        public void Splitting_follows_the_interpreters_rules()
        {
            List<string> words = new List<string>();

            MenuSelect.SplitScriptLine("  menu\tform  f ;rest of line", words);
            Assert.That(words.Count, Is.EqualTo(3));
            Assert.That(words[0], Is.EqualTo("menu"));
            Assert.That(words[1], Is.EqualTo("form"));
            Assert.That(words[2], Is.EqualTo("f"));

            MenuSelect.SplitScriptLine("menu form;f", words);   // ';' only starts a comment at a word's start
            Assert.That(words.Count, Is.EqualTo(2));
            Assert.That(words[1], Is.EqualTo("form;f"));

            MenuSelect.SplitScriptLine("; menu form f", words);
            Assert.That(words.Count, Is.Zero);
        }

        [Test]
        public void Each_one_six_only_word_selects_one_six()
        {
            string[] words =
            {
                "form", "Panel", "RADIO", "getprop", "SetProp", "getdef", "setdef", "pushdef", "popdef",
            };

            foreach (string word in words)
            {
                Assert.That(
                    Choose("menu text t 1 1 hi" + CrLf + "Menu " + word + " x 1"),
                    Is.EqualTo(MenuLogic.Menu16),
                    word);
            }

            Assert.That(
                Choose("menu clear" + CrLf + "menu button b 1 1 10 10 Go" + CrLf +
                    "menu font transparent #true" + CrLf + "menu hideeuo"),
                Is.EqualTo(MenuLogic.Menu15),
                "old commands only");
            Assert.That(Choose(string.Empty), Is.EqualTo(MenuLogic.Menu15), "empty script");
        }

        [Test]
        public void Only_real_code_counts()
        {
            Assert.That(Choose("; menu form f 1 1 10 10"), Is.EqualTo(MenuLogic.Menu15), "comment line");
            Assert.That(
                Choose("menu text t 1 1 hi ; menu setprop t visible #false"),
                Is.EqualTo(MenuLogic.Menu15),
                "trailing comment");
            Assert.That(Choose("menu formx f 1 1 10 10"), Is.EqualTo(MenuLogic.Menu15), "longer word");
            Assert.That(Choose("menuform f"), Is.EqualTo(MenuLogic.Menu15), "no space");
            Assert.That(Choose("menu %sub f 1 1 10 10"), Is.EqualTo(MenuLogic.Menu15), "sub-command from a variable");
            Assert.That(Choose("set %form setprop"), Is.EqualTo(MenuLogic.Menu15), "not a MENU line");
            Assert.That(
                Choose("\t  MENU\tSetProp b visible #true"),
                Is.EqualTo(MenuLogic.Menu16),
                "tabs and leading blanks");
        }

        [Test]
        public void Reforge_mode_forces_either_logic()
        {
            Assert.That(
                Choose("menu reforge mode 1.5" + CrLf + "menu form f 1 1 10 10", out bool forced),
                Is.EqualTo(MenuLogic.Menu15));
            Assert.That(forced, Is.True, "forced");

            Assert.That(
                Choose("menu text t 1 1 hi" + CrLf + "menu reforge mode 1.6", out forced),
                Is.EqualTo(MenuLogic.Menu16));
            Assert.That(forced, Is.True, "forced, from the last line too");

            Assert.That(Choose("menu setprop t visible #true", out forced), Is.EqualTo(MenuLogic.Menu16));
            Assert.That(forced, Is.False, "detected, not forced");
        }

        [Test]
        public void The_first_valid_mode_wins()
        {
            MenuLogic logic = Choose(
                "menu reforge mode 2.0" + CrLf + "menu reforge mode %m" + CrLf +
                "MENU REFORGE MODE 1.6" + CrLf + "menu reforge mode 1.5",
                out bool forced);

            Assert.That(logic, Is.EqualTo(MenuLogic.Menu16));
            Assert.That(forced, Is.True);
        }

        [Test]
        public void An_invalid_mode_means_automatic()
        {
            Assert.That(
                Choose("menu reforge mode 2" + CrLf + "menu setprop t visible #true", out bool forced),
                Is.EqualTo(MenuLogic.Menu16));
            Assert.That(forced, Is.False);

            Assert.That(Choose("menu reforge mode", out forced), Is.EqualTo(MenuLogic.Menu15));
            Assert.That(forced, Is.False);

            Assert.That(Choose("; menu reforge mode 1.6", out forced), Is.EqualTo(MenuLogic.Menu15), "a mode in a comment");
            Assert.That(forced, Is.False);
        }

        [Test]
        public void Include_call_accepts_the_documented_spellings()
        {
            Assert.That(IncludeCallOf("menu text t 1 1 hi"), Is.False, "default");
            Assert.That(IncludeCallOf("menu reforge includecall #true"), Is.True, "#true");
            Assert.That(IncludeCallOf("menu reforge includecall TRUE"), Is.True, "TRUE");
            Assert.That(IncludeCallOf("menu reforge includecall 1"), Is.True, "1");
            Assert.That(IncludeCallOf("menu reforge includecall -1"), Is.True, "-1");
            Assert.That(IncludeCallOf("menu reforge includecall #false"), Is.False, "#false");
            Assert.That(IncludeCallOf("menu reforge includecall 0"), Is.False, "0");
            Assert.That(
                IncludeCallOf("menu reforge includecall yes" + CrLf + "menu reforge includecall #true"),
                Is.True,
                "invalid value skipped");
            Assert.That(
                IncludeCallOf("menu reforge includecall #false" + CrLf + "menu reforge includecall #true"),
                Is.False,
                "first valid wins");
            Assert.That(IncludeCallOf("menu reforge includecall %inc"), Is.False, "variable is not read");
        }

        private static bool IncludeCallOf(string script)
        {
            MenuSettings settings;
            MenuSelect.ReadMenuSettings(Lines(script), out settings);
            return settings.IncludeCall;
        }

        [Test]
        public void Called_files_are_ignored_by_default()
        {
            AddFile("lib.txt", "menu form f 1 1 10 10");

            Assert.That(Choose("call lib.txt"), Is.EqualTo(MenuLogic.Menu15));
            Assert.That(calls.Asked.Count, Is.Zero, "nothing resolved");
        }

        [Test]
        public void Include_call_scans_called_files()
        {
            AddFile("lib.txt", "menu text t 1 1 hi" + CrLf + "menu setprop t visible #true");

            Assert.That(
                Choose("menu reforge includecall #true" + CrLf + "call lib.txt arg1 arg2"),
                Is.EqualTo(MenuLogic.Menu16));
            Assert.That(
                Choose("menu reforge includecall #true" + CrLf + "call other.txt"),
                Is.EqualTo(MenuLogic.Menu15),
                "a 1.5 library leaves 1.5");
        }

        [Test]
        public void Include_call_follows_nested_calls()
        {
            AddFile("a.txt", "call b.txt");
            AddFile("b.txt", "menu panel p 1 1 10 10");

            Assert.That(
                Choose("menu reforge includecall #true" + CrLf + "call a.txt"),
                Is.EqualTo(MenuLogic.Menu16));
        }

        [Test]
        public void Include_call_survives_a_cycle()
        {
            AddFile("a.txt", "call b.txt");
            AddFile("b.txt", "call a.txt" + CrLf + "call b.txt");

            Assert.That(
                Choose("menu reforge includecall #true" + CrLf + "call a.txt"),
                Is.EqualTo(MenuLogic.Menu15));
            Assert.That(calls.Asked.Count, Is.LessThanOrEqualTo(4), "each file read once");
        }

        [Test]
        public void Include_call_skips_runtime_names_and_missing_files()
        {
            AddFile("lib.txt", "menu form f 1 1 10 10");

            Assert.That(
                Choose(
                    "menu reforge includecall #true" + CrLf + "call %lib" + CrLf + "call !lib" + CrLf +
                    "call lib , .txt" + CrLf + "call missing.txt"),
                Is.EqualTo(MenuLogic.Menu15));
            Assert.That(calls.Asked.Count, Is.EqualTo(1), "only the literal name is resolved");
            Assert.That(calls.Asked[0], Is.EqualTo("missing.txt"));
        }

        [Test]
        public void A_forced_mode_wins_over_include_call()
        {
            AddFile("lib.txt", "menu form f 1 1 10 10");

            MenuLogic logic = Choose(
                "menu reforge mode 1.5" + CrLf + "menu reforge includecall #true" + CrLf + "call lib.txt",
                out bool forced);

            Assert.That(logic, Is.EqualTo(MenuLogic.Menu15));
            Assert.That(forced, Is.True);
        }
    }
}
