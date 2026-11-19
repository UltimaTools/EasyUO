using System;
using System.Windows.Forms;

namespace EasyUO.App
{
    /// <summary>
    /// Entry point of EasyUO.exe.
    ///
    /// Placeholder shell: stage M0 replaces this with the real main window (the
    /// port of easyuo/main.pas). It exists now so the project is a runnable
    /// WinExe and the WinForms toolchain is proven end to end.
    /// </summary>
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            ApplicationConfiguration.Initialize();
            Application.Run(new Form
            {
                Text = "EasyUO",
                Width = 800,
                Height = 600,
            });
        }
    }
}
