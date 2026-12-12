using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;

namespace LxH.Notch.Views;

public partial class NotchWindow
{
    private DispatcherTimer? _notchTransitionTimer;
    private int _notchTransitionVersion;

    /// <summary>
    /// Expands or collapses the floating Notch without changing its anchor point.
    /// The animation can be reversed mid-flight and keeps both views cross-faded
    /// so the compact content never stretches across the expanded surface.
    /// </summary>
    private void AnimateNotchTransition(bool expand)
    {
        if (_settings.ReduceMotion)
        {
            ApplyNotchTransitionImmediately(expand);
            return;
        }
        var reversing = _notchTransitionTimer is not null;
        var startLeft = Left;
        var startTop = Top;
        var startWidth = Math.Max(1, Width);
        var startHeight = Math.Max(1, Height);
        var startCompactOpacity = reversing ? CompactView.Opacity : (_expanded ? 0d : 1d);
        var startExpandedOpacity = reversing ? ExpandedView.Opacity : (_expanded ? 1d : 0d);

        _notchTransitionTimer?.Stop();
        _notchTransitionTimer = null;

        _expanded = expand;
        RefreshRuntimePollingCadence();
        CompactView.Visibility = Visibility.Visible;
        ExpandedView.Visibility = Visibility.Visible;
        CompactView.Opacity = startCompactOpacity;
        ExpandedView.Opacity = startExpandedOpacity;
        ApplyAppTheme();

        var virtualLeft = SystemParameters.VirtualScreenLeft;
        var virtualTop = SystemParameters.VirtualScreenTop;
        var virtualWidth = Math.Max(1, SystemParameters.VirtualScreenWidth);
        var virtualHeight = Math.Max(1, SystemParameters.VirtualScreenHeight);

        var targetWidth = Math.Min(expand ? 620d : _settings.NotchWidth, virtualWidth);
        var targetHeight = Math.Min(expand ? 430d : _settings.NotchHeight, virtualHeight);
        targetWidth = Math.Max(1, targetWidth);
        targetHeight = Math.Max(1, targetHeight);

        // Keep the compact pill's centre fixed while the expanded surface grows
        // in both directions. Clamp to the current virtual desktop, including
        // monitors positioned left or above the primary display.
        var anchorX = startLeft + (startWidth / 2);
        var targetLeft = Math.Clamp(anchorX - (targetWidth / 2), virtualLeft, virtualLeft + virtualWidth - targetWidth);
        var targetTop = Math.Clamp(startTop, virtualTop, virtualTop + virtualHeight - targetHeight);

        var durationMs = expand ? 260d : 220d;
        var clock = Stopwatch.StartNew();
        var version = ++_notchTransitionVersion;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _notchTransitionTimer = timer;

        timer.Tick += (_, _) =>
        {
            if (version != _notchTransitionVersion)
            {
                timer.Stop();
                return;
            }

            var progress = Math.Clamp(clock.Elapsed.TotalMilliseconds / durationMs, 0d, 1d);
            var eased = 1d - Math.Pow(1d - progress, 3d);
            Left = Lerp(startLeft, targetLeft, eased);
            Top = Lerp(startTop, targetTop, eased);
            Width = Lerp(startWidth, targetWidth, eased);
            Height = Lerp(startHeight, targetHeight, eased);

            var fadeProgress = Math.Clamp(progress / 0.78d, 0d, 1d);
            CompactView.Opacity = Lerp(startCompactOpacity, expand ? 0d : 1d, fadeProgress);
            ExpandedView.Opacity = Lerp(startExpandedOpacity, expand ? 1d : 0d, fadeProgress);

            if (progress < 1d) return;

            timer.Stop();
            if (version != _notchTransitionVersion) return;
            if (ReferenceEquals(_notchTransitionTimer, timer))
                _notchTransitionTimer = null;

            Left = targetLeft;
            Top = targetTop;
            Width = targetWidth;
            Height = targetHeight;
            CompactView.Opacity = expand ? 0d : 1d;
            ExpandedView.Opacity = expand ? 1d : 0d;
            CompactView.Visibility = expand ? Visibility.Collapsed : Visibility.Visible;
            ExpandedView.Visibility = expand ? Visibility.Visible : Visibility.Collapsed;
            Shell.CornerRadius = new CornerRadius(Math.Min((expand ? 54d : Height) / 2d, 30d));
            ApplyAppTheme();
        };

        timer.Start();
    }


    private void ApplyNotchTransitionImmediately(bool expand)
    {
        StopNotchTransition();
        var virtualLeft = SystemParameters.VirtualScreenLeft;
        var virtualTop = SystemParameters.VirtualScreenTop;
        var virtualWidth = Math.Max(1, SystemParameters.VirtualScreenWidth);
        var virtualHeight = Math.Max(1, SystemParameters.VirtualScreenHeight);
        var targetWidth = Math.Clamp(expand ? 620d : _settings.NotchWidth, 1d, virtualWidth);
        var targetHeight = Math.Clamp(expand ? 430d : _settings.NotchHeight, 1d, virtualHeight);
        var anchorX = Left + Width / 2d;

        _expanded = expand;
        RefreshRuntimePollingCadence();
        Width = targetWidth;
        Height = targetHeight;
        Left = Math.Clamp(anchorX - targetWidth / 2d, virtualLeft, virtualLeft + virtualWidth - targetWidth);
        Top = Math.Clamp(Top, virtualTop, virtualTop + virtualHeight - targetHeight);
        CompactView.Visibility = expand ? Visibility.Collapsed : Visibility.Visible;
        ExpandedView.Visibility = expand ? Visibility.Visible : Visibility.Collapsed;
        CompactView.Opacity = expand ? 0d : 1d;
        ExpandedView.Opacity = expand ? 1d : 0d;
        Shell.CornerRadius = new CornerRadius(Math.Min((expand ? 54d : Height) / 2d, 30d));
        ApplyAppTheme();
    }

    private static double Lerp(double from, double to, double amount) =>
        from + ((to - from) * amount);

    private void StopNotchTransition()
    {
        _notchTransitionVersion++;
        _notchTransitionTimer?.Stop();
        _notchTransitionTimer = null;
    }
}
