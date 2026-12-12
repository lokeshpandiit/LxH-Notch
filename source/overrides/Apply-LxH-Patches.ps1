param(
    [Parameter(Mandatory = $true)]
    [string] $SourceRoot
)

$ErrorActionPreference = 'Stop'
$project = Join-Path $SourceRoot 'LxH-Notch/src/LxH.Notch'
if (-not (Test-Path -LiteralPath $project -PathType Container)) {
    throw "Extracted LxH.Notch project folder was not found: $project"
}

# Copy maintained, readable source additions over the immutable baseline package.
$overlay = Join-Path $PSScriptRoot 'src/LxH.Notch'
foreach ($file in Get-ChildItem -LiteralPath $overlay -File -Recurse) {
    $relative = $file.FullName.Substring($overlay.Length).TrimStart([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)
    $destination = Join-Path $project $relative
    New-Item -ItemType Directory -Path (Split-Path -Parent $destination) -Force | Out-Null
    Copy-Item -LiteralPath $file.FullName -Destination $destination -Force
}

function Replace-ExactlyOnce {
    param([string] $Path, [string] $Old, [string] $New, [string] $Description)
    $content = [IO.File]::ReadAllText($Path)
    $count = ([regex]::Matches($content, [regex]::Escape($Old))).Count
    if ($count -ne 1) {
        throw "Expected one match for '$Description' in '$Path'; found $count. Source baseline may have changed."
    }
    $content = $content.Replace($Old, $New)
    [IO.File]::WriteAllText($Path, $content, [Text.UTF8Encoding]::new($false))
}

function Replace-RegexExactlyOnce {
    param([string] $Path, [string] $Pattern, [string] $Replacement, [string] $Description)
    $content = [IO.File]::ReadAllText($Path)
    $count = ([regex]::Matches($content, $Pattern)).Count
    if ($count -ne 1) {
        throw "Expected one regex match for '$Description' in '$Path'; found $count. Source baseline may have changed."
    }
    $content = [regex]::Replace($content, $Pattern, [System.Text.RegularExpressions.MatchEvaluator]{ param($match) $Replacement }, 1)
    [IO.File]::WriteAllText($Path, $content, [Text.UTF8Encoding]::new($false))
}

# Upgrade the WPF app to the latest supported LTS target. The immutable source archive stays pinned.
$projectFile = Join-Path $project 'LxH.Notch.csproj'
Replace-ExactlyOnce -Path $projectFile -Old '<TargetFramework>net8.0-windows</TargetFramework>' -New ('<TargetFramework>net10.0-windows10.0.26100.0</TargetFramework>' + [Environment]::NewLine + '    <SupportedOSPlatformVersion>10.0.17763.0</SupportedOSPlatformVersion>' + [Environment]::NewLine + '    <WindowsSdkPackageVersion>10.0.26100.87</WindowsSdkPackageVersion>') -Description '.NET 10 with Windows SDK 28000 references and Windows 10 1809 minimum'
Replace-ExactlyOnce -Path $projectFile -Old '</Project>' -New ('  <ItemGroup>' + [Environment]::NewLine + '    <PackageReference Include="System.Speech" Version="11.0.1" />'  + [Environment]::NewLine + '    <PackageReference Include="NAudio" Version="2.2.1" />' + [Environment]::NewLine + '  </ItemGroup>' + [Environment]::NewLine + '</Project>') -Description 'Bundle offline speech and configure the Windows SDK C#/WinRT targeting pack'
Replace-RegexExactlyOnce -Path $projectFile -Pattern '(?s)<ItemGroup>\s*<Content Include="StudyEngine\\\*\*\\\*">.*?</ItemGroup>' -Replacement @'
  <ItemGroup>
    <EmbeddedResource Include="StudyEngineBundle.zip">
      <LogicalName>LxH.Notch.StudyEngineBundle.zip</LogicalName>
    </EmbeddedResource>
  </ItemGroup>
'@ -Description 'Embed the complete Study Engine bundle into the app executable'

$settingsService = Join-Path $project 'Services/SettingsService.cs'
Replace-RegexExactlyOnce -Path $settingsService -Pattern '(?s)    public AppSettings Load\(\)\s*\{.*?\n    \}' -Replacement @'
    public AppSettings Load()
    {
        try { return AtomicFileStorage.ReadJson<AppSettings>(SettingsPath) ?? new AppSettings(); }
        catch { return new AppSettings(); }
    }
'@ -Description 'Recover Notch settings from the last valid local backup'

Replace-RegexExactlyOnce -Path $settingsService -Pattern '(?s)    public void Save\(AppSettings settings\)\s*\{.*?\n    \}' -Replacement @'
    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        AtomicFileStorage.WriteJson(SettingsPath, settings);
    }
'@ -Description 'Atomically persist Notch preferences with a previous-version backup'

Replace-RegexExactlyOnce -Path $settingsService -Pattern '(?s)    public List<T> LoadList<T>\(string path\)\s*\{.*?\n    \}' -Replacement @'
    public List<T> LoadList<T>(string path)
    {
        try { return AtomicFileStorage.ReadJson<List<T>>(path) ?? new List<T>(); }
        catch { return new List<T>(); }
    }
'@ -Description 'Recover local list data from the last valid JSON backup'

Replace-RegexExactlyOnce -Path $settingsService -Pattern '(?s)    public void SaveList<T>\(string path, IEnumerable<T> items\)\s*\{.*?\n    \}' -Replacement @'
    public void SaveList<T>(string path, IEnumerable<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        AtomicFileStorage.WriteJson(path, items.ToList());
    }
'@ -Description 'Atomically persist Notch list data with a previous-version backup'

Replace-ExactlyOnce -Path $settingsService -Old 'public string NotesPath => Path.Combine(DataDirectory, "notes.txt");' -New ('public string NotesPath => Path.Combine(DataDirectory, "notes.txt");' + [Environment]::NewLine + '    public string NotificationsPath => Path.Combine(DataDirectory, "notifications.json");' + [Environment]::NewLine + '    public string CalendarPath => Path.Combine(DataDirectory, "calendar-events.json");') -Description 'Persistent local notifications and calendar paths'


# Compile fix: C# does not permit a null-coalescing expression as a bare statement.
$studyService = Join-Path $project 'Services/StudyModeService.cs'
Replace-ExactlyOnce -Path $studyService -Old 'private readonly string _bundledDirectory = Path.Combine(AppContext.BaseDirectory, "StudyEngine");' -New 'private string _bundledDirectory => EmbeddedStudyBundleExtractor.EnsureExtracted();' -Description 'Read Study files from embedded resource'
Replace-ExactlyOnce -Path $studyService -Old '    private string VenvDirectory => Path.Combine(RootDirectory, ".venv");' -New '    private string RuntimeDirectory => Path.Combine(RootDirectory, "Runtime");' -Description 'Use bundled Python runtime directory'
Replace-ExactlyOnce -Path $studyService -Old '    private string PythonExe => Path.Combine(VenvDirectory, "Scripts", "python.exe");' -New '    private string PythonExe => Path.Combine(RuntimeDirectory, "python.exe");' -Description 'Use bundled Python executable'
Replace-ExactlyOnce -Path $studyService -Old '    private string PythonwExe => Path.Combine(VenvDirectory, "Scripts", "pythonw.exe");' -New '    private string PythonwExe => Path.Combine(RuntimeDirectory, "pythonw.exe");' -Description 'Use bundled Python windowless executable'
Replace-ExactlyOnce -Path $studyService -Old '    private string RequirementsMarker => Path.Combine(VenvDirectory, ".lxh-requirements-installed");' -New '' -Description 'Remove first-run package marker'

Replace-RegexExactlyOnce -Path $studyService -Pattern '(?s)    public async Task PrepareAsync\(IProgress<string>\? progress = null, CancellationToken cancellationToken = default\)\s*\{.*?\n    \}' -Replacement @'
    public Task PrepareAsync(IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (UsesExistingInstallation)
        {
            progress?.Report("Preparing a safe Notch bridge for the existing Study installation…");
            EnsureExistingInstallBridge(progress);
            return Task.CompletedTask;
        }

        progress?.Report("Extracting the built-in Study Engine and Python runtime…");
        CopyMissingEngineFiles();
        Directory.CreateDirectory(RootDirectory);

        if (!File.Exists(PythonExe) || !File.Exists(PythonwExe))
            throw new InvalidOperationException("The built-in Study Python runtime is incomplete. Reinstall the LxH Notch executable.");

        File.WriteAllText(Path.Combine(RootDirectory, "python_path.txt"), PythonwExe, Encoding.UTF8);
        EnsureExistingInstallBridge(progress);
        progress?.Report("Built-in Python runtime and Study packages are ready. No separate Python download is required.");
        return Task.CompletedTask;
    }
'@ -Description 'Prepare Study Mode from embedded runtime without network downloads'

Replace-ExactlyOnce -Path $studyService -Old 'using System.IO;' -New 'using System.IO;' + [Environment]::NewLine + 'using System.Linq;' -Description 'Use LINQ for bridge compatibility checks'

