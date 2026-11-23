// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using EasyUO.Common.Text;

namespace EasyUO.Parser.Sql
{
    /// <summary>
    /// Port of <c>parser/EuoSql.pas</c>'s <c>TEuoSql</c>: one SQLite connection per interpreter,
    /// a row snapshot for SQL QUERY, and the <c>euo_vars</c> key-value table behind
    /// SQL SAVE/LOAD/DELETE.
    ///
    /// Nothing raises. Every failure -- a missing library, a failed open, a bad statement, a
    /// constraint -- ends up in <see cref="LastError"/>, which the interpreter publishes as
    /// <c>#SqlRes</c>. An exception here would stop the script thread, and EasyUO commands are
    /// silent on bad input.
    ///
    /// The connection is opened with a busy handler that waits up to five seconds for another
    /// connection's lock and a progress handler that aborts a running statement, both watching
    /// the interpreter's break flag. That is what makes STOP end a long query instead of leaving
    /// the executor to terminate the thread mid-SQLite.
    ///
    /// This class is used only by the script thread, and by the interpreter's Clear/Free while
    /// the script is stopped; nothing here is shared across threads.
    /// </summary>
    public sealed class SqlEngine : IDisposable
    {
        public const string NoLibraryError = "SQLite library not available";
        public const string NotOpenError = "no database open";
        public const string NoStatementError = "no SQL statement given";
        public const string NoFileError = "no database file given";

        private const int BusyTimeoutMs = 5000;

        private readonly Func<bool> isBreakRequested;
        private readonly List<string> columns = new List<string>();
        private readonly List<List<string>> rows = new List<List<string>>();

        private IntPtr db;
        private GCHandle self;
        private long busyStart;
        private long changes;
        private long lastId;
        private string lastError = string.Empty;

        public SqlEngine(Func<bool> isBreakRequested)
        {
            this.isBreakRequested = isBreakRequested ?? NeverBreak;
        }

        /// <summary>The snapshot's column names, already made variable-safe.</summary>
        public int ColCount
        {
            get { return columns.Count; }
        }

        /// <summary>The snapshot's row count.</summary>
        public int RowCount
        {
            get { return rows.Count; }
        }

        /// <summary>Rows affected by the last successful statement, as SQL CHANGES reports them.</summary>
        public long Changes
        {
            get { return changes; }
        }

        /// <summary>The last inserted row id after the last successful statement.</summary>
        public long LastID
        {
            get { return lastId; }
        }

        /// <summary>The last failure, or the empty string after a success.</summary>
        public string LastError
        {
            get { return lastError; }
        }

        public bool IsOpen
        {
            get { return db != IntPtr.Zero; }
        }

        /// <summary>
        /// Opens <paramref name="fileName"/>, closing any previous connection first. SQLite wants
        /// UTF-8 file names, so this is the one string in the SQL layer that is converted rather
        /// than passed as bytes. <c>:memory:</c> is a name like any other.
        /// </summary>
        public bool Open(string fileName)
        {
            Close();

            if (string.IsNullOrEmpty(fileName))
            {
                lastError = NoFileError;
                return false;
            }

            Sqlite.Api api = Sqlite.Functions;
            if (api == null)
            {
                lastError = NoLibraryError;
                return false;
            }

            IntPtr opened = IntPtr.Zero;
            IntPtr name = Sqlite.AllocUtf8Z(fileName);

            try
            {
                int result = api.OpenV2(
                    name,
                    out opened,
                    Sqlite.OPEN_READWRITE | Sqlite.OPEN_CREATE | Sqlite.OPEN_FULLMUTEX,
                    IntPtr.Zero);

                if (result != Sqlite.OK)
                {
                    if (opened != IntPtr.Zero)
                    {
                        lastError = Sqlite.FromZString(api.ErrMsg(opened));
                        api.CloseV2(opened);
                    }
                    else
                    {
                        lastError = "out of memory";
                    }

                    return false;
                }
            }
            finally
            {
                Marshal.FreeHGlobal(name);
            }

            self = GCHandle.Alloc(this);
            IntPtr user = GCHandle.ToIntPtr(self);

            api.BusyHandler(opened, BusyCallbackDelegate, user);
            api.ProgressHandler(opened, 1000, ProgressCallbackDelegate, user);

            db = opened;
            lastError = string.Empty;
            return true;
        }

