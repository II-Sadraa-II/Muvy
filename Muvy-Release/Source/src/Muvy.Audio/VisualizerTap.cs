using NAudio.Wave;

namespace Muvy.Audio;

/// <summary>
/// Taps the output stream and computes a 48-band spectrum with a small FFT.
/// The UI polls <see cref="Bands"/> at its own frame rate, so playback is never blocked.
/// </summary>
public sealed class VisualizerTap : ISampleProvider
{
    private const int FftSize = 1024;
    private readonly ISampleProvider _source;
    private readonly float[] _ring = new float[FftSize];
    private readonly float[] _real = new float[FftSize];
    private readonly float[] _imag = new float[FftSize];
    private readonly float[] _window = new float[FftSize];
    private int _ringIndex;
    private int _samplesSinceUpdate;
    private volatile float[] _bands = new float[48];

    public VisualizerTap(ISampleProvider source)
    {
        _source = source;
        WaveFormat = source.WaveFormat;
        for (int i = 0; i < FftSize; i++) _window[i] = 0.5f - 0.5f * MathF.Cos(2 * MathF.PI * i / (FftSize - 1));
    }

    public WaveFormat WaveFormat { get; }
    public float[] Bands => _bands;
    public bool Enabled { get; set; } = true;

    public int Read(Span<float> buffer)
    {
        int read = _source.Read(buffer);
        if (!Enabled) return read;

        int channels = WaveFormat.Channels;
        for (int i = 0; i + channels <= read; i += channels)
        {
            float mono = 0;
            for (int ch = 0; ch < channels; ch++) mono += buffer[i + ch];
            _ring[_ringIndex] = mono / channels;
            _ringIndex = (_ringIndex + 1) % FftSize;
            _samplesSinceUpdate++;
        }

        if (_samplesSinceUpdate >= FftSize) Analyze();
        return read;
    }

    private void Analyze()
    {
        _samplesSinceUpdate = 0;
        for (int i = 0; i < FftSize; i++)
        {
            _real[i] = _ring[(_ringIndex + i) % FftSize] * _window[i];
            _imag[i] = 0;
        }
        Fft(_real, _imag);

        var bands = new float[48];
        for (int b = 0; b < bands.Length; b++)
        {
            double low = 30 * Math.Pow(16000.0 / 30, b / (double)bands.Length);
            double high = 30 * Math.Pow(16000.0 / 30, (b + 1) / (double)bands.Length);
            int binLow = Math.Max(1, (int)(low * FftSize / WaveFormat.SampleRate));
            int binHigh = Math.Max(binLow + 1, (int)(high * FftSize / WaveFormat.SampleRate));
            float peak = 0;
            for (int bin = binLow; bin < binHigh && bin < FftSize / 2; bin++)
            {
                float magnitude = MathF.Sqrt(_real[bin] * _real[bin] + _imag[bin] * _imag[bin]) / (FftSize / 2f);
                if (magnitude > peak) peak = magnitude;
            }
            float scaled = MathF.Min(1f, MathF.Sqrt(peak * 3.2f));
            float previous = _bands[b];
            bands[b] = scaled > previous ? scaled : previous * 0.86f + scaled * 0.14f;
        }
        _bands = bands;
    }

    private static void Fft(float[] real, float[] imag)
    {
        int n = real.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j)
            {
                (real[i], real[j]) = (real[j], real[i]);
                (imag[i], imag[j]) = (imag[j], imag[i]);
            }
        }
        for (int len = 2; len <= n; len <<= 1)
        {
            double angle = 2 * Math.PI / len * -1;
            float wReal = (float)Math.Cos(angle);
            float wImag = (float)Math.Sin(angle);
            for (int i = 0; i < n; i += len)
            {
                float curReal = 1, curImag = 0;
                for (int k = 0; k < len / 2; k++)
                {
                    int u = i + k;
                    int v = i + k + len / 2;
                    float vr = real[v] * curReal - imag[v] * curImag;
                    float vi = real[v] * curImag + imag[v] * curReal;
                    real[v] = real[u] - vr;
                    imag[v] = imag[u] - vi;
                    real[u] += vr;
                    imag[u] += vi;
                    float nextReal = curReal * wReal - curImag * wImag;
                    curImag = curReal * wImag + curImag * wReal;
                    curReal = nextReal;
                }
            }
        }
    }
}
