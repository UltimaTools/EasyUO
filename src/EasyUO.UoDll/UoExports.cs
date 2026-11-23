// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace EasyUO.UoDll
{
    /// <summary>
    /// The <c>uo.dll</c> export surface: one thin call per <see cref="Stack"/> method, plus
    /// <c>Version</c>, <c>Open</c>, <c>Close</c>, <c>Query</c> and <c>Execute</c> (a port of
    /// <c>uo/uodef.pas</c>). The Pascal names its exports <c>_UOVersion@0</c> and so on; the
    /// decorated strings are kept as literal entry points for consumers that stored them.
    ///
    /// Handles are monotonic ids into a dictionary rather than object pointers: the ABI promises
    /// only an opaque pointer-sized value, and an id is also compatible with a caller that stored
    /// the old 32-bit handle. A call with an unknown handle does nothing; the Pascal would have
    /// dereferenced it.
    /// </summary>
    public static class UoExports
    {
        private static readonly object Sync = new object();
        private static readonly System.Collections.Generic.Dictionary<IntPtr, UoWrap> OpenWraps =
            new System.Collections.Generic.Dictionary<IntPtr, UoWrap>();
        private static long nextHandle;

        private static UoWrap Find(IntPtr handle)
        {
            lock (Sync)
            {
                return OpenWraps.TryGetValue(handle, out UoWrap wrap) ? wrap : null;
            }
        }

        ////////////////////////////////////////////////////////////////////////////////
        // The handle and the two generic calls.

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) }, EntryPoint = "_UOVersion@0")]
        public static int Version()
        {
            return UoApi.ApiVersion;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) }, EntryPoint = "_UOOpen@0")]
        public static IntPtr Open()
        {
            UoWrap wrap = new UoWrap();

            lock (Sync)
            {
                IntPtr handle = new IntPtr(++nextHandle);
                OpenWraps.Add(handle, wrap);
                return handle;
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) }, EntryPoint = "_UOClose@4")]
        public static void Close(IntPtr handle)
        {
            UoWrap wrap;

            lock (Sync)
            {
                if (!OpenWraps.TryGetValue(handle, out wrap))
                {
                    return;
                }

                OpenWraps.Remove(handle);
            }

            wrap.Dispose();
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) }, EntryPoint = "_UOQuery@4")]
        public static int Query(IntPtr handle)
        {
            UoWrap wrap = Find(handle);
            return wrap == null ? UoWrap.ErrGeneric : wrap.Query();
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) }, EntryPoint = "_UOExecute@4")]
        public static int Execute(IntPtr handle)
        {
            UoWrap wrap = Find(handle);
            return wrap == null ? UoWrap.ErrGeneric : wrap.Execute();
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Stack utilities.

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) }, EntryPoint = "_UOGetTop@4")]
        public static int GetTop(IntPtr handle)
        {
            return Find(handle)?.Stack.GetTop() ?? 0;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) }, EntryPoint = "_UOGetType@8")]
        public static int GetType(IntPtr handle, int index)
        {
            return Find(handle)?.Stack.GetType(index) ?? Stack.T_NIL;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) }, EntryPoint = "_UOInsert@8")]
        public static void Insert(IntPtr handle, int index)
        {
            Find(handle)?.Stack.Insert(index);
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Pushing.

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) }, EntryPoint = "_UOPushNil@4")]
        public static void PushNil(IntPtr handle)
        {
            Find(handle)?.Stack.PushNil();
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) }, EntryPoint = "_UOPushBoolean@8")]
        public static void PushBoolean(IntPtr handle, int value)
        {
            Find(handle)?.Stack.PushBoolean(value != 0);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) }, EntryPoint = "_UOPushPointer@8")]
        public static void PushPointer(IntPtr handle, IntPtr value)
        {
            Find(handle)?.Stack.PushPointer(value);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) }, EntryPoint = "_UOPushPtrOrNil@8")]
        public static void PushPtrOrNil(IntPtr handle, IntPtr value)
        {
            Find(handle)?.Stack.PushPtrOrNil(value);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) }, EntryPoint = "_UOPushInteger@8")]
        public static void PushInteger(IntPtr handle, int value)
        {
            Find(handle)?.Stack.PushInteger(value);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) }, EntryPoint = "_UOPushDouble@12")]
        public static void PushDouble(IntPtr handle, double value)
        {
            Find(handle)?.Stack.PushDouble(value);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) }, EntryPoint = "_UOPushStrRef@8")]
        public static void PushStrRef(IntPtr handle, IntPtr value)
        {
            Find(handle)?.Stack.PushStrRef(value);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) }, EntryPoint = "_UOPushStrVal@8")]
        public static void PushStrVal(IntPtr handle, IntPtr value)
        {
            UoWrap wrap = Find(handle);

            if (wrap != null)
            {
                wrap.Stack.PushStrVal(value);
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) }, EntryPoint = "_UOPushLStrRef@12")]
        public static void PushLStrRef(IntPtr handle, IntPtr value, int length)
        {
            Find(handle)?.Stack.PushLStrRef(value, length);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) }, EntryPoint = "_UOPushLStrVal@12")]
        public static void PushLStrVal(IntPtr handle, IntPtr value, int length)
        {
            UoWrap wrap = Find(handle);

            if (wrap != null)
            {
                wrap.Stack.PushLStrVal(value, length);
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) }, EntryPoint = "_UOPushValue@8")]
        public static void PushValue(IntPtr handle, int index)
        {
            Find(handle)?.Stack.PushValue(index);
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Reading.

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) }, EntryPoint = "_UOGetBoolean@8")]
        public static int GetBoolean(IntPtr handle, int index)
        {
            UoWrap wrap = Find(handle);
            return wrap != null && wrap.Stack.GetBoolean(index) ? -1 : 0;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) }, EntryPoint = "_UOGetPointer@8")]
        public static IntPtr GetPointer(IntPtr handle, int index)
        {
            return Find(handle)?.Stack.GetPointer(index) ?? IntPtr.Zero;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) }, EntryPoint = "_UOGetInteger@8")]
        public static int GetInteger(IntPtr handle, int index)
        {
            return Find(handle)?.Stack.GetInteger(index) ?? 0;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) }, EntryPoint = "_UOGetDouble@8")]
        public static double GetDouble(IntPtr handle, int index)
        {
            return Find(handle)?.Stack.GetDouble(index) ?? 0;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) }, EntryPoint = "_UOGetString@8")]
        public static IntPtr GetString(IntPtr handle, int index)
        {
            return Find(handle)?.Stack.GetString(index) ?? IntPtr.Zero;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) }, EntryPoint = "_UOGetLString@12")]
        public static unsafe IntPtr GetLString(IntPtr handle, int index, int* length)
        {
            UoWrap wrap = Find(handle);

            if (wrap == null)
            {
                if (length != null)
                {
                    *length = 0;
                }

                return IntPtr.Zero;
            }

            IntPtr pointer = wrap.Stack.GetLString(index, out int size);

            if (length != null)
            {
                *length = size;
            }

            return pointer;
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Removing and the marker.

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) }, EntryPoint = "_UORemove@8")]
        public static void Remove(IntPtr handle, int index)
        {
            Find(handle)?.Stack.Remove(index);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) }, EntryPoint = "_UOSetTop@8")]
        public static void SetTop(IntPtr handle, int index)
        {
            Find(handle)?.Stack.SetTop(index);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) }, EntryPoint = "_UOMark@4")]
        public static void Mark(IntPtr handle)
        {
            Find(handle)?.Stack.Mark();
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) }, EntryPoint = "_UOClean@4")]
        public static void Clean(IntPtr handle)
        {
            Find(handle)?.Stack.Clean();
        }
    }
}
