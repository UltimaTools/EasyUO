// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;

namespace EasyUO.Parser.Script
{
    /// <summary>One token of the current script line: the command word, then its arguments.</summary>
    public sealed class Par
    {
        /// <summary>The token as written.</summary>
        public string Str = string.Empty;

        /// <summary>The token upper-cased the way the interpreter compares commands.</summary>
        public string StrU = string.Empty;

        /// <summary>The token as a number, valid when <see cref="IntValid"/>.</summary>
        public long Int;

        public bool IntValid;

        public bool CardValid;
    }

    /// <summary>
    /// Port of <c>parser/EuoTokens.pas</c>'s <c>TParList</c> (itself the original Delphi 7
    /// <c>parser/param.pas</c> verbatim): one <see cref="Par"/> per token on the current script
    /// line, the command word at index 0 and its arguments after.
    ///
    /// The important behaviour is the out-of-range answer: rather than raising, the indexer
    /// returns one shared record that is reset on every out-of-range access (empty strings, -1,
    /// both validity flags false). Command handlers read optional trailing arguments without a
    /// bounds check, so a list of one token answers "no argument" for every later index -- and a
    /// handler that writes to such an answer writes to a scratch record, not the list, exactly as
    /// it did through the Pascal pointer.
    ///
    /// A negative index is the one case that raises, because the Pascal's own <c>TList</c> raised
    /// before <c>Get</c>'s bounds test could return the empty record. No caller in the interpreter
    /// ever passes one; the case is kept as it is rather than tidied.
    /// </summary>
    public sealed class ParList
    {
        private readonly List<Par> list = new List<Par>();
        private readonly Par empty = new Par();

        /// <summary>How many tokens the line has.</summary>
        public int Count
        {
            get { return list.Count; }
        }

        /// <summary>
        /// The token at <paramref name="index"/>, or -- past the end -- the shared empty record,
        /// freshly reset.
        /// </summary>
        public Par this[int index]
        {
            get
            {
                if (index < list.Count)
                {
                    return list[index];
                }

                empty.Str = string.Empty;
                empty.StrU = string.Empty;
                empty.Int = -1;
                empty.IntValid = false;
                empty.CardValid = false;
                return empty;
            }
        }

        public void AddNew()
        {
            InsertNew(list.Count);
        }

        public void InsertNew(int index)
        {
            list.Insert(index, new Par());
        }

        public void Delete(int index)
        {
            list.RemoveAt(index);
        }

        public void Clear()
        {
            list.Clear();
        }

        /// <summary>The last token; the line always has at least the command word.</summary>
        public Par Last
        {
            get { return list[list.Count - 1]; }
        }
    }
}
