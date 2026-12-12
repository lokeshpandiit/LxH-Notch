using System.Windows;
using System.Windows.Controls;
using LxH.Notch.Services;

namespace LxH.Notch.Views;

public partial class NotchWindow
{
    private OfflineVoiceCommandService? _voiceCommands;

    private void InitializeVoiceCommands()
    {
        _voiceCommands = new OfflineVoiceCommandService();
        _voiceCommands.CommandRecognized += phrase =>
            Dispatcher.BeginInvoke(new Action(() => ExecuteVoiceCommand(phrase)));
        _voiceCommands.StatusChanged += message =>
            Dispatcher.BeginInvoke(new Action(() => VoiceStatusText.Text = message));

        VoiceStartButton.IsEnabled = true;
        VoiceStopButton.IsEnabled = false;
        VoiceStatusText.Text = "Offline voice is idle. Press Start Listening to activate the microphone.";
        Closed += (_, _) =>
        {
            _voiceCommands?.Dispose();
            StopStudyStatusPolling();
        };
    }

    private void VoiceStart_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            VoiceStartButton.IsEnabled = false;
            VoiceStatusText.Text = "Checking Windows offline speech recognizer…";
            var status = _voiceCommands?.Start() ?? "Voice service is unavailable.";
            VoiceStatusText.Text = status;
            VoiceStopButton.IsEnabled = _voiceCommands?.IsListening == true;
            VoiceStartButton.IsEnabled = _voiceCommands?.IsListening != true;
        }
        catch (Exception ex)
        {
            VoiceStatusText.Text = "Offline voice unavailable · " + ex.Message;
            VoiceStartButton.IsEnabled = true;
            VoiceStopButton.IsEnabled = false;
        }
    }

    private void VoiceStop_Click(object sender, RoutedEventArgs e)
    {
        _voiceCommands?.Stop();
        VoiceStartButton.IsEnabled = true;
        VoiceStopButton.IsEnabled = false;
        VoiceStatusText.Text = "Voice commands stopped · microphone released";
    }

    private void ExecuteVoiceCommand(string phrase)
    {
        VoiceStatusText.Text = "Heard: " + phrase;
        StatusText.Text = "Offline voice command · " + phrase;

        switch (phrase)
        {
            case "start study": SendStudyVoiceCommand("start_study", "Start Study"); break;
            case "quick study": SendStudyVoiceCommand("quick_study", "Quick Study"); break;
            case "show timer": SendStudyVoiceCommand("show_timer", "Show Timer"); break;
            case "hide timer": SendStudyVoiceCommand("hide_timer", "Hide Timer"); break;
            case "show tasks": SendStudyVoiceCommand("today_tasks", "Today's Tasks"); break;
            case "edit tasks": SendStudyVoiceCommand("edit_tasks", "Edit Tasks"); break;
            case "show study records": SendStudyVoiceCommand("study_records", "Study Records"); break;
            case "start parent break": SendStudyVoiceCommand("start_parent_break", "Start Parent Break"); break;
            case "end parent break": SendStudyVoiceCommand("end_parent_break", "End Parent Break"); break;
            case "pause resume study": SendStudyVoiceCommand("pause_resume", "Pause / Resume"); break;
            case "open study": NavigateToPage(6); break;
            case "open clipboard": NavigateToPage(2); break;
            case "open notes": NavigateToPage(4); break;
            case "open settings": NavigateToPage(5); break;
            case "open launcher": NavigateToPage(8); break;
            case "open notifications": NavigateToPage(9); break;
            case "open voice commands": NavigateToPage(10); break;
            case "open calendar": NavigateToPage(12); break;
            case "open weather": NavigateToPage(13); break;
            case "open media": NavigateToPage(14); break;
            case "take screenshot":
                NavigateToPage(7);
                CaptureFullScreen_Click(this, new RoutedEventArgs());
                break;
            case "start focus":
                if (!_focusRunning) FocusStart_Click(this, new RoutedEventArgs());
                break;
            case "pause focus":
                if (_focusRunning) FocusStart_Click(this, new RoutedEventArgs());
                break;
            case "reset focus": FocusReset_Click(this, new RoutedEventArgs()); break;
        }
    }

    private void NavigateToPage(int index)
    {
        Tab_Click(new Button { Tag = index.ToString() }, new RoutedEventArgs());
    }

    private void SendStudyVoiceCommand(string action, string label)
    {
        NavigateToPage(6);
        StudyControl_Click(new Button { Tag = action, Content = label }, new RoutedEventArgs());
    }
}