        /// <summary>
        /// Closes the connection and clears the snapshot. <c>close_v2</c> rolls back a
        /// transaction the script left open, which is why Clear calls this.
        /// </summary>
        public void Close()
        {
            ClearSnapshot();

            if (db != IntPtr.Zero)
            {
                Sqlite.Api api = Sqlite.Functions;
                if (api != null)
                {
                    api.CloseV2(db);
                }
            }

            db = IntPtr.Zero;

            if (self.IsAllocated)
            {
                self.Free();
            }
        }

        public void Dispose()
        {
            Close();
        }

        /// <summary>
        /// Runs the first statement in <paramref name="statement"/>. Anything after its semicolon
        /// (an EasyUO comment, say) is ignored.
        ///
        /// When <paramref name="wantRows"/> is true the snapshot is replaced by the rows returned,
        /// even when the statement fails; when false the snapshot is left alone, so SQL EXEC does
        /// not disturb a preceding SQL QUERY. Variables are bound through <paramref name="getVar"/>
        /// and never pasted into the statement.
        /// </summary>
        public bool Run(string statement, bool wantRows, Func<string, string> getVar)
        {
            if (wantRows)
            {
                ClearSnapshot();
            }

            if (!CheckOpen())
            {
                return false;
            }

            Sqlite.Api api = Sqlite.Functions;
            List<string> names = new List<string>();
            string sql = SqlRewriteVars.Rewrite(statement, names);
            IntPtr sqlText = Sqlite.AllocLatin1Z(sql);

            try
            {
                IntPtr prepared = IntPtr.Zero;
                int result = api.PrepareV2(db, sqlText, sql.Length, out prepared, IntPtr.Zero);

                if (result != Sqlite.OK)
                {
                    SetDbError(api);
                    return false;
                }

                if (prepared == IntPtr.Zero)
                {
                    lastError = NoStatementError;
                    return false;
                }

                try
                {
                    if (getVar != null)
                    {
                        int parameters = api.BindParameterCount(prepared);
                        for (int i = 1; i <= parameters; i++)
                        {
                            if (i <= names.Count)
                            {
                                BindValue(api, prepared, i, getVar(names[i - 1]));
                            }
                        }
                    }

                    int columnCount = api.ColumnCount(prepared);
                    if (wantRows)
                    {
                        for (int i = 0; i < columnCount; i++)
                        {
                            string name = Sqlite.FromZString(api.ColumnName(prepared, i));
                            columns.Add(SafeColName(name, i));
                        }
                    }

                    int before = api.TotalChanges(db);
                    int step;

                    do
                    {
                        step = api.Step(prepared);

                        if (step == Sqlite.ROW && wantRows)
                        {
                            List<string> row = new List<string>(columnCount);
                            for (int i = 0; i < columnCount; i++)
                            {
                                row.Add(ColumnValue(api, prepared, i));
                            }

                            rows.Add(row);
                        }
                    }
                    while (step == Sqlite.ROW);

                    if (step != Sqlite.DONE)
                    {
                        SetDbError(api);

                        if (wantRows)
                        {
                            ClearSnapshot();
                        }

                        return false;
                    }

                    changes = (long)api.TotalChanges(db) - before;
                    lastId = api.LastInsertRowId(db);
                    lastError = string.Empty;
                    return true;
                }
                finally
                {
                    api.Finalize(prepared);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(sqlText);
            }
        }

        /// <summary>
        /// SQL SAVE: stores each <c>%</c> or <c>!var</c> under its lower-cased name, all inside one
        /// savepoint so the list is all-or-nothing. <paramref name="count"/> is the number written,
        /// or zero on failure.
        /// </summary>
        public bool KvSave(IList<string> names, Func<string, string> getVar, out int count)
        {
            count = 0;

            if (!KvPrepare(
                "INSERT OR REPLACE INTO euo_vars(name,value) VALUES(?1,?2)",
                out IntPtr statement,
                out Sqlite.Api api))
            {
                return false;
            }

            try
            {
                if (!Run("SAVEPOINT euo_save", false, null))
                {
                    return false;
                }

                for (int i = 0; i < names.Count; i++)
                {
                    api.Reset(statement);
                    BindValue(api, statement, 1, Latin1.AsciiLower(names[i]));
                    BindValue(api, statement, 2, getVar(names[i]));

                    if (api.Step(statement) != Sqlite.DONE)
                    {
                        SetDbError(api);
                        string error = lastError;

                        api.Reset(statement);
                        Run("ROLLBACK TO euo_save", false, null);
                        Run("RELEASE euo_save", false, null);

                        lastError = error;
                        count = 0;
                        return false;
                    }

                    count++;
                }

                api.Reset(statement);

                bool result = Run("RELEASE euo_save", false, null);
                if (!result)
                {
                    count = 0;
                }

                return result;
            }
            finally
            {
                api.Finalize(statement);
            }
        }

        /// <summary>
        /// SQL LOAD: one <c>Name=Value</c> line per variable found, in <paramref name="names"/>
        /// order. A name with no stored entry is left out, so the caller's variable is untouched.
        /// </summary>
        public bool KvLoad(IList<string> names, IList<string> values, out int count)
        {
            count = 0;
            values.Clear();

            if (!KvPrepare(
                "SELECT value FROM euo_vars WHERE name=?1",
                out IntPtr statement,
                out Sqlite.Api api))
            {
                return false;
            }

            try
            {
                for (int i = 0; i < names.Count; i++)
                {
                    api.Reset(statement);
                    BindValue(api, statement, 1, Latin1.AsciiLower(names[i]));

                    int result = api.Step(statement);
                    if (result == Sqlite.ROW)
                    {
                        values.Add(names[i] + "=" + ColumnValue(api, statement, 0));
                        count++;
                    }
                    else if (result != Sqlite.DONE)
                    {
                        SetDbError(api);
                        return false;
                    }
                }

                lastError = string.Empty;
                return true;
            }
            finally
            {
                api.Finalize(statement);
            }
        }

        /// <summary>SQL DELETE: removes the stored entries and counts the rows actually removed.</summary>
        public bool KvDelete(IList<string> names, out int count)
        {
            count = 0;

            if (!KvPrepare(
                "DELETE FROM euo_vars WHERE name=?1",
                out IntPtr statement,
                out Sqlite.Api api))
            {
                return false;
            }

            try
            {
                for (int i = 0; i < names.Count; i++)
                {
                    api.Reset(statement);
                    BindValue(api, statement, 1, Latin1.AsciiLower(names[i]));

                    if (api.Step(statement) != Sqlite.DONE)
                    {
                        SetDbError(api);
                        return false;
                    }

                    count += api.Changes(db);
                }

                lastError = string.Empty;
                return true;
            }
            finally
            {
                api.Finalize(statement);
            }
        }

        public string ColName(int column)
        {
            return columns[column];
        }

        /// <summary>A cell of the snapshot. Both indices are 0-based.</summary>
        public string Cell(int row, int column)
        {
            return rows[row][column];
        }

        private bool CheckOpen()
        {
            if (db != IntPtr.Zero)
            {
                return true;
            }

            lastError = NotOpenError;
            return false;
        }

        private bool KvPrepare(string sql, out IntPtr statement, out Sqlite.Api api)
        {
            statement = IntPtr.Zero;
            api = null;

            if (!CheckOpen())
            {
                return false;
            }

            if (!Run(
                "CREATE TABLE IF NOT EXISTS euo_vars(name TEXT PRIMARY KEY, value)",
                false,
                null))
            {
                return false;
            }

            api = Sqlite.Functions;
            IntPtr text = Sqlite.AllocLatin1Z(sql);

            try
            {
                int result = api.PrepareV2(db, text, sql.Length, out statement, IntPtr.Zero);
                if (result != Sqlite.OK)
                {
                    SetDbError(api);
                    return false;
                }

                return true;
            }
            finally
            {
                Marshal.FreeHGlobal(text);
            }
        }

        private void SetDbError(Sqlite.Api api)
        {
            lastError = db == IntPtr.Zero ? NotOpenError : Sqlite.FromZString(api.ErrMsg(db));
        }

        private void ClearSnapshot()
        {
            rows.Clear();
            columns.Clear();
        }

        /// <summary>
        /// <c>N/A</c> binds as NULL, a canonical integer binds as INTEGER so numeric ordering
        /// works, and everything else binds as TEXT byte for byte.
        /// </summary>
        private static void BindValue(Sqlite.Api api, IntPtr statement, int index, string value)
        {
            value = value ?? string.Empty;

            if (value == "N/A")
            {
                api.BindNull(statement, index);
                return;
            }

            if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long number)
                && number.ToString(CultureInfo.InvariantCulture) == value)
            {
                api.BindInt64(statement, index, number);
                return;
            }

