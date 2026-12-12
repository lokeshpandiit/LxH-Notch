using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media.Imaging;

namespace LxH.Notch.Services;

public static class ScreenshotCaptureService
{
    private const int SmXVirtualScreen = 76;
    private const int SmYVirtualScreen = 77;
    private const int SmCxVirtualScreen = 78;
    private const int SmCyVirtualScreen = 79;
    private const long MaximumCapturePixels = 100_000_000;
    private const int ClipboardRetryCount = 4;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetSystemMetrics(int index);

    public static Rectangle GetVirtualScreenBounds()
    {
        var bounds = new Rectangle(
            GetSystemMetrics(SmXVirtualScreen),
            GetSystemMetrics(SmYVirtualScreen),
            GetSystemMetrics(SmCxVirtualScreen),
            GetSystemMetrics(SmCyVirtualScreen));

        if (bounds.Width <= 0 || bounds.Height <= 0)
            throw new InvalidOperationException("Windows did not return valid virtual-screen dimensions.");

        return bounds;
    }

    public static BitmapSource CaptureVirtualScreen() => CaptureRegion(GetVirtualScreenBounds());

    public static BitmapSource CaptureRegion(Rectangle bounds)
    {
        if (bounds.Width < 2 || bounds.Height < 2)
            throw new ArgumentException("Select a larger screenshot area.", nameof(bounds));

        if ((long)bounds.Width * bounds.Height > MaximumCapturePixels)
            throw new ArgumentOutOfRangeException(nameof(bounds), "The selected screenshot area is too large to capture safely.");

        var virtualBounds = GetVirtualScreenBounds();
        if (!virtualBounds.Contains(bounds))
            throw new ArgumentOutOfRangeException(nameof(bounds), "The selected area is outside the connected desktop screens.");

        try
        {
            using var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
            using (var graphics = Graphics.FromImage(bitmap))
                graphics.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size, CopyPixelOperation.SourceCopy | CopyPixelOperation.CaptureBlt);

            using var memory = new MemoryStream();
            bitmap.Save(memory, ImageFormat.Png);
            memory.Position = 0;

            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = memory;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex)
        {
            LogDiagnostic("Screen capture", ex);
            throw;
        }
    }

    public static void SavePng(BitmapSource source, string path)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath)
            ?? throw new InvalidOperationException("The screenshot destination folder could not be resolved.");
        Directory.CreateDirectory(directory);

        var tempPath = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(source));
            using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                encoder.Save(stream);
            File.Move(tempPath, fullPath, overwrite: true);
        }
        catch (Exception ex)
        {
            TryDeleteTemporaryFile(tempPath);
            LogDiagnostic("Save screenshot", ex);
            throw;
        }
    }

    public static void CopyToClipboard(BitmapSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
            throw new InvalidOperationException("Screenshot copy must run on the Windows UI thread.");

        Exception? lastError = null;
        for (var attempt = 0; attempt < ClipboardRetryCount; attempt++)
        {
            try
            {
                Clipboard.SetImage(source);
                return;
            }
            catch (COMException ex)
            {
                lastError = ex;
                if (attempt < ClipboardRetryCount - 1) Thread.Sleep(20 * (attempt + 1));
            }
            catch (InvalidOperationException ex)
            {
                lastError = ex;
                if (attempt < ClipboardRetryCount - 1) Thread.Sleep(20 * (attempt + 1));
            }
        }

        LogDiagnostic("Copy screenshot to clipboard", lastError ?? new InvalidOperationException("Clipboard remained busy."));
        throw new InvalidOperationException("Windows clipboard is busy. Try copying the screenshot again in a moment.", lastError);
    }

    private static void TryDeleteTemporaryFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch { }
    }

    private static void LogDiagnostic(string operation, Exception exception)
    {
        try
        {
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LxH Notch", "Logs");
            Directory.CreateDirectory(directory);
            File.AppendAllText(Path.Combine(directory, "capture.log"), $"[{DateTime.Now:O}] {operation}: {exception}\r\n");
        }
        catch { }
    }
}
