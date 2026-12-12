using System.Windows;
using System.Windows.Media;

namespace LxH.Notch.Views;

public partial class NotchWindow
{
    private double _smoothedMusicEnergy;
    private long _musicAnimationFrame;

    private void UpdateCompactRightInfoVisibility()
    {
        var showMusic = _settings.AlwaysShowMusicIndicator && _isMusicPlaying;
        MusicIndicatorPanel.Visibility = showMusic ? Visibility.Visible : Visibility.Collapsed;
        ClockText.Visibility = _settings.ShowClock && !showMusic ? Visibility.Visible : Visibility.Collapsed;
        UpdateMusicProgressLine();
    }

    private void UpdateMusicProgressLine()
    {
        if (_currentMediaDuration > TimeSpan.Zero)
        {
            var currentPosition = _currentMediaPosition;
            if (_isMusicPlaying)
                currentPosition += DateTimeOffset.UtcNow - _mediaTimelineCapturedAt;
            var progress = Math.Clamp(currentPosition.TotalMilliseconds / _currentMediaDuration.TotalMilliseconds, 0, 1);
            MusicProgressBar.Value = progress * 100;
            MusicProgressBar.Visibility = Visibility.Visible;
            MusicIndicatorPanel.ToolTip = $"Music playing · {progress:P0}";
        }
        else
        {
            MusicProgressBar.Value = 0;
            MusicProgressBar.Visibility = Visibility.Collapsed;
            MusicIndicatorPanel.ToolTip = "Music playing";
        }
    }

    private void ApplyMusicEyeMotion(float[] levels)
    {
        if (!_settings.EyesEnabled || !_settings.MusicReactiveEyesEnabled || !_isMusicPlaying)
        {
            _smoothedMusicEnergy *= 0.72;
            EyeLeftScale.ScaleX = 1;
            EyeRightScale.ScaleX = 1;
            EyeLeftScale.ScaleY = 1;
            EyeRightScale.ScaleY = 1;
            EyeLeftTranslate.Y = 0;
            EyeRightTranslate.Y = 0;
            return;
        }

        var energy = 0d;
        if (levels.Length > 1)
        {
            for (var index = 1; index < levels.Length; index++)
                energy += levels[index];
            energy /= levels.Length - 1;
        }
        energy = Math.Clamp(energy, 0, 1);
        _smoothedMusicEnergy = (_smoothedMusicEnergy * 0.78) + (energy * 0.22);
        var beat = Math.Pow(_smoothedMusicEnergy, 0.72);
        var frame = Interlocked.Increment(ref _musicAnimationFrame);

        if (_settings.MusicDanceModeEnabled)
        {
            var waveLeft = Math.Sin(frame * 0.34);
            var waveRight = Math.Sin((frame * 0.34) + 1.05);
            EyeLeftScale.ScaleY = 1 + (beat * 0.25) + (Math.Max(0, waveLeft) * 0.12 * beat);
            EyeRightScale.ScaleY = 1 + (beat * 0.25) + (Math.Max(0, waveRight) * 0.12 * beat);
            EyeLeftScale.ScaleX = 1 + (beat * 0.07);
            EyeRightScale.ScaleX = 1 + (beat * 0.07);
            EyeLeftTranslate.Y = -beat * (1.0 + Math.Max(0, waveLeft) * 1.2);
            EyeRightTranslate.Y = -beat * (1.0 + Math.Max(0, waveRight) * 1.2);
        }
        else
        {
            // Default Soft Beat: restrained, symmetric pulse without moving the Notch shell.
            var pulse = beat * 0.13;
            EyeLeftScale.ScaleY = 1 + pulse;
            EyeRightScale.ScaleY = 1 + pulse;
            EyeLeftScale.ScaleX = 1 + (pulse * 0.24);
            EyeRightScale.ScaleX = 1 + (pulse * 0.24);
            EyeLeftTranslate.Y = -beat * 0.55;
            EyeRightTranslate.Y = -beat * 0.55;
        }
    }
}