$existingBridgeMethod = @'
    private void EnsureExistingInstallBridge(IProgress<string>? progress)
    {
        var bundledRoot = _bundledDirectory;
        var sourceBridge = Path.Combine(bundledRoot, "study_control_bridge.py");
        var sourceSettingsBridge = Path.Combine(bundledRoot, "study_settings_bridge.py");
        if (!File.Exists(sourceBridge) || !File.Exists(sourceSettingsBridge))
            throw new FileNotFoundException("The embedded Study settings bridge bundle is incomplete.");

        Directory.CreateDirectory(RootDirectory);
        var targetBridge = Path.Combine(RootDirectory, "study_control_bridge.py");
        if (File.Exists(targetBridge))
        {
            var current = File.ReadAllText(targetBridge, Encoding.UTF8);
            if (!current.Contains("# LxH_NOTCH_BRIDGE_PROTOCOL = 2", StringComparison.Ordinal))
            {
                if (!current.Contains("class _StudyBridgeHandler", StringComparison.Ordinal)
                    || !current.Contains("start_study_control_bridge", StringComparison.Ordinal))
                    throw new InvalidOperationException("An unrecognized Study bridge helper is present. It was left unchanged.");
                var oldHelperBackup = targetBridge + ".lxh-notch-v1.bak";
                if (!File.Exists(oldHelperBackup)) File.Copy(targetBridge, oldHelperBackup, overwrite: false);
                AtomicFileStorage.WriteAllText(targetBridge, File.ReadAllText(sourceBridge, Encoding.UTF8), createBackup: true);
                progress?.Report("The Notch-owned Study bridge helper was upgraded to authenticated settings protocol v2.");
            }
        }
        else
        {
            File.Copy(sourceBridge, targetBridge, overwrite: false);
        }

        var targetSettingsBridge = Path.Combine(RootDirectory, "study_settings_bridge.py");
        if (File.Exists(targetSettingsBridge))
        {
            var existingSettingsHelper = File.ReadAllText(targetSettingsBridge, Encoding.UTF8);
            if (!existingSettingsHelper.Contains("def create_settings_callbacks(namespace):", StringComparison.Ordinal))
            {
                var settingsBackup = targetSettingsBridge + ".pre-v2.bak";
                if (!File.Exists(settingsBackup)) File.Copy(targetSettingsBridge, settingsBackup, overwrite: false);
                AtomicFileStorage.WriteAllText(targetSettingsBridge,
                    File.ReadAllText(sourceSettingsBridge, Encoding.UTF8), createBackup: true);
            }
        }
        else
        {
            File.Copy(sourceSettingsBridge, targetSettingsBridge, overwrite: false);
        }

        var scriptPath = Path.Combine(RootDirectory, "study_mode.pyw");
        if (!File.Exists(scriptPath))
            throw new FileNotFoundException("The Study Mode script could not be found. No timer or settings files were changed.", scriptPath);

        var source = File.ReadAllText(scriptPath, Encoding.UTF8);
        const string startMarker = "# LxH NOTCH STUDY CONTROL BRIDGE";
        const string endMarker = "# END LxH NOTCH STUDY CONTROL BRIDGE";
        var startIndex = source.IndexOf(startMarker, StringComparison.Ordinal);
        var endIndex = source.IndexOf(endMarker, StringComparison.Ordinal);
        if ((startIndex >= 0) != (endIndex >= 0) || (endIndex >= 0 && endIndex < startIndex))
            throw new InvalidOperationException("The existing Notch bridge markers are incomplete. The Study script was left unchanged.");
        if (startIndex >= 0 &&
            (source.IndexOf(startMarker, startIndex + startMarker.Length, StringComparison.Ordinal) >= 0 ||
             source.IndexOf(endMarker, endIndex + endMarker.Length, StringComparison.Ordinal) >= 0))
            throw new InvalidOperationException("The existing Notch bridge markers are ambiguous. The Study script was left unchanged.");

        if (startIndex >= 0 &&
            source.Contains("create_settings_callbacks(globals())", StringComparison.Ordinal) &&
            source.Contains("_lxh_notch_apply_settings_patch", StringComparison.Ordinal))
        {
            progress?.Report("Study settings bridge protocol v2 is already enabled. The running Study process was not restarted.");
            return;
        }

        var requiredMarkers = new[]
        {
            "app.mainloop()",
            "def start_study_from_tray(",
            "def quick_study_duration_dialog(",
            "def show_tasks_window(",
            "def show_edit_tasks(",
            "def show_records(",
            "def open_settings(",
            "def reset_today(",
            "def tray_exit(",
            "def start_parent_break(",
            "def stop_parent_break_hotkey(",
            "def toggle_manual_pause(",
            "def get_study_day(",
            "def get_current_schedule_slot(",
            "def exited_today(",
            "def passive_after_completion_today(",
            "def required_tasks_completed_today(",
            "def reload_external_config_if_changed(",
            "def save_config(",
            "def save_state(",
            "def update_timer("
        };
        var missing = requiredMarkers.Where(marker => !source.Contains(marker, StringComparison.Ordinal)).ToArray();
        if (missing.Length > 0)
            throw new InvalidOperationException(
                "This installed Study Mode version is not compatible with the safe settings bridge. No original files were changed. Missing: "
                + string.Join(", ", missing));

        const string mainLoop = "app.mainloop()";
        var mainLoopIndex = source.LastIndexOf(mainLoop, StringComparison.Ordinal);
        if (startIndex < 0 && (mainLoopIndex < 0 || source.IndexOf(mainLoop, StringComparison.Ordinal) != mainLoopIndex))
            throw new InvalidOperationException("Could not identify one safe Study Mode startup point. The original script was left unchanged.");

        var backupPath = scriptPath + ".lxh-notch-original.bak";
        if (!File.Exists(backupPath))
        {
            File.Copy(scriptPath, backupPath, overwrite: false);
            progress?.Report("Original Study script backup created.");
        }

        var bridgeHook = """
# LxH NOTCH STUDY CONTROL BRIDGE
# Additive bridge only. Original timer, tasks, blocking and shortcuts remain in their existing functions.
def _lxh_notch_status_snapshot():
    try:
        _now = datetime.now()
        if exited_today():
            _phase, _remaining = "STUDY ENDED", 0
        elif quick_study_active and quick_study_end_time:
            _phase = "QUICK STUDY"
            _remaining = (quick_study_end_time - _now).total_seconds()
        elif parent_break_running and parent_break_start_timestamp:
            _phase = "PARENT BREAK"
            _remaining = parent_break_left - (_now - parent_break_start_timestamp).total_seconds()
        elif bool(globals().get("manual_pause", False)):
            _phase = "PAUSED"
            _remaining = globals().get("manual_pause_remaining", 0)
        elif cfg.get("active_mode", "cyclic") == "schedule":
            _slot, _remaining, _next = get_current_schedule_slot()
            _phase = "SCHEDULE " + str(_slot.get("type", "FREE")).upper() if _slot else "FREE TIME"
        elif is_break:
            _phase = "STARTING BREAK" if current_duration == FIRST_BREAK else "BREAK"
            _remaining = (end_time - _now).total_seconds() if end_time else 0
        else:
            _phase = "STUDY"
            _remaining = study_seconds_left

        return {
            "phase": _phase,
            "remaining_seconds": max(0, int(_remaining)),
            "parent_break_left": max(0, int(parent_break_left)),
            "is_break": bool(is_break),
            "quick_study_active": bool(quick_study_active),
            "manual_pause": bool(globals().get("manual_pause", False)),
            "study_day": str(get_study_day()),
        }
    except Exception as _status_error:
        _startup_log("NOTCH STATUS SNAPSHOT ERROR: " + repr(_status_error))
        return {"phase": "STATUS UNAVAILABLE", "remaining_seconds": 0}

try:
    from study_settings_bridge import create_settings_callbacks
    _lxh_notch_settings_snapshot, _lxh_notch_apply_settings_patch = create_settings_callbacks(globals())
except Exception as _settings_bridge_error:
    _startup_log("NOTCH SETTINGS BRIDGE ERROR: " + repr(_settings_bridge_error))
    _lxh_notch_settings_snapshot = None
    _lxh_notch_apply_settings_patch = None

try:
    from study_control_bridge import start_study_control_bridge
    start_study_control_bridge(
        app,
        {
            'start_study': start_study_from_tray,
            'quick_study': lambda: quick_study_duration_dialog(app),
            'show_timer': show_window,
            'hide_timer': hide_window,
            'today_tasks': show_tasks_window,
            'edit_tasks': show_edit_tasks,
            'study_records': show_records,
            'settings': open_settings,
            'reset_today': reset_today,
            'exit_today': tray_exit,
            'skip_starting_break': skip_starting_break,
            'start_parent_break': start_parent_break,
            'end_parent_break': stop_parent_break_hotkey,
            'pause_resume': toggle_manual_pause,
        },
        _startup_log,
        _lxh_notch_status_snapshot,
        _lxh_notch_settings_snapshot,
        _lxh_notch_apply_settings_patch,
    )
except Exception as _lxh_bridge_error:
    _startup_log('NOTCH CONTROL BRIDGE ERROR: ' + repr(_lxh_bridge_error))
# END LxH NOTCH STUDY CONTROL BRIDGE
""";

        var updated = startIndex >= 0
            ? source[..startIndex] + bridgeHook + Environment.NewLine + source[(endIndex + endMarker.Length)..]
            : source.Insert(mainLoopIndex, bridgeHook + Environment.NewLine + Environment.NewLine);
        AtomicFileStorage.WriteAllText(scriptPath, updated, createBackup: true);
        progress?.Report("Study settings and controls bridge v2 is ready. Original timer, tasks, records, blockers, shortcuts and config/state paths remain owned by Study Mode; it activates on the next normal Study launch.");
    }

'@
Replace-ExactlyOnce -Path $studyService -Old '    public Task PrepareAsync(IProgress<string>? progress = null, CancellationToken cancellationToken = default)' -New ($existingBridgeMethod + '    public Task PrepareAsync(IProgress<string>? progress = null, CancellationToken cancellationToken = default)') -Description 'Add backup-first Study bridge v2 and safe settings synchronisation'
Replace-ExactlyOnce -Path $studyService -Old '    public Task PrepareAsync(IProgress<string>? progress = null, CancellationToken cancellationToken = default)' -New ($existingBridgeMethod + '    public Task PrepareAsync(IProgress<string>? progress = null, CancellationToken cancellationToken = default)') -Description 'Add safe backup-first bridge activation for existing Study installations'


Replace-RegexExactlyOnce -Path $studyService -Pattern '(?s)    private void CopyMissingEngineFiles\(\)\s*\{.*?\n    \}' -Replacement @'
    private void CopyMissingEngineFiles()
    {
        var bundledDirectory = _bundledDirectory;
        if (!Directory.Exists(bundledDirectory))
            throw new DirectoryNotFoundException("The embedded Study Engine bundle could not be extracted.");

        Directory.CreateDirectory(RootDirectory);
        foreach (var source in Directory.EnumerateFiles(bundledDirectory, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(bundledDirectory, source);
            if (relative.Equals(".lxh-bundle-ready", StringComparison.OrdinalIgnoreCase))
                continue;

            var destination = Path.Combine(RootDirectory, relative);
            if (File.Exists(destination)) continue;

            var directory = Path.GetDirectoryName(destination);
            if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);
            File.Copy(source, destination, overwrite: false);
        }
    }
'@ -Description 'Copy bundled runtime without overwriting existing user files'

Replace-ExactlyOnce -Path $studyService -Old '        Process.Start(start) ?? throw new InvalidOperationException("Windows Script Host did not start the Study watchdog.");' -New '        using var watchdogProcess = Process.Start(start) ?? throw new InvalidOperationException("Windows Script Host did not start the Study watchdog.");' -Description 'Study watchdog Process.Start compile fix'

# The Study companion changes the Windows hosts file, so launch only its watchdog elevated.
# The Notch shell remains asInvoker; Windows will display the standard UAC consent prompt.
$launcherPattern = '(?s)        var start = new ProcessStartInfo\s*\{\s*FileName = wscript,\s*WorkingDirectory = RootDirectory,\s*UseShellExecute = false,\s*CreateNoWindow = true\s*\};\s*start\.ArgumentList\.Add\(watchdog\);'
$launcherReplacement = @'
        var start = new ProcessStartInfo
        {
            FileName = wscript,
            WorkingDirectory = RootDirectory,
            UseShellExecute = true,
            Verb = "runas",
            Arguments = '"' + watchdog + '"',
            WindowStyle = ProcessWindowStyle.Hidden
        };
'@
Replace-RegexExactlyOnce -Path $studyService -Pattern $launcherPattern -Replacement $launcherReplacement -Description 'Elevated Study watchdog launch with UAC consent'


$studyService = Join-Path $project 'Services/StudyModeService.cs'
Replace-ExactlyOnce -Path $studyService -Old 'File.WriteAllText(scriptPath, updated, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));' -New 'AtomicFileStorage.WriteAllText(scriptPath, updated, createBackup: true);' -Description 'Atomically apply the additive Study bridge patch while preserving the previous script'

# Remove the duplicate namespace import from the original code-behind.
$windowCode = Join-Path $project 'Views/NotchWindow.xaml.cs'
$lines = [IO.File]::ReadAllLines($windowCode)
$seenServicesImport = $false
$kept = [Collections.Generic.List[string]]::new()
foreach ($line in $lines) {
    if ($line.Trim() -eq 'using LxH.Notch.Services;') {
        if ($seenServicesImport) { continue }
        $seenServicesImport = $true
    }
    $kept.Add($line)
}
[IO.File]::WriteAllLines($windowCode, $kept, [Text.UTF8Encoding]::new($false))


Replace-ExactlyOnce -Path $windowCode -Old 'private void LoadNotes() { try { if (File.Exists(_storage.NotesPath)) NotesBox.Text = File.ReadAllText(_storage.NotesPath); } catch { } }' -New 'private void LoadNotes() { NotesBox.Text = AtomicFileStorage.ReadTextWithBackup(_storage.NotesPath) ?? string.Empty; }' -Description 'Recover Quick Notes from the last valid local text backup'


$clipboardService = Join-Path $project 'Services/ClipboardHistoryService.cs'
Replace-RegexExactlyOnce -Path $clipboardService -Pattern '        Entries.Clear\(\);\s*_pendingPersist = true;\s*Persist\(\);\s*_lastClipboardSequence = GetClipboardSequenceNumber\(\);' -Replacement @'
        Entries.Clear();
        _pendingPersist = true;
        if (Persist()) AtomicFileStorage.DeleteBackup(_storage.ClipboardPath);
        _lastClipboardSequence = GetClipboardSequenceNumber();
'@ -Description 'Make explicit clipboard clear remove recoverable copies only after the empty history is saved'

