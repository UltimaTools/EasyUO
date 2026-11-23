// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System.Collections.Generic;
using EasyUO.Parser.Script;
using NUnit.Framework;

namespace EasyUO.Parser.Tests
{
    /// <summary>
    /// Port of the Pascal <c>EuoExpressionTests.pas</c>: the script language's expression
    /// evaluator, one case per behaviour the extraction had to preserve.
    ///
    /// Most of these exist because the obvious "improvement" is wrong: normalising booleans to 0/1,
    /// making comparisons symmetric about string fallback, or turning unary <c>!</c> into a logical
    /// not. Each one is a case here.
    /// </summary>
    [TestFixture]
    public class ExpressionTests
    {
        private ParList tokens;

        [SetUp]
        public void SetUp()
        {
            tokens = new ParList();
        }

        /// <summary>Fills the list the way ParseLine does, through the already-ported token fill.</summary>
        private void Tok(params string[] words)
        {
            tokens.Clear();   // each call is a fresh expression, not an append
            ScriptWords.WordsToParList(words, tokens);
        }

        private long EvalInt(int first = 0)
        {
            Expression.Eval(tokens, first);
            return tokens[first].Int;
        }

        [Test]
        public void Addition()
        {
            Tok("2", "+", "3");
            Assert.That(EvalInt(), Is.EqualTo(5));
        }

        [Test]
        public void Multiplication_binds_tighter_than_addition()
        {
            Tok("2", "+", "3", "*", "4");
            Assert.That(EvalInt(), Is.EqualTo(14));
        }

        [Test]
        public void Parentheses_override_precedence()
        {
            Tok("(", "2", "+", "3", ")", "*", "4");
            Assert.That(EvalInt(), Is.EqualTo(20));
        }

        [Test]
        public void Nested_parentheses_resolve_from_the_inside()
        {
            Tok("(", "(", "1", "+", "2", ")", "*", "(", "3", "+", "4", ")", ")", "-", "1");
            Assert.That(EvalInt(), Is.EqualTo(20));
        }

        [Test]
        public void Division_by_zero_is_zero()
        {
            Tok("5", "/", "0");
            Assert.That(EvalInt(), Is.EqualTo(0));
        }

        [Test]
        public void Modulo_by_zero_is_zero()
        {
            Tok("5", "%", "0");
            Assert.That(EvalInt(), Is.EqualTo(0));
        }

        [Test]
        public void True_is_minus_one_not_one()
        {
            Tok("1", "=", "1");
            Assert.That(EvalInt(), Is.EqualTo(-1));

            Tok("1", "=", "2");
            Assert.That(EvalInt(), Is.EqualTo(0));
        }

        /// <summary>
        /// SET %y (%x + %x) where %x holds a comparison result: -1 + -1. An accidental 0/1
        /// normalisation breaks exactly this.
        /// </summary>
        [Test]
        public void A_boolean_result_can_be_added()
        {
            Tok("(", "1", "=", "1", ")", "+", "(", "1", "=", "1", ")");
            Assert.That(EvalInt(), Is.EqualTo(-2));
        }

        [Test]
        public void Equality_falls_back_to_a_case_insensitive_string_compare()
        {
            Tok("Hello", "=", "HELLO");
            Assert.That(EvalInt(), Is.EqualTo(-1));

            Tok("Hello", "=", "World");
            Assert.That(EvalInt(), Is.EqualTo(0));
        }

        [Test]
        public void Equality_is_numeric_when_both_sides_parse()
        {
            Tok("007", "=", "7");
            Assert.That(EvalInt(), Is.EqualTo(-1));
        }

        [Test]
        public void Less_than_is_false_when_not_both_numeric()
        {
            Tok("Apple", "<", "Banana");
            Assert.That(EvalInt(), Is.EqualTo(0), "< does not fall back to a string compare, unlike =");
        }

        [Test]
        public void Greater_than_is_false_when_not_both_numeric()
        {
            Tok("Banana", ">", "Apple");
            Assert.That(EvalInt(), Is.EqualTo(0));
        }

        [Test]
        public void Less_or_equal_accepts_both_spellings()
        {
            Tok("3", "<=", "3");
            Assert.That(EvalInt(), Is.EqualTo(-1));

            Tok("3", "=<", "3");
            Assert.That(EvalInt(), Is.EqualTo(-1), "=< is an alternate spelling");
        }

        [Test]
        public void Greater_or_equal_accepts_both_spellings()
        {
            Tok("3", ">=", "3");
            Assert.That(EvalInt(), Is.EqualTo(-1));

            Tok("3", "=>", "3");
            Assert.That(EvalInt(), Is.EqualTo(-1), "=> is an alternate spelling");
        }

        [Test]
        public void In_tests_substring_containment()
        {
            Tok("Cat", "IN", "Concatenate");
            Assert.That(EvalInt(), Is.EqualTo(-1));

            Tok("Dog", "IN", "Concatenate");
            Assert.That(EvalInt(), Is.EqualTo(0));
        }

        [Test]
        public void Not_in_is_the_negation()
        {
            Tok("Dog", "NOTIN", "Concatenate");
            Assert.That(EvalInt(), Is.EqualTo(-1));
        }

        [Test]
        public void And_is_bitwise()
        {
            Tok("-1", "&&", "-1");
            Assert.That(EvalInt(), Is.EqualTo(-1));

            Tok("-1", "&&", "0");
            Assert.That(EvalInt(), Is.EqualTo(0));
        }

        [Test]
        public void Or_is_bitwise_with_the_ascii_spelling()
        {
            Tok("0", "||", "-1");
            Assert.That(EvalInt(), Is.EqualTo(-1));
        }

        /// <summary>The alternate spelling is the two bytes 0xA6 0xA6, not the ASCII operator again.</summary>
        [Test]
        public void Or_is_bitwise_with_the_byte_sequence_spelling()
        {
            Tok("0", "\u00A6\u00A6", "-1");
            Assert.That(EvalInt(), Is.EqualTo(-1));
        }

        [Test]
        public void Unary_not_is_bitwise_not_on_the_boolean_encoding()
        {
            Tok("!", "0");
            Assert.That(EvalInt(), Is.EqualTo(-1));

            Tok("!", "-1");
            Assert.That(EvalInt(), Is.EqualTo(0));
        }

        /// <summary>Not normalised to a logical not: this is what the original does.</summary>
        [Test]
        public void Unary_not_on_a_non_boolean_is_a_raw_bitwise_not()
        {
            Tok("!", "5");
            Assert.That(EvalInt(), Is.EqualTo(-6));
        }

        [Test]
        public void Unary_abs()
        {
            Tok("ABS", "-5");
            Assert.That(EvalInt(), Is.EqualTo(5));
        }

        [Test]
        public void The_full_precedence_chain()
        {
            // ABS(-2) * 3 + 1 = 7 ; 7 <= 10 -> -1 ; -1 && -1 -> -1 ; -1 || 0 -> -1
            Tok("ABS", "-2", "*", "3", "+", "1", "<=", "10", "&&", "-1", "||", "0");
            Assert.That(EvalInt(), Is.EqualTo(-1));
        }
    }
}
