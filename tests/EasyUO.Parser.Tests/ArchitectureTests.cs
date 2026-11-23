// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System.Reflection;
using EasyUO.TestSupport;
using NUnit.Framework;

namespace EasyUO.Parser.Tests
{
    /// <summary>
    /// The layer rule that keeps the parser testable: <c>EasyUO.Parser</c> must never grow a
    /// UI or application dependency. In the Pascal build the parser <c>uses</c> the menu unit
    /// directly; here the menu sits behind <c>IMenuEngine</c> and the app behind
    /// <c>IPlatformServices</c>, so the rule can be checked mechanically.
    ///
    /// Only forbidden references are asserted. Asserting that a reference EXISTS would be a
    /// false test today: the projects are still scaffolds, and a compiler omits assembly
    /// references that no code uses.
    /// </summary>
    [TestFixture]
    public class ArchitectureTests
    {
        [Test]
        public void Parser_is_headless()
        {
            Assembly parser = AssemblyGraph.Load("EasyUO.Parser");

            foreach (string forbidden in new[]
            {
                "System.Windows.Forms",
                "System.Drawing.Common",
                "EasyUO.Menu",
                "EasyUO.App",
                "EasyUO.MenuDesigner",
                "EasyUO.Updater",
            })
            {
                Assert.That(AssemblyGraph.References(parser, forbidden), Is.False,
                    "EasyUO.Parser must not reference " + forbidden + ". " + AssemblyGraph.Describe(parser));
            }
        }
    }
}
