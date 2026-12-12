using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using LxH.Notch.Services;

namespace LxH.Notch.Views;

public partial class NotchWindow
{
    private readonly MediaSessionService _mediaService = new();
    private readonly DispatcherTimer _mediaRefreshTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private bool _mediaRefreshInProgress;

    private void InitializeMediaControls()
    {
        _mediaRefreshTimer.Tick += async (_, _) => await RefreshMediaSessionAsync();
        _mediaRefreshTimer.Start();
        Closed += (_, _) => _mediaRefreshTimer.Stop();
        _ = RefreshMediaSessionAsync();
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
