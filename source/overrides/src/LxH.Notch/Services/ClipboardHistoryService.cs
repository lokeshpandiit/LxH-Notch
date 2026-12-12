using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;
using LxH.Notch.Models;

namespace LxH.Notch.Services;

/// <summary>
/// Local-only clipboard history. Capture is opt-in in Settings and must be called
/// from the WPF UI/STA dispatcher because Windows clipboard access is STA-bound.
/// </summary>
public sealed class ClipboardHistoryService
{
    private readonly SettingsService _storage;
    private uint _lastClipboardSequence;

    public List<ClipboardEntry> Entries { get; private set; }
    public string? LastError { get; private set; }
    public event EventHandler? Changed;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetClipboardSequenceNumber();

    public ClipboardHistoryService(SettingsService storage)
    {
        _storage = storage;
        Entries = _storage.LoadList<ClipboardEntry>(_storage.ClipboardPath);
        _lastClipboardSequence = GetClipboardSequenceNumber();
    }

    public void Capture()
    {
        var sequence = GetClipboardSequenceNumber();
        if (sequence == 0 || sequence == _lastClipboardSequence) return;

        try
        {
            var data = Clipboard.GetDataObject();
            if (data is null)
            {
                _lastClipboardSequence = sequence;
                return;
            }

            var changed = false;

            // Some applications publish both text and an image (or a URL and a
            // thumbnail). Check formats independently instead of using else-if,
            // otherwise the image is silently skipped whenever text is present.
            if (TryReadText(data, out var text) && !string.IsNullOrWhiteSpace(text)
                && !string.Equals(Entries.FirstOrDefault()?.Text, text, StringComparison.Ordinal))
            {
                var preview = text.Replace("\r", " ").Replace("\n", " ").Trim();
                Entries.Insert(0, new ClipboardEntry
                {
                    Kind = Uri.IsWellFormedUriString(text, UriKind.Absolute) ? "Link" : "Text",
                    Text = text,
                    Preview = preview.Length > 90 ? preview[..90] + "…" : preview
                });
                changed = true;
            }

            if (TryReadImage(data, out var image) && image is not null)
            {
                var directory = Path.Combine(_storage.DataDirectory, "ClipboardImages");
                Directory.CreateDirectory(directory);
                var path = Path.Combine(directory, $"clip-{DateTime.Now:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.png");
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image));
                using (var stream = File.Create(path)) encoder.Save(stream);

                Entries.Insert(0, new ClipboardEntry
                {
                    Kind = "Image",
                    Preview = $"Image copied · {image.PixelWidth} × {image.PixelHeight}",
                    LocalImagePath = path
                });
                changed = true;
            }

            // Unsupported clipboard formats are ignored once per sequence. If
            // Windows reports the clipboard as busy, leave the sequence unchanged
            // so the next dispatcher tick can retry.
            _lastClipboardSequence = sequence;
            LastError = null;
            if (changed)
            {
                TrimHistory();
                Persist();
            }
        }
        catch (COMException ex)
        {
            LastError = "Clipboard is temporarily busy. Retrying automatically.";
            LogDiagnostic("Clipboard read", ex);
        }
        catch (InvalidOperationException ex)
        {
            LastError = "Clipboard is temporarily unavailable. Retrying automatically.";
            LogDiagnostic("Clipboard read", ex);
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            LogDiagnostic("Clipboard capture", ex);
        }
    }

    private static bool TryReadText(IDataObject data, out string text)
    {
        text = string.Empty;
        try
        {
            if (!data.GetDataPresent(DataFormats.UnicodeText, true)
                && !data.GetDataPresent(DataFormats.Text, true))
                return false;

            var raw = data.GetData(DataFormats.UnicodeText, true) as string
                ?? data.GetData(DataFormats.Text, true) as string;
            text = raw?.TrimEnd('\0') ?? string.Empty;
            return !string.IsNullOrWhiteSpace(text);
        }
        catch (COMException) { throw; }
        catch { return false; }
    }

    private static bool TryReadImage(IDataObject data, out BitmapSource? image)
    {
        image = null;
        try
        {
            if (!data.GetDataPresent(DataFormats.Bitmap, true)) return false;

            image = data.GetData(DataFormats.Bitmap, true) as BitmapSource;
            image ??= Clipboard.GetImage();
            if (image is null) return false;

            // Detach the bitmap from the clipboard's delayed-rendered stream.
            var copy = new WriteableBitmap(image);
            copy.Freeze();
            image = copy;
            return true;
        }
        catch (COMException) { throw; }
        catch { return false; }
    }

    public void Copy(ClipboardEntry? entry)
    {
        if (entry is null) return;
        try
        {
            if (entry.Text is not null)
                Clipboard.SetText(entry.Text, TextDataFormat.UnicodeText);
            else if (entry.LocalImagePath is not null && File.Exists(entry.LocalImagePath))
            {
                using var stream = File.OpenRead(entry.LocalImagePath);
                var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                Clipboard.SetImage(decoder.Frames[0]);
            }

            _lastClipboardSequence = GetClipboardSequenceNumber();
            LastError = null;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            LogDiagnostic("Clipboard copy", ex);
        }
    }

    public void Clear()
    {
        foreach (var image in Entries.Where(x => x.LocalImagePath is not null).Select(x => x.LocalImagePath!))
            TryDeleteOwnedImage(image);
        Entries.Clear();
        Persist();
        _lastClipboardSequence = GetClipboardSequenceNumber();
    }

    private void TrimHistory()
    {
        if (Entries.Count <= 60) return;
        var removed = Entries.Skip(60).ToArray();
        Entries = Entries.Take(60).ToList();
        foreach (var item in removed)
            if (item.LocalImagePath is not null) TryDeleteOwnedImage(item.LocalImagePath);
    }

    private void TryDeleteOwnedImage(string path)
    {
        try
        {
            var imageDirectory = Path.GetFullPath(Path.Combine(_storage.DataDirectory, "ClipboardImages")) + Path.DirectorySeparatorChar;
            var fullPath = Path.GetFullPath(path);
            if (fullPath.StartsWith(imageDirectory, StringComparison.OrdinalIgnoreCase)
                && string.Equals(Path.GetExtension(fullPath), ".png", StringComparison.OrdinalIgnoreCase)
                && File.Exists(fullPath))
                File.Delete(fullPath);
        }
        catch (Exception ex) { LogDiagnostic("Clipboard image cleanup", ex); }
    }

    private void Persist()
    {
        try
        {
            _storage.SaveList(_storage.ClipboardPath, Entries);
            Changed?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            LogDiagnostic("Clipboard history save", ex);
        }
    }

    private void LogDiagnostic(string operation, Exception exception)
    {
        try
        {
            Directory.CreateDirectory(_storage.DataDirectory);
            var log = Path.Combine(_storage.DataDirectory, "diagnostics.log");
            File.AppendAllText(log, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {operation}: {exception}\r\n");
        }
        catch { /* Diagnostics must never interrupt clipboard monitoring. */ }
    }
}