# Dashboard summary now reflects opt-in local screen-time data instead of a placeholder.
$xamlPath = Join-Path $project 'Views/NotchWindow.xaml'
Replace-ExactlyOnce -Path $xamlPath -Old 'Title="LxH Notch" Width="420" Height="58" WindowStyle="None"' -New 'Title="LxH Notch" Width="420" Height="58" WindowStyle="None" ShowActivated="False"' -Description 'Do not steal focus when browser auto-hide restores the Notch'
Replace-ExactlyOnce -Path $xamlPath -Old '<TextBlock Text="SCREEN TIME" Style="{StaticResource SmallLabel}"/><TextBlock Text="Not enabled" Foreground="#F3F4F8" FontSize="20" FontWeight="SemiBold" Margin="0,4,0,0"/><TextBlock Text="Enable privacy controls in Settings" Style="{StaticResource SmallLabel}" Margin="0,4,0,0"/>' -New '<TextBlock Text="SCREEN TIME · TODAY" Style="{StaticResource SmallLabel}"/><TextBlock x:Name="HomeScreenTimeValue" Text="Not enabled" Foreground="#F3F4F8" FontSize="20" FontWeight="SemiBold" Margin="0,4,0,0"/><TextBlock x:Name="HomeScreenTimeDetail" Text="Turn on local tracking in Settings" Style="{StaticResource SmallLabel}" Margin="0,4,0,0" TextWrapping="Wrap"/>' -Description 'Home screen-time dashboard controls'

Replace-ExactlyOnce -Path $xamlPath -Old '<TextBlock Text="PRIVACY" Foreground="#A8BFFF" FontSize="10" FontWeight="Bold" Margin="0,8,0,7"/><CheckBox x:Name="ClipboardTrackingCheck" Content="Save clipboard history locally" Foreground="#E8EAF0" Checked="Settings_Changed" Unchecked="Settings_Changed"/><TextBlock Text="Clipboard capture is off by default. Saved content stays on this PC." Foreground="#858A99" FontSize="9" TextWrapping="Wrap" Margin="0,3,0,5"/>' -New '<TextBlock Text="PRIVACY" Foreground="#A8BFFF" FontSize="10" FontWeight="Bold" Margin="0,8,0,7"/><CheckBox x:Name="ClipboardTrackingCheck" Content="Save clipboard history locally" Foreground="#E8EAF0" Checked="Settings_Changed" Unchecked="Settings_Changed"/><TextBlock Text="Clipboard capture is off by default. Saved content stays on this PC." Foreground="#858A99" FontSize="9" TextWrapping="Wrap" Margin="0,3,0,5"/><CheckBox x:Name="ScreenTimeTrackingCheck" Content="Track foreground app usage locally" Foreground="#E8EAF0" Margin="0,6,0,0"/><TextBlock Text="Stores app names and usage seconds only. No window titles, keystrokes, screenshots or page content are collected." Foreground="#858A99" FontSize="9" TextWrapping="Wrap" Margin="0,3,0,5"/><Button x:Name="ScreenTimeClearButton" Content="Clear screen-time history" HorizontalAlignment="Left" Margin="0,3,0,5"/>' -Description 'Screen-time privacy settings'

# Give browser tabs their full click target by hiding the floating Notch while a browser is foreground.
Replace-ExactlyOnce -Path $xamlPath -Old '<Button x:Name="ScreenTimeClearButton" Content="Clear screen-time history" HorizontalAlignment="Left" Margin="0,3,0,5"/>' -New '<Button x:Name="ScreenTimeClearButton" Content="Clear screen-time history" HorizontalAlignment="Left" Margin="0,3,0,5"/><CheckBox x:Name="BrowserAutoHideCheck" Content="Auto-hide Notch while using browsers" Foreground="#E8EAF0" Margin="0,8,0,0"/><TextBlock Text="The Notch returns when you switch away from Brave, Chrome, Edge, Opera or Firefox. You can turn this off here." Foreground="#858A99" FontSize="9" TextWrapping="Wrap" Margin="0,3,0,5"/>' -Description 'Browser auto-hide preference'

# The original Study page was accidentally nested inside SettingsPage. Make the pages siblings.
$newline = [string][char]10
$beforePage = '</StackPanel></ScrollViewer>' + $newline + '          <Grid x:Name="StudyPage"'
$afterPage = '</StackPanel></ScrollViewer>' + $newline + '          </Grid>' + $newline + '          <Grid x:Name="StudyPage"'
Replace-ExactlyOnce -Path $xamlPath -Old $beforePage -New $afterPage -Description 'Study page separation from Settings page'

$closingBefore = '          </Grid>' + $newline + '          </Grid>' + $newline + '        </Grid>' + $newline + '        <TextBlock Grid.Row="3"'
$closingAfter = '          </Grid>' + $newline + '        </Grid>' + $newline + '        <TextBlock Grid.Row="3"'
Replace-ExactlyOnce -Path $xamlPath -Old $closingBefore -New $closingAfter -Description 'XAML page closing after Study page move'


# Add a narrow, reversible IPC hook to the Study engine so the Notch can invoke the
# existing tray commands. The original script is backed up during Prepare Study.
$studyScriptPath = Join-Path $project 'StudyEngine/study_mode.pyw'
$studyBridgePath = Join-Path $project 'StudyEngine/study_control_bridge.py'
if (-not (Test-Path -LiteralPath $studyBridgePath)) {
    throw "The Study control bridge helper is missing: $studyBridgePath"
}
$studyScriptContent = [IO.File]::ReadAllText($studyScriptPath)
if (-not $studyScriptContent.Contains('# LxH NOTCH STUDY CONTROL BRIDGE')) {
    $studyBridgeHook = @'
# LxH NOTCH STUDY CONTROL BRIDGE
# Additive integration only: every action calls the original Study Mode function.
def _lxh_notch_status_snapshot():
    try:
        _now = datetime.now()
        if exited_today():
            _phase, _remaining = "STUDY ENDED", 0
        elif quick_study_active and quick_study_end_time:
            _phase = "QUICK STUDY"
            _remaining = (quick_study_end_time - _now).total_seconds()
        elif parent_break_running and parent_break_start_timestamp:
            _phase = "PARENT BREAK"
            _remaining = parent_break_left - (_now - parent_break_start_timestamp).total_seconds()
        elif bool(globals().get("manual_pause", False)):
            _phase = "PAUSED"
            _remaining = globals().get("manual_pause_remaining", 0)
        elif cfg.get("active_mode", "cyclic") == "schedule":
            _slot, _remaining, _next = get_current_schedule_slot()
            _phase = "SCHEDULE " + str(_slot.get("type", "FREE")).upper() if _slot else "FREE TIME"
        elif is_break:
            _phase = "STARTING BREAK" if current_duration == FIRST_BREAK else "BREAK"
            _remaining = (end_time - _now).total_seconds() if end_time else 0
        else:
            _phase = "STUDY"
            _remaining = study_seconds_left

        return {
            "phase": _phase,
            "remaining_seconds": max(0, int(_remaining)),
            "parent_break_left": max(0, int(parent_break_left)),
            "is_break": bool(is_break),
            "quick_study_active": bool(quick_study_active),
            "manual_pause": bool(globals().get("manual_pause", False)),
            "study_day": str(get_study_day()),
        }
    except Exception as _status_error:
        _startup_log("NOTCH STATUS SNAPSHOT ERROR: " + repr(_status_error))
        return {"phase": "STATUS UNAVAILABLE", "remaining_seconds": 0}

try:
    from study_control_bridge import start_study_control_bridge
    start_study_control_bridge(app, {
        'start_study': start_study_from_tray,
        'quick_study': lambda: quick_study_duration_dialog(app),
        'show_timer': show_window,
        'hide_timer': hide_window,
        'today_tasks': show_tasks_window,
        'edit_tasks': show_edit_tasks,
        'study_records': show_records,
        'settings': open_settings,
        'reset_today': reset_today,
        'exit_today': tray_exit,
        'skip_starting_break': skip_starting_break,
        'start_parent_break': start_parent_break,
        'end_parent_break': stop_parent_break_hotkey,
        'pause_resume': toggle_manual_pause,
    }, _startup_log, _lxh_notch_status_snapshot)
except Exception as _lxh_bridge_error:
    _startup_log('NOTCH CONTROL BRIDGE ERROR: ' + repr(_lxh_bridge_error))
# END LxH NOTCH STUDY CONTROL BRIDGE
'@
    Replace-ExactlyOnce -Path $studyScriptPath -Old 'app.mainloop()' -New ($studyBridgeHook + [Environment]::NewLine + 'app.mainloop()') -Description 'Study tray command bridge hook'
}


# Enable the one-time safe bridge step for existing Study installations.
$windowCode = Join-Path $project 'Views/NotchWindow.xaml.cs'
Replace-RegexExactlyOnce -Path $windowCode -Pattern '(?s)    private void InitializeStudyPanel\(\)\s*\{.*?\n    \}' -Replacement @'
    private void InitializeStudyPanel()
    {
        StudyLocationText.Text = $"Engine folder: {_studyMode.RootDirectory}";
        StudyStartupCheck.IsEnabled = _studyMode.CanManageStartup;
        StudyStartupCheck.IsChecked = _studyMode.IsStartupEnabled;
        if (_studyMode.UsesExistingInstallation)
        {
            StudySetupButton.Content = "Enable Notch Controls";
            StudySetupButton.IsEnabled = true;
            StudyLaunchButton.IsEnabled = true;
            StudyStatusText.Text = "Existing Study Mode detected. Enabling Notch Controls creates a backup and adds only the local bridge. The running process is not restarted.";
        }
        else
        {
            StudySetupButton.Content = "Prepare Study";
            StudySetupButton.IsEnabled = true;
            StudyLaunchButton.IsEnabled = _studyMode.IsPrepared;
            StudyStatusText.Text = _studyMode.IsPrepared
                ? "Study Engine is bundled and ready to launch offline."
                : "First-time setup: the embedded Python runtime and Study packages will be extracted locally.";
        }
    }
'@ -Description 'Allow safe Notch bridge activation on an existing Study installation'

Replace-ExactlyOnce -Path $windowCode -Old '            StudyStatusText.Text = "Study Mode is ready. Its original engine files and logic are kept separate from the Notch.";' -New '            StudyStatusText.Text = _studyMode.UsesExistingInstallation ? "Notch bridge prepared. Existing Study process left untouched; it activates next time Study Mode is started normally." : "Study Mode is ready with its embedded offline runtime.";' -Description 'Report existing bridge activation state correctly'
Replace-ExactlyOnce -Path $windowCode -Old 'StudySetupButton.IsEnabled = !_studyMode.UsesExistingInstallation;' -New 'StudySetupButton.IsEnabled = true;' -Description 'Keep existing-install bridge action available after setup'

# Keep the generated integrated-source artifact's documentation in sync with the repository.
$docs = Join-Path $PSScriptRoot 'docs'
Copy-Item -LiteralPath (Join-Path $docs 'README.md') -Destination (Join-Path $SourceRoot 'LxH-Notch/README.md') -Force
Copy-Item -LiteralPath (Join-Path $docs 'ROADMAP.md') -Destination (Join-Path $SourceRoot 'LxH-Notch/ROADMAP.md') -Force

# Include the repeatable Windows installer recipe with the integrated source package.
$packaging = Join-Path $SourceRoot 'LxH-Notch/Packaging'
New-Item -ItemType Directory -Path $packaging -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'installer/LxH-Notch.iss') -Destination (Join-Path $packaging 'LxH-Notch.iss') -Force


# Compact, persistent Notch customization and working screenshot capture.
# WPF on Windows already includes System.Drawing.Common; no separate runtime package is needed.

