// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;

namespace EasyUO.UoDll
{
    /// <summary>
    /// Port of the lookup half of <c>uo/tables.pas</c>: the name tables, the parameter-mask
    /// match, and <c>Check</c>, which picks the first row of a name whose kind and parameter
    /// mask fit the stack.
    ///
    /// The Pascal used a binary search over a CompareStr-sorted table because the table was
    /// large and the lookup happened per call; this port keeps the same row order and the same
    /// ordinal comparison, so the first matching row -- the one whose code decides -- is the
    /// same. A linear scan is enough here (171 rows) and cannot drift from the order.
    /// </summary>
    public static class UoLookup
    {
        /// <summary>No row of that name.</summary>
        public const int ErrNotFound = -1;

        /// <summary>The name exists, but no row has this kind or these parameters.</summary>
        public const int ErrWrongPar = -2;

        /// <summary>The name exists but its row is not a known kind.</summary>
        public const int ErrGeneric = -3;

        /// <summary>The first row with this name, or -1.</summary>
        public static int FindFirst(UoRow[] rows, string name)
        {
            for (int i = 0; i < rows.Length; i++)
            {
                if (string.CompareOrdinal(rows[i].Name, name) == 0)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>The next row in a run of equal names, or -1.</summary>
        public static int FindNext(UoRow[] rows, int first, int current)
        {
            if (first < 0 || current < 0 || current + 1 >= rows.Length)
            {
                return -1;
            }

            return string.CompareOrdinal(rows[current + 1].Name, rows[first].Name) == 0
                ? current + 1
                : -1;
        }

        /// <summary>
        /// <c>Check</c>: walks the rows of <paramref name="name"/> until one has an allowed kind
        /// and, when <paramref name="parameters"/> is set, a parameter mask the stack satisfies.
        /// Returns its code, or <see cref="ErrNotFound"/> / <see cref="ErrWrongPar"/>.
        /// </summary>
        public static int Check(
            string name, Stack stack, int index, UoRow[] rows,
            bool parameters, params UoKind[] allowed)
        {
            int first = FindFirst(rows, name);

            if (first < 0)
            {
                return ErrNotFound;
            }

            for (int at = first; at >= 0; at = FindNext(rows, first, at))
            {
                UoRow row = rows[at];

                bool kindOk = false;
                for (int i = 0; i < allowed.Length; i++)
                {
                    if (allowed[i] == row.Kind)
                    {
                        kindOk = true;
                        break;
                    }
                }

                if (!kindOk)
                {
                    continue;
                }

                if (parameters && !ParComp(stack, index, row.Parameters))
                {
                    continue;
                }

                return row.Code;
            }

            return ErrWrongPar;
        }

        /// <summary>
        /// <c>ParComp</c>: does the stack from <paramref name="index"/> on match the mask?
        /// <c>n</c> number, <c>b</c> boolean, <c>s</c> string, <c>p</c> pointer, <c>?</c> any
        /// value, <c>*</c> the rest of the stack, nothing left a successful end. A <c>-</c> or
        /// <c>[...]</c> accepts nil; the object-class form is unused by these tables.
        /// </summary>
        public static bool ParComp(Stack stack, int index, string mask)
        {
            int at = index;
            int j = 0;

            while (true)
            {
                if (j >= mask.Length)
                {
                    return stack.GetTop() == at - 1;
                }

                char want = mask[j];

                if (want == '?')
                {
                    j++;
                    at++;
                    continue;
                }

                if (want == '*')
                {
                    return stack.GetTop() >= at - 1;
                }

                switch (stack.GetType(at))
                {
                    case Stack.T_NIL:
                        if (want != '-')
                        {
                            if (want != '[')
                            {
                                return false;
                            }

                            do
                            {
                                j++;
                                if (j >= mask.Length)
                                {
                                    return false;
                                }
                            }
                            while (mask[j] != ']');
                        }

                        break;

                    case Stack.T_BOOLEAN:
                        if (want != 'b')
                        {
                            return false;
                        }

                        break;

                    case Stack.T_NUMBER:
                        if (want != 'n')
                        {
                            return false;
                        }

                        break;

                    case Stack.T_STRING:
                        if (want != 's')
                        {
                            return false;
                        }

                        break;

                    case Stack.T_POINTER:
                        if (want != 'p')
                        {
                            return false;
                        }

                        break;

                    default:
                        return false;
                }

                j++;
                at++;
            }
        }
    }
}
