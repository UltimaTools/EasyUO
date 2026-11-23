// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using EasyUO.Parser.Script;
using NUnit.Framework;

namespace EasyUO.Parser.Tests
{
    /// <summary>
    /// Port of the Pascal <c>EuoCommandRegistryTests.pas</c>: one name-to-handler table standing in
    /// for the original's two passes.
    ///
    /// The distinction the cases pin is the one callers cannot see: an unknown word, a
    /// client-gated word with no client, and a word registered with a no-op handler all do nothing,
    /// but only the last is "recognised and handled".
    /// </summary>
    [TestFixture]
    public class CommandRegistryTests
    {
        private int hits;

        private void IncHits()
        {
            hits++;
        }

        private static void NoOp()
        {
        }

        [SetUp]
        public void SetUp()
        {
            hits = 0;
        }

        [Test]
        public void An_exact_match_dispatches()
        {
            CommandRegistry registry = new CommandRegistry();
            registry.Register("Pause", IncHits);

            Assert.That(registry.Dispatch("PAUSE", false), Is.True);
            Assert.That(hits, Is.EqualTo(1));
        }

        [Test]
        public void The_lookup_ignores_case()
        {
            CommandRegistry registry = new CommandRegistry();
            registry.Register("Pause", IncHits);

            Assert.That(registry.Dispatch("pAuSe", false), Is.True);
            Assert.That(hits, Is.EqualTo(1));
        }

        [Test]
        public void An_unknown_name_is_a_silent_no_op()
        {
            CommandRegistry registry = new CommandRegistry();
            registry.Register("Pause", IncHits);

            Assert.That(registry.Dispatch("NoSuchCommand", true), Is.False);
            Assert.That(hits, Is.Zero);
        }

        [Test]
        public void A_client_gated_command_does_nothing_without_a_client()
        {
            CommandRegistry registry = new CommandRegistry();
            registry.Register("FindItem", IncHits, true);

            Assert.That(
                registry.Dispatch("FindItem", false),
                Is.False,
                "it must no-op like an unknown word; callers need not tell them apart");
            Assert.That(hits, Is.Zero);
        }

        [Test]
        public void A_client_gated_command_runs_with_a_client()
        {
            CommandRegistry registry = new CommandRegistry();
            registry.Register("FindItem", IncHits, true);

            Assert.That(registry.Dispatch("FindItem", true), Is.True);
            Assert.That(hits, Is.EqualTo(1));
        }

        [Test]
        public void An_ungated_command_runs_either_way()
        {
            CommandRegistry registry = new CommandRegistry();
            registry.Register("Set", IncHits, false);

            Assert.That(registry.Dispatch("Set", false), Is.True);
            Assert.That(registry.Dispatch("Set", true), Is.True);
            Assert.That(hits, Is.EqualTo(2));
        }

        /// <summary>
        /// StopCD and PlayCD are registered with an explicit no-op handler: recognised but doing
        /// nothing, which dispatch must still report as handled.
        /// </summary>
        [Test]
        public void An_explicit_no_op_registration_still_reports_handled()
        {
            CommandRegistry registry = new CommandRegistry();
            registry.Register("StopCD", NoOp);

            Assert.That(registry.Dispatch("StopCD", false), Is.True);
        }

        [Test]
        public void A_duplicate_registration_is_a_table_bug()
        {
            CommandRegistry registry = new CommandRegistry();
            registry.Register("Pause", IncHits);

            Assert.That(
                () => registry.Register("pause", NoOp),
                Throws.InstanceOf<ArgumentException>(),
                "the original's sorted list rejected duplicates");
        }
    }
}