$xamlPath = Join-Path $project 'Views/NotchWindow.xaml'
Replace-ExactlyOnce -Path $xamlPath -Old 'Title="LxH Notch" Width="420" Height="58"' -New 'Title="LxH Notch" Width="220" Height="38"' -Description 'Compact MacBook-style default Notch size'
Replace-ExactlyOnce -Path $xamlPath -Old '<StackPanel Grid.Column="0" Orientation="Horizontal" VerticalAlignment="Center"><TextBlock Text="LxH"' -New '<StackPanel x:Name="NotchBranding" Grid.Column="0" Orientation="Horizontal" VerticalAlignment="Center"><TextBlock Text="LxH"' -Description 'Keep compact Notch branding independent from the hover-expanded drag handle'
Replace-ExactlyOnce -Path $xamlPath -Old '<StackPanel DockPanel.Dock="Left">' -New '<StackPanel DockPanel.Dock="Left" MouseLeftButtonDown="NotchDragArea_MouseLeftButtonDown">' -Description 'Make the expanded Notch title area draggable without intercepting close-button clicks'


$themeRow = '<StackPanel Orientation="Horizontal" Margin="0,0,0,8"><TextBlock Text="Theme" Foreground="#D7D9E1" Width="105" VerticalAlignment="Center"/><ComboBox x:Name="ThemeCombo" Width="180" SelectionChanged="Settings_Changed"><ComboBoxItem Content="Pure Black"/><ComboBoxItem Content="Ember Dark"/><ComboBoxItem Content="Ocean Blue"/><ComboBoxItem Content="Silver Light"/></ComboBox></StackPanel>'
$notchControls = $themeRow + @'
              <TextBlock Text="NOTCH SIZE & POSITION" Foreground="#A8BFFF" FontSize="10" FontWeight="Bold" Margin="0,10,0,7"/>
              <TextBlock Text="Compact width" Foreground="#D7D9E1"/>
              <Slider x:Name="NotchWidthSlider" Minimum="150" Maximum="420" Value="220" ValueChanged="NotchCustomization_Changed"/>
              <TextBlock Text="Compact height" Foreground="#D7D9E1"/>
              <Slider x:Name="NotchHeightSlider" Minimum="28" Maximum="70" Value="38" ValueChanged="NotchCustomization_Changed"/>
              <CheckBox x:Name="ShowClockCheck" Content="Show time beside Living Eyes" Foreground="#E8EAF0" IsChecked="True" Checked="NotchCustomization_Changed" Unchecked="NotchCustomization_Changed" Margin="0,5,0,7"/>
              <StackPanel Orientation="Horizontal" Margin="0,0,0,8">
                <Button Content="Set current position as default" Click="SetPositionAsDefault_Click" Margin="0,0,7,0"/>
                <Button Content="Reset position" Click="ResetNotchPosition_Click"/>
              </StackPanel>
              <TextBlock Text="Hover to expand, then drag the LxH NOTCH header to move it. Save the current position as default; size and clock preference save automatically." Foreground="#858A99" FontSize="9" TextWrapping="Wrap" Margin="0,0,0,7"/>
'@
Replace-ExactlyOnce -Path $xamlPath -Old $themeRow -New $notchControls -Description 'Notch size, position and clock settings'
Replace-ExactlyOnce -Path $xamlPath -Old 'NOTCH SIZE & POSITION' -New 'NOTCH SIZE &amp; POSITION' -Description 'Escape ampersand in XAML notch settings label'

$studyStatusAnchor = '<TextBlock x:Name="StudyStatusText" Text="Study module is not prepared yet." Foreground="#A8BFFF" FontSize="10" TextWrapping="Wrap" Margin="0,11,0,0"/>'
$studySettingsCard = $studyStatusAnchor + @'
                    <Border x:Name="StudySettingsCard" Background="#10141E" BorderBrush="#303A50" BorderThickness="1" CornerRadius="11" Padding="10" Margin="2,10,2,4">
                      <StackPanel>
                        <TextBlock Text="LIVE STUDY SETTINGS" Foreground="#A8BFFF" FontSize="10" FontWeight="Bold" Margin="0,0,0,7"/>
                        <StackPanel x:Name="StudySettingsContentPanel"/>
                      </StackPanel>
                    </Border>
'@
Replace-ExactlyOnce -Path $xamlPath -Old $studyStatusAnchor -New $studySettingsCard -Description 'Add a dedicated live settings card to the original Study page'


$settingsTab = '<Button Style="{StaticResource TabButton}" Content="Settings" Tag="5" Click="Tab_Click"/>'
Replace-ExactlyOnce -Path $xamlPath -Old $settingsTab -New ($settingsTab + '<Button Style="{StaticResource TabButton}" Content="Capture" Tag="7" Click="Tab_Click"/><Button Style="{StaticResource TabButton}" Content="Launch" Tag="8" Click="Tab_Click"/><Button Style="{StaticResource TabButton}" Content="Alerts" Tag="9" Click="Tab_Click"/><Button Style="{StaticResource TabButton}" Content="Voice" Tag="10" Click="Tab_Click"/><Button Style="{StaticResource TabButton}" Content="Timers" Tag="11" Click="Tab_Click"/><Button Style="{StaticResource TabButton}" Content="Calendar" Tag="12" Click="Tab_Click"/><Button Style="{StaticResource TabButton}" Content="Weather" Tag="13" Click="Tab_Click"/><Button Style="{StaticResource TabButton}" Content="Media" Tag="14" Click="Tab_Click"/>') -Description 'Screenshot, Quick Launcher, Alerts, Voice, Timers, Calendar and Weather tabs'
Replace-ExactlyOnce -Path $xamlPath -Old '<Setter Property="Padding" Value="12,8"/>' -New '<Setter Property="Padding" Value="6,6"/>' -Description 'Fit compact navigation tabs including offline voice'
Replace-ExactlyOnce -Path $xamlPath -Old '<Setter Property="Margin" Value="3,0"/>' -New '<Setter Property="Margin" Value="2,0"/>' -Description 'Keep all navigation tabs within the expanded Notch'
Replace-ExactlyOnce -Path $xamlPath -Old '<StackPanel Grid.Row="1" Orientation="Horizontal" HorizontalAlignment="Center" Margin="0,0,0,8">' -New '<WrapPanel Grid.Row="1" HorizontalAlignment="Center" Margin="0,0,0,8">' -Description 'Wrap the expanded Notch tabs cleanly at narrow widths'
Replace-RegexExactlyOnce -Path $xamlPath -Pattern '</StackPanel>(?:\r?\n)        <Grid Grid.Row="2">' -Replacement ('</WrapPanel>' + [Environment]::NewLine + '        <Grid Grid.Row="2">') -Description 'Close the expanded Notch tab wrap panel without losing any tab buttons'

$clipboardDockOld = '<DockPanel Grid.Row="0" Margin="5"><TextBlock Text="Local clipboard history · double-click to copy" Foreground="#A7AAB6" FontSize="11" VerticalAlignment="Center"/><Button Content="Clear" DockPanel.Dock="Right" Click="ClearClipboard_Click"/></DockPanel>'
$clipboardDockNew = '<DockPanel Grid.Row="0" Margin="5"><StackPanel><TextBlock Text="Local clipboard history · double-click an item to copy it back" Foreground="#A7AAB6" FontSize="11"/><TextBlock x:Name="ClipboardCaptureStatusText" Text="Checking clipboard capture…" Foreground="#858A99" FontSize="9" TextWrapping="Wrap" Margin="0,3,0,0"/></StackPanel><StackPanel DockPanel.Dock="Right" Orientation="Horizontal"><Button x:Name="ClipboardCaptureToggleButton" Content="Enable capture" Click="ClipboardCaptureToggle_Click" Margin="2"/><Button Content="Clear" Click="ClearClipboard_Click" Margin="2"/></StackPanel></DockPanel>'
Replace-ExactlyOnce -Path $xamlPath -Old $clipboardDockOld -New $clipboardDockNew -Description 'Add direct clipboard capture toggle and status'
$clipboardListOld = '<ListBox x:Name="ClipboardList" Grid.Row="1" DisplayMemberPath="Preview" MouseDoubleClick="Clipboard_MouseDoubleClick" Margin="5"/>'
$clipboardListNew = '<ListBox x:Name="ClipboardList" Grid.Row="1" MouseDoubleClick="Clipboard_MouseDoubleClick" Margin="5"><ListBox.ItemTemplate><DataTemplate><Border BorderBrush="#252B38" BorderThickness="0,0,0,1" Padding="6"><StackPanel Orientation="Horizontal"><Border x:Name="ClipImageBorder" Width="64" Height="48" Background="#171922" CornerRadius="5" Margin="0,0,9,0" Visibility="Collapsed"><Image Source="{Binding LocalImagePath}" Stretch="UniformToFill"/></Border><StackPanel VerticalAlignment="Center"><TextBlock Text="{Binding Kind}" Foreground="#A8BFFF" FontSize="9" FontWeight="Bold"/><TextBlock Text="{Binding Preview}" Foreground="#E8EAF0" FontSize="11" TextWrapping="Wrap" MaxWidth="430"/></StackPanel></StackPanel></Border><DataTemplate.Triggers><DataTrigger Binding="{Binding Kind}" Value="Image"><Setter TargetName="ClipImageBorder" Property="Visibility" Value="Visible"/></DataTrigger></DataTemplate.Triggers></DataTemplate></ListBox.ItemTemplate><ListBox.ItemContainerStyle><Style TargetType="ListBoxItem"><Setter Property="Padding" Value="0"/><Setter Property="HorizontalContentAlignment" Value="Stretch"/></Style></ListBox.ItemContainerStyle></ListBox>'
Replace-ExactlyOnce -Path $xamlPath -Old $clipboardListOld -New $clipboardListNew -Description 'Show clipboard image preview thumbnails'
$studyMarker = '          <Grid x:Name="StudyPage" Visibility="Collapsed">'
$screenshotPage = @'
          <Grid x:Name="ScreenshotPage" Visibility="Collapsed">
            <Grid.RowDefinitions><RowDefinition Height="Auto"/><RowDefinition Height="*"/></Grid.RowDefinitions>
            <DockPanel Grid.Row="0" Margin="5">
              <TextBlock Text="Capture the full desktop or select a region. The Notch hides briefly during capture." Foreground="#A7AAB6" FontSize="10" VerticalAlignment="Center" TextWrapping="Wrap"/>
              <StackPanel DockPanel.Dock="Right" Orientation="Horizontal">
                <Button Content="Full screen" Click="CaptureFullScreen_Click" Margin="2"/>
                <Button Content="Select area" Click="CaptureRegion_Click" Margin="2"/>
                <Button Content="Copy" Click="CopyScreenshot_Click" Margin="2"/>
                <Button Content="Save PNG" Click="SaveScreenshot_Click" Margin="2"/>
              </StackPanel>
            </DockPanel>
            <Border Grid.Row="1" Background="#11131A" BorderBrush="#2B2E3A" BorderThickness="1" CornerRadius="12" Margin="5" Padding="8">
              <Grid>
                <TextBlock Text="Your screenshot preview will appear here." Foreground="#858A99" HorizontalAlignment="Center" VerticalAlignment="Center"/>
                <Image x:Name="ScreenshotPreview" Stretch="Uniform"/>
              </Grid>
            </Border>
          </Grid>
'@
Replace-ExactlyOnce -Path $xamlPath -Old $studyMarker -New ($screenshotPage + $studyMarker) -Description 'Screenshot capture page'

