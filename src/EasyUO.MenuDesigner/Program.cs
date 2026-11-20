using System;
using System.Windows.Forms;

namespace EasyUO.MenuDesigner
{
    /// <summary>
    /// Entry point of EUOMenuDesigner.exe: the script editor and live MENU
    /// preview. The Pascal designer's canvas and inspector are still to come.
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
