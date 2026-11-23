// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using EasyUO.Common.Text;

namespace EasyUO.UoDll
{
    /// <summary>
    /// Port of <c>uo/stack.pas</c>: the Lua-C-API-style value stack behind the external API.
    /// Values are one-based at the interface and negative indices count from the top, exactly as
    /// the Pascal comments describe; invalid indices answer the default and do nothing.
    ///
    /// Strings are kept in unmanaged, NUL-terminated buffers so <see cref="GetString"/> and
    /// <see cref="GetLString"/> can return the <c>PChar</c> the ABI promises. A reference push
    /// keeps the caller's pointer; a value push copies. The buffer is freed when the element is
    /// removed or the stack is cleared.
    /// </summary>
    public sealed class Stack
    {
        public const int T_NIL = 0;
        public const int T_BOOLEAN = 1;
        public const int T_POINTER = 2;
        public const int T_NUMBER = 3;
        public const int T_STRING = 4;

        private const int S_NIL = 0;
        private const int S_BOOLEAN = 1;
        private const int S_POINTER = 2;
        private const int S_INTEGER = 3;
        private const int S_DOUBLE = 4;
        private const int S_STRREF = 5;
        private const int S_LSTRREF = 6;
        private const int S_LSTRVAL = 7;

        private sealed class Element
        {
            public int Kind;
            public bool Bool;
            public int Integer;
            public double Double;
            public IntPtr Pointer;
            public IntPtr Value;
            public int Length;
        }

        private readonly List<Element> elements = new List<Element>();
        private int marker;

        public int GetTop()
        {
            return elements.Count;
        }

        public int GetType(int index)
        {
            if (!GetIndex(index, out int at))
            {
                return T_NIL;
            }

            switch (elements[at].Kind)
            {
                case S_BOOLEAN:
                    return T_BOOLEAN;

                case S_POINTER:
                    return T_POINTER;

                case S_INTEGER:
                case S_DOUBLE:
                    return T_NUMBER;

                case S_STRREF:
                case S_LSTRREF:
                case S_LSTRVAL:
                    return T_STRING;

                default:
                    return T_NIL;
            }
        }

        /// <summary>Moves the top element to <paramref name="index"/>, as the Pascal Insert did.</summary>
        public void Insert(int index)
        {
            if (!GetIndex(index, out int at) || elements.Count == 0)
            {
                return;
            }

            Element top = elements[elements.Count - 1];
            elements.RemoveAt(elements.Count - 1);
            elements.Insert(at, top);
        }

        public void PushNil()
        {
            Add(S_NIL);
        }

        public void PushBoolean(bool value)
        {
            Element element = Add(S_BOOLEAN);
            element.Bool = value;
        }

        public void PushPointer(IntPtr value)
        {
            Element element = Add(S_POINTER);
            element.Pointer = value;
        }

        public void PushPtrOrNil(IntPtr value)
        {
            if (value == IntPtr.Zero)
            {
                PushNil();
            }
            else
            {
                PushPointer(value);
            }
        }

        public void PushInteger(int value)
        {
            Element element = Add(S_INTEGER);
            element.Integer = value;
        }

        public void PushDouble(double value)
        {
            Element element = Add(S_DOUBLE);
            element.Double = value;
        }

        public void PushStrRef(IntPtr value)
        {
            Element element = Add(S_STRREF);
            element.Pointer = value;
        }

        public void PushStrVal(string value)
        {
            PushValueString(value, null);
        }

        /// <summary>Copies a caller's NUL-terminated byte string (the PChar the ABI passes).</summary>
        public void PushStrVal(IntPtr value)
        {
            PushStrVal(Latin1.FromZString(ReadCString(value)));
        }

        /// <summary>Copies a caller's counted byte string (an LStr).</summary>
        public void PushLStrVal(IntPtr value, int length)
        {
            if (value == IntPtr.Zero || length <= 0)
            {
                PushLStrVal(string.Empty, 0);
                return;
            }

            byte[] bytes = new byte[length];
            Marshal.Copy(value, bytes, 0, length);
            PushLStrVal(Latin1.FromBytes(bytes), length);
        }

        public void PushLStrRef(IntPtr value, int length)
        {
            Element element = Add(S_LSTRREF);
            element.Pointer = value;
            element.Length = length;
        }

        public void PushLStrVal(string value, int length)
        {
            PushValueString(value, length);
        }

        public void PushValue(int index)
        {
            if (!GetIndex(index, out int at))
            {
                return;
            }

            Element source = elements[at];
            Element copy = Add(source.Kind);

            switch (source.Kind)
            {
                case S_BOOLEAN:
                    copy.Bool = source.Bool;
                    break;

                case S_POINTER:
                    copy.Pointer = source.Pointer;
                    break;

                case S_INTEGER:
                    copy.Integer = source.Integer;
                    break;

                case S_DOUBLE:
                    copy.Double = source.Double;
                    break;

                case S_STRREF:
                    copy.Pointer = source.Pointer;
                    break;

                case S_LSTRREF:
                    copy.Pointer = source.Pointer;
                    copy.Length = source.Length;
                    break;

                case S_LSTRVAL:
                    copy.Length = source.Length;
                    copy.Value = Allocate(CopyBytes(source.Value, source.Length));
                    break;
            }
        }

