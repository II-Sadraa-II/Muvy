using System.IO;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using Muvy.Core.Models;

namespace Muvy.Audio;

public sealed class PlaybackException : Exception
{
    public PlaybackException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>
/// The playback core. Decodes one or two tracks at a time so crossfade and gapless
/// hand-off happen inside the audio pipeline, independent of the UI page being shown.
/// </summary>
public sealed class AudioEngine : ISampleProvider, IDisposable
{
    private sealed class Deck : IDisposable
    {
        public Deck(Song song, double startSeconds = 0)
        {
            Song = song;
            Track = new DecodedTrack(song.Path);
            if (startSeconds > 0.1) Track.Seek(TimeSpan.FromSeconds(startSeconds));
            DurationSeconds = Track.Duration.TotalSeconds > 0 ? Track.Duration.TotalSeconds : song.DurationSeconds;
        }

        public Song Song { get; }
        public DecodedTrack Track { get; }
        public double DurationSeconds { get; }
        public double PositionSeconds => Track.PositionSeconds;
        public double RemainingSeconds => Math.Max(0, DurationSeconds - PositionSeconds);
        public bool IsFinished => InitialRead && (Track.SamplesRead <= 0 || RemainingSeconds <= 0.02);
        public bool InitialRead { get; set; }
        public int Read(Span<float> buffer)
        {
            int read = Track.Read(buffer);
            InitialRead = true;
            return read;
        }
        public void Seek(double seconds)
        {
            Track.Seek(TimeSpan.FromSeconds(seconds));
            InitialRead = true;
        }
        public void Dispose() => Track.Dispose();
    }

    private readonly object _gate = new();
    private readonly EqualizerProvider _equalizer;
    private readonly SpeedProvider _speed;
    private readonly VolumeProvider _volume;
    private readonly VisualizerTap _visualizer;
    private IWavePlayer? _output;
    private Deck? _deckA;
    private Deck? _deckB;
    private Song? _nextSong;
    private string? _deviceId;
    private double _crossfadeSeconds;
    private bool _gapless = true;
    private bool _crossfading;
    private bool _ending;
    private bool _disposed;
    private float _fadeProgress;
    private float[] _mixScratch = Array.Empty<float>();

    public AudioEngine()
    {
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(DecodedTrack.OutputSampleRate, 2);
        _equalizer = new EqualizerProvider(this);
        _speed = new SpeedProvider(_equalizer);
        _volume = new VolumeProvider(_speed);
        _visualizer = new VisualizerTap(_volume);
    }

    public WaveFormat WaveFormat { get; }
    public VisualizerTap Visualizer => _visualizer;

    public event Action<Song>? TrackAdvanced;
    public event Action? PlaybackEnded;
    public event Action<string>? PlaybackError;

    public Song? CurrentSong
    {
        get { lock (_gate) return _deckA?.Song; }
    }

    public bool IsPlaying => _output?.PlaybackState == PlaybackState.Playing;

    public double PositionSeconds
    {
        get { lock (_gate) return _deckA?.PositionSeconds ?? 0; }
    }

    public double DurationSeconds
    {
        get
        {
            lock (_gate)
            {
                if (_deckA is not null) return _deckA.DurationSeconds;
                return 0;
            }
        }
    }

    public double Volume
    {
        get => _volume.Volume;
        set => _volume.Volume = (float)value;
    }

    public bool Muted
    {
        get => _volume.Muted;
        set
        {
            _volume.Muted = value;
            _volume.Snap();
        }
    }

    public double Speed
    {
        get => _speed.Speed;
        set => _speed.Speed = value;
    }

    public bool EqualizerEnabled
    {
        get => _equalizer.Enabled;
        set => _equalizer.Enabled = value;
    }

    public bool Gapless
    {
        get => _gapless;
        set => _gapless = value;
    }

    public double CrossfadeSeconds
    {
        get => _crossfadeSeconds;
        set => _crossfadeSeconds = Math.Clamp(value, 0, 12);
    }

