// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System.Reflection;
using EasyUO.TestSupport;
using NUnit.Framework;

namespace EasyUO.Engine.Tests
{
    /// <summary>
    /// The engine sits between the bottom layer and everything UI-shaped: it may use
    /// <c>EasyUO.Common</c> and nothing above it. The parser calls the engine, never the other
    /// way round, which is what lets the engine's live-client work be tested without a
    /// script, and the parser be tested without a client.
    /// </summary>
    [TestFixture]
    public class ArchitectureTests
    {
        [Test]
        public void Engine_does_not_depend_upwards()
        {
            Assembly engine = AssemblyGraph.Load("EasyUO.Engine");

            foreach (string forbidden in new[]
            {
                "EasyUO.Parser",
                "EasyUO.Menu",
                "EasyUO.App",
                "System.Windows.Forms",
            })
            {
                Assert.That(AssemblyGraph.References(engine, forbidden), Is.False,
                    "EasyUO.Engine must not reference " + forbidden + ". " + AssemblyGraph.Describe(engine));
            }
        }
    }
}
