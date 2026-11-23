// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System.Collections.Generic;
using EasyUO.Parser.Script;
using NUnit.Framework;

namespace EasyUO.Parser.Tests
{
    /// <summary>
    /// Port of the Pascal <c>EuoScriptWordsTests.pas</c>: the interpreter's continuation join, its
    /// <c>.</c> and <c>,</c> glue with the substitution hook, <see cref="ScriptWords.IsVar"/>, and
    /// the token-list fill. The interpreter's own ParseLine, which calls the same code, is pinned
    /// separately by the interpreter tests and the golden corpus.
    /// </summary>
    [TestFixture]
    public class ScriptWordsTests
    {
        private readonly Dictionary<string, string> values = new Dictionary<string, string>();

        [SetUp]
        public void SetUp()
        {
            values.Clear();
            values["%i"] = "3";
            values["%list3"] = "third";
            values["%a"] = "A";
            values["%b"] = "B";
            values["#dot"] = ".";
            values["#comma"] = ",";
        }

        private string Subst(string word)
        {
            return values.TryGetValue(word, out string value) ? value : "N/A";
        }

        /// <summary>The line split on single spaces, glued, and joined back with '|'.</summary>
        private string Glue(string line, bool withSubst, bool keepFirstArg)
        {
            List<string> words = new List<string>(line.Split(' '));
            ScriptWords.GlueWords(words, withSubst ? (ScriptWords.Subst)Subst : null, keepFirstArg);
            return string.Join("|", words);
        }

        [Test]
        public void A_variable_word_is_a_sigil_and_a_name()
        {
            Assert.That(ScriptWords.IsVar("%a"), Is.True);
            Assert.That(ScriptWords.IsVar("#true"), Is.True);
            Assert.That(ScriptWords.IsVar("!x_1"), Is.True);
            Assert.That(ScriptWords.IsVar("*1"), Is.True);

            Assert.That(ScriptWords.IsVar("%"), Is.False, "a lone sigil");
            Assert.That(ScriptWords.IsVar("%a.b"), Is.False, "a dot inside");
            Assert.That(ScriptWords.IsVar("a%"), Is.False, "no sigil first");
            Assert.That(ScriptWords.IsVar("#a;"), Is.False, "a semicolon");
        }

        [Test]
        public void Continuation_lines_are_joined()
        {
            string[] lines = { "  menu text t 0 0 a b", "  + c", "+d", "menu show" };
            int index = 0;

            Assert.That(ScriptWords.JoinContinuation(lines, ref index), Is.EqualTo("menu text t 0 0 a b cd"));
            Assert.That(index, Is.EqualTo(3), "the first line not joined");
        }

        [Test]
        public void A_join_at_the_last_line_stops()
        {
            string[] lines = { "a", " halt " };
            int index = 1;

            Assert.That(ScriptWords.JoinContinuation(lines, ref index), Is.EqualTo("halt"));
            Assert.That(index, Is.EqualTo(2));
        }

        [Test]
        public void A_dot_glues_its_neighbours()
        {
            Assert.That(Glue("menu text a . b", false, false), Is.EqualTo("menu|text|ab"));
            Assert.That(Glue("menu a . b . c", false, false), Is.EqualTo("menu|abc"));
        }

        [Test]
        public void A_dot_at_an_edge_stays()
        {
            Assert.That(Glue(". a", false, false), Is.EqualTo(".|a"));
            Assert.That(Glue("a .", false, false), Is.EqualTo("a|."));
        }

        [Test]
        public void A_comma_glues_its_neighbours()
        {
            Assert.That(Glue("menu a , b", false, false), Is.EqualTo("menu|ab"));
            Assert.That(Glue("menu a ,", false, false), Is.EqualTo("menu|a|,"), "a last comma stays");
        }

        /// <summary>
        /// Three standalone commas in the right-to-left loop: the last two glue into ",b", which
        /// the first then glues onto "a".
        /// </summary>
        [Test]
        public void Consecutive_commas_glue_inward()
        {
            Assert.That(Glue("a , , , b", false, false), Is.EqualTo("a,b"));
        }

        [Test]
        public void Without_a_hook_nothing_is_substituted()
        {
            Assert.That(Glue("display %a %b", false, false), Is.EqualTo("display|%a|%b"));
        }

        /// <summary>"%list . %i": %i first, then the glue, then the glued %list3.</summary>
        [Test]
        public void The_array_idiom_substitutes_after_gluing()
        {
            Assert.That(Glue("display %list . %i", true, false), Is.EqualTo("display|third"));
        }

        [Test]
        public void The_first_argument_can_be_kept()
        {
            Assert.That(Glue("set %a %b", true, true), Is.EqualTo("set|%a|B"));
            Assert.That(Glue("set %a %b", true, false), Is.EqualTo("set|A|B"));
        }

        [Test]
        public void The_comma_pass_runs_after_substitution()
        {
            Assert.That(Glue("x %a , %b", true, false), Is.EqualTo("x|AB"), "the comma is discarded");
            Assert.That(Glue("x a #comma %b", true, false), Is.EqualTo("x|aB"), "a substituted comma glues");
        }

        /// <summary>The dot pass has already passed a word by the time it substitutes it.</summary>
        [Test]
        public void A_substituted_dot_is_not_glued()
        {
            Assert.That(Glue("x a #dot b", true, false), Is.EqualTo("x|a|.|b"));
        }

        [Test]
        public void The_token_list_is_filled_with_text_and_conversions()
        {
            List<string> words = new List<string>("menu,12,-5,abc,$FF".Split(','));
            ParList tokens = new ParList();

            ScriptWords.WordsToParList(words, tokens);

            Assert.That(tokens.Count, Is.EqualTo(5));
            Assert.That(tokens[0].StrU, Is.EqualTo("MENU"));
            Assert.That(tokens[1].IntValid && tokens[1].CardValid, Is.True);
            Assert.That(tokens[1].Int, Is.EqualTo(12));
            Assert.That(tokens[2].IntValid, Is.True);
            Assert.That(tokens[2].CardValid, Is.False);
            Assert.That(tokens[3].IntValid, Is.False);
            Assert.That(tokens[4].Int, Is.EqualTo(255));
        }
    }
}