$windowCode = Join-Path $project 'Views/NotchWindow.xaml.cs'
Replace-ExactlyOnce -Path $windowCode -Old '        InitializeComponent();' -New '        _loadingSettings = true;'+[Environment]::NewLine+'        InitializeComponent();' -Description 'Suppress XAML initialization change events until controls are ready'
Replace-ExactlyOnce -Path $windowCode -Old 'var pages = new[] { HomePage, FilesPage, ClipboardPage, FocusPage, NotesPage, SettingsPage, StudyPage };' -New 'var pages = new[] { HomePage, FilesPage, ClipboardPage, FocusPage, NotesPage, SettingsPage, StudyPage, ScreenshotPage };' -Description 'Screenshot page navigation mapping'
Replace-ExactlyOnce -Path $windowCode -Old '"Independent Study Mode companion" }[index]' -New '"Independent Study Mode companion", "Screenshot capture tools" }[index]' -Description 'Screenshot page status label'
Replace-RegexExactlyOnce -Path $windowCode -Pattern '(?s)    private void Window_Loaded\(object sender, RoutedEventArgs e\)\s*\{.*?\n    \}' -Replacement @'
    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        InitializeDashboardExtras();
        InitializeVoiceCommands();
        InitializeTimerTools();
        InitializeCalendar();
        InitializeWeatherSettings();
        InitializeMediaControls();
        InitializeClipboardControls();
        StartStudyStatusPolling();
        InitializeScreenCompatibility();
        InitializeNotchCustomization();
        PositionAtTopCenter();
        _focusRemaining = TimeSpan.FromMinutes(Math.Clamp(_settings.FocusMinutes, 1, 180));
        UpdateFocusDisplay();
        UpdateClock(); UpdateSystemStats();
    }
'@ -Description 'Initialize all productivity services and persisted Notch settings at startup'
Replace-RegexExactlyOnce -Path $windowCode -Pattern '(?s)    private void PositionAtTopCenter\(\)\s*\{.*?\n    \}' -Replacement @'
    private void PositionAtTopCenter()
    {
        if (_settings.HasSavedNotchPosition)
        {
            var virtualLeft = SystemParameters.VirtualScreenLeft;
            var virtualTop = SystemParameters.VirtualScreenTop;
            var virtualWidth = Math.Max(Width, SystemParameters.VirtualScreenWidth);
            var virtualHeight = Math.Max(Height, SystemParameters.VirtualScreenHeight);
            var savedLeft = _settings.NotchLeft + (_settings.NotchWidth - Width) / 2;
            Left = Math.Clamp(savedLeft, virtualLeft, virtualLeft + virtualWidth - Width);
            Top = Math.Clamp(_settings.NotchTop, virtualTop, virtualTop + virtualHeight - Height);
            return;
        }

        var area = SystemParameters.WorkArea;
        Left = area.Left + (area.Width - Width) / 2;
        Top = area.Top + 2;
    }
'@ -Description 'Restore saved Notch location and keep it on a visible screen'
Replace-RegexExactlyOnce -Path $windowCode -Pattern '(?s)    private void Collapse\(\)\s*\{.*?\n    \}' -Replacement @'
    private void Collapse()
    {
        if (!_expanded) return;
        _expanded = false;
        ExpandedView.Visibility = Visibility.Collapsed;
        CompactView.Visibility = Visibility.Visible;
        Width = _settings.NotchWidth;
        Height = _settings.NotchHeight;
        Shell.CornerRadius = new CornerRadius(Math.Min(Height / 2, 30));
        PositionAtTopCenter();
    }
'@ -Description 'Restore configured compact Notch dimensions'
Replace-ExactlyOnce -Path $windowCode -Old '_settings.EyeSize = EyeSizeSlider.Value; _settings.EyeSpacing = EyeSpacingSlider.Value; _settings.EyeGlow = EyeGlowSlider.Value; _settings.BlinkIntervalSeconds = BlinkSlider.Value;' -New '_settings.EyeSize = EyeSizeSlider.Value; _settings.EyeSpacing = EyeSpacingSlider.Value; _settings.EyeGlow = EyeGlowSlider.Value; _settings.BlinkIntervalSeconds = BlinkSlider.Value; ApplyNotchCustomizationFromUi();' -Description 'Persist Notch customization with other settings'



# Copy the local authenticated command bridge into the bundled Study engine.
$studyEngineOverlay = Join-Path $PSScriptRoot 'src/LxH.Notch/StudyEngine/study_control_bridge.py'
if (-not (Test-Path -LiteralPath $studyEngineOverlay)) {
    throw "The maintained Study bridge helper is missing from the overlay: $studyEngineOverlay"
}
$studyEngineTarget = Join-Path $project 'StudyEngine'
New-Item -ItemType Directory -Path $studyEngineTarget -Force | Out-Null
Copy-Item -LiteralPath $studyEngineOverlay -Destination (Join-Path $studyEngineTarget 'study_control_bridge.py') -Force

# Show the original Study Mode controls inside the Notch. Each button dispatches to
# the original Python function through a loopback-only token-authenticated bridge.
$studyControlsMarker = '<TextBlock x:Name="StudyStatusText" Text="Study module is not prepared yet." Foreground="#A8BFFF" FontSize="10" TextWrapping="Wrap" Margin="0,11,0,0"/>'
$studyControlsBlock = @'
                    <TextBlock Text="STUDY CONTROL CENTER" Foreground="#A8BFFF" FontSize="10" FontWeight="Bold" Margin="0,12,0,7"/>
                    <WrapPanel>
                      <Button Content="Start Study" Tag="start_study" Click="StudyControl_Click" Margin="2"/>
                      <Button Content="Quick Study" Tag="quick_study" Click="StudyControl_Click" Margin="2"/>
                      <Button Content="Skip Starting Break" Tag="skip_starting_break" Click="StudyControl_Click" Margin="2"/>
                      <Button Content="Start Parent Break" Tag="start_parent_break" Click="StudyControl_Click" Margin="2"/>
                      <Button Content="End Parent Break" Tag="end_parent_break" Click="StudyControl_Click" Margin="2"/>
                      <Button Content="Pause / Resume" Tag="pause_resume" Click="StudyControl_Click" Margin="2"/>
                      <Button Content="Show Timer" Tag="show_timer" Click="StudyControl_Click" Margin="2"/>
                      <Button Content="Hide Timer" Tag="hide_timer" Click="StudyControl_Click" Margin="2"/>
                      <Button Content="Today's Tasks" Tag="today_tasks" Click="StudyControl_Click" Margin="2"/>
                      <Button Content="Edit Tasks" Tag="edit_tasks" Click="StudyControl_Click" Margin="2"/>
                      <Button Content="Study Records" Tag="study_records" Click="StudyControl_Click" Margin="2"/>
                      <Button Content="Settings" Tag="settings" Click="StudyControl_Click" Margin="2"/>
                      <Button Content="Reset Today" Tag="reset_today" Click="StudyControl_Click" Margin="2"/>
                      <Button Content="Exit Today" Tag="exit_today" Click="StudyControl_Click" Margin="2"/>
                    </WrapPanel>
                    <Border Background="#101B28" BorderBrush="#20364D" BorderThickness="1" CornerRadius="12" Padding="12" Margin="2,8,2,2">
                      <StackPanel>
                        <TextBlock x:Name="StudyLivePhaseText" Text="CONNECTING TO STUDY ENGINE" Foreground="#A8BFFF" FontSize="10" FontWeight="Bold"/>
                        <TextBlock x:Name="StudyLiveRemainingText" Text="--:--:--" Foreground="#F5F6FA" FontSize="28" FontWeight="Bold" Margin="0,3,0,0"/>
                      </StackPanel>
                    </Border>
'@ + $studyControlsMarker
Replace-ExactlyOnce -Path $xamlPath -Old $studyControlsMarker -New $studyControlsBlock -Description 'Expose original Study tray controls inside the Notch'


# Productivity features: auto-saved notes, quick launcher, in-app notifications, daily score and battery alerts.
$notesOld = @'
          <Grid x:Name="NotesPage" Visibility="Collapsed">
            <Grid.RowDefinitions><RowDefinition Height="*"/><RowDefinition Height="Auto"/></Grid.RowDefinitions>
            <TextBox x:Name="NotesBox" Grid.Row="0" AcceptsReturn="True" TextWrapping="Wrap" VerticalScrollBarVisibility="Auto" Background="#11131A" BorderBrush="#2B2E3A"/>
            <Button Grid.Row="1" Content="Save notes" HorizontalAlignment="Right" Margin="5" Click="SaveNotes_Click"/>
          </Grid>
'@
$notesNew = @'
          <Grid x:Name="NotesPage" Visibility="Collapsed">
            <Grid.RowDefinitions><RowDefinition Height="Auto"/><RowDefinition Height="*"/><RowDefinition Height="Auto"/></Grid.RowDefinitions>
            <CheckBox x:Name="PinNotesCheck" Grid.Row="0" Content="Pin note on Home dashboard" Foreground="#E8EAF0" Margin="8,4,8,8" Checked="NotesPin_Changed" Unchecked="NotesPin_Changed"/>
            <TextBox x:Name="NotesBox" Grid.Row="1" AcceptsReturn="True" TextWrapping="Wrap" VerticalScrollBarVisibility="Auto" Background="#11131A" BorderBrush="#2B2E3A" TextChanged="Notes_TextChanged"/>
            <Button Grid.Row="2" Content="Save notes now" HorizontalAlignment="Right" Margin="5" Click="SaveNotes_Click"/>
          </Grid>
'@
$notesPattern = '(?s)<Grid x:Name="NotesPage" Visibility="Collapsed">\s*<Grid.RowDefinitions>.*?</Grid.RowDefinitions>\s*<TextBox x:Name="NotesBox".*?</Grid>'
Replace-RegexExactlyOnce -Path $xamlPath -Pattern $notesPattern -Replacement $notesNew -Description 'Notes auto-save and pin interface'

Replace-ExactlyOnce -Path $xamlPath -Old '<TextBlock Text="LIVE MODULES" Style="{StaticResource SmallLabel}"/><TextBlock Text="Music · Calendar · Weather" Foreground="#F3F4F8" FontSize="13" Margin="0,5,0,0"/><TextBlock Text="Connectors are in development; no sample data is shown." TextWrapping="Wrap" Style="{StaticResource SmallLabel}" Margin="0,5,0,0"/>' -New '<TextBlock Text="DAILY PRODUCTIVITY SCORE" Style="{StaticResource SmallLabel}"/><TextBlock x:Name="ProductivityScoreText" Text="—" Foreground="#F3F4F8" FontSize="24" FontWeight="SemiBold" Margin="0,4,0,0"/><TextBlock x:Name="ProductivityDetailText" Text="Start Study Mode to begin tracking" Foreground="#A7AAB6" FontSize="9" TextWrapping="Wrap" Margin="0,3,0,0"/><TextBlock x:Name="PinnedNoteLabel" Text="PINNED NOTE" Foreground="#A8BFFF" FontSize="9" FontWeight="Bold" Margin="0,8,0,2" Visibility="Collapsed"/><TextBlock x:Name="HomePinnedNote" Foreground="#D5D7E0" FontSize="10" TextWrapping="Wrap" Visibility="Collapsed"/>' -Description 'Productivity score dashboard and pinned note preview'

Replace-ExactlyOnce -Path $xamlPath -Old '<CheckBox x:Name="BrowserAutoHideCheck" Content="Auto-hide Notch while using browsers" Foreground="#E8EAF0" Margin="0,8,0,0"/>' -New '<CheckBox x:Name="BatteryAlertsCheck" Content="Show low and critical battery alerts" Foreground="#E8EAF0" Margin="0,8,0,0" Checked="Settings_Changed" Unchecked="Settings_Changed"/><CheckBox x:Name="BrowserAutoHideCheck" Content="Auto-hide Notch while using browsers" Foreground="#E8EAF0" Margin="0,8,0,0"/>' -Description 'Battery alert preference'

