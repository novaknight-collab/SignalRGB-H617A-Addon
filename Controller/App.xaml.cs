using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;

namespace H617AController;

public partial class App : System.Windows.Application
{
    private static readonly string LogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "H617AController", "app.log");

    public App()
    {
        DispatcherUnhandledException += (sender, args) =>
        {
            WriteLog("DISPATCHER UNHANDLED EXCEPTION", args.Exception.ToString());
            System.Windows.MessageBox.Show(args.Exception.ToString(), "H617A Controller Exception",
                System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            args.Handled = true;
        };

        AppDomain.CurrentDomain.UnhandledException += (sender, args) =>
        {
            WriteLog("APPDOMAIN UNHANDLED EXCEPTION", args.ExceptionObject?.ToString() ?? "(no details)");
        };

        TaskScheduler.UnobservedTaskException += (sender, args) =>
        {
            WriteLog("UNOBSERVED TASK EXCEPTION", args.Exception.ToString());
            args.SetObserved();
        };
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        bool backgroundStartup = e.Args.Any(a => a.Equals("--background", StringComparison.OrdinalIgnoreCase));
        WriteLog("APP START", $"Startup arguments: {string.Join(" ", e.Args)}; background startup: {backgroundStartup}");
        base.OnStartup(e);

        try
        {
            var window = new MainWindow();
            MainWindow = window;
            window.Closed += (_, _) =>
            {
                WriteLog("MAIN WINDOW CLOSED", "Window Closed event fired. Application shutdown mode: " + ShutdownMode);
            };
            window.Show();
            if (backgroundStartup)
            {
                window.Hide();
                WriteLog("BACKGROUND START", "Controller started hidden in the system tray.");
            }
            WriteLog("WINDOW SHOWN", "Main window Show() returned successfully.");
        }
        catch (Exception ex)
        {
            WriteLog("STARTUP FAILURE", ex.ToString());
            System.Windows.MessageBox.Show(ex.ToString(), "H617A Controller Startup Failure",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(-1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        WriteLog("APP EXIT", $"Exit code: {e.ApplicationExitCode}");
        base.OnExit(e);
    }

    public static void WriteLog(string title, string details = "")
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
            File.AppendAllText(LogPath,
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {title}\r\n{details}\r\n\r\n");
        }
        catch { }
    }

    public static string GetLogPath() => LogPath;
}