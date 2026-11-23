// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using EasyUO.Parser.Script;

namespace EasyUO.Parser.Menu
{
    /// <summary>
    /// The interpreter's view of a MENU implementation. The Pascal parser held a
    /// <c>TMenuObj</c> for EasyUO 1.5 and a <c>TMenu16</c> for 1.6 directly; this keeps the parser
    /// free of WinForms while the two logics, and their tests, live in <c>EasyUO.Menu</c>.
    ///
    /// <see cref="Run"/> is synchronous despite the thread hop: the script thread blocks until
    /// the main thread has run the whole MENU line, which is what makes MENU GET followed by
    /// <c>#MenuRes</c> work.
    /// </summary>
    public interface IMenuEngine
    {
        string MenuButton { get; set; }

        string MenuRes { get; set; }

        /// <summary>Reset to the state a new script starts with (Clear/ScriptStart).</summary>
        void Start();

        /// <summary>Take the window down before switching to the other logic.</summary>
        void Stop();

        /// <summary>Run one parsed MENU line, including its MENU keyword.</summary>
        void Run(ParList line);
    }
}
