using Microsoft.Win32;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using LxH.Notch.Services;

namespace LxH.Notch.Views;

public partial class NotchWindow
{
    private BitmapSource? _lastScreenshot;

    private async void CaptureFullScreen_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Hide();
            await Task.Delay(180);
            _lastScreenshot = ScreenshotCaptureService.CaptureVirtualScreen();
            ScreenshotPreview.Source = _lastScreenshot;
            StatusText.Text = $"Screenshot captured · {_lastScreenshot.PixelWidth} × {_lastScreenshot.PixelHeight}";
        }
        catch (Exception ex)
        {
            StatusText.Text = "Screenshot failed: " + ex.Message;
            MessageBox.Show(ex.Message, "LxH Screenshot", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            Show();
            PositionAtTopCenter();
        }
    }

    private async void CaptureRegion_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Hide();
            await Task.Delay(150);
            var selector = new RegionSelectWindow();
            if (selector.ShowDialog() != true || selector.SelectedPixels is not Rectangle region) return;
            await Task.Delay(120);
            _lastScreenshot = ScreenshotCaptureService.CaptureRegion(region);
            ScreenshotPreview.Source = _lastScreenshot;
            StatusText.Text = $"Region captured · {_lastScreenshot.PixelWidth} × {_lastScreenshot.PixelHeight}";
        }
        catch (Exception ex)
        {
            StatusText.Text = "Screenshot failed: " + ex.Message;
            MessageBox.Show(ex.Message, "LxH Screenshot", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            Show();
            PositionAtTopCenter();
        }
    }

    private void CopyScreenshot_Click(object sender, RoutedEventArgs e)
    {
        if (_lastScreenshot is null)
        {
            StatusText.Text = "Capture a screenshot first";
            return;
        }

        try
        {
            ScreenshotCaptureService.CopyToClipboard(_lastScreenshot);
            StatusText.Text = "Screenshot copied to clipboard";
        }
        catch (Exception ex)
        {
            StatusText.Text = "Could not copy screenshot: " + ex.Message;
        }
    }

    private void SaveScreenshot_Click(object sender, RoutedEventArgs e)
    {
        if (_lastScreenshot is null)
        {
            StatusText.Text = "Capture a screenshot first";
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Save LxH screenshot",
            Filter = "PNG image (*.png)|*.png",
            FileName = $"LxH-Screenshot-{DateTime.Now:yyyyMMdd-HHmmss}.png",
            AddExtension = true,
            DefaultExt = ".png"
        };

        if (dialog.ShowDialog() != true) return;
        try
        {
            ScreenshotCaptureService.SavePng(_lastScreenshot, dialog.FileName);
            StatusText.Text = "Screenshot saved · " + dialog.FileName;
        }
        catch (Exception ex)
        {
            StatusText.Text = "Could not save screenshot: " + ex.Message;
            MessageBox.Show(ex.Message, "LxH Screenshot", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}