// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.IO;
using EasyUO.Parser.Sql;
using NUnit.Framework;

namespace EasyUO.Parser.Tests
{
    /// <summary>
    /// Tests for <c>parser/EuoSql.pas</c>: the variable rewrite on its own, and the connection,
    /// binding, snapshot and key-value operations against a real SQLite library.
    ///
    /// The Pascal suite runs most of these through the interpreter; the interpreter is not ported
    /// yet, so the direct engine tests below cover the same contract, and the rewrite cases are
    /// lifted from the Pascal suite verbatim. Tests that need SQLite report themselves as ignored
    /// when neither <c>sqlite3.dll</c> nor Windows' <c>winsqlite3.dll</c> loads, the same way the
    /// Pascal tests did.
    /// </summary>
    [TestFixture]
    public class SqlTests
    {
        ////////////////////////////////////////////////////////////////////////////////
        // SqlRewriteVars
        ////////////////////////////////////////////////////////////////////////////////

        private static string Rewrite(string statement, out string[] names)
        {
            List<string> list = new List<string>();
            string result = SqlRewriteVars.Rewrite(statement, list);
            names = list.ToArray();
            return result;
        }

        [Test]
        public void Rewrite_leaves_operators_alone()
        {
            const string statement =
                "SELECT a % b, a%b, price*qty, price * qty, count(*), t.*, x != y, -%z FROM t";

            Assert.That(
                Rewrite(statement, out string[] names),
                Is.EqualTo("SELECT a % b, a%b, price*qty, price * qty, count(*), t.*, x != y, -?1 FROM t"));
            Assert.That(names, Is.EqualTo(new[] { "%z" }));
        }

        [Test]
        public void Rewrite_binds_variables_that_start_a_word()
        {
            Assert.That(
                Rewrite("INSERT INTO t VALUES(%petid, !owner, #charid, *g, %1)", out string[] names),
                Is.EqualTo("INSERT INTO t VALUES(?1, ?2, ?3, ?4, ?5)"));
            Assert.That(names, Is.EqualTo(new[] { "%petid", "!owner", "#charid", "*g", "%1" }));

            Assert.That(Rewrite("SELECT a %b", out names), Is.EqualTo("SELECT a ?1"));
            Assert.That(names, Is.EqualTo(new[] { "%b" }));

            Assert.That(Rewrite("WHERE a=%x OR b=%x", out names), Is.EqualTo("WHERE a=?1 OR b=?2"));
            Assert.That(names, Is.EqualTo(new[] { "%x", "%x" }));
        }

        [Test]
        public void Rewrite_skips_quotes_and_comments()
        {
            const string statement =
                "SELECT '%a', 'it''s %b', \"%c\", [%d], `%e` -- %f\n/* %g */ %h LIKE '%dog%'";

            Assert.That(
                Rewrite(statement, out string[] names),
                Is.EqualTo(
                    "SELECT '%a', 'it''s %b', \"%c\", [%d], `%e` -- %f\n/* %g */ ?1 LIKE '%dog%'"));
            Assert.That(names, Is.EqualTo(new[] { "%h" }));
        }

        [Test]
        public void An_unterminated_quote_or_comment_swallows_the_rest()
        {
            Assert.That(Rewrite("SELECT '%a", out string[] names), Is.EqualTo("SELECT '%a"));
            Assert.That(names, Is.Empty);

            Assert.That(Rewrite("SELECT /* %a", out names), Is.EqualTo("SELECT /* %a"));
            Assert.That(names, Is.Empty);

            Assert.That(Rewrite("SELECT [%a", out names), Is.EqualTo("SELECT [%a"));
            Assert.That(names, Is.Empty);
        }

