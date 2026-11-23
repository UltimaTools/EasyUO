// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System.Collections.Generic;
using System.Text;
using EasyUO.Common.Syntax;
using NUnit.Framework;

namespace EasyUO.Common.Tests
{
    /// <summary>
    /// The EasyUO vocabulary and line tokenizer used by the editor. The expected spans are the
    /// ones EUOSyn.hlr colours: commands bold black, built-ins and variables teal, comments grey,
    /// strings/numbers green, operators and brackets red.
    /// </summary>
    [TestFixture]
    public class EuoSyntaxTests
    {
        private static string Describe(string line)
        {
            List<EuoToken> tokens = new List<EuoToken>();
            EuoSyntax.Tokenize(line, tokens);

            StringBuilder text = new StringBuilder();
            foreach (EuoToken token in tokens)
            {
                if (text.Length > 0)
                {
                    text.Append(' ');
                }

                text.Append(token.Kind).Append(':').Append(line.Substring(token.Start, token.Length));
            }

            return text.ToString();
        }

        [Test]
        public void A_command_variable_number_and_comment_are_separate_spans()
        {
            Assert.That(
                Describe("SET %x 10 ; note"),
                Is.EqualTo("Command:SET UserVariable:%x Number:10 Comment:; note"));
        }

        [Test]
        public void A_built_in_variable_and_operator_are_recognised()
        {
            Assert.That(
                Describe("IF #CHARPOSX > 100"),
                Is.EqualTo("Command:IF SystemVariable:#CHARPOSX Operator:> Number:100"));
        }

        [Test]
        public void A_semicolon_inside_a_string_is_not_a_comment()
        {
            Assert.That(
                Describe("MSG \"a ; b\" ; c"),
                Is.EqualTo("Command:MSG String:\"a ; b\" Comment:; c"));
        }

        [Test]
        public void Persistent_and_namespace_variables_are_teal_and_hex_is_green()
        {
            Assert.That(
                Describe("SET *persist !L~ns $FF"),
                Is.EqualTo("Command:SET PersistentVariable:*persist Namespace:!L~ns Hex:$FF"));
        }

        [Test]
        public void Word_operators_and_brackets_are_marked()
        {
            Assert.That(
                Describe("ABS ( %x )"),
                Is.EqualTo("Operator:ABS Bracket:( UserVariable:%x Bracket:)"));
        }

        [Test]
        public void Command_matching_is_case_insensitive()
        {
            Assert.That(Describe("halt"), Is.EqualTo("Command:halt"));
        }

        [Test]
        public void An_unknown_hash_name_is_not_a_system_variable()
        {
            Assert.That(Describe("SET #BOGUS 1"), Is.EqualTo("Command:SET Number:1"));
        }

        [Test]
        public void Multiplication_with_a_variable_is_an_operator()
        {
            Assert.That(
                Describe("SET %x 2 * %y"),
                Is.EqualTo("Command:SET UserVariable:%x Number:2 Operator:* UserVariable:%y"));
        }

        [Test]
        public void Arithmetic_signs_are_operators()
        {
            Assert.That(
                Describe("SET %x 1+2"),
                Is.EqualTo("Command:SET UserVariable:%x Number:1 Operator:+ Number:2"));
        }
    }
}
