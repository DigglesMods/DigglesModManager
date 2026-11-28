using DigglesModManager.Properties;
using System;
using System.Windows.Forms;

namespace DigglesModManager
{
    public static class Program
    {
        /// <summary>
        /// Der Haupteinstiegspunkt für die Anwendung.
        /// </summary>
        [STAThread]
        public static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetHighDpiMode(HighDpiMode.SystemAware);
            Application.SetCompatibleTextRenderingDefault(false);
            // log all exceptions that are not handled anywhere else
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (sender, args) =>
            {
                Log.Error("Unhandled exception", args.Exception);
                Helpers.ShowErrorMessage(args.Exception.Message);
            };
            AppDomain.CurrentDomain.UnhandledException += (sender, args) =>
            {
                Log.Error("Unhandled exception (the mod manager is closed)", args.ExceptionObject as Exception);
            };
            try
            {
                Application.Run(new FormMain());
            }
            catch (System.IO.FileNotFoundException e)
            {
                Log.Error("Could not find a file", e);
                Helpers.ShowErrorMessage(Resources.FormMain_CouldNotFindFile.Replace("FILENAME", e.FileName));
            }

        }
    }
}
