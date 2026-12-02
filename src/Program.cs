using System;
using System.Windows.Forms;
using Microsoft.Win32;

namespace NetTimeCheck
{
    internal static class Program
    {
        private const string FrameworkKey =
            @"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full";
        private const int Framework48Release = 528040;

        [STAThread]
        private static void Main()
        {
            if (!HasFramework48())
            {
                MessageBox.Show(
                    "NetTimeCheck needs .NET Framework 4.8 or newer."
                    + Environment.NewLine
                    + "Install .NET Framework 4.8 and try again.",
                    "NetTimeCheck",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += OnThreadException;
            AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;

            Application.Run(new MainForm());
        }

        private static bool HasFramework48()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(FrameworkKey))
                {
                    object release = key == null ? null : key.GetValue("Release");
                    return release is int && (int)release >= Framework48Release;
                }
            }
            catch (System.Security.SecurityException)
            {
                // Policy blocks the registry read; let the loader decide instead of
                // refusing to start on a machine that may well have 4.8.
                return true;
            }
        }

        private static void OnThreadException(object sender, System.Threading.ThreadExceptionEventArgs e)
        {
            ShowError(e.Exception);
        }

        private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            ShowError(e.ExceptionObject as Exception);
        }

        private static void ShowError(Exception ex)
        {
            MessageBox.Show(
                ex == null ? "Unexpected error." : ex.Message,
                "NetTimeCheck",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }
}
