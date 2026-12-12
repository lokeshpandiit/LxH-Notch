using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media.Imaging;
using LxH.Notch.Models;

namespace LxH.Notch.Services;

/// <summary>
/// Local-only clipboard history. Capture is opt-in and all WPF clipboard access
/// must run on the UI/STA dispatcher. Busy or changing clipboard snapshots are retried.
/// </summary>
public sealed class ClipboardHistoryService
{
    private const int ClipboardRetryCount = 4;
    private readonly SettingsService _storage;
    private readonly List<string> _pendingImageCleanup = new();
    private uint _lastClipboardSequence;
    private bool _pendingPersist;
    private DateTime _nextPersistRetryUtc = DateTime.MinValue;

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
        if (!EnsureSta("capture")) return;

        var currentSequence = GetClipboardSequenceNumber();
        if (currentSequence == 0 || currentSequence == _lastClipboardSequence)
        {
            RetryPendingPersistence();
            return;
        }

        for (var attempt = 0; attempt < ClipboardRetryCount; attempt++)
        {
            try
            {
                var sequenceBefore = GetClipboardSequenceNumber();
                if (sequenceBefore == 0 || sequenceBefore == _lastClipboardSequence) return;

                var data = Clipboard.GetDataObject();
                if (data is null)
                {
                    var emptySequence = GetClipboardSequenceNumber();
                    if (sequenceBefore == emptySequence)
                    {
                        _lastClipboardSequence = emptySequence;
                        LastError = null;
                        return;
                    }

                    RetryDelay(attempt);
                    continue;
                }

                // Read each supported format independently. Some apps publish text
                // and a thumbnail/image in the same clipboard transaction.
                var hasText = TryReadText(data, out var text);
                var hasImage = TryReadImage(data, out var image) && image is not null;
                var sequenceAfter = GetClipboardSequenceNumber();

                // A clipboard owner can replace the data while delayed rendering is
                // in progress. Never persist a mixed snapshot from two clipboard states.
                if (sequenceBefore != sequenceAfter)
                {
                    RetryDelay(attempt);
                    continue;
                }

                var changed = false;
                if (hasImage && image is not null)
                {
                    var path = SaveClipboardImage(image);
                    Entries.Insert(0, new ClipboardEntry
                    {
                        Kind = "Image",
                        Preview = $"Image copied · {image.PixelWidth} × {image.PixelHeight}",
                        LocalImagePath = path
                    });
                    changed = true;
                }

                // Place text after the image so that paired text+image clipboard
                // payloads keep the text item at the top and do not duplicate it
                // on the next sequence check.
                if (hasText && !string.IsNullOrWhiteSpace(text)
                    && !Entries.Take(5).Any(x => string.Equals(x.Text, text, StringComparison.Ordinal)))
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

                _lastClipboardSequence = sequenceAfter;
                LastError = null;

                if (changed)
                {
                    TrimHistory();
                    _pendingPersist = true;
                    Persist();
                }
                return;
            }
            catch (COMException ex)
            {
                LastError = "Clipboard is temporarily busy. LxH will retry automatically.";
                if (attempt == ClipboardRetryCount - 1) LogDiagnostic("Clipboard read", ex);
                RetryDelay(attempt);
            }
            catch (InvalidOperationException ex)
            {
                LastError = "Clipboard is temporarily unavailable. LxH will retry automatically.";
                if (attempt == ClipboardRetryCount - 1) LogDiagnostic("Clipboard read", ex);
                RetryDelay(attempt);
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                LogDiagnostic("Clipboard capture", ex);
                return;
            }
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
        var formats = new[]
        {
            DataFormats.Bitmap,
            DataFormats.Dib,
            DataFormats.GetDataFormat("PNG").Name
        };

        foreach (var format in formats)
        {
            try
            {
                if (!data.GetDataPresent(format, true)) continue;
                image = DecodeImageObject(data.GetData(format, true));
                if (image is not null) return true;
            }
            catch (COMException) { throw; }
            catch
            {
                // An application may advertise a format but provide a different
                // representation. Try the next standard bitmap format.
            }
        }

        try
        {
            // WPF handles a few clipboard-owned DIB variations that are not exposed
            // as BitmapSource by IDataObject.GetData.
            image = Clipboard.GetImage();
            if (image is null) return false;
            image = DetachImage(image);
            return true;
        }
        catch (COMException) { throw; }
        catch { return false; }
    }

    private static BitmapSource? DecodeImageObject(object? value)
    {
        if (value is BitmapSource source)
            return DetachImage(source);

        byte[]? bytes = value as byte[];
        if (value is Stream sourceStream)
        {
            using var copy = new MemoryStream();
            var originalPosition = sourceStream.CanSeek ? sourceStream.Position : 0;
            if (sourceStream.CanSeek) sourceStream.Position = 0;
            sourceStream.CopyTo(copy);
            if (sourceStream.CanSeek) sourceStream.Position = originalPosition;
            bytes = copy.ToArray();
        }

        if (bytes is null || bytes.Length == 0) return null;

        using var stream = new MemoryStream(bytes, writable: false);
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        if (decoder.Frames.Count == 0) return null;
        return DetachImage(decoder.Frames[0]);
    }

