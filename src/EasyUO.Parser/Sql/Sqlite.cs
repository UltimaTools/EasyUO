// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using EasyUO.Common.Text;

namespace EasyUO.Parser.Sql
{
    /// <summary>
    /// The SQLite entry points behind <see cref="SqlEngine"/>, loaded lazily on the first SQL
    /// line a script runs.
    ///
    /// The original loads <c>&lt;exe&gt;\sqlite3.dll</c> if it exists, otherwise Windows' own
    /// <c>System32\winsqlite3.dll</c>, always by full path so the DLL search order cannot pick up
    /// a stray copy. <see cref="NativeLibrary"/> gives the same two steps. The library is never
    /// unloaded once loaded, and nothing here runs at startup.
    ///
    /// All strings crossing this boundary are byte strings. SQL text and bound values go in as
    /// the Latin-1 bytes the script language already carries; file names are the one exception,
    /// converted to UTF-8 because that is what SQLite's file API expects. Text coming back is read
    /// as bytes, not decoded as UTF-8, so a value round-trips exactly.
    /// </summary>
    internal static class Sqlite
    {
        internal const int OK = 0;
        internal const int ROW = 100;
        internal const int DONE = 101;
        internal const int NULL = 5;

        internal const int OPEN_READWRITE = 0x00000002;
        internal const int OPEN_CREATE = 0x00000004;
        internal const int OPEN_FULLMUTEX = 0x00010000;

        /// <summary><c>SQLITE_TRANSIENT</c>: SQLite copies the bound text, so the caller may free it.</summary>
        internal static readonly IntPtr Transient = new IntPtr(-1);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int OpenV2(IntPtr fileName, out IntPtr db, int flags, IntPtr vfs);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int CloseV2(IntPtr db);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int PrepareV2(
            IntPtr db, IntPtr sql, int length, out IntPtr statement, IntPtr tail);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int Step(IntPtr statement);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int Finalize(IntPtr statement);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int Reset(IntPtr statement);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int BindParameterCount(IntPtr statement);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int BindNull(IntPtr statement, int index);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int BindInt64(IntPtr statement, int index, long value);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int BindText(
            IntPtr statement, int index, IntPtr text, int length, IntPtr destructor);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int ColumnCount(IntPtr statement);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate IntPtr ColumnName(IntPtr statement, int column);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int ColumnType(IntPtr statement, int column);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate IntPtr ColumnText(IntPtr statement, int column);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int ColumnBytes(IntPtr statement, int column);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate IntPtr ErrMsg(IntPtr db);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int Changes(IntPtr db);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int TotalChanges(IntPtr db);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate long LastInsertRowId(IntPtr db);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int BusyCallback(IntPtr user, int count);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int ProgressCallback(IntPtr user);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int BusyHandler(IntPtr db, BusyCallback callback, IntPtr user);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int ProgressHandler(
            IntPtr db, int operations, ProgressCallback callback, IntPtr user);

        /// <summary>The bound entry points; non-null only after a successful load.</summary>
        internal sealed class Api
        {
            internal OpenV2 OpenV2;
            internal CloseV2 CloseV2;
            internal PrepareV2 PrepareV2;
            internal Step Step;
            internal Finalize Finalize;
            internal Reset Reset;
            internal BindParameterCount BindParameterCount;
            internal BindNull BindNull;
            internal BindInt64 BindInt64;
            internal BindText BindText;
            internal ColumnCount ColumnCount;
            internal ColumnName ColumnName;
            internal ColumnType ColumnType;
            internal ColumnText ColumnText;
            internal ColumnBytes ColumnBytes;
            internal ErrMsg ErrMsg;
            internal Changes Changes;
            internal TotalChanges TotalChanges;
            internal LastInsertRowId LastInsertRowId;
            internal BusyHandler BusyHandler;
            internal ProgressHandler ProgressHandler;

