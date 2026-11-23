// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;

namespace EasyUO.Parser.Script
{
    /// <summary>
    /// A frame's "info" list: the open FOR/WHILE/IF blocks of that frame, each a text key (its own
    /// line number and a rendering of the statement) with the line number as the value.
    ///
    /// The Pascal kept this as a <c>TStringList</c> with <c>Objects</c>, kept in sorted order by
    /// hand -- <c>FindSortedPos</c> for the insertion point, then <c>Insert</c>/<c>InsertObject</c>,
    /// never <c>.Add</c> -- because FPC's <c>Sorted</c> mode also replaces on a duplicate. The
    /// interpreter's block bookkeeping searches it that way, and the search is a lower-bound one:
    /// the prefix it looks for ("5 ") is never an exact match against the full entry ("5 FOR X 10 +
    /// 6"), and only the returned index is used. <see cref="Keys"/> is what that search reads; the
    /// values stay alongside it.
    /// </summary>
    public sealed class ScriptInfoList
    {
        private readonly List<string> lines = new List<string>();
        private readonly List<uint> values = new List<uint>();

        public int Count
        {
            get { return lines.Count; }
        }

        /// <summary>The searchable keys, in sorted order.</summary>
        public IReadOnlyList<string> Keys
        {
            get { return lines; }
        }

        public string this[int index]
        {
            get { return lines[index]; }
        }

        /// <summary>The line number stored with entry <paramref name="index"/>.</summary>
        public uint ObjectAt(int index)
        {
            return values[index];
        }

        public void InsertObject(int index, string text, uint value)
        {
            lines.Insert(index, text);
            values.Insert(index, value);
        }

        /// <summary>Removes one entry; used when IF/FOR/WHILE replaces a block's record.</summary>
        public void Delete(int index)
        {
            lines.RemoveAt(index);
            values.RemoveAt(index);
        }

        public void Clear()
        {
            lines.Clear();
            values.Clear();
        }
    }

    /// <summary>
    /// Port of <c>parser/EuoScriptStack.pas</c>'s <c>TScriptList</c> (the original Delphi 7
    /// <c>parser/scripts.pas</c>): the run's frame state -- one frame per CALL level, each with its
    /// own script lines, its open-block info list, and its GOSUB stack.
    ///
    /// Three quirks are preserved on purpose, each one documented in the Pascal header because it
    /// is easy to "round off" by accident:
    ///
    ///   - <see cref="AddSub"/>'s steady-state cap is 1001 entries, not a round 1000. The cap check
    ///     runs *before* the level is incremented for that call, so the 1001st add still goes
    ///     through and only the 1002nd trims the oldest. A script with very deep GoSub recursion
    ///     can observe the exact depth at which entries start dropping.
    ///   - <see cref="DelCall"/> captures the return line before the frame goes, then recomputes the
    ///     GOSUB level from the parent frame -- the order the Pascal deleted its parallel lists in.
    ///   - <see cref="Clear"/> clears the base frame's info and GOSUB stacks but deliberately not
    ///     its script lines (a restart re-reads the file).
    ///
    /// <see cref="Scrs"/>, <see cref="ScrNames"/> and <see cref="CallLines"/> are read-only views
    /// on the same state, added during the Pascal migration for a call-stack panel: they let a
    /// caller enumerate the whole two-dimensional stack, not only the innermost frame's counts.
    /// </summary>
    public sealed class ScriptList
    {
        private struct SubEntry
        {
            public string Name;
            public uint Line;
        }

        private sealed class Frame
        {
            public readonly List<string> Scr = new List<string>();
            public readonly ScriptInfoList Info = new ScriptInfoList();
            public readonly List<SubEntry> Subs = new List<SubEntry>();
            public string Name = string.Empty;
            public uint CallLine;
        }

        /// <summary>The most GOSUB entries one frame keeps (see the class comment for the 1001).</summary>
        private const uint SubCap = 1000;

