using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;

namespace LxH.Notch.Services;

/// <summary>
/// Crash-resilient local persistence. Writes are staged beside the destination,
/// flushed before replacement, and retain the previous valid version as a .bak file.
/// </summary>
public static class AtomicFileStorage
{
    private static readonly object Gate = new();
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public static T? ReadJson<T>(string path, JsonSerializerOptions? options = null) where T : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = Path.GetFullPath(path);
        var backupPath = fullPath + ".bak";

        foreach (var candidate in new[] { fullPath, backupPath })
        {
            if (!File.Exists(candidate)) continue;
            try
            {
                var json = File.ReadAllText(candidate, Encoding.UTF8);
                var value = JsonSerializer.Deserialize<T>(json, options);
                if (value is null) throw new JsonException("The saved JSON contained null.");

                if (string.Equals(candidate, backupPath, StringComparison.OrdinalIgnoreCase))
                    RestorePrimaryFromBackup(fullPath, json);

                return value;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
            {
                Trace.TraceWarning("LxH local recovery: could not read '{0}': {1}", candidate, ex.Message);
                if (string.Equals(candidate, fullPath, StringComparison.OrdinalIgnoreCase))
                    PreserveDamagedFile(fullPath);
            }
        }

        return null;
    }

    public static string? ReadTextWithBackup(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = Path.GetFullPath(path);
        var backupPath = fullPath + ".bak";

        foreach (var candidate in new[] { fullPath, backupPath })
        {
            if (!File.Exists(candidate)) continue;
            try
            {
                var content = File.ReadAllText(candidate, Encoding.UTF8);
                if (string.Equals(candidate, backupPath, StringComparison.OrdinalIgnoreCase))
                    RestorePrimaryFromBackup(fullPath, content);
                return content;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning("LxH local text recovery: could not read '{0}': {1}", candidate, ex.Message);
                if (string.Equals(candidate, fullPath, StringComparison.OrdinalIgnoreCase))
                    PreserveDamagedFile(fullPath);
            }
        }

        return null;
    }

    public static void WriteJson<T>(string path, T value, JsonSerializerOptions? options = null, bool createBackup = true)
    {
        ArgumentNullException.ThrowIfNull(value);
        WriteAllText(path, JsonSerializer.Serialize(value, options), createBackup);
    }

    public static void WriteAllText(string path, string content, bool createBackup = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(content);

        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath)
            ?? throw new InvalidOperationException("The destination directory could not be determined.");
        Directory.CreateDirectory(directory);

        lock (Gate)
        {
            var tempPath = CreateTemporaryPath(fullPath);
            var backupPath = fullPath + ".bak";
            var backupTempPath = CreateTemporaryPath(backupPath);
            try
            {
                var bytes = Utf8NoBom.GetBytes(content);
                using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 16 * 1024, FileOptions.WriteThrough))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(flushToDisk: true);
                }

                if (createBackup && File.Exists(fullPath))
                {
                    File.Copy(fullPath, backupTempPath, overwrite: false);
                    File.Move(backupTempPath, backupPath, overwrite: true);
                }

                File.Move(tempPath, fullPath, overwrite: true);
            }
            finally
            {
                TryDelete(tempPath);
                TryDelete(backupTempPath);
            }
        }
    }

    public static void DeleteBackup(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = Path.GetFullPath(path);
        lock (Gate)
        {
            TryDelete(fullPath + ".bak");
            var directory = Path.GetDirectoryName(fullPath);
            var fileName = Path.GetFileName(fullPath);
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) return;
            foreach (var damaged in Directory.EnumerateFiles(directory, fileName + ".corrupt-*"))
                TryDelete(damaged);
        }
    }

    public static void DeleteFileAndBackup(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = Path.GetFullPath(path);
        lock (Gate)
        {
            TryDelete(fullPath);
            TryDelete(fullPath + ".bak");
            var directory = Path.GetDirectoryName(fullPath);
            var fileName = Path.GetFileName(fullPath);
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) return;

            foreach (var damaged in Directory.EnumerateFiles(directory, fileName + ".corrupt-*"))
                TryDelete(damaged);
            foreach (var temp in Directory.EnumerateFiles(directory, "." + fileName + ".*.tmp"))
                TryDelete(temp);
        }
    }

    private static string CreateTemporaryPath(string destination) =>
        Path.Combine(Path.GetDirectoryName(destination)!, "." + Path.GetFileName(destination) + "." + Guid.NewGuid().ToString("N") + ".tmp");

    private static void RestorePrimaryFromBackup(string path, string content)
    {
        try { WriteAllText(path, content, createBackup: false); }
        catch (Exception ex) { Trace.TraceWarning("LxH local backup restore deferred for '{0}': {1}", path, ex.Message); }
    }

    private static void PreserveDamagedFile(string path)
    {
        try
        {
            if (!File.Exists(path)) return;
            var quarantine = path + ".corrupt-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff");
            File.Move(path, quarantine, overwrite: false);
        }
        catch (Exception ex)
        {
            Trace.TraceWarning("LxH could not quarantine damaged file '{0}': {1}", path, ex.Message);
        }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception ex) { Trace.TraceWarning("LxH temporary cleanup skipped for '{0}': {1}", path, ex.Message); }
    }
}