        [Test]
        public void A_bracket_quote_has_no_doubled_escape()
        {
            Assert.That(Rewrite("[a]] %b", out string[] names), Is.EqualTo("[a]] ?1"));
            Assert.That(names, Is.EqualTo(new[] { "%b" }));
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Connection and statements
        ////////////////////////////////////////////////////////////////////////////////

        [Test]
        public void Opening_without_a_file_name_is_an_error()
        {
            using (SqlEngine engine = new SqlEngine(null))
            {
                Assert.That(engine.Open(string.Empty), Is.False);
                Assert.That(engine.LastError, Is.EqualTo(SqlEngine.NoFileError));
                Assert.That(engine.IsOpen, Is.False);
            }
        }

        [Test]
        public void Running_without_an_open_database_is_an_error()
        {
            using (SqlEngine engine = new SqlEngine(null))
            {
                Assert.That(engine.Run("SELECT 1", true, null), Is.False);
                Assert.That(engine.LastError, Is.EqualTo(SqlEngine.NotOpenError));
            }
        }

        [Test]
        public void A_round_trip_keeps_values_byte_for_byte()
        {
            const string tricky = "it's a,  b . c ; d %e";

            using (SqlEngine engine = OpenMemory())
            {
                Assert.That(
                    engine.Run("CREATE TABLE pets(id TEXT PRIMARY KEY, name TEXT, hp INTEGER)", false, null),
                    Is.True);
                Assert.That(
                    engine.Run("INSERT INTO pets VALUES(%petid, %tricky, %pethp)", false, Values),
                    Is.True);
                Assert.That(engine.Changes, Is.EqualTo(1));

                Assert.That(
                    engine.Run("SELECT name, hp FROM pets WHERE id = %petid", true, Values),
                    Is.True);

                Assert.That(engine.RowCount, Is.EqualTo(1));
                Assert.That(engine.ColCount, Is.EqualTo(2));
                Assert.That(engine.Cell(0, 0), Is.EqualTo(tricky));
                Assert.That(engine.Cell(0, 1), Is.EqualTo("42"));
                Assert.That(engine.LastError, Is.Empty);
            }
        }

        /// <summary>
        /// "100" and "9" bind as INTEGER, "007" does not (it is not canonical), and "N/A" binds as
        /// NULL. That is what makes ORDER BY numeric and typeof() report what the script expects.
        /// </summary>
        [Test]
        public void Integer_text_and_null_binding()
        {
            using (SqlEngine engine = OpenMemory())
            {
                Assert.That(
                    engine.Run("CREATE TABLE t(v)", false, null),
                    Is.True);

                Assert.That(engine.Run("INSERT INTO t VALUES(%a)", false, Values), Is.True);
                Assert.That(engine.Run("INSERT INTO t VALUES(%b)", false, Values), Is.True);
                Assert.That(engine.Run("INSERT INTO t VALUES(%c)", false, Values), Is.True);

                Assert.That(engine.Run("SELECT v FROM t ORDER BY v", true, null), Is.True);
                Assert.That(engine.Cell(0, 0), Is.EqualTo("9"), "numeric ORDER BY");

                Assert.That(
                    engine.Run(
                        "SELECT typeof(%a) AS ta, typeof(%c) AS tc, %c AS c, "
                        + "typeof(%unset) AS tn, %unset AS n",
                        true,
                        Values),
                    Is.True);

                Assert.That(engine.Cell(0, 0), Is.EqualTo("integer"));
                Assert.That(engine.Cell(0, 1), Is.EqualTo("text"), "non-canonical number stays text");
                Assert.That(engine.Cell(0, 2), Is.EqualTo("007"));
                Assert.That(engine.Cell(0, 3), Is.EqualTo("null"), "N/A binds as NULL");
                Assert.That(engine.Cell(0, 4), Is.EqualTo("N/A"), "NULL reads back as N/A");
            }
        }

        [Test]
        public void Row_navigation_and_counters()
        {
            using (SqlEngine engine = OpenMemory())
            {
                Assert.That(
                    engine.Run("CREATE TABLE t(n INTEGER PRIMARY KEY, s TEXT)", false, null),
                    Is.True);
                Assert.That(
                    engine.Run("INSERT INTO t(s) VALUES('one'), ('two'), ('three')", false, null),
                    Is.True);

                Assert.That(engine.Changes, Is.EqualTo(3));
                Assert.That(engine.LastID, Is.EqualTo(3));

                Assert.That(engine.Run("SELECT n, s FROM t ORDER BY n", true, null), Is.True);
                Assert.That(engine.RowCount, Is.EqualTo(3));
                Assert.That(engine.Cell(0, 1), Is.EqualTo("one"));
                Assert.That(engine.Cell(1, 1), Is.EqualTo("two"));

                Assert.That(engine.Run("UPDATE t SET s = 'x' WHERE n > 1", false, null), Is.True);
                Assert.That(engine.Changes, Is.EqualTo(2));
                Assert.That(engine.RowCount, Is.EqualTo(3), "an exec keeps the query snapshot");
                Assert.That(engine.Cell(1, 1), Is.EqualTo("two"));
            }
        }

        [Test]
        public void Column_names_become_variable_names()
        {
            using (SqlEngine engine = OpenMemory())
            {
                Assert.That(
                    engine.Run("SELECT count(*), 5 AS \"my col\", 6 AS Plain", true, null),
                    Is.True);

                Assert.That(engine.ColName(0), Is.EqualTo("count___"));
                Assert.That(engine.ColName(1), Is.EqualTo("my_col"));
                Assert.That(engine.ColName(2), Is.EqualTo("Plain"));
                Assert.That(engine.Cell(0, 0), Is.EqualTo("1"));
                Assert.That(engine.Cell(0, 1), Is.EqualTo("5"));
                Assert.That(engine.Cell(0, 2), Is.EqualTo("6"));
            }
        }

        [Test]
        public void Errors_land_in_last_error_and_a_failed_query_clears_the_snapshot()
        {
            using (SqlEngine engine = OpenMemory())
            {
                Assert.That(engine.Run("CREATE TABLE t(a)", false, null), Is.True);

                Assert.That(engine.Run("SELEC 1", false, null), Is.False);
                Assert.That(engine.LastError, Does.Contain("syntax error"));

                Assert.That(engine.Run("SELECT * FROM %table", true, Values), Is.False);
                Assert.That(engine.LastError, Is.Not.EqualTo("OK"));
                Assert.That(engine.RowCount, Is.Zero);

                Assert.That(engine.Run("SELECT 1", true, null), Is.True);
                Assert.That(engine.LastError, Is.Empty);
                Assert.That(engine.RowCount, Is.EqualTo(1));
            }
        }

        [Test]
        public void A_trailing_comment_and_continuation_are_ignored()
        {
            using (SqlEngine engine = OpenMemory())
            {
                Assert.That(
                    engine.Run("CREATE TABLE t(a, b) ; make the table", false, null),
                    Is.True);
                Assert.That(engine.Run("INSERT INTO t VALUES(1, 2)", false, null), Is.True);
                Assert.That(
                    engine.Run(
                        "SELECT a + b AS s FROM t ; a comment with %vars and an unclosed ' quote",
                        true,
                        null),
                    Is.True);

                Assert.That(engine.Cell(0, 0), Is.EqualTo("3"));
            }
        }

        [Test]
        public void Closing_drops_the_snapshot_and_the_connection()
        {
            using (SqlEngine engine = OpenMemory())
            {
                Assert.That(engine.Run("SELECT 1", true, null), Is.True);
                Assert.That(engine.RowCount, Is.EqualTo(1));

                engine.Close();

                Assert.That(engine.IsOpen, Is.False);
                Assert.That(engine.RowCount, Is.Zero);
                Assert.That(engine.ColCount, Is.Zero);
                Assert.That(engine.Run("SELECT 1", true, null), Is.False);
                Assert.That(engine.LastError, Is.EqualTo(SqlEngine.NotOpenError));
            }
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Key-value persistence
        ////////////////////////////////////////////////////////////////////////////////

        [Test]
        public void Save_load_and_delete_persist_across_connections()
        {
            string file = Path.Combine(
                Path.GetTempPath(), "euo_sql_" + Guid.NewGuid().ToString("N") + ".db");

            try
            {
                List<string> names = new List<string> { "%kills", "!x" };

                using (SqlEngine first = OpenFile(file))
                {
                    Assert.That(first.KvSave(names, Values, out int saved), Is.True);
                    Assert.That(saved, Is.EqualTo(2));
                }

                using (SqlEngine second = OpenFile(file))
                {
                    List<string> values = new List<string>();
                    Assert.That(
                        second.KvLoad(names, values, out int found),
                        Is.True);

                    Assert.That(found, Is.EqualTo(2));
                    Assert.That(
                        values,
                        Is.EqualTo(new[] { "%kills=twelve, or so", "!x=7" }));

                    Assert.That(
                        second.KvDelete(new List<string> { "%kills" }, out int deleted),
                        Is.True);
                    Assert.That(deleted, Is.EqualTo(1));

                    values.Clear();
                    Assert.That(second.KvLoad(names, values, out found), Is.True);
                    Assert.That(found, Is.EqualTo(1), "only the remaining entry loads");
                    Assert.That(values, Is.EqualTo(new[] { "!x=7" }));
                }
            }
            finally
            {
                File.Delete(file);
            }
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Stop
        ////////////////////////////////////////////////////////////////////////////////

        [Test]
        public void The_break_flag_interrupts_a_running_query()
        {
            bool breakRequested = false;

            using (SqlEngine engine = OpenMemory(delegate { return breakRequested; }))
            {
                Assert.That(engine.Run("CREATE TABLE t(a)", false, null), Is.True);

                breakRequested = true;

                Assert.That(
                    engine.Run(
                        "WITH RECURSIVE c(x) AS (SELECT 1 UNION ALL SELECT x+1 FROM c LIMIT 50000000) "
                        + "SELECT count(*) AS n FROM c",
                        true,
                        null),
                    Is.False);

                Assert.That(engine.LastError, Is.EqualTo("interrupted"));
                Assert.That(engine.RowCount, Is.Zero);
            }
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Helpers
        ////////////////////////////////////////////////////////////////////////////////

        private static string Values(string name)
        {
            switch (name)
            {
                case "%petid":
                    return "ABCDEF";
                case "%tricky":
                    return "it's a,  b . c ; d %e";
                case "%pethp":
                    return "42";
                case "%a":
                    return "100";
                case "%b":
                    return "9";
                case "%c":
                    return "007";
                case "%kills":
                    return "twelve, or so";
                case "!x":
                    return "7";
                default:
                    return "N/A";
            }
        }

        private static SqlEngine OpenMemory()
        {
            return Open(":memory:");
        }

        private static SqlEngine OpenMemory(Func<bool> isBreakRequested)
        {
            return Open(":memory:", isBreakRequested);
        }

        private static SqlEngine OpenFile(string file)
        {
            return Open(file);
        }

        private static SqlEngine Open(string name)
        {
            return Open(name, null);
        }

        private static SqlEngine Open(string name, Func<bool> isBreakRequested)
        {
            SqlEngine engine = new SqlEngine(isBreakRequested);
            if (engine.Open(name))
            {
                return engine;
            }

            string error = engine.LastError;
            engine.Dispose();

            if (error == SqlEngine.NoLibraryError)
            {
                Assert.Ignore(
                    "No SQLite library could be loaded (no sqlite3.dll next to the test exe, "
                    + "no winsqlite3.dll in System32).");
            }

            Assert.Fail("could not open " + name + ": " + error);
            return null;
        }
    }
}
