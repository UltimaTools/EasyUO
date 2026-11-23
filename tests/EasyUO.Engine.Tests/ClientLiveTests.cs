// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using EasyUO.Engine.Client;
using NUnit.Framework;

namespace EasyUO.Engine.Tests
{
    /// <summary>
    /// A live smoke test for the values EasyUO reads from a running client. It is explicit
    /// because it needs one; run it after starting the client, e.g.
    /// <c>dotnet test tests/EasyUO.Engine.Tests --filter "Name~Live"</c>.
    ///
    /// The 7.0.119 client keeps its status gump in the gump list rather than at the character
    /// field older layouts use, so this is also the regression check for that fallback and for
    /// the character serial.
    /// </summary>
    [TestFixture]
    [Explicit("Live client only")]
    public class ClientLiveTests
    {
        [Test]
        public void The_client_reports_the_character_and_its_status()
        {
            using (ClientSelector selector = new ClientSelector())
            {
                if (selector.Cnt == 0)
                {
                    Assert.Ignore("No UO client is running.");
                }

                Assert.That(selector.SelectClient(1), Is.True, "attach to client 1");

                ClientVariables variables = new ClientVariables(selector);

                Assert.That(variables.CharName, Is.Not.Empty, "CharName");
                Assert.That(variables.CharID, Is.Not.Zero, "CharID");
                Assert.That(variables.CharPosX, Is.Not.Zero, "CharPosX");
                Assert.That(variables.CharPosY, Is.Not.Zero, "CharPosY");
                Assert.That(variables.Hits, Is.GreaterThanOrEqualTo(0), "Hits");
                Assert.That(variables.MaxHits, Is.GreaterThanOrEqualTo(0), "MaxHits");
                Assert.That(variables.Mana, Is.GreaterThanOrEqualTo(0), "Mana");
                Assert.That(variables.MaxMana, Is.GreaterThanOrEqualTo(0), "MaxMana");
                Assert.That(variables.Gold, Is.GreaterThanOrEqualTo(0), "Gold");

                TestContext.Out.WriteLine(
                    variables.CharName + " " + variables.CharID.ToString("X")
                    + " at " + variables.CharPosX + "," + variables.CharPosY + ","
                    + variables.CharPosZ + " hits " + variables.Hits + "/"
                    + variables.MaxHits + " mana " + variables.Mana + "/"
                    + variables.MaxMana + " gold " + variables.Gold);
            }
        }
    }
}
