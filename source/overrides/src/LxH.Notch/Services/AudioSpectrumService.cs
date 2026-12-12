using System.Numerics;
using NAudio.Wave;

namespace LxH.Notch.Services;

/// <summary>
/// Opt-in, in-memory output spectrum meter. It never writes the loopback audio
/// to disk or retains audio buffers after the FFT window has been processed.
/// </summary>
public sealed class AudioSpectrumService : IDisposable
{
    private const int FftSize = 1024;
    private const int BandCount = 16;
    private readonly float[] _ring = new float[FftSize];
    private readonly float[] _lastLevels = new float[BandCount];
    private readonly object _sync = new();
    private WasapiLoopbackCapture? _capture;
    private int _writeIndex;
    private int _samplesSinceFft;
    private int _samplesPerFft = FftSize / 2;
    private bool _disposed;

    public event Action<float[]>? LevelsUpdated;
    public event Action<string>? StatusChanged;
    public bool IsRunning => _capture is not null;

    /// <summary>Reduces FFT frequency while retaining the same in-memory audio window.</summary>
    public void SetLowResourceMode(bool enabled)
    {
        lock (_sync)
        {
            _samplesPerFft = enabled ? FftSize * 2 : FftSize / 2;
            _samplesSinceFft = 0;
        }
    }

    public void Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_capture is not null) return;

        var capture = new WasapiLoopbackCapture();
        capture.DataAvailable += Capture_DataAvailable;
        capture.RecordingStopped += Capture_RecordingStopped;
        try
        {
            _capture = capture;
            capture.StartRecording();
            StatusChanged?.Invoke("Live audio visualizer running · audio is processed in memory only.");
        }
        catch
        {
            _capture = null;
            capture.DataAvailable -= Capture_DataAvailable;
            capture.RecordingStopped -= Capture_RecordingStopped;
            capture.Dispose();
            throw;
        }
    }

    public void Stop()
    {
        var capture = _capture;
        _capture = null;
        if (capture is null) return;

        try
        {
            capture.DataAvailable -= Capture_DataAvailable;
            capture.RecordingStopped -= Capture_RecordingStopped;
            capture.StopRecording();
        }
        catch { /* The output device can disappear while the Notch is open. */ }
        finally
        {
            try { capture.Dispose(); } catch { }
        }

        lock (_sync)
        {
            Array.Clear(_ring);
            Array.Clear(_lastLevels);
            _writeIndex = 0;
            _samplesSinceFft = 0;
        }
        LevelsUpdated?.Invoke(new float[BandCount]);
        StatusChanged?.Invoke("Visualizer stopped · no audio was saved.");
    }

    private void Capture_DataAvailable(object? sender, WaveInEventArgs e)
    {
        var capture = _capture;
        if (capture is null || e.BytesRecorded <= 0) return;

        var format = capture.WaveFormat;
        var bytesPerSample = Math.Max(1, format.BitsPerSample / 8);
        var channels = Math.Max(1, format.Channels);
        var frameBytes = bytesPerSample * channels;
        if (frameBytes <= 0) return;

        float[]? levels = null;
        lock (_sync)
        {
            for (var frame = 0; frame + frameBytes <= e.BytesRecorded; frame += frameBytes)
            {
                var mono = 0f;
                for (var channel = 0; channel < channels; channel++)
                    mono += ReadSample(e.Buffer, frame + channel * bytesPerSample, format);
                mono /= channels;

                _ring[_writeIndex] = Math.Clamp(mono, -1f, 1f);
                _writeIndex = (_writeIndex + 1) % FftSize;
                _samplesSinceFft++;
                if (_samplesSinceFft >= _samplesPerFft)
                {
                    _samplesSinceFft = 0;
                    levels = ComputeBands();
                }
            }
        }

        if (levels is not null) LevelsUpdated?.Invoke(levels);
    }

    private static float ReadSample(byte[] buffer, int offset, WaveFormat format)
    {
        if (format.BitsPerSample == 32)
        {
            // WASAPI normally exposes IEEE float for the default shared-mode
            // output. PCM32 is handled as a signed integer if advertised as PCM.
            var value = BitConverter.ToSingle(buffer, offset);
            if (format.Encoding == WaveFormatEncoding.IeeeFloat)
                return float.IsFinite(value) ? value : 0f;
            return BitConverter.ToInt32(buffer, offset) / 2147483648f;
        }

        if (format.BitsPerSample == 24)
        {
            var value = buffer[offset] | (buffer[offset + 1] << 8) | (buffer[offset + 2] << 16);
            if ((value & 0x800000) != 0) value |= unchecked((int)0xFF000000);
            return value / 8388608f;
        }

        if (format.BitsPerSample == 16)
            return BitConverter.ToInt16(buffer, offset) / 32768f;

        if (format.BitsPerSample == 8)
            return (buffer[offset] - 128) / 128f;

        return 0f;
    }

    private float[] ComputeBands()
    {
        var values = new Complex[FftSize];
        for (var i = 0; i < FftSize; i++)
        {
            var index = (_writeIndex + i) % FftSize;
            var window = 0.5 - (0.5 * Math.Cos(2 * Math.PI * i / (FftSize - 1)));
            values[i] = new Complex(_ring[index] * window, 0);
        }

        FourierTransform(values);
        var levels = new float[BandCount];
        const int maxBin = FftSize / 2;
        for (var band = 0; band < BandCount; band++)
        {
            var low = Math.Max(1, (int)Math.Pow(maxBin, band / (double)BandCount));
            var high = Math.Min(maxBin, Math.Max(low + 1, (int)Math.Pow(maxBin, (band + 1) / (double)BandCount)));
            var peak = 0.0;
            for (var bin = low; bin < high; bin++)
                peak = Math.Max(peak, values[bin].Magnitude / FftSize);

            var normalized = (float)Math.Clamp(Math.Log10(1 + peak * 90) / 1.5, 0.03, 1.0);
            _lastLevels[band] = Math.Max(normalized, _lastLevels[band] * 0.72f);
            levels[band] = _lastLevels[band];
        }
        return levels;
    }

    private static void FourierTransform(Complex[] data)
    {
        var n = data.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            var bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) (data[i], data[j]) = (data[j], data[i]);
        }

        for (var length = 2; length <= n; length <<= 1)
        {
            var angle = -2.0 * Math.PI / length;
            var root = Complex.FromPolarCoordinates(1.0, angle);
            for (var start = 0; start < n; start += length)
            {
                var factor = Complex.One;
                var half = length >> 1;
                for (var j = 0; j < half; j++)
                {
                    var even = data[start + j];
                    var odd = factor * data[start + j + half];
                    data[start + j] = even + odd;
                    data[start + j + half] = even - odd;
                    factor *= root;
                }
            }
        }
    }

    private void Capture_RecordingStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception is not null)
            StatusChanged?.Invoke("Audio visualizer stopped · " + e.Exception.Message);
    }

    public void Dispose()
    {
        if (_disposed) return;
        Stop();
        _disposed = true;
    }
}
