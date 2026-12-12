using System.IO;
using System.Net.NetworkInformation;

namespace LxH.Notch.Services;

public sealed record DriveUsage(string Name, long TotalBytes, long FreeBytes);
public sealed record NetworkThroughput(double DownloadBytesPerSecond, double UploadBytesPerSecond, long TotalReceivedBytes, long TotalSentBytes);
public sealed record SystemDetailSnapshot(IReadOnlyList<DriveUsage> Drives, NetworkThroughput Network);

/// <summary>
/// Lightweight local-only disk and network sampler. It reads Windows performance counters
/// exposed by DriveInfo and NetworkInterface; it makes no network requests and stores no history.
/// </summary>
public sealed class SystemDetailService
{
    private long _lastReceived;
    private long _lastSent;
    private DateTimeOffset _lastSampleAt;
    private bool _hasNetworkBaseline;

    public SystemDetailSnapshot Capture()
    {
        var drives = new List<DriveUsage>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (!drive.IsReady) continue;
                var total = Math.Max(0, drive.TotalSize);
                var free = Math.Clamp(drive.AvailableFreeSpace, 0, total);
                drives.Add(new DriveUsage(
                    string.IsNullOrWhiteSpace(drive.Name) ? drive.VolumeLabel : drive.Name.TrimEnd('\\'),
                    total,
                    free));
            }
            catch
            {
                // Removable, disconnected or permission-restricted drives are skipped.
            }
        }

        long received = 0;
        long sent = 0;
        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (adapter.OperationalStatus != OperationalStatus.Up
                || adapter.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                continue;
            try
            {
                var stats = adapter.GetIPv4Statistics();
                received = checked(received + Math.Max(0, stats.BytesReceived));
                sent = checked(sent + Math.Max(0, stats.BytesSent));
            }
            catch (NetworkInformationException) { }
            catch (OverflowException) { }
        }

        var now = DateTimeOffset.UtcNow;
        var elapsed = _hasNetworkBaseline ? (now - _lastSampleAt).TotalSeconds : 0;
        var download = elapsed is > 0.1 and < 60 ? Math.Max(0, received - _lastReceived) / elapsed : 0;
        var upload = elapsed is > 0.1 and < 60 ? Math.Max(0, sent - _lastSent) / elapsed : 0;
        _lastReceived = received;
        _lastSent = sent;
        _lastSampleAt = now;
        _hasNetworkBaseline = true;

        return new SystemDetailSnapshot(
            drives.OrderBy(drive => drive.Name, StringComparer.OrdinalIgnoreCase).ToArray(),
            new NetworkThroughput(download, upload, received, sent));
    }

    public static string FormatBytes(double bytes)
    {
        if (!double.IsFinite(bytes) || bytes < 0) bytes = 0;
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        var unit = 0;
        while (bytes >= 1024 && unit < units.Length - 1)
        {
            bytes /= 1024;
            unit++;
        }
        return unit == 0 ? $"{bytes:0} {units[unit]}" : $"{bytes:0.0} {units[unit]}";
    }

    public static string FormatRate(double bytesPerSecond) =>
        $"{FormatBytes(bytesPerSecond)}/s";
}
