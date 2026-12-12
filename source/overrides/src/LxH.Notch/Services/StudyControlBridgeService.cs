using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LxH.Notch.Services;

public sealed class StudyLiveStatus
{
    [JsonPropertyName("phase")] public string Phase { get; set; } = "UNKNOWN";
    [JsonPropertyName("remaining_seconds")] public int RemainingSeconds { get; set; }
    [JsonPropertyName("parent_break_left")] public int ParentBreakLeft { get; set; }
    [JsonPropertyName("is_break")] public bool IsBreak { get; set; }
    [JsonPropertyName("quick_study_active")] public bool QuickStudyActive { get; set; }
    [JsonPropertyName("manual_pause")] public bool ManualPause { get; set; }
    [JsonPropertyName("study_day")] public string StudyDay { get; set; } = "";
}

public sealed class StudyControlBridgeService
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(3) };
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private sealed class BridgeInfo
    {
        public int Version { get; set; }
        public string Host { get; set; } = "";
        public int Port { get; set; }
        public string Token { get; set; } = "";
        public int ProcessId { get; set; }
    }

    private static async Task<BridgeInfo?> ReadBridgeInfoAsync(string studyRoot, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(studyRoot)) return null;

        var metadataPath = Path.Combine(studyRoot, "notch_control_bridge.json");
        if (!File.Exists(metadataPath)) return null;

        var json = await File.ReadAllTextAsync(metadataPath, cancellationToken).ConfigureAwait(false);
        var bridge = JsonSerializer.Deserialize<BridgeInfo>(json, JsonOptions);

        if (bridge is null
            || bridge.Version != 1
            || !string.Equals(bridge.Host, "127.0.0.1", StringComparison.Ordinal)
            || bridge.Port is < 1 or > 65535
            || string.IsNullOrWhiteSpace(bridge.Token)
            || bridge.Token.Length > 256
            || bridge.ProcessId <= 0)
            return null;

        // The bridge metadata is only valid while the owning Study process is alive.
        // This prevents a stale metadata file from being treated as a live connection.
        try
        {
            using var process = Process.GetProcessById(bridge.ProcessId);
            if (process.HasExited) return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }

        return bridge;
    }

    public async Task<StudyLiveStatus?> GetStatusAsync(string studyRoot, CancellationToken cancellationToken = default)
    {
        try
        {
            var bridge = await ReadBridgeInfoAsync(studyRoot, cancellationToken).ConfigureAwait(false);
            if (bridge is null) return null;

            using var request = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{bridge.Port}/status");
            request.Headers.TryAddWithoutValidation("X-LxH-Token", bridge.Token);
            using var response = await Client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;

            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            using var document = JsonDocument.Parse(responseBody);
            if (!document.RootElement.TryGetProperty("ok", out var ok) || ok.ValueKind != JsonValueKind.True)
                return null;
            if (!document.RootElement.TryGetProperty("status", out var status))
                return null;

            var result = status.Deserialize<StudyLiveStatus>(JsonOptions);
            if (result is null || string.IsNullOrWhiteSpace(result.Phase))
                return null;

            result.RemainingSeconds = Math.Clamp(result.RemainingSeconds, 0, 7 * 24 * 60 * 60);
            result.ParentBreakLeft = Math.Clamp(result.ParentBreakLeft, 0, 24 * 60 * 60);
            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return null;
        }
    }

    public async Task<bool> SendCommandAsync(string studyRoot, string action, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(action) || action.Length > 64)
            return false;

        try
        {
            var bridge = await ReadBridgeInfoAsync(studyRoot, cancellationToken).ConfigureAwait(false);
            if (bridge is null) return false;

            using var response = await Client.PostAsJsonAsync(
                $"http://127.0.0.1:{bridge.Port}/command",
                new { token = bridge.Token, action },
                cancellationToken).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode) return false;

            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            using var document = JsonDocument.Parse(body);
            if (!document.RootElement.TryGetProperty("ok", out var ok) || ok.ValueKind != JsonValueKind.True)
                return false;
            if (!document.RootElement.TryGetProperty("accepted", out var accepted))
                return false;

            return string.Equals(accepted.GetString(), action, StringComparison.Ordinal);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return false;
        }
    }
}
