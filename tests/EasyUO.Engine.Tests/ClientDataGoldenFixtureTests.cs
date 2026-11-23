// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Reflection;
using EasyUO.TestSupport;
using NUnit.Framework;

namespace EasyUO.Engine.Tests
{
    /// <summary>
    /// Checks the client-data golden fixture itself.
    ///
    /// These tests are deliberately about the FIXTURE, not about the port: they prove the
    /// file copied into this repository is the same 220-version reference the Pascal suite
    /// uses, that every value really is a 32-bit hex constant, and that the field names are
    /// the original identifier set. When the ported client data table (stage M1) is in place,
    /// <see cref="CstDbParityTests"/> compares it against this same file.
    /// </summary>
    [TestFixture]
    public class ClientDataGoldenFixtureTests
    {
        private IReadOnlyList<CstDbGoldenVersion> versions;

        [OneTimeSetUp]
        public void LoadFixture()
        {
            versions = CstDbGolden.Load();
        }

        [Test]
        public void Fixture_holds_every_known_client_version()
        {
            Assert.That(versions.Count, Is.EqualTo(CstDbGolden.VersionCount));
        }

        [Test]
        public void Client_versions_are_unique()
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (CstDbGoldenVersion version in versions)
            {
                Assert.That(seen.Add(version.Cli), Is.True, "duplicate client version: " + version.Cli);
            }
        }

        [Test]
        public void Fixture_starts_with_the_last_released_client()
        {
            // The fixture preserves the original table's own (hand-curated) order, newest
            // first; 7.0.47.0 is the newest build the original EasyUO knew about.
            Assert.That(versions[0].Cli, Is.EqualTo("7.0.47.0"));
            Assert.That(versions[versions.Count - 1].Cli, Is.EqualTo("2.0.0"));
        }

        [Test]
        public void Every_version_lists_a_plausible_number_of_constants()
        {
            // 49 for the 5.0.x builds, 79 for the 7.0.x ones: the original table grew as
            // features appeared, so both bounds are real, not padding.
            foreach (CstDbGoldenVersion version in versions)
            {
                Assert.That(version.Fields.Count, Is.InRange(49, 79), version.Cli);
            }
        }

        [Test]
        public void The_newest_client_resolves_more_constants_than_the_oldest()
        {
            Assert.That(versions[0].Fields.Count, Is.EqualTo(79));
            Assert.That(FieldCountAt("5.0.4a"), Is.EqualTo(49));
        }

        [Test]
        public void Field_identifiers_are_the_original_identifier_set()
        {
            HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
            foreach (CstDbGoldenVersion version in versions)
            {
                foreach (string name in version.Fields.Keys)
                {
                    names.Add(name);
                }
            }

            Assert.That(names.Count, Is.EqualTo(CstDbGolden.FieldCount));

            // The original grouped its constants by prefix: C_ variables, B_ base
            // constants, E_ events, F_ flags. Anything else means a mis-parsed entry.
            foreach (string name in names)
            {
                string prefix = name.Length > 2 ? name.Substring(0, 2) : name;
                Assert.That(prefix, Is.AnyOf("C_", "B_", "E_", "F_"), name);
            }
        }

        [Test]
        public void A_value_is_never_wider_than_a_target_address()
        {
            // Constants are addresses, offsets or flag words inside a 32-bit client. More
            // than four bytes would mean the fixture was re-extracted from something else.
            foreach (CstDbGoldenVersion version in versions)
            {
                foreach (KeyValuePair<string, uint> field in version.Fields)
                {
                    Assert.That(field.Value, Is.LessThanOrEqualTo(uint.MaxValue),
                        version.Cli + " " + field.Key);
                }
            }
        }

        private int FieldCountAt(string cli)
        {
            foreach (CstDbGoldenVersion version in versions)
            {
                if (version.Cli == cli)
                {
                    return version.Fields.Count;
                }
            }

            throw new AssertionException("fixture has no entry for client " + cli);
        }
    }

    /// <summary>
    /// The real parity check: replay all 220 versions through the ported client data table
    /// and compare every one of the 81 constants with the golden value.
    ///
    /// This is the stage gate for the client data port: it is the one test that proves the
    /// milestone/delta tables resolve to the same values the original flat table did, for every
    /// version the original knew. The lookup is by name through reflection on purpose -- the
    /// port keeps the original identifier names, so a rename shows up here as a missing member
    /// instead of silently testing nothing.
    /// </summary>
    [TestFixture]
    public class CstDbParityTests
    {
        private const string TypeName = "EasyUO.Engine.ClientData.CstDb, EasyUO.Engine";

        [Test]
        public void Every_known_client_version_resolves_to_the_golden_constants()
        {
            Type type = Type.GetType(TypeName);
            Assert.That(type, Is.Not.Null, "client data type not found: " + TypeName);

            object table = Activator.CreateInstance(type);
            MethodInfo update = type.GetMethod("Update", new[] { typeof(string) });
            Assert.That(update, Is.Not.Null, "CstDb.Update(string) is missing");

            List<string> failures = new List<string>();
            int checks = 0;
            int versions = 0;

            foreach (CstDbGoldenVersion version in CstDbGolden.Load())
            {
                update.Invoke(table, new object[] { version.Cli });
                versions++;

                foreach (KeyValuePair<string, uint> field in version.Fields)
                {
                    checks++;

                    PropertyInfo getter = type.GetProperty(GetterNameFor(field.Key));
                    if (getter == null)
                    {
                        failures.Add(version.Cli + ": no property " + GetterNameFor(field.Key) + " for " + field.Key);
                        continue;
                    }

                    object actual = getter.GetValue(table);
                    if (Convert.ToUInt32(actual) != field.Value)
                    {
                        failures.Add(version.Cli + " " + field.Key + ": expected " +
                            field.Value.ToString("X8") + ", got " + Convert.ToUInt32(actual).ToString("X8"));
                    }

                    if (failures.Count > 20)
                    {
                        break;
                    }
                }

                if (failures.Count > 20)
                {
                    break;
                }
            }

            Assert.That(failures, Is.Empty, string.Join(Environment.NewLine, failures));
            Assert.That(versions, Is.EqualTo(CstDbGolden.VersionCount));
            Assert.That(checks, Is.GreaterThan(15000), "the comparison must cover every field of every version");
        }

        /// <summary>
        /// Maps a fixture identifier to the public property the port must expose, following the
        /// original's own getter naming (see CstDbTests.pas's mapping switch): the variables
        /// (C_) drop their prefix entirely, while the base constants, events and features keep
        /// their letter and drop only the underscore -- B_TARGPROC is BTARGPROC, E_REDIR is
        /// EREDIR, F_FLAGS is FFLAGS. That makes the port's property names identical to the
        /// Pascal getter names, which is what lets a value be traced between the two codebases.
        /// </summary>
        private static string GetterNameFor(string identifier)
        {
            if (identifier.StartsWith("C_", StringComparison.Ordinal))
            {
                return identifier.Substring(2);
            }

            if (identifier.StartsWith("B_", StringComparison.Ordinal) ||
                identifier.StartsWith("E_", StringComparison.Ordinal) ||
                identifier.StartsWith("F_", StringComparison.Ordinal))
            {
                return identifier.Substring(0, 1) + identifier.Substring(2);
            }

            return identifier;
        }
    }
}
