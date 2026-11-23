// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using EasyUO.UoDll;
using NUnit.Framework;

namespace EasyUO.UoDll.Tests
{
    /// <summary>
    /// The external API's name tables, parameter masks and generic dispatch: the port of
    /// <c>uo/tables.pas</c> and <c>uo/uowrap.pas</c>. The engine side needs a client, so these
    /// tests use names whose answers do not.
    /// </summary>
    [TestFixture]
    public class UoWrapTests
    {
        private UoWrap wrap;

        [SetUp]
        public void SetUp()
        {
            wrap = new UoWrap();
        }

        [TearDown]
        public void TearDown()
        {
            wrap.Dispose();
        }

        [Test]
        public void The_tables_are_in_ordinal_order()
        {
            for (int i = 1; i < UoTables.Functions.Length; i++)
            {
                Assert.That(
                    string.CompareOrdinal(
                        UoTables.Functions[i - 1].Name, UoTables.Functions[i].Name),
                    Is.LessThanOrEqualTo(0),
                    "Functions row " + i);
            }

            for (int i = 1; i < UoTables.Commands.Length; i++)
            {
                Assert.That(
                    string.CompareOrdinal(
                        UoTables.Commands[i - 1].Name, UoTables.Commands[i].Name),
                    Is.LessThanOrEqualTo(0),
                    "Commands row " + i);
            }
        }

        private static Stack StackWith(string mask)
        {
            Stack stack = new Stack();
            stack.PushStrVal("Call");
            stack.PushStrVal("Click");

            for (int i = 0; i < mask.Length; i++)
            {
                if (mask[i] == 'b')
                {
                    stack.PushBoolean(true);
                }
                else
                {
                    stack.PushInteger(i);
                }
            }

            return stack;
        }

        [Test]
        public void A_name_with_several_signatures_picks_the_first_mask_that_fits()
        {
            int[] expected = { 45, 46, 47, 48, 49 };
            string[] masks = { "nn", "nnn", "nnnb", "nnnbbb", "nnbbbb" };

            for (int count = 2; count <= 6; count++)
            {
                Stack stack = StackWith(masks[count - 2]);

                try
                {
                    Assert.That(
                        UoLookup.Check(
                            "Click", stack, 3, UoTables.Functions, true, UoKind.Method),
                        Is.EqualTo(expected[count - 2]),
                        count + " parameters");
                }
                finally
                {
                    stack.SetTop(0);
                }
            }

            Stack many = StackWith("nnnbbbbb");

            try
            {
                Assert.That(
                    UoLookup.Check(
                        "Click", many, 3, UoTables.Functions, true, UoKind.Method),
                    Is.EqualTo(3),
                    "the full click");
            }
            finally
            {
                many.SetTop(0);
            }

            Stack none = StackWith("nnnnnnn");

            try
            {
                Assert.That(
                    UoLookup.Check(
                        "Click", none, 3, UoTables.Functions, true, UoKind.Method),
                    Is.EqualTo(UoLookup.ErrWrongPar),
                    "no click has seven parameters");
            }
            finally
            {
                none.SetTop(0);
            }
        }

        [Test]
        public void An_unknown_name_is_not_found_and_a_wrong_kind_is_refused()
        {
            Stack stack = new Stack();

            Assert.That(
                UoLookup.Check("Nope", stack, 3, UoTables.Functions, true, UoKind.ReadOnly),
                Is.EqualTo(UoLookup.ErrNotFound));

            Assert.That(
                UoLookup.Check("Click", stack, 3, UoTables.Functions, true, UoKind.ReadOnly),
                Is.EqualTo(UoLookup.ErrWrongPar));

            stack.SetTop(0);
        }

        [Test]
        public void Type_pushes_the_kind_and_every_mask()
        {
            wrap.Stack.PushStrVal("Type");
            wrap.Stack.PushStrVal("Click");

            Assert.That(wrap.Execute(), Is.EqualTo(UoWrap.ResOk));

            Assert.That(wrap.Stack.GetTop(), Is.EqualTo(7), "the kind and six masks");
            Assert.That(wrap.Stack.GetInteger(1), Is.EqualTo((int)UoKind.Method));

            List<string> masks = new List<string>();
            for (int i = 2; i <= 7; i++)
            {
                masks.Add(wrap.Stack.GetStringText(i));
            }

            Assert.That(masks, Does.Contain("nnnbbbbb"));
            Assert.That(masks, Does.Contain("nn"));
            Assert.That(masks, Does.Contain("nnnb"));
        }

