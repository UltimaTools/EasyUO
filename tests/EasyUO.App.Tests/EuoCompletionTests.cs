// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System.Collections.Generic;
using EasyUO.App.Editor;
using NUnit.Framework;

namespace EasyUO.App.Tests
{
    /// <summary>
    /// The completion vocabulary and its sub-command contexts. The popup itself is a thin
    /// no-activate listbox; these tests pin what it is given.
    /// </summary>
    [TestFixture]
    public class EuoCompletionTests
    {
        private static List<string> Build(string text, string lineBeforeCaret, out string prefix)
        {
            List<string> candidates = new List<string>();
            prefix = EuoCompletion.Build(text, lineBeforeCaret, candidates);
            return candidates;
        }

        [Test]
        public void An_empty_prefix_offers_the_language()
        {
            List<string> candidates = Build(string.Empty, "SET ", out string prefix);

            Assert.That(prefix, Is.Empty);
            Assert.That(candidates, Does.Contain("SET"));
            Assert.That(candidates, Does.Contain("MSG"));
            Assert.That(candidates, Does.Contain("#CHARPOSX"));
        }

        [Test]
        public void A_user_variable_is_found_in_the_script_text()
        {
            List<string> candidates = Build("SET %alpha 1\nSET %beta 2", "SET %", out string prefix);

            Assert.That(prefix, Is.EqualTo("%"));
            Assert.That(candidates, Does.Contain("%alpha"));
            Assert.That(candidates, Does.Contain("%beta"));
            Assert.That(candidates, Does.Not.Contain("SET"));
        }

        [Test]
        public void A_persistent_variable_is_found_too()
        {
            List<string> candidates = Build("SET *persist 1", "SET *p", out string prefix);

            Assert.That(prefix, Is.EqualTo("*p"));
            Assert.That(candidates, Does.Contain("*persist"));
        }

        [Test]
        public void Menu_offers_only_its_sub_commands()
        {
            List<string> candidates = Build("menu f", "menu f", out string prefix);

            Assert.That(prefix, Is.EqualTo("f"));
            Assert.That(candidates, Does.Contain("FONT"));
            Assert.That(candidates, Does.Contain("FORM"));
            Assert.That(candidates, Does.Not.Contain("MSG"));
        }

        [Test]
        public void A_second_level_menu_context_narrows_again()
        {
            List<string> candidates = Build("menu getprop f1 vi", "menu getprop f1 vi", out string prefix);

            Assert.That(prefix, Is.EqualTo("vi"));
            Assert.That(candidates, Does.Contain("VISIBLE"));
            Assert.That(candidates, Does.Not.Contain("FONT"));
        }

        [Test]
        public void A_path_context_offers_its_setting_words()
        {
            List<string> candidates = Build("path set mo", "path set mo", out string prefix);

            Assert.That(prefix, Is.EqualTo("mo"));
            Assert.That(candidates, Does.Contain("MODE"));
            Assert.That(candidates, Does.Contain("MOBILES"));
        }

        [Test]
        public void A_wildcard_sub_command_accepts_any_name()
        {
            List<string> candidates = Build("event skilllock str d", "event skilllock str d", out string prefix);

            Assert.That(prefix, Is.EqualTo("d"));
            Assert.That(candidates, Is.EquivalentTo(new[] { "DOWN" }));
        }

        [Test]
        public void A_context_with_no_matching_words_falls_back_to_the_language()
        {
            List<string> candidates = Build(string.Empty, "menu font %fontname", out string prefix);

            Assert.That(prefix, Is.EqualTo("%fontname"));
            Assert.That(candidates, Is.Empty);

            candidates = Build(string.Empty, "menu font z", out prefix);
            Assert.That(prefix, Is.EqualTo("z"));
            Assert.That(candidates, Is.Empty);
        }

        [Test]
        public void Matching_is_case_insensitive()
        {
            List<string> candidates = Build(string.Empty, "me", out string prefix);

            Assert.That(prefix, Is.EqualTo("me"));
            Assert.That(candidates, Does.Contain("MENU"));
        }
    }
}
