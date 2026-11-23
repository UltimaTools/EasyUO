// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using EasyUO.Parser.Script;
using NUnit.Framework;

namespace EasyUO.Parser.Tests
{
    /// <summary>
    /// Port of the Pascal <c>EuoVariablesTests.pas</c>: the variable lists and the three sigil
    /// spaces.
    ///
    /// The shared-namespace case is the one that matters most: it is written so that a future
    /// "cleanup" making the global store per-instance fails loudly instead of silently breaking
    /// every namespace in every script.
    /// </summary>
    [TestFixture]
    public class VariablesTests
    {
        [Test]
        public void A_variable_round_trips()
        {
            VarList list = new VarList();
            list.SetVar("FOO", "bar");

            Assert.That(list.GetVar("FOO"), Is.EqualTo("bar"));
        }

        [Test]
        public void Names_are_case_insensitive()
        {
            VarList list = new VarList();
            list.SetVar("Foo", "bar");

            Assert.That(list.GetVar("foo"), Is.EqualTo("bar"));
            Assert.That(list.GetVar("FOO"), Is.EqualTo("bar"));
        }

        [Test]
        public void An_unset_name_answers_NA()
        {
            VarList list = new VarList();
            Assert.That(list.GetVar("NEVERSET"), Is.EqualTo("N/A"));
        }

        [Test]
        public void Setting_a_name_twice_overwrites_it()
        {
            VarList list = new VarList();
            list.SetVar("X", "1");
            list.SetVar("X", "2");

            Assert.That(list.GetVar("X"), Is.EqualTo("2"));
        }

        [Test]
        public void Listing_vars_matches_the_prefix_and_strips_it()
        {
            VarList list = new VarList();
            list.SetVar("AB1", "1");
            list.SetVar("AB2", "2");
            list.SetVar("ZZ", "9");

            string listed = list.ListVars("AB");

            Assert.That(listed, Does.Contain("1"));
            Assert.That(listed, Does.Contain("2"));
            Assert.That(listed, Does.Not.Contain("9"), "non-matching prefix must not appear");
            Assert.That(listed, Does.Not.Contain("AB"), "the prefix is stripped");
        }

        [Test]
        public void Listing_vars_returns_names_not_values()
        {
            VarList list = new VarList();
            list.SetVar("NS~ITEM", "42");

            Assert.That(list.ListVars("NS~").Trim(), Is.EqualTo("ITEM"));
        }

        [Test]
        public void An_exact_delete_removes_only_that_name()
        {
            VarList list = new VarList();
            list.SetVar("AB", "1");
            list.SetVar("ABC", "2");

            list.DelVars("AB", true);

            Assert.That(list.GetVar("AB"), Is.EqualTo("N/A"));
            Assert.That(list.GetVar("ABC"), Is.EqualTo("2"), "the longer prefix match must survive");
        }

        [Test]
        public void A_prefix_delete_removes_every_match()
        {
            VarList list = new VarList();
            list.SetVar("AB1", "1");
            list.SetVar("AB2", "2");
            list.SetVar("ZZ", "9");

            list.DelVars("AB", false);

            Assert.That(list.GetVar("AB1"), Is.EqualTo("N/A"));
            Assert.That(list.GetVar("AB2"), Is.EqualTo("N/A"));
            Assert.That(list.GetVar("ZZ"), Is.EqualTo("9"));
        }

        [Test]
        public void The_user_sigil_routes_to_user_vars()
        {
            using (VarStore store = new VarStore())
            {
                store.SetVar("%myvar", "42");

                Assert.That(store.GetVar("%myvar"), Is.EqualTo("42"));
                Assert.That(store.UserVars.GetVar("%myvar"), Is.EqualTo("42"), "visible without the sigil too");
            }
        }

        [Test]
        public void The_namespace_sigil_round_trips()
        {
            using (VarStore store = new VarStore())
            {
                store.SetVar("!x", "hello");
                Assert.That(store.GetVar("!x"), Is.EqualTo("hello"));
            }
        }

        [Test]
        public void Namespaces_default_to_the_local_std()
        {
            using (VarStore store = new VarStore())
            {
                Assert.That(store.NSType, Is.EqualTo(NSType.Local), "defaults to local namespace type");
                Assert.That(store.NSName, Is.EqualTo("std"));

                store.SetVar("!x", "v");

                Assert.That(store.NSLocal.GetVar("!std~x"), Is.EqualTo("v"), "stored under !std~X");
            }
        }

        [Test]
        public void A_namespace_can_switch_between_local_and_global()
        {
            using (VarStore store = new VarStore())
            {
                store.NSName = "myns";
                store.NSType = NSType.Global;
                store.SetVar("!x", "g");

                Assert.That(store.NSGlobal.GetVar("!myns~x"), Is.EqualTo("g"));
                Assert.That(store.NSLocal.GetVar("!myns~x"), Is.EqualTo("N/A"));
            }
        }

        /// <summary>
        /// The critical one: the global namespace store is a real process-wide singleton, shared
        /// across independently created stores with no wiring.
        /// </summary>
        [Test]
        public void The_global_namespace_is_shared_across_instances()
        {
            using (VarStore first = new VarStore())
            using (VarStore second = new VarStore())
            {
                first.NSType = NSType.Global;
                second.NSType = NSType.Global;
                first.NSName = "shared";
                second.NSName = "shared";

                first.SetVar("!ping", "from-v1");

                Assert.That(second.GetVar("!ping"), Is.EqualTo("from-v1"));
            }
        }

        [Test]
        public void The_local_namespace_is_per_instance()
        {
            using (VarStore first = new VarStore())
            using (VarStore second = new VarStore())
            {
                first.SetVar("!local1", "only-in-v1");
                Assert.That(second.GetVar("!local1"), Is.EqualTo("N/A"));
            }
        }

        [Test]
        public void A_name_with_no_sigil_is_not_a_variable()
        {
            using (VarStore store = new VarStore())
            {
                store.SetVar("plain", "x");
                Assert.That(store.GetVar("plain"), Is.EqualTo("N/A"));
                Assert.That(store.GetVar(string.Empty), Is.EqualTo("N/A"));
            }
        }
    }
}
