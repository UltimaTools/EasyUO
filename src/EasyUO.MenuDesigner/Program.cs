using System;
using System.Windows.Forms;

namespace EasyUO.MenuDesigner
{
    /// <summary>
    /// Entry point of EUOMenuDesigner.exe. Placeholder shell until stage M5
    /// replaces it with the port of tools/EUOMenuDesigner/mdmain.pas.
    /// </summary>
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            ApplicationConfiguration.Initialize();
            Application.Run(new Form
            {
                Text = "EUO MENU Designer",
                Width = 1000,
                Height = 700,
            });
        }
    }
}
