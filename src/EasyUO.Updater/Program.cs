// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Windows.Forms;

namespace EasyUO.Updater
{
    /// <summary>
    /// Entry point of NeoEzUOUpdtr.exe. Placeholder shell until stage M5 replaces it
    /// with the port of tools/EUOUpdater/main.pas.
    /// </summary>
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            ApplicationConfiguration.Initialize();
            Application.Run(new MainForm());
        }
    }
}
