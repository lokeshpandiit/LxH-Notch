using System.IO;
using System.Diagnostics;

namespace LxH.Notch.Services;

public sealed record LauncherEntry(string Name, string Path, string Kind)
{
    public string DisplayText => $"{Name}  ·  {Kind}";
}

/// <summary>Searches Start Menu and Desktop shortcuts; does not enumerate the whole disk.</summary>
public sealed class QuickLauncherService
{
    private readonly List<LauncherEntry> _entries = new();

    public QuickLauncherService() => Refresh();

    public void Refresh()
    {
        _entries.Clear();
        var roots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
        };

        foreach (var root in roots.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            foreach (var path in EnumerateShortcuts(root))
            {
                var extension = Path.GetExtension(path).ToLowerInvariant();
                var kind = extension == ".url" ? "Website" : extension == ".exe" ? "Application" : "Shortcut";
                var name = Path.GetFileNameWithoutExtension(path);
                if (string.IsNullOrWhiteSpace(name)) continue;
                if (_entries.All(x => !string.Equals(x.Path, path, StringComparison.OrdinalIgnoreCase)))
                    _entries.Add(new LauncherEntry(name, path, kind));
                if (_entries.Count >= 800) break;
            }
            if (_entries.Count >= 800) break;
        }

        _entries.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
    }

    public IReadOnlyList<LauncherEntry> Search(string? query)
    {
        var q = (query ?? string.Empty).Trim();
        if (q.Length == 0) return _entries.Take(80).ToArray();

        if (Uri.TryCreate(q, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            return new[] { new LauncherEntry(q, q, "Website") };

        if (File.Exists(q) || Directory.Exists(q))
        {
            var name = Path.GetFileName(q.TrimEnd(Path.DirectorySeparatorChar));
            return new[] { new LauncherEntry(string.IsNullOrWhiteSpace(name) ? q : name, q, "Path") };
        }

        return _entries
            .Where(x => x.Name.Contains(q, StringComparison.OrdinalIgnoreCase))
            .OrderBy(x => x.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .Take(80)
            .ToArray();
    }

    public void Launch(LauncherEntry? entry)
    {
        if (entry is null || string.IsNullOrWhiteSpace(entry.Path)) return;
        Process.Start(new ProcessStartInfo { FileName = entry.Path, UseShellExecute = true });
    }

    public void LaunchQuery(string? query) => Launch(Search(query).FirstOrDefault());

    private static IEnumerable<string> EnumerateShortcuts(string root)
    {
        try
        {
            return Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
                .Where(path =>
                {
                    var extension = Path.GetExtension(path);
                    return extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase)
                        || extension.Equals(".url", StringComparison.OrdinalIgnoreCase)
                        || extension.Equals(".exe", StringComparison.OrdinalIgnoreCase);
                })
                .Take(800)
                .ToArray();
        }
        catch { return Array.Empty<string>(); }
    }
}