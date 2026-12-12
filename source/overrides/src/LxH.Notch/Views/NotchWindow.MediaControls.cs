using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using LxH.Notch.Services;

namespace LxH.Notch.Views;

public partial class NotchWindow
{
    private readonly MediaSessionService _mediaService = new();
    private readonly DispatcherTimer _mediaRefreshTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly DispatcherTimer _musicUiTimer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private bool _mediaRefreshInProgress;
    private bool _audioCaptureUnavailable;
    private AudioSpectrumService? _audioSpectrum;
    private float[] _latestSpectrumLevels = new float[16];
    private bool _isMusicPlaying;
    private TimeSpan _currentMediaPosition;
    private TimeSpan _currentMediaDuration;
    private DateTimeOffset _mediaTimelineCapturedAt = DateTimeOffset.UtcNow;

    private void InitializeMediaControls()
    {
        MediaVisualizerCheck.IsChecked = _settings.MediaVisualizerEnabled;
        MediaVisualizerCheck.Checked += MediaVisualizerChanged;
        MediaVisualizerCheck.Unchecked += MediaVisualizerChanged;
        _audioSpectrum = new AudioSpectrumService();
        _audioSpectrum.LevelsUpdated += levels => Interlocked.Exchange(ref _latestSpectrumLevels, levels);
        _audioSpectrum.StatusChanged += message => Dispatcher.BeginInvoke(new Action(() => MediaVisualizerStatusText.Text = message));
        VisualizerBarsPanel.Children.Clear();
        for (var i = 0; i < 16; i++)
            VisualizerBarsPanel.Children.Add(new Rectangle { Width = 6, Height = 4, Margin = new Thickness(2, 0, 2, 0), Fill = new SolidColorBrush(Color.FromRgb(150, 178, 255)), VerticalAlignment = VerticalAlignment.Bottom });
        _mediaRefreshTimer.Tick += async (_, _) => await RefreshMediaSessionAsync();
        _musicUiTimer.Tick += (_, _) => ApplyVisualizerLevels(Interlocked.Exchange(ref _latestSpectrumLevels, new float[16]));
        _mediaRefreshTimer.Start();
        Closed += (_, _) => { _mediaRefreshTimer.Stop(); _musicUiTimer.Stop(); _audioSpectrum?.Dispose(); };
        IsVisibleChanged += (_, _) => UpdateAudioCaptureState();
        UpdateAudioCaptureState();
        _ = RefreshMediaSessionAsync();
    }

    private void MediaVisualizerChanged(object sender, RoutedEventArgs e)
    {
        _settings.MediaVisualizerEnabled = MediaVisualizerCheck.IsChecked == true;
        _storage.Save(_settings);
        UpdateAudioCaptureState();
    }

    private void UpdateAudioCaptureState()
    {
        var shouldCaptureAudio = IsVisible && (_settings.MediaVisualizerEnabled || (_settings.MusicReactiveEyesEnabled && _isMusicPlaying));
        var shouldRunUiTimer = IsVisible && (shouldCaptureAudio || (_isMusicPlaying && _settings.AlwaysShowMusicIndicator));

        if (shouldRunUiTimer) _musicUiTimer.Start();
        else _musicUiTimer.Stop();

        if (!shouldCaptureAudio)
        {
            _audioSpectrum?.Stop();
            Interlocked.Exchange(ref _latestSpectrumLevels, new float[16]);
            ApplyMusicEyeMotion(new float[16]);
            return;
        }

        if (_audioCaptureUnavailable) return;
        try
        {
            _audioSpectrum?.Start();
            MediaVisualizerStatusText.Text = "Music reaction active · audio is analysed in memory only.";
        }
        catch (Exception ex)
        {
            _audioCaptureUnavailable = true;
            MediaVisualizerStatusText.Text = "Audio reaction unavailable · " + ex.Message;
            ApplyMusicEyeMotion(new float[16]);
        }
    }

    private void ApplyVisualizerLevels(float[] levels)
    {
        if (levels.Length != VisualizerBarsPanel.Children.Count) return;
        for (var i = 0; i < levels.Length; i++)
            if (VisualizerBarsPanel.Children[i] is Rectangle bar)
                bar.Height = 4 + Math.Clamp(levels[i], 0, 1) * 42;
        ApplyMusicEyeMotion(levels);
        UpdateMusicProgressLine();
    }

