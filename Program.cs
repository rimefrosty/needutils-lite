using RimeToolsNext.UI;

namespace RimeToolsNext;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.ThreadException += (_, e) => Report(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Report(e.ExceptionObject as Exception);
        try
        {
            Application.Run(new MainForm());
        }
        finally
        {
            // The form has closed and every component has finished logging. Write the queued entries and close app.log.
            AppLog.Shutdown();
        }
    }

    static void Report(Exception? ex)
    {
        AppLog.Error("Unhandled exception", ex);
        MessageBox.Show(
            $"Something went wrong:\n\n{ex?.Message}\n\nDetails were written to:\n{AppPaths.LogFile}",
            AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
    }
}