$pageMarkup = @'
          <Grid x:Name="QuickLauncherPage" Visibility="Collapsed">
            <Grid.RowDefinitions><RowDefinition Height="Auto"/><RowDefinition Height="*"/></Grid.RowDefinitions>
            <DockPanel Grid.Row="0" Margin="6">
              <TextBox x:Name="LauncherSearchBox" MinWidth="300" FontSize="13" ToolTip="Search Start Menu apps, desktop shortcuts, paths or websites" TextChanged="QuickLauncherSearch_TextChanged" KeyDown="QuickLauncherSearch_KeyDown"/>
              <Button Content="Open" DockPanel.Dock="Right" Click="QuickLauncherOpen_Click" Margin="6,0,0,0"/>
            </DockPanel>
            <ListBox x:Name="LauncherResults" Grid.Row="1" DisplayMemberPath="DisplayText" MouseDoubleClick="LauncherResult_DoubleClick" Margin="5"/>
          </Grid>
          <Grid x:Name="NotificationsPage" Visibility="Collapsed">
            <Grid.RowDefinitions><RowDefinition Height="Auto"/><RowDefinition Height="*"/></Grid.RowDefinitions>
            <DockPanel Grid.Row="0" Margin="6">
              <TextBlock Text="LxH alerts and local app events" Foreground="#A7AAB6" FontSize="11" VerticalAlignment="Center"/>
              <Button Content="Clear history" DockPanel.Dock="Right" Click="NotificationsClear_Click"/>
            </DockPanel>
            <ListBox x:Name="NotificationsList" Grid.Row="1" DisplayMemberPath="DisplayText" Margin="5"/>
          </Grid>
          <Grid x:Name="VoicePage" Visibility="Collapsed">
            <ScrollViewer VerticalScrollBarVisibility="Auto">
              <StackPanel Margin="12">
                <TextBlock Text="OFFLINE VOICE COMMANDS" Foreground="#A8BFFF" FontSize="11" FontWeight="Bold"/>
                <TextBlock Text="Voice recognition runs on this PC using an installed Windows speech recognizer. Press Start Listening to activate the microphone; press Stop to release it. LxH does not send or store microphone audio." Foreground="#A7AAB6" FontSize="10" TextWrapping="Wrap" Margin="0,7,0,12"/>
                <StackPanel Orientation="Horizontal">
                  <Button x:Name="VoiceStartButton" Content="Start Listening" Click="VoiceStart_Click" Margin="0,0,8,0"/>
                  <Button x:Name="VoiceStopButton" Content="Stop" Click="VoiceStop_Click" IsEnabled="False"/>
                </StackPanel>
                <TextBlock x:Name="VoiceStatusText" Text="Offline voice is idle." Foreground="#A8BFFF" FontSize="10" TextWrapping="Wrap" Margin="0,10,0,12"/>
                <TextBlock Text="SUPPORTED PHRASES" Foreground="#A8BFFF" FontSize="10" FontWeight="Bold" Margin="0,0,0,6"/>
                <TextBlock Text="Start Study · Quick Study · Show Timer · Hide Timer · Show Tasks · Edit Tasks · Show Study Records · Start Parent Break · End Parent Break · Pause Resume Study&#10;Open Study · Open Clipboard · Open Notes · Open Settings · Open Launcher · Open Notifications · Open Voice Commands · Open Calendar · Open Weather · Open Media · Take Screenshot · Start Focus · Pause Focus · Reset Focus" Foreground="#D5D7E0" FontSize="10" TextWrapping="Wrap" LineHeight="18"/>
                <TextBlock Text="If no offline recognizer appears, install an offline speech recognition language through Windows Settings → Time &amp; language → Language &amp; region. No cloud speech service is used." Foreground="#858A99" FontSize="9" TextWrapping="Wrap" Margin="0,12,0,0"/>
              </StackPanel>
            </ScrollViewer>
          </Grid>
          <Grid x:Name="TimersPage" Visibility="Collapsed">
            <ScrollViewer VerticalScrollBarVisibility="Auto">
              <StackPanel Margin="12">
                <TextBlock Text="STOPWATCH" Foreground="#A8BFFF" FontSize="10" FontWeight="Bold"/>
                <TextBlock x:Name="StopwatchValueText" Text="00:00:00" Foreground="#F5F6FA" FontSize="36" FontWeight="SemiBold" Margin="0,5,0,10"/>
                <StackPanel Orientation="Horizontal">
                  <Button x:Name="StopwatchToggleButton" Content="Start" Click="StopwatchToggle_Click" Margin="0,0,8,0"/>
                  <Button Content="Reset" Click="StopwatchReset_Click"/>
                </StackPanel>
                <Border Background="#101B28" BorderBrush="#20364D" BorderThickness="1" CornerRadius="12" Padding="12" Margin="0,16,0,14">
                  <StackPanel>
                    <TextBlock Text="COUNTDOWN TIMER" Foreground="#A8BFFF" FontSize="10" FontWeight="Bold"/>
                    <TextBlock x:Name="CountdownValueText" Text="25:00" Foreground="#F5F6FA" FontSize="34" FontWeight="SemiBold" Margin="0,5,0,8"/>
                    <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
                      <TextBox x:Name="CountdownMinutesBox" Text="25" Width="70" ToolTip="Duration in minutes"/>
                      <TextBlock Text=" minutes" Foreground="#A7AAB6" VerticalAlignment="Center" Margin="7,0,12,0"/>
                      <Button x:Name="CountdownToggleButton" Content="Start" Click="CountdownToggle_Click" Margin="0,0,7,0"/>
                      <Button Content="Reset" Click="CountdownReset_Click"/>
                    </StackPanel>
                  </StackPanel>
                </Border>
                <Border Background="#101B28" BorderBrush="#20364D" BorderThickness="1" CornerRadius="12" Padding="12" Margin="0,8,0,10">
                  <StackPanel>
                    <TextBlock Text="POMODORO · 25 MIN FOCUS / 5 MIN BREAK" Foreground="#A8BFFF" FontSize="10" FontWeight="Bold"/>
                    <TextBlock x:Name="PomodoroPhaseText" Text="FOCUS · CYCLE 1" Foreground="#A7AAB6" FontSize="10" Margin="0,6,0,0"/>
                    <TextBlock x:Name="PomodoroValueText" Text="25:00" Foreground="#F5F6FA" FontSize="30" FontWeight="SemiBold" Margin="0,2,0,8"/>
                    <StackPanel Orientation="Horizontal">
                      <Button x:Name="PomodoroToggleButton" Content="Start" Click="PomodoroToggle_Click" Margin="0,0,8,0"/>
                      <Button Content="Stop" Click="PomodoroStop_Click"/>
                    </StackPanel>
                  </StackPanel>
                </Border>
                <TextBlock x:Name="TimerStatusText" Text="Ready" Foreground="#A7AAB6" FontSize="10" TextWrapping="Wrap"/>
              </StackPanel>
            </ScrollViewer>
          </Grid>
          <Grid x:Name="CalendarPage" Visibility="Collapsed">
            <ScrollViewer VerticalScrollBarVisibility="Auto">
              <StackPanel Margin="12">
                <TextBlock Text="CALENDAR &amp; REMINDERS" Foreground="#A8BFFF" FontSize="10" FontWeight="Bold"/>
                <TextBox x:Name="CalendarTitleBox" ToolTip="Event title" Margin="0,8,0,6"/>
                <DatePicker x:Name="CalendarDatePicker" Margin="0,0,0,6"/>
                <StackPanel Orientation="Horizontal" Margin="0,0,0,6">
                  <TextBox x:Name="CalendarTimeBox" Width="90" Text="09:00" ToolTip="24-hour time HH:mm"/>
                  <TextBlock Text="Time · 24-hour HH:mm" Foreground="#A7AAB6" VerticalAlignment="Center" Margin="8,0,0,0"/>
                </StackPanel>
                <TextBox x:Name="CalendarNotesBox" AcceptsReturn="True" Height="54" TextWrapping="Wrap" ToolTip="Optional notes" Margin="0,0,0,6"/>
                <StackPanel Orientation="Horizontal">
                  <Button Content="Add event" Click="AddCalendarEvent_Click" Margin="0,0,8,0"/>
                  <Button Content="Remove selected" Click="RemoveCalendarEvent_Click"/>
                </StackPanel>
                <TextBlock Text="UPCOMING EVENTS" Foreground="#A8BFFF" FontSize="10" FontWeight="Bold" Margin="0,14,0,6"/>
                <ListBox x:Name="CalendarEventsList" DisplayMemberPath="DisplayText" MinHeight="130"/>
                <TextBlock x:Name="CalendarStatusText" Text="Events are stored locally on this PC." Foreground="#A7AAB6" FontSize="10" TextWrapping="Wrap" Margin="0,8,0,0"/>
                <TextBlock Text="Reminders are added to the local Notification Center up to five minutes before an event." Foreground="#858A99" FontSize="9" TextWrapping="Wrap" Margin="0,6,0,0"/>
              </StackPanel>
            </ScrollViewer>
          </Grid>
          <Grid x:Name="WeatherPage" Visibility="Collapsed">
            <ScrollViewer VerticalScrollBarVisibility="Auto">
              <StackPanel Margin="12">
                <TextBlock Text="LIVE WEATHER" Foreground="#A8BFFF" FontSize="10" FontWeight="Bold"/>
                <StackPanel Orientation="Horizontal" Margin="0,8,0,8">
                  <TextBox x:Name="WeatherLocationBox" MinWidth="180" ToolTip="City or town name"/>
                  <Button x:Name="WeatherRefreshButton" Content="Refresh" Click="RefreshWeather_Click" Margin="8,0,0,0"/>
                </StackPanel>
                <TextBlock x:Name="WeatherPlaceText" Text="Choose your city" Foreground="#A7AAB6" FontSize="11"/>
                <TextBlock x:Name="WeatherTemperatureText" Text="--°C" Foreground="#F5F6FA" FontSize="42" FontWeight="SemiBold" Margin="0,4,0,0"/>
                <TextBlock x:Name="WeatherConditionText" Text="Current conditions" Foreground="#D5D7E0" FontSize="14" Margin="0,0,0,10"/>
                <TextBlock x:Name="WeatherFeelsLikeText" Text="Feels like --°C" Foreground="#A7AAB6" FontSize="10" Margin="0,2,0,0"/>
                <TextBlock x:Name="WeatherHumidityText" Text="Humidity · --" Foreground="#A7AAB6" FontSize="10" Margin="0,2,0,0"/>
                <TextBlock x:Name="WeatherWindText" Text="Wind · --" Foreground="#A7AAB6" FontSize="10" Margin="0,2,0,0"/>
                <TextBlock x:Name="WeatherStatusText" Text="Enter a city to see current weather. Internet is required." Foreground="#A7AAB6" FontSize="9" TextWrapping="Wrap" Margin="0,12,0,0"/>
                <TextBlock Text="Weather data by Open-Meteo. City search and current conditions require internet access." Foreground="#858A99" FontSize="9" TextWrapping="Wrap" Margin="0,6,0,0"/>
              </StackPanel>
            </ScrollViewer>
          </Grid>
          <Grid x:Name="MediaPage" Visibility="Collapsed">
            <ScrollViewer VerticalScrollBarVisibility="Auto">
              <StackPanel Margin="12">
                <TextBlock Text="NOW PLAYING ON THIS PC" Foreground="#A8BFFF" FontSize="10" FontWeight="Bold"/>
                <Border Background="#101B28" BorderBrush="#20364D" BorderThickness="1" CornerRadius="12" Padding="12" Margin="0,8,0,10">
                  <StackPanel>
                    <Image x:Name="MediaArtwork" Width="150" Height="150" Stretch="UniformToFill" HorizontalAlignment="Center" Margin="0,0,0,12"/>
                    <TextBlock x:Name="MediaTitleText" Text="Nothing playing" Foreground="#F5F6FA" FontSize="17" FontWeight="SemiBold" TextWrapping="Wrap" TextAlignment="Center"/>
                    <TextBlock x:Name="MediaArtistText" Text="Start music or video on this PC" Foreground="#D5D7E0" FontSize="12" TextWrapping="Wrap" TextAlignment="Center" Margin="0,4,0,0"/>
                    <TextBlock x:Name="MediaAlbumText" Text="" Foreground="#A7AAB6" FontSize="10" TextWrapping="Wrap" TextAlignment="Center" Margin="0,3,0,0"/>
                    <TextBlock x:Name="MediaSourceText" Text="" Foreground="#858A99" FontSize="9" TextWrapping="Wrap" TextAlignment="Center" Margin="0,6,0,0"/>
                    <TextBlock x:Name="MediaPlaybackText" Text="Idle" Foreground="#A8BFFF" FontSize="9" TextAlignment="Center" Margin="0,3,0,0"/>
                  </StackPanel>
                </Border>
                <StackPanel x:Name="MediaPlaybackControls" Orientation="Horizontal" HorizontalAlignment="Center" IsEnabled="False">
                  <Button Content="Previous" Click="MediaPrevious_Click" Margin="2"/>
                  <Button x:Name="MediaPlayPauseButton" Content="Play" Click="MediaPlayPause_Click" Margin="2"/>
                  <Button Content="Next" Click="MediaNext_Click" Margin="2"/>
                  <Button Content="Refresh" Click="MediaRefresh_Click" Margin="2"/>
                </StackPanel>
                <TextBlock Text="LIVE AUDIO VISUALIZER" Foreground="#A8BFFF" FontSize="10" FontWeight="Bold" Margin="0,16,0,5"/>
                <CheckBox x:Name="MediaVisualizerCheck" Content="Enable local output spectrum visualizer" Foreground="#E8EAF0"/>
                <TextBlock Text="When enabled, LxH analyzes system output in memory to draw spectrum bars. It does not save or record audio." Foreground="#858A99" FontSize="9" TextWrapping="Wrap" Margin="0,4,0,8"/>
                <StackPanel x:Name="VisualizerBarsPanel" Orientation="Horizontal" Height="50" HorizontalAlignment="Center" VerticalAlignment="Bottom"/>
                <TextBlock x:Name="MediaVisualizerStatusText" Text="Visualizer is off." Foreground="#A7AAB6" FontSize="9" TextWrapping="Wrap" Margin="0,6,0,0"/>
                <TextBlock x:Name="MediaStatusText" Text="Windows media sessions are checked automatically." Foreground="#A7AAB6" FontSize="9" TextWrapping="Wrap" Margin="0,8,0,0"/>
              </StackPanel>
            </ScrollViewer>
          </Grid>
