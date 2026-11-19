using System;
using System.Windows.Forms;

namespace EasyUO.Updater
{
    /// <summary>
    /// Entry point of EUOUpdtr.exe. Placeholder shell until stage M5 replaces it
    /// with the port of tools/EUOUpdater/main.pas.
    /// </summary>
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            ApplicationConfiguration.Initialize();
            Application.Run(new Form
            {
                Text = "EUO Updater",
                Width = 700,
                Height = 500,
            });
        }
    }
}
