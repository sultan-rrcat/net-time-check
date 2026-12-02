using System;
using System.Windows.Forms;


static class Program
{
    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        Application.ThreadException += (s, e) =>
        {
            Logger.Error("UI thread exception", e.Exception);
            MessageBox.Show(e.Exception.Message, "Error");
        };
        AppDomain.CurrentDomain.UnhandledException += (s, e) =>
        {
            Logger.Error("Unhandled exception", e.ExceptionObject as Exception);
        };
        Application.Run(new MainForm());
    }

}