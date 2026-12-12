using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LxH.Notch.Services;

namespace LxH.Notch.Views;

public partial class NotchWindow
{
    private readonly Dictionary<string, TextBox> _studySettingEditors = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TextBox> _studyListEditors = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TextBox> _studyShortcutEditors = new(StringComparer.Ordinal);
    private ComboBox? _studyModeEditor;
    private TextBox? _studyScheduleEditor;
    private TextBlock? _studySettingsStatus;
    private Button? _studySettingsRefreshButton;
    private Button? _studySettingsApplyButton;
    private StudySettingsSnapshot? _studySettingsSnapshot;
    private bool _studySettingsBuilt;
    private bool _studySettingsLoading;
    private bool _studySettingsDirty;
    private bool _studySettingsRefreshInFlight;
    private DateTime _lastStudySettingsSyncAt = DateTime.MinValue;

    private static readonly (string Key, string Title)[] StudyListSettingGroups =
    [
        ("study_sites", "Study websites"),
        ("reference_sites", "Permitted / reference websites"),
        ("blocked_sites", "Blocked websites"),
        ("study_apps", "Study applications"),
        ("reference_apps", "Permitted / reference applications"),
        ("blocked_apps", "Blocked applications"),
    ];

    private static readonly (string Key, string Title)[] StudyShortcutGroups =
    [
        ("skip_starting_break", "Skip starting break"),
        ("parent_break_toggle", "Parent Break toggle"),
        ("parent_break_stop", "End Parent Break"),
        ("timer_show_hide", "Show / Hide timer"),
        ("status", "Show status"),
        ("pause_resume", "Pause / Resume"),
    ];