    public string? OutputDeviceId => _deviceId;

    public void SetEqualizerGains(IReadOnlyList<double> gains) => _equalizer.SetGains(gains);

    public void Play(Song song, double startSeconds = 0)
    {
        if (!File.Exists(song.Path)) throw new PlaybackException("The audio file is missing.");
        Deck deck;
        try
        {
            deck = new Deck(song, startSeconds);
        }
        catch (Exception ex)
        {
            throw new PlaybackException($"Muvy cannot play this file: {Path.GetFileName(song.Path)}", ex);
        }

        lock (_gate)
        {
            DisposeDeck(ref _deckA);
            DisposeDeck(ref _deckB);
            _deckA = deck;
            _nextSong = null;
            _crossfading = false;
            _fadeProgress = 0;
            _ending = false;
            _speed.Reset();
        }

        EnsureOutput();
        try { _output!.Play(); }
        catch (Exception ex) { RaiseError("Cannot open the audio device. " + ex.Message); }
    }

    public void Pause()
    {
        var output = _output;
        if (output is null) return;
        try { output.Pause(); } catch { }
    }

    public void Resume()
    {
        if (CurrentSong is null) return;
        EnsureOutput();
        try { _output!.Play(); } catch (Exception ex) { RaiseError("Cannot resume playback. " + ex.Message); }
    }

    public void Stop()
    {
        lock (_gate)
        {
            DisposeDeck(ref _deckA);
            DisposeDeck(ref _deckB);
            _nextSong = null;
            _crossfading = false;
            _ending = false;
        }
        try { _output?.Pause(); } catch { }
    }

    public void Seek(double seconds)
    {
        lock (_gate)
        {
            if (_deckA is null) return;
            _deckA.Seek(seconds);
            _crossfading = false;
            _fadeProgress = 0;
            DisposeDeck(ref _deckB);
            if (_nextSong is not null && (_gapless || _crossfadeSeconds > 0)) PreloadLocked(_nextSong);
        }
    }

    public void SetNext(Song? song)
    {
        lock (_gate)
        {
            _nextSong = song;
            DisposeDeck(ref _deckB);
            _crossfading = false;
            _fadeProgress = 0;
            if (song is null || _deckA is null || song.Id == _deckA.Song.Id) return;
            if (!_gapless && _crossfadeSeconds <= 0) return;
            PreloadLocked(song);
        }
    }

    public void SetOutputDevice(string? deviceId)
    {
        bool wasPlaying = IsPlaying;
        lock (_gate) DisposeOutput();
        _deviceId = string.IsNullOrWhiteSpace(deviceId) ? null : deviceId;
        if (CurrentSong is not null)
        {
            try
            {
                EnsureOutput();
                if (wasPlaying) _output!.Play();
            }
            catch (Exception ex) { RaiseError("Cannot use the selected audio device. " + ex.Message); }
        }
    }

    public void RefreshOutput()
    {
        SetOutputDevice(_deviceId);
    }

    private void PreloadLocked(Song song)
    {
        try
        {
            if (!File.Exists(song.Path)) return;
            _deckB = new Deck(song);
        }
        catch (Exception ex)
        {
            RaiseError($"Cannot load the next track: {Path.GetFileName(song.Path)} ({ex.Message})");
        }
    }

    private void EnsureOutput()
    {
        if (_output is not null) return;
        IWavePlayer? output = null;
        try
        {
            MMDevice? device = null;
            try
            {
                if (!string.IsNullOrWhiteSpace(_deviceId))
                {
                    var enumerator = new MMDeviceEnumerator();
                    device = enumerator.GetDevice(_deviceId);
                }
            }
            catch { device = null; }

            output = device is not null
                ? new WasapiOut(device, AudioClientShareMode.Shared, true, 120)
                : new WasapiOut(AudioClientShareMode.Shared, true, 120);
        }
        catch
        {
            output?.Dispose();
            output = null;
        }

        if (output is null)
        {
            try { output = new WaveOut { BufferMilliseconds = 120, NumberOfBuffers = 3 }; }
            catch (Exception ex)
            {
                RaiseError("No audio output device is available. " + ex.Message);
                return;
            }
        }

        try
        {
            output.Init(_tapProvider());
            output.PlaybackStopped += OnPlaybackStopped;
            _output = output;
        }
        catch (Exception ex)
        {
            try { output.Dispose(); } catch { }
            RaiseError("Cannot initialise the audio output. " + ex.Message);
        }
    }

