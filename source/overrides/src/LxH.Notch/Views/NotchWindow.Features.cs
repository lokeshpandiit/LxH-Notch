using System.ComponentModel;
using System.Windows;
using LxH.Notch.Services;

namespace LxH.Notch.Views;

public partial class NotchWindow
{
    private TrayIconService? _trayFeature;
    private bool _featuresAllowClose;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        try
        {
            _trayFeature = new TrayIconService(this, ShowFromTray, HideToTray, StartFocusFromTray, ExitFromTray);
            Closed += (_, _) =>
            {
                _browserAutoHideTimer.Stop();
                _trayFeature?.Dispose();
            };
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Tray icon unavailable · {ex.Message}";
        }
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        ConfigureBrowserAutoHideFeature();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_featuresAllowClose && _trayFeature is not null)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnClosing(e);
    }

    private void ShowFromTray()
    {
        Show();
        PositionAtTopCenter();
        Activate();
    }

    private void HideToTray() => Hide();

    private void StartFocusFromTray()
    {
        ShowFromTray();
        if (!_focusRunning) FocusStart_Click(this, new RoutedEventArgs());
    }

    private void ExitFromTray()
    {
        _featuresAllowClose = true;
        Close();
    }
}
