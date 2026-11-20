using System;
using System.Windows.Forms;

namespace EasyUO.App
{
    /// <summary>
    /// Entry point of EasyUO.exe.
    ///
    /// Starts the editor shell. The Pascal main window's syntax highlighter,
    /// find dialog, completion and settings are still being ported.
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