    private IWaveProvider _tapProvider() => _visualizer.ToWaveProvider();

    private void OnPlaybackStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception is not null) RaiseError("Playback stopped: " + e.Exception.Message);
    }

    public int Read(Span<float> buffer)
    {
        buffer.Clear();
        lock (_gate)
        {
            if (_disposed || _deckA is null) return buffer.Length;
            var a = _deckA;
            var b = _deckB;
            if (b is not null && _crossfadeSeconds > 0 && !_crossfading && a.RemainingSeconds <= _crossfadeSeconds)
            {
                _crossfading = true;
                _fadeProgress = 0;
                try { b.Seek(0); } catch { }
            }

            int read;
            if (_crossfading && b is not null)
            {
                if (_mixScratch.Length < buffer.Length) _mixScratch = new float[buffer.Length];
                int readA = a.Read(buffer);
                int readB = b.Read(_mixScratch.AsSpan(0, buffer.Length));
                int length = Math.Max(readA, readB);
                float step = (float)((buffer.Length / (double)WaveFormat.Channels) /
                                     (DecodedTrack.OutputSampleRate * Math.Max(0.25, _crossfadeSeconds)));
                for (int frame = 0; frame < length / 2; frame++)
                {
                    int index = frame * 2;
                    float gainB = Math.Clamp(_fadeProgress + step * frame, 0f, 1f);
                    float gainA = 1f - gainB;
                    buffer[index] = (index < readA ? buffer[index] : 0) * gainA + (index < readB ? _mixScratch[index] : 0) * gainB;
                    buffer[index + 1] = (index + 1 < readA ? buffer[index + 1] : 0) * gainA + (index + 1 < readB ? _mixScratch[index + 1] : 0) * gainB;
                }
                _fadeProgress = Math.Clamp(_fadeProgress + step * (length / 2), 0f, 1f);
                read = length;
            }
            else
            {
                read = a.Read(buffer);
            }

            if (a.IsFinished || read == 0)
            {
                if (b is not null && b.RemainingSeconds > 0.05)
                {
                    var promoted = b;
                    DisposeDeck(ref _deckA);
                    _deckA = promoted;
                    promoted.Seek(0);
                    _deckB = null;
                    _crossfading = false;
                    _fadeProgress = 0;
                    _nextSong = null;
                    RaiseAdvanced(promoted.Song);
                }
                else if (!_ending)
                {
                    _ending = true;
                    RaiseEnded();
                }
            }
        }
        return buffer.Length;
    }

    private void RaiseAdvanced(Song song)
    {
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try { TrackAdvanced?.Invoke(song); } catch { }
        });
    }

    private void RaiseEnded()
    {
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try { PlaybackEnded?.Invoke(); } catch { }
        });
    }

    private void RaiseError(string message)
    {
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try { PlaybackError?.Invoke(message); } catch { }
        });
    }

    private void DisposeDeck(ref Deck? deck)
    {
        if (deck is null) return;
        try { deck.Dispose(); } catch { }
        deck = null;
    }

    private void DisposeOutput()
    {
        var output = _output;
        _output = null;
        if (output is null) return;
        try { output.PlaybackStopped -= OnPlaybackStopped; } catch { }
        try { output.Stop(); } catch { }
        try { output.Dispose(); } catch { }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            DisposeDeck(ref _deckA);
            DisposeDeck(ref _deckB);
            DisposeOutput();
        }
    }
}
