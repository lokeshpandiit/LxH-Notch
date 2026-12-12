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

public sealed class StudySettingsSnapshot
{
    [JsonPropertyName("version")] public int Version { get; set; }
    [JsonPropertyName("values")] public Dictionary<string, JsonElement> Values { get; set; } = new(StringComparer.Ordinal);
    [JsonPropertyName("editable_keys")] public string[] EditableKeys { get; set; } = Array.Empty<string>();
    [JsonPropertyName("password_configured")] public bool PasswordConfigured { get; set; }
    [JsonPropertyName("notes")] public string[] Notes { get; set; } = Array.Empty<string>();
}

public sealed record StudySettingsUpdateResult(bool Success, string Message, StudySettingsSnapshot? Snapshot);

public sealed class StudyControlBridgeService
{
    private const int MaximumMetadataBytes = 4096;
    private const int MaximumResponseBytes = 64 * 1024;
    private static readonly HttpClient Client = new(
        new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false })
    {
        Timeout = TimeSpan.FromSeconds(4)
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
    private static readonly HashSet<string> SupportedSettings = new(StringComparer.Ordinal)
    {
        "active_mode", "first_break", "study_time", "break_time",
        "parent_break_limit", "daily_reset_time", "schedule_slots",
        "study_sites", "reference_sites", "blocked_sites",
        "study_apps", "reference_apps", "blocked_apps", "shortcuts",
        "ideal_study_hours", "opacity", "window_width", "window_height",
        "position_x", "position_y", "font", "font_size", "theme"
    };

    private sealed class BridgeInfo
    {
        public int Version { get; set; }
        [JsonPropertyName("bridge_protocol")] public int BridgeProtocol { get; set; } = 1;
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
        catch (ArgumentException) { return null; }
        catch (InvalidOperationException) { return null; }
        catch (System.ComponentModel.Win32Exception) { return null; }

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
            if (result is null || !IsSafeText(result.Phase, 80)) return null;

            result.Phase = result.Phase.Trim();
            result.StudyDay = IsSafeText(result.StudyDay, 64) ? result.StudyDay.Trim() : "Unknown";
            result.RemainingSeconds = Math.Clamp(result.RemainingSeconds, 0, 7 * 24 * 60 * 60);
            result.ParentBreakLeft = Math.Clamp(result.ParentBreakLeft, 0, 24 * 60 * 60);
            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch { return null; }
    }

    public async Task<StudySettingsSnapshot?> GetSettingsAsync(string studyRoot, CancellationToken cancellationToken = default)
    {
        try
        {
            var bridge = await ReadBridgeInfoAsync(studyRoot, cancellationToken).ConfigureAwait(false);
            if (bridge is null || bridge.BridgeProtocol < 2) return null;

            using var request = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{bridge.Port}/settings");
            request.Headers.TryAddWithoutValidation("X-LxH-Token", bridge.Token);
            using var response = await Client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;

            var responseBody = await ReadBoundedBodyAsync(response, cancellationToken).ConfigureAwait(false);
            using var document = JsonDocument.Parse(responseBody);
            if (!document.RootElement.TryGetProperty("ok", out var ok) || ok.ValueKind != JsonValueKind.True
                || !document.RootElement.TryGetProperty("settings", out var settings)
                || settings.ValueKind != JsonValueKind.Object) return null;

            var snapshot = settings.Deserialize<StudySettingsSnapshot>(JsonOptions);
            if (snapshot is null || snapshot.Version != 2 || snapshot.Values.Count > 40) return null;
            snapshot.EditableKeys = snapshot.EditableKeys
                .Where(SupportedSettings.Contains)
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            foreach (var key in snapshot.Values.Keys.ToArray())
                if (!SupportedSettings.Contains(key)) snapshot.Values.Remove(key);
            return snapshot;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch { return null; }
    }

    public async Task<StudySettingsUpdateResult> UpdateSettingsAsync(
        string studyRoot,
        IReadOnlyDictionary<string, object?> settings,
        CancellationToken cancellationToken = default)
    {
        if (settings is null || settings.Count is < 1 or > 40)
            return new StudySettingsUpdateResult(false, "Select at least one setting to update.", null);
        if (settings.Keys.Any(key => !SupportedSettings.Contains(key)))
            return new StudySettingsUpdateResult(false, "The settings request contains an unsupported or sensitive key.", null);

        try
        {
            var bridge = await ReadBridgeInfoAsync(studyRoot, cancellationToken).ConfigureAwait(false);
            if (bridge is null || bridge.BridgeProtocol < 2)
                return new StudySettingsUpdateResult(false, "Enable the Notch bridge and restart Study Mode to use live settings.", null);

            using var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{bridge.Port}/settings");
            request.Headers.TryAddWithoutValidation("X-LxH-Token", bridge.Token);
            request.Content = JsonContent.Create(new { token = bridge.Token, settings });

            using var response = await Client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            var responseBody = await ReadBoundedBodyAsync(response, cancellationToken).ConfigureAwait(false);
            using var document = JsonDocument.Parse(responseBody);
            if (!response.IsSuccessStatusCode
                || !document.RootElement.TryGetProperty("ok", out var ok)
                || ok.ValueKind != JsonValueKind.True)
            {
                var message = document.RootElement.TryGetProperty("message", out var errorMessage)
                    && errorMessage.ValueKind == JsonValueKind.String
                    ? errorMessage.GetString() ?? "Study Mode rejected the settings update."
                    : "Study Mode rejected the settings update.";
                return new StudySettingsUpdateResult(false, message, null);
            }

            var snapshot = document.RootElement.TryGetProperty("settings", out var settingElement)
                ? settingElement.Deserialize<StudySettingsSnapshot>(JsonOptions)
                : null;
            if (snapshot is null || snapshot.Version != 2)
                return new StudySettingsUpdateResult(false, "Study Mode did not return a valid updated settings snapshot.", null);

            return new StudySettingsUpdateResult(true, "Settings saved in the original Study Mode process.", snapshot);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            return new StudySettingsUpdateResult(false, "Could not update Study settings: " + ex.Message, null);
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
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch { return false; }
    }
}
