using System;
using System.Windows.Forms;

namespace EasyUO.App
{
    /// <summary>
    /// Entry point of NeoEzUO.exe.
    ///
    /// Starts the editor shell.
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
