using Microsoft.Win32;
using System;
using System.Windows;
using System.Windows.Threading;

namespace LxH.Notch.Views;

public partial class NotchWindow
{
    private bool _screenCompatibilityHooked;

    /// <summary>
    /// Re-clamps the floating Notch when Windows changes display topology.
    /// Per-Monitor-V2 DPI scaling is declared in app.manifest; WPF handles
    /// the DPI transition while this handler prevents an unplugged monitor
    /// from leaving the saved window position outside the new desktop.
    /// </summary>
    private void InitializeScreenCompatibility()
    {
        if (_screenCompatibilityHooked) return;

        try
        {
            SystemEvents.DisplaySettingsChanged += ScreenDisplaySettingsChanged;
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

        _ = Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
        {
            if (!IsLoaded || !IsVisible) return;

            // Re-target an active animation against the new desktop bounds.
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
            if (Width > safeWidth) Width = safeWidth;
            if (Height > safeHeight) Height = safeHeight;

            Left = Math.Clamp(Left, virtualLeft, virtualLeft + virtualWidth - safeWidth);
            Top = Math.Clamp(Top, virtualTop, virtualTop + virtualHeight - safeHeight);

            if (_settings.HasSavedNotchPosition)
            {
                _settings.NotchLeft = Left + (Width - _settings.NotchWidth) / 2d;
                _settings.NotchTop = Top;
                _storage.Save(_settings);
            }
        }));
    }

    private void ScreenCompatibility_Closed(object? sender, EventArgs e)
    {
        Closed -= ScreenCompatibility_Closed;
        if (!_screenCompatibilityHooked) return;
        SystemEvents.DisplaySettingsChanged -= ScreenDisplaySettingsChanged;
        _screenCompatibilityHooked = false;
    }
}