            internal bool Bind(IntPtr library)
            {
                OpenV2 = Get<OpenV2>(library, "sqlite3_open_v2");
                CloseV2 = Get<CloseV2>(library, "sqlite3_close_v2");
                PrepareV2 = Get<PrepareV2>(library, "sqlite3_prepare_v2");
                Step = Get<Step>(library, "sqlite3_step");
                Finalize = Get<Finalize>(library, "sqlite3_finalize");
                Reset = Get<Reset>(library, "sqlite3_reset");
                BindParameterCount = Get<BindParameterCount>(library, "sqlite3_bind_parameter_count");
                BindNull = Get<BindNull>(library, "sqlite3_bind_null");
                BindInt64 = Get<BindInt64>(library, "sqlite3_bind_int64");
                BindText = Get<BindText>(library, "sqlite3_bind_text");
                ColumnCount = Get<ColumnCount>(library, "sqlite3_column_count");
                ColumnName = Get<ColumnName>(library, "sqlite3_column_name");
                ColumnType = Get<ColumnType>(library, "sqlite3_column_type");
                ColumnText = Get<ColumnText>(library, "sqlite3_column_text");
                ColumnBytes = Get<ColumnBytes>(library, "sqlite3_column_bytes");
                ErrMsg = Get<ErrMsg>(library, "sqlite3_errmsg");
                Changes = Get<Changes>(library, "sqlite3_changes");
                TotalChanges = Get<TotalChanges>(library, "sqlite3_total_changes");
                LastInsertRowId = Get<LastInsertRowId>(library, "sqlite3_last_insert_rowid");
                BusyHandler = Get<BusyHandler>(library, "sqlite3_busy_handler");
                ProgressHandler = Get<ProgressHandler>(library, "sqlite3_progress_handler");

                return OpenV2 != null
                    && CloseV2 != null
                    && PrepareV2 != null
                    && Step != null
                    && Finalize != null
                    && Reset != null
                    && BindParameterCount != null
                    && BindNull != null
                    && BindInt64 != null
                    && BindText != null
                    && ColumnCount != null
                    && ColumnName != null
                    && ColumnType != null
                    && ColumnText != null
                    && ColumnBytes != null
                    && ErrMsg != null
                    && Changes != null
                    && TotalChanges != null
                    && LastInsertRowId != null
                    && BusyHandler != null
                    && ProgressHandler != null;
            }

            private static T Get<T>(IntPtr library, string name) where T : Delegate
            {
                if (!NativeLibrary.TryGetExport(library, name, out IntPtr address))
                {
                    return null;
                }

                return Marshal.GetDelegateForFunctionPointer<T>(address);
            }
        }

        private static readonly object Gate = new object();

        // 0 = not tried, 1 = loaded, -1 = neither library could be used.
        private static int state;
        private static Api api;

        /// <summary>True once a load has succeeded; never loads anything itself.</summary>
        internal static bool Loaded
        {
            get
            {
                lock (Gate)
                {
                    return state == 1;
                }
            }
        }

        /// <summary>The entry points, loading the library on first use. Null when unavailable.</summary>
        internal static Api Functions
        {
            get
            {
                lock (Gate)
                {
                    if (state == 0)
                    {
                        Load();
                    }

                    return api;
                }
            }
        }

        /// <summary>True when a usable library is available, trying the same two paths the original did.</summary>
        internal static bool Available()
        {
            return Functions != null;
        }

        private static void Load()
        {
            state = -1;

            string besideExe = Path.Combine(AppContext.BaseDirectory, "sqlite3.dll");
            if (TryLoad(besideExe))
            {
                state = 1;
                return;
            }

            string system = Path.Combine(Environment.SystemDirectory, "winsqlite3.dll");
            if (TryLoad(system))
            {
                state = 1;
            }
        }

        private static bool TryLoad(string path)
        {
            if (!File.Exists(path))
            {
                return false;
            }

            IntPtr library;
            try
            {
                if (!NativeLibrary.TryLoad(path, out library))
                {
                    return false;
                }
            }
            catch (Exception)
            {
                // A bad image or a missing dependency is "this path did not work", not a script
                // error. The next candidate still gets its turn.
                return false;
            }

            Api loaded = new Api();
            if (!loaded.Bind(library))
            {
                NativeLibrary.Free(library);
                return false;
            }

            api = loaded;
            return true;
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Byte strings at the boundary.
        ////////////////////////////////////////////////////////////////////////////////

        /// <summary>A NUL-terminated UTF-8 copy of a file name, for <c>sqlite3_open_v2</c>.</summary>
        internal static IntPtr AllocUtf8Z(string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text ?? string.Empty);
            IntPtr pointer = Marshal.AllocHGlobal(bytes.Length + 1);

            Marshal.Copy(bytes, 0, pointer, bytes.Length);
            Marshal.WriteByte(pointer, bytes.Length, 0);

            return pointer;
        }

        /// <summary>A NUL-terminated Latin-1 copy of a SQL statement or bound value.</summary>
        internal static IntPtr AllocLatin1Z(string text)
        {
            byte[] bytes = Latin1.ToBytes(text ?? string.Empty);
            IntPtr pointer = Marshal.AllocHGlobal(bytes.Length + 1);

            Marshal.Copy(bytes, 0, pointer, bytes.Length);
            Marshal.WriteByte(pointer, bytes.Length, 0);

            return pointer;
        }

        /// <summary>A NUL-terminated native string read as bytes.</summary>
        internal static string FromZString(IntPtr pointer)
        {
            if (pointer == IntPtr.Zero)
            {
                return string.Empty;
            }

            int length = 0;
            while (Marshal.ReadByte(pointer, length) != 0)
            {
                length++;
            }

            return FromNativeBytes(pointer, length);
        }

        /// <summary>A native buffer with an explicit length, read as bytes.</summary>
        internal static string FromNativeBytes(IntPtr pointer, int length)
        {
            if (pointer == IntPtr.Zero || length <= 0)
            {
                return string.Empty;
            }

            byte[] bytes = new byte[length];
            Marshal.Copy(pointer, bytes, 0, length);
            return Latin1.FromBytes(bytes);
        }
    }
}