        private readonly List<Frame> frames = new List<Frame>();
        private uint subLevel;

        public ScriptList()
        {
            AddCall(0, "main");   // the lowest level
        }

        /// <summary>The innermost CALL level, 0 for the base frame.</summary>
        public uint CallLevel
        {
            get { return (uint)(frames.Count - 1); }
        }

        /// <summary>The innermost frame's GOSUB depth.</summary>
        public uint SubLevel
        {
            get { return subLevel; }
        }

        /// <summary>The innermost frame's script lines.</summary>
        public List<string> Scr
        {
            get { return frames[(int)CallLevel].Scr; }
        }

        /// <summary>The innermost frame's open-block list.</summary>
        public ScriptInfoList Info
        {
            get { return frames[(int)CallLevel].Info; }
        }

        /// <summary>The innermost frame's script name.</summary>
        public string ScrName
        {
            get { return frames[(int)CallLevel].Name; }
        }

        public List<string> Scrs(int level)
        {
            return frames[level].Scr;
        }

        public string ScrNames(int level)
        {
            return frames[level].Name;
        }

        /// <summary>
        /// The line the frame will return to when it ends. Frame 0 has no caller, so its value is 0
        /// and meaningless by design.
        /// </summary>
        public uint CallLines(int level)
        {
            return frames[level].CallLine;
        }

        /// <summary>Pushes a CALL frame that will return to <paramref name="oldLine"/>.</summary>
        public void AddCall(uint oldLine, string name)
        {
            Frame frame = new Frame();
            frame.Name = name ?? string.Empty;
            frame.CallLine = oldLine;
            frames.Add(frame);
            subLevel = 0;
        }

        /// <summary>Pops the innermost CALL frame, answering its return line (0 at the base frame).</summary>
        public uint DelCall()
        {
            if (CallLevel < 1)
            {
                return 0;
            }

            uint level = CallLevel;
            uint oldLine = frames[(int)level].CallLine;

            frames.RemoveAt((int)level);
            subLevel = (uint)frames[(int)CallLevel].Subs.Count;
            return oldLine;
        }

        /// <summary>Pushes a GOSUB frame onto the innermost CALL frame's stack.</summary>
        public void AddSub(uint oldLine, string name)
        {
            List<SubEntry> subs = frames[(int)CallLevel].Subs;

            SubEntry entry;
            entry.Name = name ?? string.Empty;
            entry.Line = oldLine;
            subs.Add(entry);

            if (subLevel > SubCap)
            {
                subs.RemoveAt(0);
            }
            else
            {
                subLevel++;
            }
        }

        /// <summary>Pops the innermost GOSUB frame, answering its return line (0 when there is none).</summary>
        public uint DelSub()
        {
            List<SubEntry> subs = frames[(int)CallLevel].Subs;
            if (subs.Count == 0)
            {
                return 0;
            }

            uint oldLine = subs[subs.Count - 1].Line;
            subs.RemoveAt(subs.Count - 1);
            subLevel = (uint)subs.Count;
            return oldLine;
        }

        /// <summary>
        /// Drops every frame above the base one; the base's script lines stay. The cached GOSUB
        /// level keeps whatever the last pop left it at -- the original did not reset it after
        /// clearing the base frame's stack either, so it can be stale until the next AddSub.
        /// </summary>
        public void Clear()
        {
            while (CallLevel > 0)
            {
                DelCall();
            }

            frames[0].Info.Clear();
            frames[0].Subs.Clear();
        }

        /// <summary>The innermost frame's GOSUB stack size (the accessors below take an explicit level).</summary>
        public int SubCount(int level)
        {
            return frames[level].Subs.Count;
        }

        public string SubName(int level, int index)
        {
            return frames[level].Subs[index].Name;
        }

        public uint SubLine(int level, int index)
        {
            return frames[level].Subs[index].Line;
        }
    }
}
