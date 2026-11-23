// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Reflection;
using EasyUO.Common.Text;
using EasyUO.TestSupport;
using NUnit.Framework;

namespace EasyUO.Common.Tests
{
    /// <summary>
    /// common/ is the bottom layer. If it ever grows a reference upwards, the port
    /// has gone wrong somewhere and this catches it before the compiler's own error
    /// (which only appears once the cycle is already in place).
    /// </summary>
    [TestFixture]
    public class ArchitectureTests
    {
        [Test]
        public void Common_references_no_other_EasyUO_project()
        {
            Assembly common = typeof(Latin1).Assembly;

            foreach (string forbidden in new[] { "EasyUO.Engine", "EasyUO.Parser", "EasyUO.Menu", "EasyUO.App" })
            {
                Assert.That(AssemblyGraph.References(common, forbidden), Is.False,
                    forbidden + " must not be referenced by EasyUO.Common. " + AssemblyGraph.Describe(common));
            }
        }
    }
}
