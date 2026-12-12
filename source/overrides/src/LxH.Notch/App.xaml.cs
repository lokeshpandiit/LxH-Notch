using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using LxH.Notch.Views;

namespace LxH.Notch;

public partial class App : Application
{
    private static readonly object LogLock = new();
    private static readonly string LogPath = BuildLogPath();
    private bool _errorDialogVisible;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnLastWindowClose;

        DispatcherUnhandledException += HandleDispatcherException;
        AppDomain.CurrentDomain.UnhandledException += HandleDomainException;
        TaskScheduler.UnobservedTaskException += HandleUnobservedTaskException;

        WriteLog($"Starting LxH Notch. Version={typeof(App).Assembly.GetName().Version}; OS={Environment.OSVersion}; 64BitProcess={Environment.Is64BitProcess}; BaseDirectory={AppContext.BaseDirectory}");

        try
        {
            // Create the main window explicitly so constructor/startup failures
            // are caught and written to a useful diagnostic log.
            var window = new NotchWindow();
            MainWindow = window;
            window.Show();
            WriteLog("Main Notch window created and Show() completed.");
        }
        catch (Exception ex)
        {
            WriteLog("FATAL STARTUP ERROR", ex);
            MessageBox.Show(
                $"LxH Notch could not start.\n\nA diagnostic log was saved here:\n{LogPath}\n\nShare that log to help identify the problem.",
                "LxH Notch — Startup Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(-1);
        }
    }

    private void HandleDispatcherException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        WriteLog("Dispatcher exception; app will remain open if WPF can recover.", e.Exception);
        e.Handled = true;

        if (_errorDialogVisible) return;
        _errorDialogVisible = true;
        try
        {
            MessageBox.Show(
                $"A Notch component encountered an error. The app will stay open where possible.\n\nDiagnostic log:\n{LogPath}",
                "LxH Notch — Component Error",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        finally
        {
            _errorDialogVisible = false;
        }
    }

    private static void HandleDomainException(object sender, UnhandledExceptionEventArgs e)
    {
        WriteLog($"Process-level unhandled exception. IsTerminating={e.IsTerminating}", e.ExceptionObject as Exception);
    }

    private static void HandleUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        WriteLog("Unobserved background task exception.", e.Exception);
        e.SetObserved();
    }

    private static string BuildLogPath()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var root = string.IsNullOrWhiteSpace(localAppData) ? Path.GetTempPath() : localAppData;
        return Path.Combine(root, "LxH Notch", "Logs", "startup.log");
    }

    private static void WriteLog(string message, Exception? exception = null)
    {
        var entry = $"[{DateTimeOffset.Now:O}] {message}{Environment.NewLine}"
            + (exception is null ? string.Empty : exception + Environment.NewLine);

        lock (LogLock)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
                File.AppendAllText(LogPath, entry, new UTF8Encoding(false));
            }
            catch
            {
                try
                {
                    File.AppendAllText(Path.Combine(Path.GetTempPath(), "LxH-Notch-startup.log"), entry, new UTF8Encoding(false));
                }
                catch
                {
                    // Diagnostics must never be able to crash the application.
                }
            }
        }
    }
}
