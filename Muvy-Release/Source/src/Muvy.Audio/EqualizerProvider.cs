using NAudio.Wave;

namespace Muvy.Audio;

/// <summary>
/// 10-band peaking equalizer. Each band is a direct-form biquad filter applied to both channels.
/// These settings change the actual audio samples that reach the output device.
/// </summary>
public sealed class EqualizerProvider : ISampleProvider
{
    private readonly ISampleProvider _source;
    private readonly Biquad[] _left = new Biquad[10];
    private readonly Biquad[] _right = new Biquad[10];
    private float[] _internal = Array.Empty<float>();
    private bool _enabled = true;

    public EqualizerProvider(ISampleProvider source)
    {
        _source = source;
        WaveFormat = source.WaveFormat;
        for (int i = 0; i < 10; i++)
        {
            _left[i] = new Biquad();
            _right[i] = new Biquad();
            _left[i].Configure(WaveFormat.SampleRate, Muvy.Core.Models.Equalizer.Frequencies[i], 0);
            _right[i].Configure(WaveFormat.SampleRate, Muvy.Core.Models.Equalizer.Frequencies[i], 0);
        }
    }

    public WaveFormat WaveFormat { get; }

    public bool Enabled
    {
        get => _enabled;
        set => _enabled = value;
    }

    public void SetGains(IReadOnlyList<double> gains)
    {
        for (int i = 0; i < 10 && i < gains.Count; i++)
        {
            _left[i].Configure(WaveFormat.SampleRate, Muvy.Core.Models.Equalizer.Frequencies[i], gains[i]);
            _right[i].Configure(WaveFormat.SampleRate, Muvy.Core.Models.Equalizer.Frequencies[i], gains[i]);
        }
    }

    public int Read(Span<float> buffer)
    {
        if (_internal.Length < buffer.Length) _internal = new float[buffer.Length];
        int read = _source.Read(_internal.AsSpan(0, buffer.Length));
        if (!_enabled)
        {
            _internal.AsSpan(0, read).CopyTo(buffer);
            return read;
        }

        int channels = WaveFormat.Channels;
        for (int n = 0; n < read; n += channels)
        {
            if (channels >= 2)
            {
                var l = _internal[n];
                var r = _internal[n + 1];
                for (int band = 0; band < 10; band++)
                {
                    l = _left[band].Process(l);
                    r = _right[band].Process(r);
                }
                buffer[n] = l;
                buffer[n + 1] = r;
                for (int ch = 2; ch < channels; ch++) buffer[n + ch] = _internal[n + ch];
            }
            else
            {
                var v = _internal[n];
                for (int band = 0; band < 10; band++) v = _left[band].Process(v);
                buffer[n] = v;
            }
        }
        return read;
    }
}

/// <summary>RBJ peaking EQ biquad.</summary>
public sealed class Biquad
{
    private float _b0 = 1, _b1, _b2, _a1, _a2;
    private float _x1, _x2, _y1, _y2;

    public void Configure(int sampleRate, double frequency, double gainDb, double q = 1.0)
    {
        if (sampleRate <= 0) sampleRate = 44100;
        frequency = Math.Clamp(frequency, 20, sampleRate / 2.0 - 100);
        double a = Math.Pow(10, gainDb / 40.0);
        double w0 = 2 * Math.PI * frequency / sampleRate;
        double alpha = Math.Sin(w0) / (2 * q);
        double cos = Math.Cos(w0);
        double b0 = 1 + alpha * a;
        double b1 = -2 * cos;
        double b2 = 1 - alpha * a;
        double a0 = 1 + alpha / a;
        double a1 = -2 * cos;
        double a2 = 1 - alpha / a;
        _b0 = (float)(b0 / a0);
        _b1 = (float)(b1 / a0);
        _b2 = (float)(b2 / a0);
        _a1 = (float)(a1 / a0);
        _a2 = (float)(a2 / a0);
    }

    public float Process(float x)
    {
        float y = _b0 * x + _b1 * _x1 + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
        _x2 = _x1;
        _x1 = x;
        _y2 = _y1;
        _y1 = y;
        return y;
    }
}
