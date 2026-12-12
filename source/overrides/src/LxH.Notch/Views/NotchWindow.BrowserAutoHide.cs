using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace LxH.Notch.Views;

public partial class NotchWindow
{
    private static readonly HashSet<string> BrowserProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "brave", "chrome", "msedge", "opera", "opera_gx",
        "firefox", "vivaldi", "waterfox", "arc"
    };

    private readonly DispatcherTimer _browserAutoHideTimer = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private bool _hiddenByBrowserFocus;
    private bool _browserAutoHideArmed;
    private string? _lastForegroundProcess;

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetWindowThreadProcessId(IntPtr windowHandle, out uint processId);

    private static string? GetForegroundProcessName()
    {
        try
        {
            var handle = GetForegroundWindow();
            if (handle == IntPtr.Zero) return null;
            _ = GetWindowThreadProcessId(handle, out var processId);
            if (processId == 0) return null;
            using var process = Process.GetProcessById((int)processId);
            return process.ProcessName;
        }
        catch
        {
            return null;
        }
    }

    private static bool IsBrowserProcess(string? processName) =>
        processName is not null && BrowserProcessNames.Contains(processName);

    private static bool IsShellOrInstallerProcess(string? processName)
    {
        if (string.IsNullOrWhiteSpace(processName)) return true;

        return processName.Equals("explorer", StringComparison.OrdinalIgnoreCase)
            || processName.Equals("startmenuexperiencehost", StringComparison.OrdinalIgnoreCase)
            || processName.Equals("searchhost", StringComparison.OrdinalIgnoreCase)
            || processName.Equals("sihost", StringComparison.OrdinalIgnoreCase)
            || processName.Equals("applicationframehost", StringComparison.OrdinalIgnoreCase)
            || processName.Equals("shellhost", StringComparison.OrdinalIgnoreCase)
            || processName.Equals("msiexec", StringComparison.OrdinalIgnoreCase)
            || processName.StartsWith("is-", StringComparison.OrdinalIgnoreCase)
            || processName.Contains("setup", StringComparison.OrdinalIgnoreCase);
    }

    private void ConfigureBrowserAutoHideFeature()
    {
        BrowserAutoHideCheck.IsChecked = _settings.BrowserAutoHide;
        BrowserAutoHideCheck.Checked += BrowserAutoHideChanged;
        BrowserAutoHideCheck.Unchecked += BrowserAutoHideChanged;

        // Do not hide the Notch immediately when the user launches it while
        // a browser is already in the foreground. Keep it visible until the
        // user has switched to a non-browser app at least once; after that,
        // normal browser-aware auto-hide behaviour is armed.
        var initialForeground = GetForegroundProcessName();
        _browserAutoHideArmed = !_settings.BrowserAutoHide
            || (!IsBrowserProcess(initialForeground) && !IsShellOrInstallerProcess(initialForeground));

        _browserAutoHideTimer.Tick += (_, _) => UpdateBrowserAutoHideState();
        _browserAutoHideTimer.Start();
        UpdateBrowserAutoHideState();
    }

    private void BrowserAutoHideChanged(object sender, System.Windows.RoutedEventArgs e)
    {
        _settings.BrowserAutoHide = BrowserAutoHideCheck.IsChecked == true;
        _storage.Save(_settings);

        var foreground = GetForegroundProcessName();
        _browserAutoHideArmed = !_settings.BrowserAutoHide
            || (!IsBrowserProcess(foreground) && !IsShellOrInstallerProcess(foreground));
        UpdateBrowserAutoHideState();
    }

    private void UpdateBrowserAutoHideState()
    {
        if (_featuresAllowClose || !IsLoaded) return;

        var foreground = GetForegroundProcessName();
        _lastForegroundProcess = foreground;

        if (!_settings.BrowserAutoHide)
        {
            if (_hiddenByBrowserFocus)
            {
                _hiddenByBrowserFocus = false;
                Show();
                PositionAtTopCenter();
            }
            return;
        }

        // Launching from a browser must never make the newly installed app
        // appear broken or invisible. Arm the feature only after focus leaves
        // the browser; subsequent returns to a browser will hide the Notch.
        if (!_browserAutoHideArmed)
        {
            if (IsBrowserProcess(foreground) || IsShellOrInstallerProcess(foreground)) return;
            _browserAutoHideArmed = true;
            return;
        }

        var browserIsForeground = IsBrowserProcess(foreground);

        if (browserIsForeground && IsVisible)
        {
            _hiddenByBrowserFocus = true;
            Hide();
            return;
        }

        if (!browserIsForeground && _hiddenByBrowserFocus)
        {
            _hiddenByBrowserFocus = false;
            Show();
            PositionAtTopCenter();
        }
    }
}