        public bool GetBoolean(int index)
        {
            return GetIndex(index, out int at)
                && elements[at].Kind == S_BOOLEAN
                && elements[at].Bool;
        }

        public IntPtr GetPointer(int index)
        {
            return GetIndex(index, out int at) && elements[at].Kind == S_POINTER
                ? elements[at].Pointer
                : IntPtr.Zero;
        }

        public int GetInteger(int index)
        {
            if (!GetIndex(index, out int at))
            {
                return 0;
            }

            if (elements[at].Kind == S_INTEGER)
            {
                return elements[at].Integer;
            }

            return elements[at].Kind == S_DOUBLE ? (int)elements[at].Double : 0;
        }

        public double GetDouble(int index)
        {
            if (!GetIndex(index, out int at))
            {
                return 0;
            }

            if (elements[at].Kind == S_INTEGER)
            {
                return elements[at].Integer;
            }

            return elements[at].Kind == S_DOUBLE ? elements[at].Double : 0;
        }

        public IntPtr GetString(int index)
        {
            if (!GetIndex(index, out int at))
            {
                return IntPtr.Zero;
            }

            Element element = elements[at];

            if (element.Kind == S_STRREF || element.Kind == S_LSTRREF)
            {
                return element.Pointer;
            }

            return element.Kind == S_LSTRVAL ? element.Value : IntPtr.Zero;
        }

        public IntPtr GetLString(int index, out int length)
        {
            length = 0;

            if (!GetIndex(index, out int at))
            {
                return IntPtr.Zero;
            }

            Element element = elements[at];

            if (element.Kind == S_STRREF)
            {
                length = CStringLength(element.Pointer);
                return element.Pointer;
            }

            if (element.Kind == S_LSTRREF || element.Kind == S_LSTRVAL)
            {
                length = element.Length;
                return element.Kind == S_LSTRREF ? element.Pointer : element.Value;
            }

            return IntPtr.Zero;
        }

        /// <summary>A managed copy of a string element, for callers and tests.</summary>
        public string GetStringText(int index)
        {
            IntPtr pointer = GetString(index);
            return pointer == IntPtr.Zero ? string.Empty : Latin1.FromZString(ReadCString(pointer));
        }

        public void Remove(int index)
        {
            if (!GetIndex(index, out int at))
            {
                return;
            }

            Element element = elements[at];

            if (element.Kind == S_LSTRVAL && element.Value != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(element.Value);
            }

            elements.RemoveAt(at);
        }

        public void SetTop(int index)
        {
            GetIndex(index, out int at);

            if (at < -1)
            {
                at = -1;
            }

            while (elements.Count - 1 < at)
            {
                PushNil();
            }

            while (elements.Count - 1 > at)
            {
                Remove(-1);
            }
        }

        public void Mark()
        {
            marker = GetTop();
        }

        public void Clean()
        {
            for (int i = 1; i <= marker; i++)
            {
                Remove(1);
            }

            marker = 0;
        }

        public void MoveTo(Stack target, int index, int count)
        {
            if (!GetIndex(index, out int at))
            {
                return;
            }

            for (int i = 1; i <= count; i++)
            {
                if (at >= elements.Count)
                {
                    break;
                }

                Element element = elements[at];
                elements.RemoveAt(at);

                target.elements.Add(element);
            }
        }

        /// <summary>The one-based/negative index translation; false when it is out of range.</summary>
        private bool GetIndex(int index, out int at)
        {
            at = index >= 0 ? index - 1 : elements.Count + index;
            return at >= 0 && at < elements.Count;
        }

        private Element Add(int kind)
        {
            Element element = new Element();
            element.Kind = kind;
            elements.Add(element);
            return element;
        }

        private void PushValueString(string value, int? length)
        {
            byte[] bytes = Latin1.ToBytes(value ?? string.Empty);
            int count = length.HasValue ? Math.Min(length.Value, bytes.Length) : bytes.Length;

            Element element = Add(S_LSTRVAL);
            element.Length = count;
            element.Value = Allocate(bytes, count);
        }

        private static IntPtr Allocate(byte[] bytes)
        {
            return Allocate(bytes, bytes.Length);
        }

        private static IntPtr Allocate(byte[] bytes, int count)
        {
            IntPtr pointer = Marshal.AllocHGlobal(count + 1);
            Marshal.Copy(bytes, 0, pointer, count);
            Marshal.WriteByte(pointer, count, 0);
            return pointer;
        }

        private static byte[] CopyBytes(IntPtr pointer, int length)
        {
            byte[] bytes = new byte[length];

            if (pointer != IntPtr.Zero)
            {
                Marshal.Copy(pointer, bytes, 0, length);
            }

            return bytes;
        }

        private static byte[] ReadCString(IntPtr pointer)
        {
            int length = CStringLength(pointer);
            byte[] bytes = new byte[length];
            if (length > 0)
            {
                Marshal.Copy(pointer, bytes, 0, length);
            }

            return bytes;
        }

        private static int CStringLength(IntPtr pointer)
        {
            if (pointer == IntPtr.Zero)
            {
                return 0;
            }

            int length = 0;
            while (Marshal.ReadByte(pointer, length) != 0)
            {
                length++;
            }

            return length;
        }
    }
}