            IntPtr text = Sqlite.AllocLatin1Z(value);

            try
            {
                api.BindText(statement, index, text, value.Length, Sqlite.Transient);
            }
            finally
            {
                Marshal.FreeHGlobal(text);
            }
        }

        /// <summary>NULL reads back as <c>N/A</c>, the same as an unset variable.</summary>
        private static string ColumnValue(Sqlite.Api api, IntPtr statement, int column)
        {
            if (api.ColumnType(statement, column) == Sqlite.NULL)
            {
                return "N/A";
            }

            IntPtr text = api.ColumnText(statement, column);   // must come before column_bytes
            int bytes = api.ColumnBytes(statement, column);
            return Sqlite.FromNativeBytes(text, bytes);
        }

        /// <summary>
        /// A column name as a variable name: every byte outside the name character set becomes
        /// '_', so <c>count(*)</c> is <c>count___</c> (use AS to pick a better one). An empty name
        /// becomes <c>colN</c>.
        /// </summary>
        private static string SafeColName(string name, int column)
        {
            string result = name ?? string.Empty;
            char[] characters = result.ToCharArray();

            for (int i = 0; i < characters.Length; i++)
            {
                if (!IsNameChar(characters[i]))
                {
                    characters[i] = '_';
                }
            }

            result = new string(characters);
            return result.Length == 0
                ? "col" + (column + 1).ToString(CultureInfo.InvariantCulture)
                : result;
        }