    private void BuildStudySettingsControls()
    {
        if (_studySettingsBuilt) return;
        _studySettingsBuilt = true;
        StudySettingsContentPanel.Children.Clear();

        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        _studySettingsRefreshButton = CreateStudyActionButton("Reload", StudySettingsRefresh_Click);
        _studySettingsApplyButton = CreateStudyActionButton("Apply changes", StudySettingsApply_Click);
        _studySettingsApplyButton.IsEnabled = false;
        buttons.Children.Add(_studySettingsRefreshButton);
        buttons.Children.Add(_studySettingsApplyButton);
        DockPanel.SetDock(buttons, Dock.Right);
        header.Children.Add(buttons);
        var heading = new TextBlock
        {
            Text = "ORIGINAL STUDY SETTINGS",
            Foreground = BrushFromHex("#A8BFFF"),
            FontSize = 10,
            FontWeight = FontWeights.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        header.Children.Add(heading);
        StudySettingsContentPanel.Children.Add(header);

        _studySettingsStatus = new TextBlock
        {
            Text = "Reading settings from the running Study engine…",
            Foreground = BrushFromHex("#A8BFFF"),
            FontSize = 9,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8)
        };
        StudySettingsContentPanel.Children.Add(_studySettingsStatus);

        AddStudyExpander("TIMER & CYCLE", true, panel =>
        {
            _studyModeEditor = CreateStudyCombo(["cyclic", "schedule"]);
            AddStudyComboRow(panel, "Active mode", _studyModeEditor);
            AddStudyInputRow(panel, "First break (HH:MM:SS)", "first_break", true);
            AddStudyInputRow(panel, "Study duration (HH:MM:SS)", "study_time", true);
            AddStudyInputRow(panel, "Break duration (HH:MM:SS)", "break_time", true);
            AddStudyInputRow(panel, "Parent Break allowance (HH:MM:SS)", "parent_break_limit", true);
            AddStudyInputRow(panel, "Daily reset time (HH:MM)", "daily_reset_time");
            AddStudyInputRow(panel, "Ideal daily study hours", "ideal_study_hours");
        });

        AddStudyExpander("WEBSITES & APPLICATIONS", false, panel =>
        {
            foreach (var item in StudyListSettingGroups)
                AddStudyMultilineRow(panel, item.Title, item.Key, 74);
            panel.Children.Add(CreateStudyHint(
                "One entry per line. Lists are saved by the original Study engine and applied through its existing blocker reload path."));
        });

        AddStudyExpander("DAILY SCHEDULE", false, panel =>
        {
            panel.Children.Add(CreateStudyHint(
                "Edit as JSON. Each slot needs name, start, end and type (study, break or free). Times use 24-hour HH:MM. Slots cannot overlap."));
            _studyScheduleEditor = new TextBox
            {
                MinHeight = 110,
                MaxHeight = 220,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.NoWrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 10,
                Margin = new Thickness(0, 4, 0, 6)
            };
            _studyScheduleEditor.TextChanged += (_, _) => MarkStudySettingsDirty();
            panel.Children.Add(_studyScheduleEditor);
        });

        AddStudyExpander("KEYBOARD SHORTCUTS", false, panel =>
        {
            foreach (var item in StudyShortcutGroups)
                AddStudyInputRow(panel, item.Title, "shortcut:" + item.Key);
            panel.Children.Add(CreateStudyHint(
                "Shortcuts are validated for unique combinations. Existing F9/F10 and all other original hotkeys remain owned by Study Mode."));
        });

        AddStudyExpander("TIMER APPEARANCE", false, panel =>
        {
            AddStudyInputRow(panel, "Window opacity (0.10–1.00)", "opacity");
            AddStudyInputRow(panel, "Window width", "window_width");
            AddStudyInputRow(panel, "Window height", "window_height");
            AddStudyInputRow(panel, "Window X position", "position_x");
            AddStudyInputRow(panel, "Window Y position", "position_y");
            AddStudyInputRow(panel, "Font family", "font");
            AddStudyInputRow(panel, "Font size", "font_size");
            AddStudyInputRow(panel, "Theme (dark / light)", "theme");
        });

        AddStudyExpander("SECURITY & DATA OWNERSHIP", false, panel =>
        {
            panel.Children.Add(CreateStudyHint(
                "Password and exit-password values are deliberately excluded. Password changes remain inside the original Study Control Center."));
            panel.Children.Add(CreateStudyHint(
                "This bridge does not read or write task contents, daily records, timer-state files, hosts entries or watchdog state. Those remain with the original Study engine."));
            var openOriginal = CreateStudyActionButton("Open original Study Settings", StudyOpenOriginalSettings_Click);
            openOriginal.HorizontalAlignment = HorizontalAlignment.Left;
            panel.Children.Add(openOriginal);
        });

        StudySettingsContentPanel.Children.Add(CreateStudyHint(
            "Changes are validated by the original Study process. Normal timer phase elapsed time and Parent Break allowance are preserved when durations change."));
    }

    private static Button CreateStudyActionButton(string caption, RoutedEventHandler handler)
    {
        var button = new Button
        {
            Content = caption,
            Margin = new Thickness(3, 0, 3, 0),
            Padding = new Thickness(9, 5, 9, 5),
            FontSize = 9
        };
        button.Click += handler;
        return button;
    }

