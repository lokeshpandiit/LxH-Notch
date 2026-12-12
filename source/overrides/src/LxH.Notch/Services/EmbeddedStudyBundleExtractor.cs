using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;

namespace LxH.Notch.Services;

/// <summary>
/// Extracts the Study Engine and its bundled CPython runtime from the single-file app.
/// Extraction is local, versioned and zip-slip protected; it never downloads packages.
/// </summary>
public static class EmbeddedStudyBundleExtractor
{
    private const string ResourceName = "LxH.Notch.StudyEngineBundle.zip";
    private const string BundleVersion = "1";

    public static string EnsureExtracted()
    {
        var root = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LxHNotch", "BundledStudyEngine", "v" + BundleVersion);
        var marker = Path.Combine(root, ".lxh-bundle-ready");
        if (IsReady(root, marker)) return root;

        var parent = Path.GetDirectoryName(root)
            ?? throw new InvalidOperationException("Could not resolve the Study bundle cache directory.");
        Directory.CreateDirectory(parent);

        var staging = Path.Combine(parent, ".study-bundle-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            using var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
                ?? throw new FileNotFoundException("The embedded Study Engine bundle was not found in this LxH Notch executable.", ResourceName);
            using var archive = new ZipArchive(resource, ZipArchiveMode.Read, leaveOpen: false);
            var stagingRoot = Path.GetFullPath(staging) + Path.DirectorySeparatorChar;

            foreach (var entry in archive.Entries)
            {
                if (string.IsNullOrWhiteSpace(entry.FullName)) continue;
                var relative = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
                var destination = Path.GetFullPath(Path.Combine(staging, relative));
                if (!destination.StartsWith(stagingRoot, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The embedded Study Engine bundle contains an unsafe path.");

                if (entry.FullName.EndsWith("/", StringComparison.Ordinal))
                {
                    Directory.CreateDirectory(destination);
                    continue;
                }

                var directory = Path.GetDirectoryName(destination);
                if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);
                using var input = entry.Open();
                using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                input.CopyTo(output);
            }

            ValidateRequiredFiles(staging);
            File.WriteAllText(Path.Combine(staging, ".lxh-bundle-ready"), BundleVersion);
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
            Directory.Move(staging, root);
            return root;
        }
        catch
        {
            try { if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true); }
            catch { /* Preserve the original extraction error. */ }
            throw;
        }
    }

    private static bool IsReady(string root, string marker)
    {
        if (!File.Exists(marker)) return false;
        try
        {
            if (!string.Equals(File.ReadAllText(marker).Trim(), BundleVersion, StringComparison.Ordinal))
                return false;
            ValidateRequiredFiles(root);
            return true;
        }
        catch { return false; }
    }

    private static void ValidateRequiredFiles(string root)
    {
        var required = new[]
        {
            "study_mode.pyw", "blocker.py", "watchdog.pyw", "watchdog.vbs", "requirements.txt",
            Path.Combine("Runtime", "python.exe"), Path.Combine("Runtime", "pythonw.exe")
        };
        foreach (var relative in required)
        {
            var path = Path.Combine(root, relative);
            if (!File.Exists(path))
                throw new FileNotFoundException($"The embedded Study Engine bundle is incomplete: {relative}", path);
        }
    }
}