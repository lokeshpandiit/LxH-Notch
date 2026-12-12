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
    private bool _mediaRefreshInProgress;
    private AudioSpectrumService? _audioSpectrum;

    private void InitializeMediaControls()
    {
        MediaVisualizerCheck.IsChecked = _settings.MediaVisualizerEnabled;
        MediaVisualizerCheck.Checked += MediaVisualizerChanged;
        MediaVisualizerCheck.Unchecked += MediaVisualizerChanged;
        _audioSpectrum = new AudioSpectrumService();
        _audioSpectrum.LevelsUpdated += levels => Dispatcher.BeginInvoke(new Action(() => ApplyVisualizerLevels(levels)));
        _audioSpectrum.StatusChanged += message => Dispatcher.BeginInvoke(new Action(() => MediaVisualizerStatusText.Text = message));
        VisualizerBarsPanel.Children.Clear();
        for (var i = 0; i < 16; i++)
            VisualizerBarsPanel.Children.Add(new Rectangle { Width = 6, Height = 4, Margin = new Thickness(2, 0, 2, 0), Fill = new SolidColorBrush(Color.FromRgb(150, 178, 255)), VerticalAlignment = VerticalAlignment.Bottom, RadiusX = 2, RadiusY = 2 });
        _mediaRefreshTimer.Tick += async (_, _) => await RefreshMediaSessionAsync();
        _mediaRefreshTimer.Start();
        Closed += (_, _) => { _mediaRefreshTimer.Stop(); _audioSpectrum?.Dispose(); };
        if (_settings.MediaVisualizerEnabled) StartVisualizer();
        _ = RefreshMediaSessionAsync();
    }

    private void MediaVisualizerChanged(object sender, RoutedEventArgs e)
    {
        _settings.MediaVisualizerEnabled = MediaVisualizerCheck.IsChecked == true;
        _storage.Save(_settings);
        if (_settings.MediaVisualizerEnabled) StartVisualizer();
        else _audioSpectrum?.Stop();
    }

    private void StartVisualizer()
    {
        try
        {
            _audioSpectrum?.Start();
            MediaVisualizerStatusText.Text = "Listening to system output locally · nothing is recorded.";
        }
        catch (Exception ex)
        {
            _settings.MediaVisualizerEnabled = false;
            MediaVisualizerCheck.IsChecked = false;
            _storage.Save(_settings);
            MediaVisualizerStatusText.Text = "Visualizer unavailable · " + ex.Message;
        }
    }

    private void ApplyVisualizerLevels(float[] levels)
    {
        if (levels.Length != VisualizerBarsPanel.Children.Count) return;
        for (var i = 0; i < levels.Length; i++)
            if (VisualizerBarsPanel.Children[i] is Rectangle bar)
                bar.Height = 4 + Math.Clamp(levels[i], 0, 1) * 42;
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
            MediaPlayPauseButton.Content = string.Equals(snapshot.PlaybackStatus, "Playing", StringComparison.OrdinalIgnoreCase)
                ? "Pause" : "Play";
            MediaPlaybackControls.IsEnabled = true;
            MediaArtwork.Source = DecodeArtwork(snapshot.Artwork);
            MediaStatusText.Text = "Connected to the current Windows media session.";
        }
        catch (Exception ex)
        {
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
