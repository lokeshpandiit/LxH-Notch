using Windows.Media.Control;
using Windows.Storage.Streams;

namespace LxH.Notch.Services;

public sealed record MediaSessionSnapshot(
    string Title,
    string Artist,
    string Album,
    string SourceApp,
    string PlaybackStatus,
    byte[]? Artwork,
    TimeSpan Position,
    TimeSpan Duration);

/// <summary>
/// Reads and controls the current Windows media session. No audio is captured
/// or stored; only public session metadata and album artwork are read.
/// </summary>
public sealed class MediaSessionService
{
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _currentSession;

    public async Task<MediaSessionSnapshot?> GetCurrentAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        cancellationToken.ThrowIfCancellationRequested();

        _currentSession = _manager.GetCurrentSession();
        if (_currentSession is null) return null;

        var properties = await _currentSession.TryGetMediaPropertiesAsync();
        cancellationToken.ThrowIfCancellationRequested();
        var status = _currentSession.GetPlaybackInfo().PlaybackStatus.ToString();
        var artwork = await ReadArtworkAsync(properties.Thumbnail, cancellationToken);
        var timeline = _currentSession.GetTimelineProperties();
        var duration = timeline.EndTime - timeline.StartTime;
        if (duration < TimeSpan.Zero) duration = TimeSpan.Zero;
        var position = timeline.Position - timeline.StartTime;
        if (position < TimeSpan.Zero) position = TimeSpan.Zero;
        if (duration > TimeSpan.Zero && position > duration) position = duration;

        return new MediaSessionSnapshot(
            string.IsNullOrWhiteSpace(properties.Title) ? "Unknown title" : properties.Title,
            string.IsNullOrWhiteSpace(properties.Artist) ? "Unknown artist" : properties.Artist,
            properties.AlbumTitle ?? string.Empty,
            _currentSession.SourceAppUserModelId ?? string.Empty,
            status,
            artwork,
            position,
            duration);
    }

    public async Task<bool> TogglePlayPauseAsync()
    {
        var session = await GetSessionAsync();
        return session is not null && await session.TryTogglePlayPauseAsync();
    }

    public async Task<bool> NextAsync()
    {
        var session = await GetSessionAsync();
        return session is not null && await session.TrySkipNextAsync();
    }

    public async Task<bool> PreviousAsync()
    {
        var session = await GetSessionAsync();
        return session is not null && await session.TrySkipPreviousAsync();
    }

    private async Task<GlobalSystemMediaTransportControlsSession?> GetSessionAsync()
    {
        _manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        _currentSession = _manager.GetCurrentSession();
        return _currentSession;
    }

    private static async Task<byte[]?> ReadArtworkAsync(
        IRandomAccessStreamReference? thumbnail,
        CancellationToken cancellationToken)
    {
        if (thumbnail is null) return null;
        try
        {
            using var stream = await thumbnail.OpenReadAsync();
            var size = stream.Size;
            if (size == 0 || size > 8 * 1024 * 1024) return null;

            using var reader = new DataReader(stream.GetInputStreamAt(0));
            await reader.LoadAsync((uint)size);
            cancellationToken.ThrowIfCancellationRequested();
            var bytes = new byte[(int)size];
            reader.ReadBytes(bytes);
            return bytes;
        }
        catch (OperationCanceledException) { throw; }
        catch { return null; }
    }
}
