using Microsoft.Win32;
using System;
using System.Windows;
using System.Windows.Threading;

namespace LxH.Notch.Views;

public partial class NotchWindow
{
    private readonly DispatcherTimer _displayChangeDebounceTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(250)
    };
    private bool _screenCompatibilityHooked;

    /// <summary>
    /// Coalesces bursts of display/DPI topology notifications so docking,
    /// monitor attach/remove and resolution changes produce one re-clamp.
    /// </summary>
    private void InitializeScreenCompatibility()
    {
        if (_screenCompatibilityHooked) return;
        try
        {
            SystemEvents.DisplaySettingsChanged += ScreenDisplaySettingsChanged;
            _displayChangeDebounceTimer.Tick += DisplayChangeDebounceTimer_Tick;
            IsVisibleChanged += ScreenCompatibility_VisibilityChanged;
            _screenCompatibilityHooked = true;
        }
        catch
        {
            // The app remains usable if Windows does not expose this notification.
        }

        Closed += ScreenCompatibility_Closed;
    }

    private void ScreenDisplaySettingsChanged(object? sender, EventArgs e)
    {
        if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            if (!IsLoaded || Dispatcher.HasShutdownStarted) return;
            _displayChangeDebounceTimer.Stop();
            _displayChangeDebounceTimer.Start();
        }));
    }

    private void ScreenCompatibility_VisibilityChanged(object? sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is not true || Dispatcher.HasShutdownStarted) return;
        _displayChangeDebounceTimer.Stop();
        _displayChangeDebounceTimer.Start();
    }

    private void DisplayChangeDebounceTimer_Tick(object? sender, EventArgs e)
    {
        _displayChangeDebounceTimer.Stop();
        if (!IsLoaded || !IsVisible || Dispatcher.HasShutdownStarted) return;

        // Re-target an active animation against the current virtual desktop.
        if (_notchTransitionTimer is not null)
        {
            AnimateNotchTransition(_expanded);
            return;
        }

        var virtualLeft = SystemParameters.VirtualScreenLeft;
        var virtualTop = SystemParameters.VirtualScreenTop;
        var virtualWidth = Math.Max(1, SystemParameters.VirtualScreenWidth);
        var virtualHeight = Math.Max(1, SystemParameters.VirtualScreenHeight);
        var safeWidth = Math.Min(Math.Max(1, Width), virtualWidth);
        var safeHeight = Math.Min(Math.Max(1, Height), virtualHeight);

        if (Math.Abs(Width - safeWidth) > 0.5) Width = safeWidth;
        if (Math.Abs(Height - safeHeight) > 0.5) Height = safeHeight;
        Left = Math.Clamp(Left, virtualLeft, virtualLeft + virtualWidth - safeWidth);
        Top = Math.Clamp(Top, virtualTop, virtualTop + virtualHeight - safeHeight);
        RefreshRuntimePollingCadence();

        if (_settings.HasSavedNotchPosition)
        {
            _settings.NotchLeft = Left + (Width - _settings.NotchWidth) / 2d;
            _settings.NotchTop = Top;
            _storage.Save(_settings);
        }
    }

    private void ScreenCompatibility_Closed(object? sender, EventArgs e)
    {
        Closed -= ScreenCompatibility_Closed;
        _displayChangeDebounceTimer.Stop();
        IsVisibleChanged -= ScreenCompatibility_VisibilityChanged;
        _displayChangeDebounceTimer.Tick -= DisplayChangeDebounceTimer_Tick;
        if (!_screenCompatibilityHooked) return;
        SystemEvents.DisplaySettingsChanged -= ScreenDisplaySettingsChanged;
        _screenCompatibilityHooked = false;
    }
}
