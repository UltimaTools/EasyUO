// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Windows.Forms;

namespace EasyUO.MenuDesigner
{
    /// <summary>
    /// Entry point of NeoEzUOMenuDesigner.exe: the MENU Designer's palette, structure tree,
    /// canvas, property inspector, script pane and preview.
    /// </summary>
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            ApplicationConfiguration.Initialize();
            Application.Run(new DesignerForm());
        }
    }
}