'@
$pagesEndOld = '        </Grid>' + $newline + '        <TextBlock Grid.Row="3" x:Name="StatusText"'
$pagesEndNew = $pageMarkup + $newline + '        </Grid>' + $newline + '        <TextBlock Grid.Row="3" x:Name="StatusText"'
Replace-ExactlyOnce -Path $xamlPath -Old $pagesEndOld -New $pagesEndNew -Description 'Quick Launcher and Notification Center content pages'


# Keep the new pages in the original Tab_Click routing table.
Replace-ExactlyOnce -Path $windowCode -Old 'var pages = new[] { HomePage, FilesPage, ClipboardPage, FocusPage, NotesPage, SettingsPage, StudyPage, ScreenshotPage };' -New 'var pages = new[] { HomePage, FilesPage, ClipboardPage, FocusPage, NotesPage, SettingsPage, StudyPage, ScreenshotPage, QuickLauncherPage, NotificationsPage, VoicePage, TimersPage, CalendarPage, WeatherPage, MediaPage };' -Description 'Route all current Notch pages including Media Player'
Replace-ExactlyOnce -Path $windowCode -Old '"Independent Study Mode companion", "Screenshot capture tools" }[index]' -New '"Independent Study Mode companion", "Screenshot capture tools", "Quick Launcher", "LxH Notification Center", "Offline voice commands", "Stopwatch and countdown timers", "Calendar and local reminders", "Live weather", "Windows media player and visualizer" }[index]' -Description 'New productivity page labels including Media Player'

Replace-ExactlyOnce -Path $windowCode -Old 'EyesEnabledCheck.IsChecked = _settings.EyesEnabled; EyeTrackingCheck.IsChecked = _settings.EyeTracking; ClipboardTrackingCheck.IsChecked = _settings.ClipboardTracking;' -New 'EyesEnabledCheck.IsChecked = _settings.EyesEnabled; EyeTrackingCheck.IsChecked = _settings.EyeTracking; ClipboardTrackingCheck.IsChecked = _settings.ClipboardTracking; BatteryAlertsCheck.IsChecked = _settings.BatteryAlertsEnabled;' -Description 'Load battery alert setting'
Replace-ExactlyOnce -Path $windowCode -Old '_settings.EyesEnabled = EyesEnabledCheck.IsChecked == true; _settings.EyeTracking = EyeTrackingCheck.IsChecked == true; _settings.ClipboardTracking = ClipboardTrackingCheck.IsChecked == true;' -New '_settings.EyesEnabled = EyesEnabledCheck.IsChecked == true; _settings.EyeTracking = EyeTrackingCheck.IsChecked == true; _settings.ClipboardTracking = ClipboardTrackingCheck.IsChecked == true; _settings.BatteryAlertsEnabled = BatteryAlertsCheck.IsChecked == true;' -Description 'Save battery alert setting'

Replace-ExactlyOnce -Path $windowCode -Old 'NetworkText.Text = _stats.NetworkText;' -New 'NetworkText.Text = _stats.NetworkText; UpdateDashboardExtras();' -Description 'Refresh alerts and daily score with system stats'

Replace-RegexExactlyOnce -Path $windowCode -Pattern '(?s)_loadingSettings = false;\s*ApplyEyeAppearance\(\);\s*ScheduleBlink\(\);' -Replacement '_loadingSettings = false; ApplyEyeAppearance(); ApplyAppTheme(); ScheduleBlink();' -Description 'Apply selected light or dark app palette during initial settings load'
Replace-RegexExactlyOnce -Path $windowCode -Pattern '(?s)_storage\.Save\(_settings\);\s*ApplyEyeAppearance\(\);\s*ScheduleBlink\(\);' -Replacement '_storage.Save(_settings); ApplyEyeAppearance(); ApplyAppTheme(); ScheduleBlink();' -Description 'Apply theme changes immediately when settings are saved'
Replace-ExactlyOnce -Path $windowCode -Old '        _expanded = true;' -New '        _expanded = true;' + [Environment]::NewLine + '        ApplyAppTheme();' -Description 'Apply expanded light theme when opening the Notch'
Replace-ExactlyOnce -Path $windowCode -Old '        _expanded = false;' -New '        _expanded = false;' + [Environment]::NewLine + '        ApplyAppTheme();' -Description 'Restore compact notch palette when collapsing'
Replace-ExactlyOnce -Path $windowCode -Old '        _storage.Save(_settings); SaveFileShelf();' -New '        PrepareDashboardExtrasForClose();' + [Environment]::NewLine + '        StopStudyStatusPolling();' + [Environment]::NewLine + '        _storage.Save(_settings); SaveFileShelf();' -Description 'Flush notes and stop Study polling before closing'

Replace-RegexExactlyOnce -Path $windowCode -Pattern '(?s)    private void SaveNotes_Click\(object sender, RoutedEventArgs e\)\s*\{.*?\n    \}' -Replacement @'
    private void SaveNotes_Click(object sender, RoutedEventArgs e) => SaveNotesNow();
'@ -Description 'Route manual save through notes auto-save service'

$statsService = Join-Path $project 'Services/SystemStatsService.cs'
Replace-ExactlyOnce -Path $statsService -Old 'public string BatteryText { get; private set; } = "Battery: --";' -New ('public string BatteryText { get; private set; } = "Battery: --";' + [Environment]::NewLine + '    public int BatteryPercent { get; private set; } = -1;' + [Environment]::NewLine + '    public bool IsOnAcPower { get; private set; }') -Description 'Expose battery percentage and AC state'
Replace-ExactlyOnce -Path $statsService -Old 'if (GetSystemPowerStatus(out var power)) BatteryText = power.BatteryFlag == 128 ? "No battery" : power.BatteryLifePercent == 255 ? "Battery: --" : $"Battery: {power.BatteryLifePercent}%";' -New 'if (GetSystemPowerStatus(out var power)) { IsOnAcPower = power.ACLineStatus == 1; BatteryPercent = power.BatteryFlag == 128 || power.BatteryLifePercent == 255 ? -1 : Math.Clamp((int)power.BatteryLifePercent, 0, 100); BatteryText = BatteryPercent < 0 ? "No battery" : $"Battery: {BatteryPercent}%{(IsOnAcPower ? " · AC" : "")}"; }' -Description 'Read battery percent and charging status'


# Complete the core Notch interaction layer after all legacy-compatible overlays.
$windowCode = Join-Path $project 'Views/NotchWindow.xaml.cs'
Replace-RegexExactlyOnce -Path $windowCode -Pattern '(?s)    private void Expand\(\)\s*\{.*?\n    \}' -Replacement @'
    private void Expand()
    {
        if (_expanded && _notchTransitionTimer is null) return;
        AnimateNotchTransition(expand: true);
    }
'@ -Description 'Use a smooth reversible hover expansion transition'
Replace-RegexExactlyOnce -Path $windowCode -Pattern '(?s)    private void Collapse\(\)\s*\{.*?\n    \}' -Replacement @'
    private void Collapse()
    {
        if (!_expanded && _notchTransitionTimer is null) return;
        AnimateNotchTransition(expand: false);
    }
'@ -Description 'Use a smooth reversible collapse transition'
Replace-ExactlyOnce -Path $windowCode -Old 'if (e.ClickCount == 2) { try { DragMove(); } catch { } return; }' -New 'if (e.ClickCount == 2) { try { DragMove(); SaveCurrentNotchPosition(); } catch { } return; }' -Description 'Persist a compact Notch position changed by double-click dragging'
Replace-ExactlyOnce -Path $windowCode -Old '        base.OnClosed(e);' -New ('        StopNotchTransition();' + [Environment]::NewLine + '        base.OnClosed(e);') -Description 'Stop the short-lived Notch animation timer on exit'

$xamlPath = Join-Path $project 'Views/NotchWindow.xaml'
Replace-ExactlyOnce -Path $xamlPath -Old '<Slider x:Name="NotchHeightSlider" Minimum="28" Maximum="70" Value="38" ValueChanged="NotchCustomization_Changed"/>' -New '<Slider x:Name="NotchHeightSlider" Minimum="36" Maximum="70" Value="38" ValueChanged="NotchCustomization_Changed"/>' -Description 'Keep the compact Notch tall enough for its default eyes and text'
$customizationPath = Join-Path $project 'Views/NotchWindow.Customization.cs'
Replace-ExactlyOnce -Path $customizationPath -Old '_settings.NotchHeight = Math.Clamp(NotchHeightSlider.Value, 28, 70);' -New '_settings.NotchHeight = Math.Clamp(NotchHeightSlider.Value, 36, 70);' -Description 'Enforce the usable compact Notch minimum height'


# Independent custom colour controls for Living Eyes.
$xamlPath = Join-Path $project 'Views/NotchWindow.xaml'
$eyeColorRow = @'
<StackPanel Orientation="Horizontal" Margin="0,0,0,7"><TextBlock Text="Eye colour" Foreground="#D7D9E1" Width="105" VerticalAlignment="Center"/><ComboBox x:Name="EyeColorCombo" Width="145" SelectionChanged="Settings_Changed"><ComboBoxItem Content="Theme"/><ComboBoxItem Content="White"/><ComboBoxItem Content="Cyan"/><ComboBoxItem Content="Violet"/><ComboBoxItem Content="Orange"/><ComboBoxItem Content="Green"/><ComboBoxItem Content="Custom"/></ComboBox><Border x:Name="EyeColorSwatch" Width="24" Height="22" Margin="7,0,4,0" CornerRadius="5" Background="#A8BFFF" BorderBrush="#687287" BorderThickness="1"/><Button Content="Choose…" Click="PickEyeColor_Click" Padding="7,3" MinWidth="72"/></StackPanel>
'@
Replace-RegexExactlyOnce -Path $xamlPath -Pattern '(?s)<StackPanel Orientation="Horizontal" Margin="0,0,0,7"><TextBlock Text="Color"[^>]*/><ComboBox x:Name="EyeColorCombo"[^>]*>.*?</ComboBox></StackPanel>' -Replacement $eyeColorRow -Description 'Replace preset-only eye colour selector with custom rainbow picker control'

