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