    private async Task RefreshMediaSessionAsync()
    {
        if (_mediaRefreshInProgress) return;
        _mediaRefreshInProgress = true;
        try
        {
            var snapshot = await _mediaService.GetCurrentAsync();
            if (snapshot is null)
            {
                _isMusicPlaying = false;
                _currentMediaPosition = TimeSpan.Zero;
                _currentMediaDuration = TimeSpan.Zero;
                _mediaTimelineCapturedAt = DateTimeOffset.UtcNow;
                UpdateCompactRightInfoVisibility();
                UpdateAudioCaptureState();
                MediaTitleText.Text = "Nothing playing";
                MediaArtistText.Text = "Start music or video on this PC";
                MediaAlbumText.Text = string.Empty;
                MediaSourceText.Text = "No active Windows media session";
                MediaPlaybackText.Text = "Idle";
                MediaArtwork.Source = null;
                MediaPlaybackControls.IsEnabled = false;
                return;
            }

            MediaTitleText.Text = snapshot.Title;
            MediaArtistText.Text = snapshot.Artist;
            MediaAlbumText.Text = snapshot.Album;
            MediaSourceText.Text = string.IsNullOrWhiteSpace(snapshot.SourceApp) ? "Windows media session" : snapshot.SourceApp;
            MediaPlaybackText.Text = snapshot.PlaybackStatus;
            _isMusicPlaying = string.Equals(snapshot.PlaybackStatus, "Playing", StringComparison.OrdinalIgnoreCase);
            _currentMediaPosition = snapshot.Position;
            _currentMediaDuration = snapshot.Duration;
            _mediaTimelineCapturedAt = DateTimeOffset.UtcNow;
            UpdateCompactRightInfoVisibility();
            UpdateAudioCaptureState();
            MediaPlayPauseButton.Content = string.Equals(snapshot.PlaybackStatus, "Playing", StringComparison.OrdinalIgnoreCase)
                ? "Pause" : "Play";
            MediaPlaybackControls.IsEnabled = true;
            MediaArtwork.Source = DecodeArtwork(snapshot.Artwork);
            MediaStatusText.Text = "Connected to the current Windows media session.";
        }
        catch (Exception ex)
        {
            _isMusicPlaying = false;
            _currentMediaPosition = TimeSpan.Zero;
            _currentMediaDuration = TimeSpan.Zero;
            _mediaTimelineCapturedAt = DateTimeOffset.UtcNow;
            UpdateCompactRightInfoVisibility();
            UpdateAudioCaptureState();
            MediaTitleText.Text = "Media session unavailable";
            MediaArtistText.Text = "This app may not expose Windows media controls.";
            MediaSourceText.Text = string.Empty;
            MediaPlaybackText.Text = "Unavailable";
            MediaArtwork.Source = null;
            MediaPlaybackControls.IsEnabled = false;
            MediaStatusText.Text = ex.Message;
        }
        finally
        {
            _mediaRefreshInProgress = false;
        }
    }

    private static BitmapImage? DecodeArtwork(byte[]? bytes)
    {
        if (bytes is null || bytes.Length == 0) return null;
        try
        {
            using var stream = new MemoryStream(bytes);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch { return null; }
    }

    private async void MediaPlayPause_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var changed = await _mediaService.TogglePlayPauseAsync();
            MediaStatusText.Text = changed ? "Playback command sent." : "The current media app declined the command.";
        }
        catch (Exception ex) { MediaStatusText.Text = "Could not control playback: " + ex.Message; }
        await RefreshMediaSessionAsync();
    }

    private async void MediaNext_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var changed = await _mediaService.NextAsync();
            MediaStatusText.Text = changed ? "Next-track command sent." : "Next track is not available.";
        }
        catch (Exception ex) { MediaStatusText.Text = "Could not skip track: " + ex.Message; }
        await RefreshMediaSessionAsync();
    }

    private async void MediaPrevious_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var changed = await _mediaService.PreviousAsync();
            MediaStatusText.Text = changed ? "Previous-track command sent." : "Previous track is not available.";
        }
        catch (Exception ex) { MediaStatusText.Text = "Could not go back: " + ex.Message; }
        await RefreshMediaSessionAsync();
    }

    private async void MediaRefresh_Click(object sender, RoutedEventArgs e) =>
        await RefreshMediaSessionAsync();
}
