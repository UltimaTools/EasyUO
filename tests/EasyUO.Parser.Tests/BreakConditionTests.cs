// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System.Collections.Generic;
using EasyUO.Parser.Script;
using NUnit.Framework;

namespace EasyUO.Parser.Tests
{
    /// <summary>
    /// Tests for <c>parser/EuoBreakCondition.pas</c>: a conditional breakpoint's one-comparison
    /// grammar.
    ///
    /// The Pascal package has no test file for this unit, so the cases below are derived from its
    /// documented contract. Two of them are the point of the unit: a malformed condition must
    /// answer "break" rather than "never", and a quoted literal forces a text comparison even when
    /// it looks like a number.
    /// </summary>
    [TestFixture]
    public class BreakConditionTests
    {
        private readonly Dictionary<string, string> values = new Dictionary<string, string>();

        [SetUp]
        public void SetUp()
        {
            values.Clear();
            values["%x"] = "5";
            values["#true"] = "-1";
            values["%name"] = "Hello";
            values["%code"] = "7";
            values["%hex"] = "255";
        }

        private string Lookup(string name)
        {
            return values.TryGetValue(name, out string value) ? value : "N/A";
        }

        private bool Eval(string condition)
        {
            return BreakCondition.Eval(Lookup, condition);
        }

        [Test]
        public void Numbers_compare_numerically()
        {
            Assert.That(Eval("%x = 5"), Is.True);
            Assert.That(Eval("%x = 6"), Is.False);
            Assert.That(Eval("%x <> 6"), Is.True);
            Assert.That(Eval("%x > 4"), Is.True);
            Assert.That(Eval("%x < 4"), Is.False);
            Assert.That(Eval("%x >= 5"), Is.True);
            Assert.That(Eval("%x <= 5"), Is.True);
        }

        /// <summary><c>&gt;=</c> must not be split into <c>&gt;</c> followed by <c>=</c>.</summary>
        [Test]
        public void The_longest_operator_wins()
        {
            Assert.That(Eval("%x >= 5"), Is.True);
            Assert.That(Eval("%x <= 5"), Is.True);
            Assert.That(Eval("%x <> 6"), Is.True);
        }

        [Test]
        public void Hex_literals_compare_as_numbers()
        {
            Assert.That(Eval("%hex = $FF"), Is.True);
        }

        [Test]
        public void Text_compare_is_case_insensitive()
        {
            Assert.That(Eval("%name = HELLO"), Is.True);
            Assert.That(Eval("%name = hello"), Is.True);
            Assert.That(Eval("%name <> world"), Is.True);
        }

        /// <summary>
        /// The quotes are stripped before the comparison, and the code then still tries a number:
        /// so "007" against 7 is a numeric match. The Pascal header says a quoted literal forces a
        /// text comparison, but its own code does not do that; the port follows the code.
        /// </summary>
        [Test]
        public void Quotes_are_stripped_before_comparing()
        {
            Assert.That(Eval("%code = \"007\""), Is.True, "stripped to 007, numeric 7 = 7");
            Assert.That(Eval("%name = \"Hello\""), Is.True);
            Assert.That(Eval("%name = \"Other\""), Is.False);
        }

        [Test]
        public void An_unset_variable_answers_NA_and_compares_as_text()
        {
            Assert.That(Eval("%never = N/A"), Is.True);
            Assert.That(Eval("%never = 1"), Is.False);
        }

        [Test]
        public void A_malformed_condition_always_breaks()
        {
            Assert.That(Eval(string.Empty), Is.True, "empty");
            Assert.That(Eval("   "), Is.True, "blank");
            Assert.That(Eval("%x"), Is.True, "no operator");
            Assert.That(Eval("= 5"), Is.True, "no variable");
            Assert.That(Eval("%x ="), Is.True, "no literal");
            Assert.That(Eval("x = 5"), Is.True, "no sigil");
        }

        [Test]
        public void Every_sigil_is_a_variable()
        {
            Assert.That(Eval("#true = -1"), Is.True);
            Assert.That(Eval("%x = 5"), Is.True);
            Assert.That(Eval("*x = 5"), Is.False, "an unset persistent variable reads N/A");
            Assert.That(Eval("!x = N/A"), Is.True);
        }

        [Test]
        public void Spacing_is_irrelevant()
        {
            Assert.That(Eval("  %x   >=   5  "), Is.True);
        }
    }
}
