using System.Speech.Recognition;

namespace LxH.Notch.Services;

/// <summary>
/// Push-to-listen voice commands using Windows' installed offline SAPI recognizer.
/// Audio is handled locally by Windows and is not recorded or uploaded by LxH.
/// </summary>
public sealed class OfflineVoiceCommandService : IDisposable
{
    private static readonly string[] Commands =
    {
        "start study",
        "quick study",
        "show timer",
        "hide timer",
        "show tasks",
        "edit tasks",
        "show study records",
        "start parent break",
        "end parent break",
        "pause resume study",
        "open study",
        "open clipboard",
        "open notes",
        "open settings",
        "open launcher",
        "open notifications",
        "open voice commands",
        "open calendar",
        "open weather",
        "open media",
        "take screenshot",
        "start focus",
        "pause focus",
        "reset focus"
    };

    private SpeechRecognitionEngine? _engine;
    private bool _disposed;

    public event Action<string>? CommandRecognized;
    public event Action<string>? StatusChanged;
    public bool IsListening => _engine is not null;
    public IReadOnlyList<string> SupportedCommands => Commands;

    public string Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_engine is not null) return "Already listening.";

        var installed = SpeechRecognitionEngine.InstalledRecognizers();
        var recognizer = installed.FirstOrDefault(x =>
                string.Equals(x.Culture.Name, "en-IN", StringComparison.OrdinalIgnoreCase))
            ?? installed.FirstOrDefault(x =>
                string.Equals(x.Culture.Name, "en-US", StringComparison.OrdinalIgnoreCase))
            ?? installed.FirstOrDefault(x =>
                x.Culture.TwoLetterISOLanguageName.Equals("en", StringComparison.OrdinalIgnoreCase))
            ?? installed.FirstOrDefault();

        if (recognizer is null)
        {
            throw new InvalidOperationException(
                "No offline Windows speech recognizer is installed. Add an offline Speech recognition language in Windows Settings > Time & language > Language & region. LxH does not use cloud speech recognition.");
        }

        var engine = new SpeechRecognitionEngine(recognizer);
        try
        {
            var builder = new GrammarBuilder { Culture = recognizer.Culture };
            builder.Append(new Choices(Commands));
            engine.LoadGrammar(new Grammar(builder) { Name = "LxH offline commands" });
            engine.SetInputToDefaultAudioDevice();
            engine.BabbleTimeout = TimeSpan.FromSeconds(2);
            engine.InitialSilenceTimeout = TimeSpan.FromSeconds(5);
            engine.EndSilenceTimeout = TimeSpan.FromMilliseconds(650);
            engine.EndSilenceTimeoutAmbiguous = TimeSpan.FromMilliseconds(900);
            engine.SpeechRecognized += OnSpeechRecognized;
            engine.RecognizeCompleted += OnRecognizeCompleted;
            engine.RecognizeAsync(RecognizeMode.Multiple);
            _engine = engine;

            var message = $"Listening locally · {recognizer.Culture.Name}";
            StatusChanged?.Invoke(message);
            return message;
        }
        catch
        {
            engine.Dispose();
            throw;
        }
    }

    public void Stop()
    {
        var engine = _engine;
        _engine = null;
        if (engine is null) return;

        engine.SpeechRecognized -= OnSpeechRecognized;
        engine.RecognizeCompleted -= OnRecognizeCompleted;
        try { engine.RecognizeAsyncCancel(); } catch { /* It may already be stopped. */ }
        try { engine.Dispose(); } catch { /* Dispose must not interrupt app shutdown. */ }
        StatusChanged?.Invoke("Voice commands stopped · microphone released");
    }

    private void OnSpeechRecognized(object? sender, SpeechRecognizedEventArgs e)
    {
        if (e.Result.Confidence < 0.60) return;
        var phrase = e.Result.Text.Trim();
        if (Commands.Contains(phrase, StringComparer.OrdinalIgnoreCase))
            CommandRecognized?.Invoke(phrase.ToLowerInvariant());
    }

    private void OnRecognizeCompleted(object? sender, RecognizeCompletedEventArgs e)
    {
        if (e.Error is not null)
            StatusChanged?.Invoke("Voice recognition stopped · " + e.Error.Message);
        else if (e.Cancelled)
            StatusChanged?.Invoke("Voice commands stopped");
    }

    public void Dispose()
    {
        if (_disposed) return;
        Stop();
        _disposed = true;
    }
}
