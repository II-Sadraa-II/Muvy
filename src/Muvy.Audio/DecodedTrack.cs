using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using Muvy.Core.Models;

namespace Muvy.Audio;

/// <summary>A decoded audio file normalised to 44.1 kHz stereo float samples.</summary>
public sealed class DecodedTrack : IDisposable
{
    public const int OutputSampleRate = 44100;

    private readonly WaveStream _reader;
    private readonly ISampleProvider _provider;
    private long _samplesRead;

    public DecodedTrack(string path)
    {
        Path = path;
        _reader = OpenReader(path);
        WaveFormat format = _reader.WaveFormat;
        ISampleProvider samples = _reader as ISampleProvider ?? _reader.ToSampleProvider();

        if (samples.WaveFormat.Channels == 1)
            samples = new MonoToStereoSampleProvider(samples);
        else if (samples.WaveFormat.Channels > 2)
            samples = new MultiChannelToStereoProvider(samples);

        if (samples.WaveFormat.SampleRate != OutputSampleRate)
            samples = new WdlResamplingSampleProvider(samples, OutputSampleRate);

        _provider = samples;
        SourceFormat = format;
    }

    public string Path { get; }
    public WaveFormat SourceFormat { get; }
    public long SamplesRead => _samplesRead;
    public double PositionSeconds => _samplesRead / (double)OutputSampleRate;

    public TimeSpan Duration
    {
        get
        {
            try { return _reader.TotalTime; }
            catch { return TimeSpan.Zero; }
        }
    }

    public void Seek(TimeSpan value)
    {
        var duration = Duration;
        var target = value < TimeSpan.Zero ? TimeSpan.Zero : (value > duration ? duration : value);
        try { _reader.CurrentTime = target; } catch { }
        _samplesRead = (long)(target.TotalSeconds * OutputSampleRate);
    }

    public int Read(Span<float> buffer)
    {
        int read = _provider.Read(buffer);
        _samplesRead += read / 2;
        return read;
    }

    public static WaveStream OpenReader(string path)
    {
        var extension = System.IO.Path.GetExtension(path).ToLowerInvariant();
        return extension switch
        {
            ".wav" => new WaveFileReader(path),
            ".ogg" => new NAudio.Vorbis.VorbisWaveReader(path),
            _ => new MediaFoundationReader(path)
        };
    }

    /// <summary>True when the file has a container/extension Muvy can try to decode.</summary>
    public static bool IsSupportedExtension(string path)
    {
        var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
        return ext is ".mp3" or ".wav" or ".flac" or ".aac" or ".m4a" or ".ogg" or ".wma";
    }

    public void Dispose()
    {
        try { _reader.Dispose(); } catch { }
    }
}

/// <summary>Downmixes any channel layout above stereo to stereo.</summary>
public sealed class MultiChannelToStereoProvider : ISampleProvider
{
    private readonly ISampleProvider _source;
    private float[] _buffer = Array.Empty<float>();

    public MultiChannelToStereoProvider(ISampleProvider source)
    {
        _source = source;
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(source.WaveFormat.SampleRate, 2);
    }

    public WaveFormat WaveFormat { get; }

    public int Read(Span<float> buffer)
    {
        int channels = _source.WaveFormat.Channels;
        int frames = buffer.Length / 2;
        int needed = frames * channels;
        if (_buffer.Length < needed) _buffer = new float[needed];
        int read = _source.Read(_buffer.AsSpan(0, needed));
        int framesRead = read / channels;
        for (int frame = 0; frame < framesRead; frame++)
        {
            float left = 0, right = 0;
            var baseIndex = frame * channels;
            for (int ch = 0; ch < channels; ch++)
            {
                var value = _buffer[baseIndex + ch];
                if (ch % 2 == 0) left += value;
                else right += value;
            }
            int pairs = (channels + 1) / 2;
            buffer[frame * 2] = left / Math.Max(1, pairs);
            buffer[frame * 2 + 1] = right / Math.Max(1, pairs);
        }
        return framesRead * 2;
    }
}