$glowRow = @'
<StackPanel Orientation="Horizontal" Margin="0,0,0,7"><TextBlock Text="Glow / side colour" Foreground="#D7D9E1" Width="105" VerticalAlignment="Center"/><Border x:Name="EyeGlowColorSwatch" Width="24" Height="22" Margin="7,0,4,0" CornerRadius="5" Background="#A8BFFF" BorderBrush="#687287" BorderThickness="1"/><Button Content="Choose…" Click="PickEyeGlowColor_Click" Padding="7,3" MinWidth="95"/></StackPanel>
'@
$eyeColorRowTrimmed = $eyeColorRow.Trim()
$eyeColorAndGlow = $eyeColorRowTrimmed + [Environment]::NewLine + $glowRow.Trim()
Replace-ExactlyOnce -Path $xamlPath -Old $eyeColorRowTrimmed -New $eyeColorAndGlow -Description 'Add independent eye glow colour control'

$windowCode = Join-Path $project 'Views/NotchWindow.xaml.cs'
Replace-RegexExactlyOnce -Path $windowCode -Pattern '(?s)    private void ApplyEyeAppearance\(\)\s*\{.*?\n    \}' -Replacement @'
    private void ApplyEyeAppearance()
    {
        EyesPanel.Visibility = _settings.EyesEnabled ? Visibility.Visible : Visibility.Collapsed;

        var themeColor = _settings.Theme switch
        {
            "Ember Dark" => "#FF9B65",
            "Ocean Blue" => "#63C9FF",
            "Silver Light" => "#C6CBD8",
            _ => "#A8BFFF"
        };
        var eyeColorText = _settings.EyeColor switch
        {
            "Custom" => _settings.CustomEyeColor,
            "White" => "#FFFFFF",
            "Cyan" => "#63E6FF",
            "Violet" => "#B69AFF",
            "Orange" => "#FF9B65",
            "Green" => "#7EE0B5",
            _ => themeColor
        };

        Color eyeColor;
        Color glowColor;
        try { eyeColor = (Color)ColorConverter.ConvertFromString(eyeColorText); }
        catch { eyeColor = (Color)ColorConverter.ConvertFromString("#A8BFFF"); }
        try { glowColor = (Color)ColorConverter.ConvertFromString(_settings.CustomEyeGlowColor); }
        catch { glowColor = eyeColor; }

        var eyeBrush = new SolidColorBrush(eyeColor);
        var glowBrush = new SolidColorBrush(glowColor);

        foreach (var eye in new[] { EyeLeft, EyeRight })
        {
            eye.Background = eyeBrush;
            eye.Width = _settings.EyeShape == "Round" ? _settings.EyeSize : Math.Max(4, _settings.EyeSize * (_settings.EyeShape == "Oval" ? 0.72 : 0.43));
            eye.Height = _settings.EyeShape == "Round" ? _settings.EyeSize : _settings.EyeSize;
            eye.CornerRadius = _settings.EyeShape == "Vertical" ? new CornerRadius(eye.Width / 2) : _settings.EyeShape == "Oval" ? new CornerRadius(eye.Height / 2) : new CornerRadius(eye.Width / 2);
            eye.Effect = _settings.EyeGlow <= 0 ? null : new DropShadowEffect { Color = glowBrush.Color, BlurRadius = _settings.EyeGlow * 1.6, ShadowDepth = 0, Opacity = Math.Min(1, _settings.EyeGlow / 24) };
        }

        EyeRight.Margin = new Thickness(_settings.EyeSpacing, 0, 0, 0);
        EyeColorSwatch.Background = eyeBrush;
        EyeGlowColorSwatch.Background = glowBrush;
        EyeColorSwatch.ToolTip = $"Eye colour {eyeColorText}";
        EyeGlowColorSwatch.ToolTip = $"Glow / side colour {_settings.CustomEyeGlowColor}";
        Shell.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(_settings.Theme switch { "Ember Dark" => "#493025", "Ocean Blue" => "#243D52", "Silver Light" => "#3A3D48", _ => "#292C37" }));
    }
'@ -Description 'Apply custom eye fill and independent glow colour with saved previews'


# Compact Dynamic Island music status and editable brand; the existing centre eye column and pill height are preserved.
$xamlPath = Join-Path $project 'Views/NotchWindow.xaml'
Replace-ExactlyOnce -Path $xamlPath -Old '<TextBlock Text="LxH" Foreground="#F4F5F8" FontSize="11" FontWeight="Bold"/>' -New '<TextBlock x:Name="NotchBrandText" Text="LxH" Foreground="#F4F5F8" FontSize="11" FontWeight="Bold"/>' -Description 'Add editable compact Notch brand without changing its original text style'

$oldLeftEye = '<Border x:Name="EyeLeft" Width="6" Height="14" Background="#A8BFFF" CornerRadius="3" RenderTransformOrigin="0.5,0.5" Effect="{DynamicResource EyeGlowEffect}"><Border.RenderTransform><ScaleTransform x:Name="EyeLeftScale" ScaleY="1"/></Border.RenderTransform></Border>'
$newLeftEye = '<Border x:Name="EyeLeft" Width="6" Height="14" Background="#A8BFFF" CornerRadius="3" RenderTransformOrigin="0.5,0.5" Effect="{DynamicResource EyeGlowEffect}"><Border.RenderTransform><TransformGroup><ScaleTransform x:Name="EyeLeftScale" ScaleX="1" ScaleY="1"/><TranslateTransform x:Name="EyeLeftTranslate" X="0" Y="0"/></TransformGroup></Border.RenderTransform></Border>'
Replace-ExactlyOnce -Path $xamlPath -Old $oldLeftEye -New $newLeftEye -Description 'Add independent left eye scale and movement transforms'

$oldRightEye = '<Border x:Name="EyeRight" Width="6" Height="14" Background="#A8BFFF" CornerRadius="3" Margin="13,0,0,0" RenderTransformOrigin="0.5,0.5" Effect="{DynamicResource EyeGlowEffect}"><Border.RenderTransform><ScaleTransform x:Name="EyeRightScale" ScaleY="1"/></Border.RenderTransform></Border>'
$newRightEye = '<Border x:Name="EyeRight" Width="6" Height="14" Background="#A8BFFF" CornerRadius="3" Margin="13,0,0,0" RenderTransformOrigin="0.5,0.5" Effect="{DynamicResource EyeGlowEffect}"><Border.RenderTransform><TransformGroup><ScaleTransform x:Name="EyeRightScale" ScaleX="1" ScaleY="1"/><TranslateTransform x:Name="EyeRightTranslate" X="0" Y="0"/></TransformGroup></Border.RenderTransform></Border>'
Replace-ExactlyOnce -Path $xamlPath -Old $oldRightEye -New $newRightEye -Description 'Add independent right eye scale and movement transforms'

$oldClock = '<TextBlock x:Name="ClockText" Grid.Column="2" Text="--:--" Foreground="#C9CAD3" FontSize="11" VerticalAlignment="Center" HorizontalAlignment="Right"/>'
$newRightStatus = '<Grid Grid.Column="2" HorizontalAlignment="Right" VerticalAlignment="Center"><TextBlock x:Name="ClockText" Text="--:--" Foreground="#C9CAD3" FontSize="11" VerticalAlignment="Center" HorizontalAlignment="Right" Visibility="Collapsed"/><StackPanel x:Name="MusicIndicatorPanel" Orientation="Horizontal" VerticalAlignment="Center" HorizontalAlignment="Right" Visibility="Collapsed" ToolTip="Music playback progress"><TextBlock x:Name="MusicIndicatorIcon" Text="♫" FontFamily="Segoe UI Symbol" Foreground="#E7E9F0" FontSize="12" VerticalAlignment="Center" Margin="0,0,5,0"/><ProgressBar x:Name="MusicProgressBar" Width="46" Height="2" Minimum="0" Maximum="100" Value="0" Background="#454955" Foreground="#E7E9F0" BorderThickness="0" VerticalAlignment="Center"/></StackPanel></Grid>'
Replace-ExactlyOnce -Path $xamlPath -Old $oldClock -New $newRightStatus -Description 'Place tiny music icon and progress line in the former clock slot'

$oldClockCheck = '<CheckBox x:Name="ShowClockCheck" Content="Show time beside Living Eyes" Foreground="#E8EAF0" IsChecked="True" Checked="NotchCustomization_Changed" Unchecked="NotchCustomization_Changed" Margin="0,5,0,7"/>'
$newActivityControls = @'
              <TextBlock Text="Brand name" Foreground="#D7D9E1" Margin="0,5,0,2"/>
              <TextBox x:Name="NotchNameBox" Text="LxH" MaxLength="18" Width="180" HorizontalAlignment="Left" TextChanged="NotchName_Changed"/>
              <CheckBox x:Name="ShowClockCheck" Content="Show clock when music indicator is hidden" Foreground="#E8EAF0" IsChecked="False" Checked="NotchCustomization_Changed" Unchecked="NotchCustomization_Changed" Margin="0,5,0,5"/>
              <CheckBox x:Name="AlwaysShowMusicIndicatorCheck" Content="Always show the tiny music icon and progress line" Foreground="#E8EAF0" IsChecked="False" Checked="NotchCustomization_Changed" Unchecked="NotchCustomization_Changed" Margin="0,2,0,5"/>
              <CheckBox x:Name="MusicReactiveEyesCheck" Content="Music-reactive Eyes (Soft Beat · default)" Foreground="#E8EAF0" IsChecked="True" Checked="NotchCustomization_Changed" Unchecked="NotchCustomization_Changed" Margin="0,2,0,5"/>
              <CheckBox x:Name="MusicDanceModeCheck" Content="Dance Mode (more expressive movement)" Foreground="#E8EAF0" IsChecked="False" Checked="NotchCustomization_Changed" Unchecked="NotchCustomization_Changed" Margin="0,2,0,7"/>
'@
Replace-ExactlyOnce -Path $xamlPath -Old $oldClockCheck -New $newActivityControls.TrimEnd() -Description 'Add compact brand, clock, always-on music and Soft Beat/Dance controls'

$windowCode = Join-Path $project 'Views/NotchWindow.xaml.cs'
Replace-RegexExactlyOnce -Path $windowCode -Pattern '(?s)    private void Window_MouseMove\(object sender, MouseEventArgs e\)\s*\{.*?\n    \}' -Replacement @'
    private void Window_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_settings.EyesEnabled || !_settings.EyeTracking || !_expanded)
        {
            EyeLeftTranslate.X = 0;
            EyeRightTranslate.X = 0;
            return;
        }
        var p = e.GetPosition(EyesPanel);
        var dx = Math.Clamp((p.X - EyesPanel.ActualWidth / 2) / Math.Max(1, EyesPanel.ActualWidth / 2), -1, 1) * 1.4;
        EyeLeftTranslate.X = dx;
        EyeRightTranslate.X = dx;
    }
'@ -Description 'Keep pointer tracking independent from music eye movement'

Replace-RegexExactlyOnce -Path $windowCode -Pattern '(?s)    private async void BlinkEyes\(\)\s*\{.*?\n    \}' -Replacement @'
    private async void BlinkEyes()
    {
        _blinkTimer.Stop();
        if (_settings.EyesEnabled)
        {
            var close = new DoubleAnimation(0.12, TimeSpan.FromMilliseconds(85)) { FillBehavior = FillBehavior.Stop };
            EyeLeftScale.BeginAnimation(ScaleTransform.ScaleYProperty, close);
            EyeRightScale.BeginAnimation(ScaleTransform.ScaleYProperty, close);
            await Task.Delay(130);
            var open = new DoubleAnimation(1, TimeSpan.FromMilliseconds(120)) { FillBehavior = FillBehavior.Stop };
            EyeLeftScale.BeginAnimation(ScaleTransform.ScaleYProperty, open);
            EyeRightScale.BeginAnimation(ScaleTransform.ScaleYProperty, open);
        }
        ScheduleBlink();
    }
'@ -Description 'Preserve blink animations while applying audio-driven eye scale'

Write-Output 'LxH Notch maintained source overlay applied successfully.'