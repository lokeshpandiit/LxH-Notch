using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;
using LxH.Notch.Models;

namespace LxH.Notch.Services;

public sealed class ClipboardHistoryService
{
    private readonly SettingsService _storage;
    private uint _lastClipboardSequence;
    public List<ClipboardEntry> Entries { get; private set; }
    public string? LastError { get; private set; }
    public event EventHandler? Changed;

    [DllImport("user32.dll")]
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
            if (data.GetDataPresent(DataFormats.UnicodeText, true) || data.GetDataPresent(DataFormats.Text, true))
            {
                var raw = data.GetData(DataFormats.UnicodeText, true) as string
                    ?? data.GetData(DataFormats.Text, true) as string;
                var text = raw?.TrimEnd('\0');
                if (!string.IsNullOrWhiteSpace(text) && Entries.FirstOrDefault()?.Text != text)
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
            }
            else if (data.GetDataPresent(DataFormats.Bitmap, true))
            {
                var image = Clipboard.GetImage();
                if (image is not null)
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
            }

            // Record the sequence even when the clipboard contains an unsupported format.
            // This prevents repeatedly trying the same unchanged payload every timer tick.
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
            LastError = "Clipboard is temporarily busy. It will be retried.";
            LogDiagnostic("Clipboard read", ex);
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            LogDiagnostic("Clipboard capture", ex);
        }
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
            var log = Path.Combine(_storage.DataDirectory, "diagnostics.log");
            File.AppendAllText(log, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {operation}: {exception}\r\n");
        }
        catch { /* Diagnostics must never interrupt clipboard monitoring. */ }
    }
}