// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using EasyUO.Common.Text;

namespace EasyUO.Parser.Script
{
    /// <summary>A command handler: the interpreter's method for one keyword.</summary>
    public delegate void CommandHandler();

    /// <summary>One registered keyword: what to run, and whether it needs a client.</summary>
    public sealed class CommandEntry
    {
        public CommandEntry(CommandHandler handler, bool requiresClient)
        {
            Handler = handler;
            RequiresClient = requiresClient;
        }

        public CommandHandler Handler { get; private set; }

        public bool RequiresClient { get; private set; }
    }

    /// <summary>
    /// Port of <c>parser/EuoCommandRegistry.pas</c>: one name-to-handler table for both of the
    /// original parser's dispatch tables.
    ///
    /// The original ran two independent linear scans over disjoint keyword sets: <c>Cmd1</c> always,
    /// and <c>Cmd2</c> (<c>InterpretUO</c>) as well whenever a client was selected -- even if the
    /// first pass had matched. Here each command is registered once with a
    /// <see cref="CommandEntry.RequiresClient"/> flag (true for the original's 23 client commands),
    /// and <see cref="Dispatch"/> looks the word up once and runs it only when the flag is false or
    /// a client is selected. Because the keyword sets are disjoint, that is exactly the original's
    /// behaviour with one lookup instead of two.
    ///
    /// <c>StopCD</c> and <c>PlayCD</c> are meant to be registered with an explicit no-op handler:
    /// in the original they are recognised keywords (present in <c>Cmd1</c>) with no case label, so
    /// they are silent no-ops, not unknown words. Registering them keeps "recognised but does
    /// nothing" distinct from "not found" if the registry ever reports unknown commands.
    ///
    /// Names are ASCII-upper-cased at registration and lookup, so the comparison is ordinal and
    /// arithmetic rather than the locale-aware path the Pascal's <c>TStringList.Find</c> took --
    /// that path ran about six times per executed script line and showed up in the performance
    /// benchmark.
    /// </summary>
    public sealed class CommandRegistry
    {
        private readonly Dictionary<string, CommandEntry> names =
            new Dictionary<string, CommandEntry>(StringComparer.Ordinal);

        /// <summary>
        /// Registers one keyword. A duplicate (after upper-casing) raises, as the original's
        /// sorted list with <c>dupError</c> did -- a second registration is a table bug, not a
        /// silent replacement.
        /// </summary>
        public void Register(string name, CommandHandler handler, bool requiresClient = false)
        {
            names.Add(Latin1.AsciiUpper(name), new CommandEntry(handler, requiresClient));
        }

        /// <summary>
        /// Looks <paramref name="name"/> up (case-insensitively); if found and (not client-gated or
        /// <paramref name="clientSelected"/>), runs the handler and answers true. Otherwise --
        /// unknown, or found but gated with no client -- does nothing and answers false, which is
        /// the original's silent no-op in both cases; callers do not need to tell them apart.
        /// </summary>
        public bool Dispatch(string name, bool clientSelected)
        {
            if (!names.TryGetValue(Latin1.AsciiUpper(name), out CommandEntry entry))
            {
                return false;
            }

            if (entry.RequiresClient && !clientSelected)
            {
                return false;
            }

            entry.Handler();
            return true;
        }
    }
}
