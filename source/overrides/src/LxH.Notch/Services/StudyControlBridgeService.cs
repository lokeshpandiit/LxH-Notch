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

    private sealed class BridgeInfo
    {
        public int Version { get; set; }
        public string Host { get; set; } = "";
        public int Port { get; set; }
        public string Token { get; set; } = "";
        public int ProcessId { get; set; }
    }

    public async Task<StudyLiveStatus?> GetStatusAsync(string studyRoot, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(studyRoot)) return null;
        var metadataPath = Path.Combine(studyRoot, "notch_control_bridge.json");
        if (!File.Exists(metadataPath)) return null;

        try
        {
            var json = await File.ReadAllTextAsync(metadataPath, cancellationToken);
            var bridge = JsonSerializer.Deserialize<BridgeInfo>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

            if (bridge is null || bridge.Version != 1
                || !string.Equals(bridge.Host, "127.0.0.1", StringComparison.Ordinal)
                || bridge.Port is < 1 or > 65535
                || string.IsNullOrWhiteSpace(bridge.Token))
                return null;

            using var request = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{bridge.Port}/status");
            request.Headers.TryAddWithoutValidation("X-LxH-Token", bridge.Token);
            using var response = await Client.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode) return null;

            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
            using var document = JsonDocument.Parse(responseBody);
            if (!document.RootElement.TryGetProperty("status", out var status))
                return null;

            return status.Deserialize<StudyLiveStatus>(new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });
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
        if (string.IsNullOrWhiteSpace(studyRoot) || string.IsNullOrWhiteSpace(action))
            return false;

        var metadataPath = Path.Combine(studyRoot, "notch_control_bridge.json");
        if (!File.Exists(metadataPath))
            return false;

        try
        {
            var json = await File.ReadAllTextAsync(metadataPath, cancellationToken).ConfigureAwait(false);
            var bridge = JsonSerializer.Deserialize<BridgeInfo>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

            if (bridge is null
                || bridge.Version != 1
                || !string.Equals(bridge.Host, "127.0.0.1", StringComparison.Ordinal)
                || bridge.Port is < 1 or > 65535
                || string.IsNullOrWhiteSpace(bridge.Token))
                return false;

            using var response = await Client.PostAsJsonAsync(
                $"http://127.0.0.1:{bridge.Port}/command",
                new { token = bridge.Token, action },
                cancellationToken).ConfigureAwait(false);

            return response.IsSuccessStatusCode;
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