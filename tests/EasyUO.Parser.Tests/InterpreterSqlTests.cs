// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using EasyUO.Parser.Script;
using EasyUO.Parser.Sql;
using NUnit.Framework;

namespace EasyUO.Parser.Tests
{
    /// <summary>
    /// The SQL command end to end through the interpreter, as the Pascal suite ran it: the engine
    /// is already covered on its own in <see cref="SqlTests"/>; these cases pin the line parsing,
    /// the #Sql* counters and the variable movement.
    /// </summary>
    [TestFixture]
    public class InterpreterSqlTests
    {
        private Interpreter interpreter;

        [SetUp]
        public void SetUp()
        {
            interpreter = new Interpreter(0);
            interpreter.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            interpreter.Dispose();
        }

        private void RequireSqlite()
        {
            using (SqlEngine probe = new SqlEngine(null))
            {
                if (probe.Open(":memory:"))
                {
                    return;
                }

                if (probe.LastError == SqlEngine.NoLibraryError)
                {
                    Assert.Ignore(
                        "No SQLite library could be loaded (no sqlite3.dll next to the test exe, "
                        + "no winsqlite3.dll in System32).");
                }

                Assert.Fail("could not open SQLite: " + probe.LastError);
            }
        }

        private void PlayScript(string script, int maxSteps = 500)
        {
            interpreter.ScrList.Scr.Clear();
            foreach (string line in script.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
            {
                interpreter.ScrList.Scr.Add(line);
            }

            interpreter.NextLine = 0;
            interpreter.ResInt = Interpreter.RES_OK;

            int steps = 0;
            while (interpreter.ResInt != Interpreter.RES_STOP
                && interpreter.ResInt != Interpreter.RES_CLOSE
                && steps < maxSteps)
            {
                interpreter.PlayLine();
                steps++;
            }
        }

        [Test]
        public void No_database_open_and_unknown_subcommands_land_in_sqlres()
        {
            PlayScript(
                "SQL EXEC CREATE TABLE t(a)\r\n"
                + "SET %after yes\r\n"
                + "SQL FROBNICATE now\r\n"
                + "HALT");

            Assert.That(interpreter.GetVar("%after"), Is.EqualTo("yes"));
            Assert.That(interpreter.GetVar("#SqlRes"), Is.EqualTo("unknown SQL command: FROBNICATE now"));
        }

        [Test]
        public void A_round_trip_keeps_values_byte_for_byte()
        {
            RequireSqlite();

            const string tricky = "it's a,  b . c ; d %e";

            interpreter.SetVar("%tricky", tricky);

            PlayScript(
                "SQL OPEN :memory:\r\n"
                + "SQL EXEC CREATE TABLE pets(id TEXT PRIMARY KEY, name TEXT, hp INTEGER)\r\n"
                + "SET %petid ABCDEF\r\n"
                + "SET %pethp 42\r\n"
                + "SQL EXEC INSERT INTO pets VALUES(%petid, %tricky, %pethp)\r\n"
                + "SQL QUERY SELECT name, hp FROM pets WHERE id = %petid\r\n"
                + "HALT");

            Assert.That(interpreter.GetVar("#SqlRes"), Is.EqualTo("OK"));
            Assert.That(interpreter.GetVar("#SqlCnt"), Is.EqualTo("1"));
            Assert.That(interpreter.GetVar("%name"), Is.EqualTo(tricky));
            Assert.That(interpreter.GetVar("%hp"), Is.EqualTo("42"));
        }

        [Test]
        public void Integer_text_and_null_binding()
        {
            RequireSqlite();

            PlayScript(
                "SQL OPEN :memory:\r\n"
                + "SQL EXEC CREATE TABLE t(v)\r\n"
                + "SET %a 100\r\n"
                + "SET %b 9\r\n"
                + "SET %c 007\r\n"
                + "SQL EXEC INSERT INTO t VALUES(%a)\r\n"
                + "SQL EXEC INSERT INTO t VALUES(%b)\r\n"
                + "SQL EXEC INSERT INTO t VALUES(%c)\r\n"
                + "SQL QUERY SELECT v FROM t ORDER BY v\r\n"
                + "SET %first %v\r\n"
                + "SQL QUERY SELECT typeof(%a) AS ta, typeof(%c) AS tc, %c AS c, "
                + "typeof(%unset) AS tn, %unset AS n\r\n"
                + "HALT");

            Assert.That(interpreter.GetVar("%first"), Is.EqualTo("9"));
            Assert.That(interpreter.GetVar("%ta"), Is.EqualTo("integer"));
            Assert.That(interpreter.GetVar("%tc"), Is.EqualTo("text"));
            Assert.That(interpreter.GetVar("%c"), Is.EqualTo("007"));
            Assert.That(interpreter.GetVar("%tn"), Is.EqualTo("null"));
            Assert.That(interpreter.GetVar("%n"), Is.EqualTo("N/A"));
        }

        [Test]
        public void Row_navigation_and_counters()
        {
            RequireSqlite();

            PlayScript(
                "SQL OPEN :memory:\r\n"
                + "SQL EXEC CREATE TABLE t(n INTEGER PRIMARY KEY, s TEXT)\r\n"
                + "SQL EXEC INSERT INTO t(s) VALUES('one'), ('two'), ('three')\r\n"
                + "SET %ins #SqlChanges\r\n"
                + "SET %lastid #SqlLastID\r\n"
                + "SQL QUERY SELECT n, s FROM t ORDER BY n\r\n"
                + "SET %r1 %s\r\n"
                + "SQL ROW 2\r\n"
                + "SET %r2 %s\r\n"
                + "SQL ROW 4\r\n"
                + "SET %bad #SqlRes\r\n"
                + "SET %still %s\r\n"
                + "SQL EXEC UPDATE t SET s = 'x' WHERE n > 1\r\n"
                + "HALT");

            Assert.That(interpreter.GetVar("%ins"), Is.EqualTo("3"));
            Assert.That(interpreter.GetVar("%lastid"), Is.EqualTo("3"));
            Assert.That(interpreter.GetVar("%r1"), Is.EqualTo("one"));
            Assert.That(interpreter.GetVar("%r2"), Is.EqualTo("two"));
            Assert.That(interpreter.GetVar("%bad"), Is.EqualTo("row 4 out of range (1..3)"));
            Assert.That(interpreter.GetVar("%still"), Is.EqualTo("two"));
            Assert.That(interpreter.GetVar("#SqlCnt"), Is.EqualTo("3"));
            Assert.That(interpreter.GetVar("#SqlChanges"), Is.EqualTo("2"));
        }

        [Test]
        public void Column_names_become_variable_names()
        {
            RequireSqlite();

            PlayScript(
                "SQL OPEN :memory:\r\n"
                + "SQL QUERY SELECT count(*), 5 AS \"my col\", 6 AS Plain\r\n"
                + "HALT");

            Assert.That(interpreter.GetVar("%count___"), Is.EqualTo("1"));
            Assert.That(interpreter.GetVar("%my_col"), Is.EqualTo("5"));
            Assert.That(interpreter.GetVar("%plain"), Is.EqualTo("6"));
        }

        [Test]
        public void Errors_land_in_sqlres_and_a_failed_query_clears_the_snapshot()
        {
            RequireSqlite();

            PlayScript(
                "SQL OPEN :memory:\r\n"
                + "SQL EXEC CREATE TABLE t(a)\r\n"
                + "SQL EXEC SELEC 1\r\n"
                + "SET %e1 #SqlRes\r\n"
                + "SET %table t\r\n"
                + "SQL QUERY SELECT * FROM %table\r\n"
                + "SET %e2 #SqlRes\r\n"
                + "SET %cnt #SqlCnt\r\n"
                + "SET %after yes\r\n"
                + "HALT");

            Assert.That(interpreter.GetVar("%e1"), Does.Contain("syntax error"));
            Assert.That(interpreter.GetVar("%e2"), Is.Not.EqualTo("OK"));
            Assert.That(interpreter.GetVar("%cnt"), Is.EqualTo("0"));
            Assert.That(interpreter.GetVar("%after"), Is.EqualTo("yes"));
        }

        [Test]
        public void A_trailing_comment_and_a_continuation_are_part_of_the_statement()
        {
            RequireSqlite();

            PlayScript(
                "SQL OPEN :memory:\r\n"
                + "SQL EXEC CREATE TABLE t(a, b) ; make the table\r\n"
                + "SQL EXEC INSERT INTO t VALUES(1,\r\n"
                + "+ 2)\r\n"
                + "SQL QUERY SELECT a + b AS s FROM t ; a comment with %vars and an unclosed ' quote\r\n"
                + "HALT");

            Assert.That(interpreter.GetVar("#SqlRes"), Is.EqualTo("OK"));
            Assert.That(interpreter.GetVar("%s"), Is.EqualTo("3"));
        }

        [Test]
        public void Save_load_and_delete_take_raw_variable_names()
        {
            RequireSqlite();

            PlayScript(
                "NAMESPACE LOCAL kv\r\n"
                + "SET %kills twelve\r\n"
                + "SET !x 7\r\n"
                + "SQL OPEN :memory:\r\n"
                + "SQL SAVE %KILLS !x ; persist them\r\n"
                + "SET %saved #SqlChanges\r\n"
                + "SET %kills gone\r\n"
                + "SQL LOAD %kills !x\r\n"
                + "SET %found #SqlChanges\r\n"
                + "SQL DELETE %kills\r\n"
                + "SET %deleted #SqlChanges\r\n"
                + "SQL LOAD %kills\r\n"
                + "HALT");

            Assert.That(interpreter.GetVar("#SqlRes"), Is.EqualTo("OK"));
            Assert.That(interpreter.GetVar("%saved"), Is.EqualTo("2"));
            Assert.That(interpreter.GetVar("%found"), Is.EqualTo("2"));
            Assert.That(interpreter.GetVar("%kills"), Is.EqualTo("twelve"));
            Assert.That(interpreter.GetVar("!x"), Is.EqualTo("7"));
            Assert.That(interpreter.GetVar("%deleted"), Is.EqualTo("1"));
            Assert.That(interpreter.GetVar("#SqlChanges"), Is.EqualTo("0"));
        }

        [Test]
        public void Clear_closes_the_database()
        {
            RequireSqlite();

            PlayScript("SQL OPEN :memory:\r\nHALT");
            Assert.That(interpreter.GetVar("#SqlRes"), Is.EqualTo("OK"));

            interpreter.Clear();

            PlayScript("SQL EXEC SELECT 1\r\nHALT");
            Assert.That(interpreter.GetVar("#SqlRes"), Is.EqualTo("no database open"));
        }

        [Test]
        public void The_break_flag_interrupts_a_running_query()
        {
            RequireSqlite();

            PlayScript("SQL OPEN :memory:\r\nHALT");

            interpreter.Brk = true;
            try
            {
                PlayScript(
                    "SQL QUERY WITH RECURSIVE c(x) AS (SELECT 1 UNION ALL SELECT x+1 FROM c "
                    + "LIMIT 50000000) SELECT count(*) AS n FROM c\r\n"
                    + "HALT");
            }
            finally
            {
                interpreter.Brk = false;
            }

            Assert.That(interpreter.GetVar("#SqlRes"), Is.EqualTo("interrupted"));
            Assert.That(interpreter.GetVar("#SqlCnt"), Is.EqualTo("0"));
        }
    }
}
