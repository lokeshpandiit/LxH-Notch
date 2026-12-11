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

    private void ConfigureBrowserAutoHideFeature()
    {
        BrowserAutoHideCheck.IsChecked = _settings.BrowserAutoHide;
        BrowserAutoHideCheck.Checked += BrowserAutoHideChanged;
        BrowserAutoHideCheck.Unchecked += BrowserAutoHideChanged;
        _browserAutoHideTimer.Tick += (_, _) => UpdateBrowserAutoHideState();
        _browserAutoHideTimer.Start();
        UpdateBrowserAutoHideState();
    }

    private void BrowserAutoHideChanged(object sender, System.Windows.RoutedEventArgs e)
    {
        _settings.BrowserAutoHide = BrowserAutoHideCheck.IsChecked == true;
        _storage.Save(_settings);
        UpdateBrowserAutoHideState();
    }

    private void UpdateBrowserAutoHideState()
    {
        if (_featuresAllowClose || !IsLoaded) return;

        var foreground = GetForegroundProcessName();
        _lastForegroundProcess = foreground;

        var browserIsForeground = _settings.BrowserAutoHide
            && foreground is not null
            && BrowserProcessNames.Contains(foreground);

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