    private void AddStudyExpander(string caption, bool initiallyExpanded, Action<StackPanel> build)
    {
        var panel = new StackPanel { Margin = new Thickness(8, 5, 8, 8) };
        build(panel);
        var expander = new Expander
        {
            Header = caption,
            IsExpanded = initiallyExpanded,
            Foreground = BrushFromHex("#E8EAF0"),
            Background = BrushFromHex("#11151F"),
            BorderBrush = BrushFromHex("#303A50"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(7),
            Margin = new Thickness(0, 2, 0, 5),
            Content = panel
        };
        StudySettingsContentPanel.Children.Add(expander);
    }

    private static ComboBox CreateStudyCombo(IEnumerable<string> choices)
    {
        var combo = new ComboBox { MinWidth = 150, Height = 27, FontSize = 10 };
        foreach (var choice in choices) combo.Items.Add(choice);
        combo.SelectionChanged += (_, _) => MarkStudySettingsDirty();
        return combo;
    }

    private static void AddStudyComboRow(Panel parent, string caption, ComboBox combo)
    {
        var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(CreateStudyLabel(caption));
        Grid.SetColumn(combo, 1);
        row.Children.Add(combo);
        parent.Children.Add(row);
    }

    private void AddStudyInputRow(Panel parent, string caption, string key, bool duration = false)
    {
        var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(145) });
        row.Children.Add(CreateStudyLabel(caption));
        var input = new TextBox
        {
            MinWidth = 90,
            Height = 27,
            FontSize = 10,
            Margin = new Thickness(4, 0, 0, 0),
            VerticalContentAlignment = VerticalAlignment.Center
        };
        input.Tag = duration ? "duration" : "text";
        _studySettingEditors[key] = input;
        input.TextChanged += (_, _) => MarkStudySettingsDirty();
        Grid.SetColumn(input, 1);
        row.Children.Add(input);
        parent.Children.Add(row);
    }

    private void AddStudyMultilineRow(Panel parent, string caption, string key, double height)
    {
        parent.Children.Add(CreateStudyLabel(caption));
        var input = new TextBox
        {
            MinHeight = height,
            MaxHeight = height,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontSize = 10,
            Margin = new Thickness(0, 3, 0, 7)
        };
        _studyListEditors[key] = input;
        input.TextChanged += (_, _) => MarkStudySettingsDirty();
        parent.Children.Add(input);
    }

    private void AddStudyInputValueRow(Panel parent, string caption, string key)
    {
        AddStudyInputRow(parent, caption, "shortcut:" + key);
    }

    private static TextBlock CreateStudyLabel(string caption) => new()
    {
        Text = caption,
        Foreground = BrushFromHex("#D7D9E1"),
        FontSize = 10,
        VerticalAlignment = VerticalAlignment.Center,
        TextWrapping = TextWrapping.Wrap
    };

    private static TextBlock CreateStudyHint(string caption) => new()
    {
        Text = caption,
        Foreground = BrushFromHex("#858A99"),
        FontSize = 9,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 3, 0, 7)
    };

    private static SolidColorBrush BrushFromHex(string color) =>
        new((Color)ColorConverter.ConvertFromString(color));

    private static string DurationFromJson(JsonElement value)
    {
        if (!value.TryGetInt32(out var seconds)) return "00:00:00";
        var span = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return $"{(int)span.TotalHours:00}:{span.Minutes:00}:{span.Seconds:00}";
    }

    private static bool TryParseStudyDuration(string value, out int seconds)
    {
        seconds = 0;
        var parts = value.Trim().Split(':');
        if (parts.Length != 3
            || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var hours)
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var minutes)
            || !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var remainingSeconds))
            return false;
        if (hours is < 0 or > 24 || minutes is < 0 or > 59 || remainingSeconds is < 0 or > 59)
            return false;
        if (hours == 24 && (minutes != 0 || remainingSeconds != 0)) return false;
        seconds = (hours * 3600) + (minutes * 60) + remainingSeconds;
        return true;
    }

    private void PopulateStudySettings(StudySettingsSnapshot snapshot)
    {
        _studySettingsLoading = true;
        try
        {
            _studySettingsSnapshot = snapshot;
            foreach (var pair in _studySettingEditors)
            {
                var key = pair.Key;
                var value = snapshot.Values.TryGetValue(key, out var found) ? found : default;
                if (key.StartsWith("shortcut:", StringComparison.Ordinal))
                {
                    var shortcutKey = key["shortcut:".Length..];
                    if (snapshot.Values.TryGetValue("shortcuts", out var shortcuts)
                        && shortcuts.ValueKind == JsonValueKind.Object
                        && shortcuts.TryGetProperty(shortcutKey, out var shortcutValue))
                        pair.Value.Text = shortcutValue.GetString() ?? string.Empty;
                    continue;
                }

                if (value.ValueKind == JsonValueKind.Undefined) continue;
                pair.Value.Text = pair.Value.Tag as string == "duration"
                    ? DurationFromJson(value)
                    : value.ToString();
            }

            if (snapshot.Values.TryGetValue("active_mode", out var mode))
                _studyModeEditor!.SelectedItem = mode.GetString() ?? "cyclic";
            if (_studyScheduleEditor is not null)
                _studyScheduleEditor.Text = snapshot.Values.TryGetValue("schedule_slots", out var slots)
                    ? JsonSerializer.Serialize(slots, new JsonSerializerOptions { WriteIndented = true })
                    : "[]";

            foreach (var pair in _studyListEditors)
            {
                if (!snapshot.Values.TryGetValue(pair.Key, out var value) || value.ValueKind != JsonValueKind.Array)
                {
                    pair.Value.Clear();
                    continue;
                }
                pair.Value.Text = string.Join(Environment.NewLine,
                    value.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String)
                        .Select(item => item.GetString()).Where(item => !string.IsNullOrWhiteSpace(item)));
            }
        }
        finally { _studySettingsLoading = false; }
        _studySettingsDirty = false;
        if (_studySettingsApplyButton is not null) _studySettingsApplyButton.IsEnabled = false;
    }

    private void MarkStudySettingsDirty()
    {
        if (_studySettingsLoading || _studyBridgeDisposed) return;
        _studySettingsDirty = true;
        if (_studySettingsApplyButton is not null)
            _studySettingsApplyButton.IsEnabled = _studySettingsSnapshot is not null;
        if (_studySettingsStatus is not null && !_studySettingsRefreshInFlight)
            _studySettingsStatus.Text = "Unsaved edits · Apply changes sends validated values to the original Study engine.";
    }

    private async void StudySettingsRefresh_Click(object sender, RoutedEventArgs e)
    {
        var discardUnsaved = false;
        if (_studySettingsDirty)
        {
            var choice = MessageBox.Show(
                this,
                "You have unsaved Study settings changes. Discard them and reload values from the running Study engine?",
                "Reload Study settings",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (choice != MessageBoxResult.Yes) return;
            discardUnsaved = true;
        }
        await RefreshStudySettingsAsync(allowDiscard: discardUnsaved);
    }

    private async Task RefreshStudySettingsAsync(bool allowDiscard = false)
    {
        if (_studyBridgeDisposed || _studySettingsStatus is null || _studySettingsRefreshInFlight) return;
        if (_studySettingsDirty && !allowDiscard)
        {
            _studySettingsStatus.Text = "Unsaved edits are protected. Apply changes or use Reload to discard them before syncing.";
            return;
        }

        _studySettingsRefreshInFlight = true;
        if (_studySettingsRefreshButton is not null) _studySettingsRefreshButton.IsEnabled = false;
        _studySettingsStatus.Text = "Reading settings from the original Study process…";
        try
        {
            var snapshot = await _studyBridge.GetSettingsAsync(_studyMode.RootDirectory, _studyBridgeLifetime.Token);
            if (_studyBridgeDisposed) return;
            if (snapshot is null)
            {
                _studySettingsStatus.Text = _studySettingsSnapshot is null
                    ? "Live settings are unavailable. Enable the Notch bridge and normally relaunch Study Mode to activate settings protocol v2."
                    : "Study engine is disconnected. Showing the last received settings; local edits have not been changed.";
                return;
            }

            PopulateStudySettings(snapshot);
            _lastStudySettingsSyncAt = DateTime.UtcNow;
            _studySettingsStatus.Text = "Connected · live settings synced from the original Study process. Passwords and personal task data are not exposed.";
        }
        catch (OperationCanceledException) when (_studyBridgeLifetime.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!_studyBridgeDisposed) _studySettingsStatus.Text = "Could not read Study settings: " + ex.Message;
        }
        finally
        {
            _studySettingsRefreshInFlight = false;
            if (!_studyBridgeDisposed && _studySettingsRefreshButton is not null)
                _studySettingsRefreshButton.IsEnabled = true;
        }
    }

    private async void StudySettingsApply_Click(object sender, RoutedEventArgs e) =>
        await ApplyStudySettingsAsync();

    private async Task ApplyStudySettingsAsync()
    {
        if (_studyBridgeDisposed || _studySettingsSnapshot is null || _studySettingsStatus is null) return;
        if (!_studySettingsDirty)
        {
            _studySettingsStatus.Text = "No unsaved Study settings changes.";
            return;
        }
        if (_studySettingsApplyButton is not null) _studySettingsApplyButton.IsEnabled = false;
        _studySettingsStatus.Text = "Validating and applying changes in the original Study process…";
        try
        {
            var patch = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var pair in _studySettingEditors)
            {
                var key = pair.Key;
                var raw = pair.Value.Text.Trim();
                if (key.StartsWith("shortcut:", StringComparison.Ordinal))
                    continue;
                if (key == "first_break" || key == "study_time" || key == "break_time" || key == "parent_break_limit")
                {
                    if (!TryParseStudyDuration(raw, out var durationSeconds))
                        throw new FormatException(key + " must use HH:MM:SS (maximum 24 hours).");
                    patch[key] = durationSeconds;
                }
                else if (key == "daily_reset_time" || key == "font" || key == "theme")
                    patch[key] = raw;
                else if (key == "ideal_study_hours" || key == "opacity")
                {
                    if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
                        throw new FormatException(key + " must be numeric.");
                    patch[key] = number;
                }
                else
                {
                    if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
                        throw new FormatException(key + " must be a whole number.");
                    patch[key] = number;
                }
            }

            if (_studyModeEditor?.SelectedItem is string selectedMode)
                patch["active_mode"] = selectedMode;
            foreach (var pair in _studyListEditors)
                patch[pair.Key] = pair.Value.Text
                    .Replace("\r\n", "\n").Replace('\r', '\n')
                    .Split('\n', StringSplitOptions.RemoveEmptyEntries)
                    .Select(value => value.Trim())
                    .Where(value => value.Length > 0)
                    .ToArray();

            if (_studyScheduleEditor is not null)
            {
                using var schedule = JsonDocument.Parse(_studyScheduleEditor.Text);
                if (schedule.RootElement.ValueKind != JsonValueKind.Array)
                    throw new FormatException("Schedule must be a JSON array.");
                patch["schedule_slots"] = schedule.RootElement.Clone();
            }

            var shortcuts = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var pair in _studySettingEditors.Where(pair => pair.Key.StartsWith("shortcut:", StringComparison.Ordinal)))
            {
                var value = pair.Value.Text.Trim();
                if (value.Length > 0) shortcuts[pair.Key["shortcut:".Length..]] = value;
            }
            if (shortcuts.Count > 0) patch["shortcuts"] = shortcuts;

            var result = await _studyBridge.UpdateSettingsAsync(
                _studyMode.RootDirectory, patch, _studyBridgeLifetime.Token);
            if (_studyBridgeDisposed) return;
            if (!result.Success || result.Snapshot is null)
            {
                _studySettingsStatus.Text = "Study Mode rejected the update · " + result.Message;
                return;
            }
            PopulateStudySettings(result.Snapshot);
            _studySettingsStatus.Text = result.Message + " Timer/Parent Break elapsed time was preserved.";
            _ = RefreshStudyStatusAsync();
        }
        catch (OperationCanceledException) when (_studyBridgeLifetime.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!_studyBridgeDisposed) _studySettingsStatus.Text = "Please check the settings values · " + ex.Message;
        }
        finally
        {
            if (!_studyBridgeDisposed && _studySettingsApplyButton is not null)
                _studySettingsApplyButton.IsEnabled = _studySettingsDirty && _studySettingsSnapshot is not null;
        }
    }

    private async void StudyOpenOriginalSettings_Click(object sender, RoutedEventArgs e)
    {
        if (_studyBridgeDisposed || _studySettingsStatus is null) return;
        try
        {
            var accepted = await _studyBridge.SendCommandAsync(
                _studyMode.RootDirectory, "settings", _studyBridgeLifetime.Token);
            _studySettingsStatus.Text = accepted
                ? "Opened the original Study Control Center for password and advanced settings."
                : "Study Mode is not connected. Launch it normally and try again.";
        }
        catch (Exception ex) { _studySettingsStatus.Text = "Could not open original settings · " + ex.Message; }
    }
}