        private static bool IsNameChar(char value)
        {
            return (value >= '0' && value <= '9')
                || (value >= 'A' && value <= 'Z')
                || (value >= 'a' && value <= 'z')
                || value == '_';
        }

        private static bool NeverBreak()
        {
            return false;
        }

        ////////////////////////////////////////////////////////////////////////////////
        // SQLite callbacks. The delegates are static so SQLite never holds a pointer to a
        // temporary; the engine instance travels through the user pointer as a GCHandle.
        ////////////////////////////////////////////////////////////////////////////////

        private static readonly Sqlite.BusyCallback BusyCallbackDelegate = Busy;
        private static readonly Sqlite.ProgressCallback ProgressCallbackDelegate = Progress;

        private static int Busy(IntPtr user, int count)
        {
            SqlEngine engine = FromUser(user);
            if (engine == null)
            {
                return 0;
            }

            if (count == 0)
            {
                engine.busyStart = Environment.TickCount64;
            }

            if (engine.isBreakRequested())
            {
                return 0;
            }

            if (Environment.TickCount64 - engine.busyStart >= BusyTimeoutMs)
            {
                return 0;
            }

            System.Threading.Thread.Sleep(10);
            return 1;
        }

        private static int Progress(IntPtr user)
        {
            SqlEngine engine = FromUser(user);
            return engine != null && engine.isBreakRequested() ? 1 : 0;
        }

        private static SqlEngine FromUser(IntPtr user)
        {
            if (user == IntPtr.Zero)
            {
                return null;
            }

            return GCHandle.FromIntPtr(user).Target as SqlEngine;
        }
    }
}