        [Test]
        public void Get_reads_a_variable_without_a_client()
        {
            wrap.Stack.PushStrVal("Get");
            wrap.Stack.PushStrVal("AR");

            Assert.That(wrap.Stack.GetStringText(1), Is.EqualTo("Get"));
            Assert.That(wrap.Stack.GetStringText(2), Is.EqualTo("AR"));
            Assert.That(UoLookup.FindFirst(UoTables.Functions, "AR"), Is.EqualTo(0));
            Assert.That(
                UoLookup.Check(
                    "AR", wrap.Stack, 3, UoTables.Functions, false,
                    UoKind.ReadOnly, UoKind.ReadWrite),
                Is.EqualTo(206));
            Assert.That(
                UoLookup.Check(
                    "Get", wrap.Stack, 2, UoTables.Commands, true, UoKind.Command),
                Is.EqualTo(1));

            Assert.That(wrap.Execute(), Is.EqualTo(UoWrap.ResOk));
            Assert.That(wrap.Stack.GetTop(), Is.EqualTo(1));
            Assert.That(wrap.Stack.GetType(1), Is.EqualTo(Stack.T_NUMBER));

            wrap.Stack.SetTop(0);
            wrap.Stack.PushStrVal("Get");
            wrap.Stack.PushStrVal("CharName");

            Assert.That(wrap.Execute(), Is.EqualTo(UoWrap.ResOk));
            Assert.That(wrap.Stack.GetTop(), Is.EqualTo(1));
            Assert.That(wrap.Stack.GetType(1), Is.EqualTo(Stack.T_STRING));
        }

        [Test]
        public void Get_refuses_a_method_as_a_variable_and_an_unknown_name()
        {
            wrap.Stack.PushStrVal("Get");
            wrap.Stack.PushStrVal("Click");
            Assert.That(wrap.Execute(), Is.EqualTo(UoLookup.ErrWrongPar));

            wrap.Stack.SetTop(0);
            wrap.Stack.PushStrVal("Get");
            wrap.Stack.PushStrVal("NoSuchThing");
            Assert.That(wrap.Execute(), Is.EqualTo(UoLookup.ErrNotFound));
        }

        [Test]
        public void Set_refuses_a_read_only_variable()
        {
            wrap.Stack.PushStrVal("Set");
            wrap.Stack.PushStrVal("AR");
            wrap.Stack.PushInteger(5);

            Assert.That(wrap.Execute(), Is.EqualTo(UoLookup.ErrWrongPar));
        }

        [Test]
        public void Query_answers_the_introspection_commands()
        {
            Query("GetError", -1);
            Assert.That(wrap.Stack.GetStringText(1), Is.EqualTo("ERR_NOTFOUND"));

            wrap.Stack.SetTop(0);
            Query("GetError", 42);
            Assert.That(wrap.Stack.GetStringText(1), Is.EqualTo("ERR_UNKNOWNERR"));

            wrap.Stack.SetTop(0);
            Query("GetFeatures");
            Assert.That(wrap.Stack.GetStringText(1), Is.EqualTo("CEIKD"));

            wrap.Stack.SetTop(0);
            Query("GetCommands");
            List<string> commands = new List<string>();
            for (int i = 1; i <= wrap.Stack.GetTop(); i++)
            {
                commands.Add(wrap.Stack.GetStringText(i));
            }

            Assert.That(commands, Does.Contain("Call"));
            Assert.That(commands, Does.Not.Contain("SetDelay"), "queries are not commands");
            Assert.That(commands, Does.Not.Contain("GetKeywords"), "queries are not commands");

            wrap.Stack.SetTop(0);
            Query("GetKeywords");
            Assert.That(wrap.Stack.GetStringText(1), Is.EqualTo("AR"), "ordinal order");
            Assert.That(wrap.Stack.GetTop(), Is.EqualTo(UniqueFunctionCount()));

            wrap.Stack.SetTop(0);
            Query("GetInit");
            Assert.That(wrap.Stack.GetStringText(1), Does.Contain("setmetatable"));
        }

        private static int UniqueFunctionCount()
        {
            int count = 0;

            for (int i = 0; i < UoTables.Functions.Length; i++)
            {
                if (i == 0
                    || string.CompareOrdinal(
                        UoTables.Functions[i].Name, UoTables.Functions[i - 1].Name) != 0)
                {
                    count++;
                }
            }

            return count;
        }

        private void Query(string command, params object[] arguments)
        {
            wrap.Stack.PushStrVal(command);

            foreach (object argument in arguments)
            {
                if (argument is int number)
                {
                    wrap.Stack.PushInteger(number);
                }
                else if (argument is string text)
                {
                    wrap.Stack.PushStrVal(text);
                }
            }

            Assert.That(wrap.Query(), Is.EqualTo(UoWrap.ResOk), command);
        }

        [Test]
        public void Delay_uses_the_caller_s_callback()
        {
            bool called = false;
            IntPtr seenInfo = IntPtr.Zero;

            UoWrap.DelayProc callback = delegate(uint duration, IntPtr info)
            {
                called = true;
                seenInfo = info;
                return true;
            };

            IntPtr pointer = Marshal.GetFunctionPointerForDelegate(callback);

            wrap.Stack.PushStrVal("SetDelay");
            wrap.Stack.PushPointer(pointer);
            wrap.Stack.PushPointer(new IntPtr(1234));

            Assert.That(wrap.Query(), Is.EqualTo(UoWrap.ResOk));
            Assert.That(wrap.Delay(1), Is.True);
            Assert.That(called, Is.True);
            Assert.That(seenInfo, Is.EqualTo(new IntPtr(1234)));

            GC.KeepAlive(callback);
        }
    }
}
