using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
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
    private const int MaximumMetadataBytes = 4096;
    private const int MaximumResponseBytes = 16 * 1024;
    private static readonly HttpClient Client = new(
        new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false })
    {
        Timeout = TimeSpan.FromSeconds(3)
    };
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };
    private static readonly HashSet<string> SupportedActions = new(StringComparer.Ordinal)
    {
        "start_study", "quick_study", "show_timer", "hide_timer",
        "today_tasks", "edit_tasks", "study_records", "settings",
        "reset_today", "exit_today", "skip_starting_break",
        "start_parent_break", "end_parent_break", "pause_resume"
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
        var metadataFile = new FileInfo(metadataPath);
        if (metadataFile.Length is < 1 or > MaximumMetadataBytes) return null;

        var json = await File.ReadAllTextAsync(metadataPath, cancellationToken).ConfigureAwait(false);
        var bridge = JsonSerializer.Deserialize<BridgeInfo>(json, JsonOptions);

        if (bridge is null
            || bridge.Version != 1
            || !string.Equals(bridge.Host, "127.0.0.1", StringComparison.Ordinal)
            || bridge.Port is < 1 or > 65535
            || bridge.Token.Length is < 40 or > 128
            || bridge.Token.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            || bridge.ProcessId <= 0)
            return null;

        try
        {
            using var process = Process.GetProcessById(bridge.ProcessId);
            if (process.HasExited) return null;
            var processName = process.ProcessName;
            if (!string.Equals(processName, "python", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(processName, "pythonw", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(processName, "python3", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(processName, "pythonw3", StringComparison.OrdinalIgnoreCase))
                return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }

        return bridge;
    }

    private static async Task<string> ReadBoundedBodyAsync(
        HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength is > MaximumResponseBytes)
            throw new InvalidDataException("Study bridge response exceeded the permitted size.");

        await using var input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var output = new MemoryStream();
        var buffer = new byte[2048];
        while (true)
        {
            var read = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read == 0) break;
            if (output.Length + read > MaximumResponseBytes)
                throw new InvalidDataException("Study bridge response exceeded the permitted size.");
            output.Write(buffer, 0, read);
        }
        return Encoding.UTF8.GetString(output.ToArray());
    }

    private static bool IsSafeText(string value, int maxLength) =>
        !string.IsNullOrWhiteSpace(value)
        && value.Length <= maxLength
        && !value.Any(char.IsControl);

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

            var responseBody = await ReadBoundedBodyAsync(response, cancellationToken).ConfigureAwait(false);
            using var document = JsonDocument.Parse(responseBody);
            if (!document.RootElement.TryGetProperty("ok", out var ok) || ok.ValueKind != JsonValueKind.True)
                return null;
            if (!document.RootElement.TryGetProperty("status", out var status)
                || status.ValueKind != JsonValueKind.Object)
                return null;

            var result = status.Deserialize<StudyLiveStatus>(JsonOptions);
            if (result is null || !IsSafeText(result.Phase, 80))
                return null;

            result.Phase = result.Phase.Trim();
            result.StudyDay = IsSafeText(result.StudyDay, 64) ? result.StudyDay.Trim() : "Unknown";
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
        if (string.IsNullOrWhiteSpace(action) || !SupportedActions.Contains(action))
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

            var body = await ReadBoundedBodyAsync(response, cancellationToken).ConfigureAwait(false);
            using var document = JsonDocument.Parse(body);
            if (!document.RootElement.TryGetProperty("ok", out var ok) || ok.ValueKind != JsonValueKind.True)
                return false;
            if (!document.RootElement.TryGetProperty("accepted", out var accepted)
                || accepted.ValueKind != JsonValueKind.String)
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
