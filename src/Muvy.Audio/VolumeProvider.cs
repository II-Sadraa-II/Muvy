using NAudio.Wave;

namespace Muvy.Audio;

/// <summary>Volume with a smooth ramp so slider moves do not click, plus a final safety clamp.</summary>
public sealed class VolumeProvider : ISampleProvider
{
    private readonly ISampleProvider _source;
    private float _target = 1f;
    private float _current = 1f;

    public VolumeProvider(ISampleProvider source)
    {
        _source = source;
        WaveFormat = source.WaveFormat;
    }

    public WaveFormat WaveFormat { get; }

    public float Volume
    {
        get => _target;
        set => _target = Math.Clamp(value, 0f, 1f);
    }

    public bool Muted { get; set; }

    public void Snap() => _current = Muted ? 0 : _target;

    public int Read(Span<float> buffer)
    {
        int read = _source.Read(buffer);
        float target = Muted ? 0 : _target;
        for (int i = 0; i < read; i++)
        {
            _current += (target - _current) * 0.0025f;
            buffer[i] = Math.Clamp(buffer[i] * _current, -1f, 1f);
        }
        return read;
    }
}

/// <summary>Playback speed control with linear interpolation. Pitch follows speed.</summary>
public sealed class SpeedProvider : ISampleProvider
{
    private readonly ISampleProvider _source;
    private float[] _sourceBuffer = Array.Empty<float>();
    private double _position;
    private double _speed = 1.0;

    public SpeedProvider(ISampleProvider source)
    {
        _source = source;
        WaveFormat = source.WaveFormat;
    }

    public WaveFormat WaveFormat { get; }

    public double Speed
    {
        get => _speed;
        set => _speed = Math.Clamp(value, 0.5, 2.0);
    }

    public void Reset() => _position = 0;

    public int Read(Span<float> buffer)
    {
        if (Math.Abs(_speed - 1.0) < 0.001)
            return _source.Read(buffer);

        int channels = WaveFormat.Channels;
        int needed = (int)Math.Ceiling(buffer.Length * _speed) + channels * 2;
        if (_sourceBuffer.Length < needed) _sourceBuffer = new float[needed];
        int read = _source.Read(_sourceBuffer.AsSpan(0, needed));
        if (read <= 0) return 0;

        int framesAvailable = read / channels;
        int framesWanted = buffer.Length / channels;
        int framesOut = Math.Min(framesAvailable - 1, framesWanted);
        for (int f = 0; f < framesOut; f++)
        {
            int idx = (int)_position;
            float frac = (float)(_position - idx);
            for (int ch = 0; ch < channels; ch++)
            {
                int i0 = idx * channels + ch;
                int i1 = Math.Min(i0 + channels, read - 1);
                buffer[f * channels + ch] = _sourceBuffer[i0] * (1 - frac) + _sourceBuffer[i1] * frac;
            }
            _position += _speed;
        }
        return Math.Max(0, framesOut) * channels;
    }
}
