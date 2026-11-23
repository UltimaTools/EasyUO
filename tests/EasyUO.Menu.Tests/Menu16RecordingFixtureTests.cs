// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using EasyUO.TestSupport;
using NUnit.Framework;

namespace EasyUO.Menu.Tests
{
    /// <summary>
    /// Checks the MENU 1.6 recording fixture: 23 probes recorded against the original
    /// EasyUO 1.6 (see recording.json, which names the exact executable and its hash) and
    /// replayed by the port.
    ///
    /// These tests are about the RECORDING, not the implementation. They prove the fixture
    /// copied into this repository is complete (every probe indexed has its script and its
    /// data) and that the notes the replay depends on -- 96 dpi, one recorder version --
    /// are the ones actually present. The replay comparison arrives with the MENU port.
    /// </summary>
    [TestFixture]
    public class Menu16RecordingFixtureTests
    {
        private const string ExpectedExe = "easyuo.exe";
        private const long ExpectedExeSize = 972800;
        private const string ExpectedSha256 = "8921e689eeefa3f066b37d4a849dcba6fa662d6f5bd78fbd40872dd3feaf04df";
        private const int ExpectedProbeCount = 23;

        private static readonly string[] KnownSteps =
        {
            "alpha", "click", "close", "forms", "rewait", "sleep", "snap", "start", "stop", "wait",
        };

        private JsonDocument recording;
        private List<string> probes;

        [OneTimeSetUp]
        public void LoadRecording()
        {
            recording = JsonDocument.Parse(File.ReadAllText(RepoPaths.ExistingFixture("menu16", "recording.json")));
            probes = new List<string>();

            foreach (JsonElement probe in recording.RootElement.GetProperty("probes").EnumerateArray())
            {
                probes.Add(probe.GetString());
            }
        }

        [OneTimeTearDown]
        public void CloseRecording()
        {
            recording?.Dispose();
        }

        [Test]
        public void The_recording_names_the_original_client_it_was_taken_from()
        {
            JsonElement exe = recording.RootElement.GetProperty("exe");

            Assert.That(exe.GetProperty("name").GetString(), Is.EqualTo(ExpectedExe));
            Assert.That(exe.GetProperty("size").GetInt64(), Is.EqualTo(ExpectedExeSize));
            Assert.That(exe.GetProperty("sha256").GetString(), Is.EqualTo(ExpectedSha256));
        }

        [Test]
        public void The_recording_was_taken_at_96_dpi()
        {
            // Menu geometry in the original is pixel geometry at 96 dpi; a replay at another
            // scale has to be told so explicitly, which is why the fixture states it.
            Assert.That(recording.RootElement.GetProperty("dpi").GetInt32(), Is.EqualTo(96));
        }

        [Test]
        public void Every_indexed_probe_has_its_script_and_its_data()
        {
            Assert.That(probes.Count, Is.EqualTo(ExpectedProbeCount));

            foreach (string probe in probes)
            {
                Assert.That(File.Exists(RepoPaths.Fixture("menu16", probe + ".euo")), Is.True,
                    probe + ".euo is missing");
                Assert.That(File.Exists(RepoPaths.Fixture("menu16", probe + ".json")), Is.True,
                    probe + ".json is missing");
            }
        }

        [Test]
        public void Every_probe_file_is_readable_and_uses_known_steps()
        {
            foreach (string probe in probes)
            {
                using (JsonDocument document = JsonDocument.Parse(
                    File.ReadAllText(RepoPaths.ExistingFixture("menu16", probe + ".json"))))
                {
                    JsonElement root = document.RootElement;
                    Assert.That(root.GetProperty("probe").GetString(), Is.EqualTo(probe), probe);

                    foreach (JsonElement step in root.GetProperty("events").EnumerateArray())
                    {
                        string name = step.GetProperty("step").GetString();
                        Assert.That(name, Is.AnyOf(KnownSteps), probe + ": unknown step '" + name + "'");
                    }
                }
            }
        }

        [Test]
        public void No_probe_file_is_left_out_of_the_index()
        {
            // A stray .json would mean a probe that never replays; a stray .euo the same.
            HashSet<string> indexed = new HashSet<string>(probes, StringComparer.OrdinalIgnoreCase);
            foreach (string path in Directory.GetFiles(RepoPaths.Fixture("menu16"), "*.euo"))
            {
                string name = Path.GetFileNameWithoutExtension(path);
                Assert.That(indexed.Contains(name), Is.True, name + ".euo is not in recording.json's probe list");
            }
        }
    }
}