    private static BitmapSource DetachImage(BitmapSource image)
    {
        var detached = new WriteableBitmap(image);
        detached.Freeze();
        return detached;
    }

    private string SaveClipboardImage(BitmapSource image)
    {
        var directory = Path.Combine(_storage.DataDirectory, "ClipboardImages");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"clip-{DateTime.Now:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.png");
        var tempPath = path + ".tmp";

        try
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                encoder.Save(stream);
            File.Move(tempPath, path);
            return path;
        }
        catch
        {
            TryDeleteTemporaryFile(tempPath);
            throw;
        }
    }

    public void Copy(ClipboardEntry? entry)
    {
        if (entry is null || !EnsureSta("copy")) return;

        try
        {
            ExecuteClipboardWrite(() =>
            {
                if (entry.Text is not null)
                {
                    Clipboard.SetText(entry.Text, TextDataFormat.UnicodeText);
                }
                else if (entry.LocalImagePath is not null && File.Exists(entry.LocalImagePath))
                {
                    using var stream = File.OpenRead(entry.LocalImagePath);
                    var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    if (decoder.Frames.Count == 0) throw new InvalidDataException("The saved clipboard image is empty.");
                    Clipboard.SetImage(DetachImage(decoder.Frames[0]));
                }
                else
                {
                    throw new FileNotFoundException("The saved clipboard item is no longer available.");
                }
            });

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
        _pendingImageCleanup.AddRange(Entries.Where(x => x.LocalImagePath is not null)
            .Select(x => x.LocalImagePath!)
            .Where(path => !_pendingImageCleanup.Contains(path, StringComparer.OrdinalIgnoreCase)));

        Entries.Clear();
        _pendingPersist = true;
        Persist();
        _lastClipboardSequence = GetClipboardSequenceNumber();
    }

    private static void ExecuteClipboardWrite(Action write)
    {
        Exception? lastError = null;
        for (var attempt = 0; attempt < ClipboardRetryCount; attempt++)
        {
            try
            {
                write();
                return;
            }
            catch (COMException ex)
            {
                lastError = ex;
                RetryDelay(attempt);
            }
            catch (InvalidOperationException ex)
            {
                lastError = ex;
                RetryDelay(attempt);
            }
        }

        throw new InvalidOperationException("Windows clipboard is busy. Try copying again in a moment.", lastError);
    }

    private static bool EnsureSta(string operation)
    {
        if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA) return true;
        LogFallbackDiagnostic($"Clipboard {operation} was requested from a non-STA thread.");
        return false;
    }

    private void RetryPendingPersistence()
    {
        if (_pendingPersist && DateTime.UtcNow >= _nextPersistRetryUtc)
            Persist();
    }

    private static void RetryDelay(int attempt)
    {
        if (attempt < ClipboardRetryCount - 1)
            Thread.Sleep(20 * (attempt + 1));
    }

    private void TrimHistory()
    {
        if (Entries.Count <= 60) return;
        var removed = Entries.Skip(60).ToArray();
        Entries = Entries.Take(60).ToList();
        foreach (var item in removed)
        {
            if (item.LocalImagePath is not null
                && !_pendingImageCleanup.Contains(item.LocalImagePath, StringComparer.OrdinalIgnoreCase))
                _pendingImageCleanup.Add(item.LocalImagePath);
        }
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

    private void CleanupPendingImages()
    {
        foreach (var image in _pendingImageCleanup.ToArray())
            TryDeleteOwnedImage(image);
        _pendingImageCleanup.Clear();
    }

    private bool Persist()
    {
        try
        {
            _storage.SaveList(_storage.ClipboardPath, Entries);
            _pendingPersist = false;
            _nextPersistRetryUtc = DateTime.MinValue;
            LastError = null;
            CleanupPendingImages();
            Changed?.Invoke(this, EventArgs.Empty);
            return true;
        }
        catch (Exception ex)
        {
            _pendingPersist = true;
            _nextPersistRetryUtc = DateTime.UtcNow.AddSeconds(5);
            LastError = "Clipboard history could not be saved yet. LxH will retry automatically.";
            LogDiagnostic("Clipboard history save", ex);
            return false;
        }
    }

    private static void TryDeleteTemporaryFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch { }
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

    private static void LogFallbackDiagnostic(string message)
    {
        try
        {
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LxH Notch", "Logs");
            Directory.CreateDirectory(directory);
            File.AppendAllText(Path.Combine(directory, "capture.log"), $"[{DateTime.Now:O}] {message}\r\n");
        }
        catch { }
    }
}
