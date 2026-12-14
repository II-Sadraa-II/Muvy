using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Muvy.Audio;
using Muvy.Core.Models;
using Muvy.Core.Playback;
using Muvy.Data;
using Muvy.Library;

namespace Muvy.App.Services;

/// <summary>Connects the audio engine to the queue, history, settings and the UI state.</summary>
public sealed class PlaybackService : ObservableObject, IDisposable
{
    private readonly AudioEngine _engine;
    private readonly QueuePlanner _planner;
    private readonly SettingsStore _store;
    private readonly SongStore _songs;
    private readonly LibraryService _library;
    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _timer;
    private AppSettings _settings;
    private Song? _current;
    private double _position;
    private double _duration;
    private double _volume = 0.8;
    private bool _muted;
    private bool _isPlaying;
    private bool _isLiked;
    private bool _disposed;
    private Song? _pendingResume;
    private DateTime _lastSessionSave = DateTime.MinValue;
    private DateTime _sleepDeadline;
    private bool _sleepActive;
    private int _consecutiveErrors;

    public PlaybackService(AudioEngine engine, SettingsStore store, SongStore songs, LibraryService library, AppSettings settings)
    {
        _engine = engine;
        _store = store;
        _songs = songs;
        _library = library;
        _settings = settings;
        _dispatcher = Dispatcher.CurrentDispatcher;
        _planner = new QueuePlanner();

        _engine.TrackAdvanced += song => _dispatcher.BeginInvoke(() => OnEngineAdvanced(song));
        _engine.PlaybackEnded += () => _dispatcher.BeginInvoke(OnPlaybackEnded);
        _engine.PlaybackError += message => _dispatcher.BeginInvoke(() => PlaybackError?.Invoke(this, message));

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _timer.Tick += (_, _) => OnTimerTick();
        _timer.Start();

        ApplySettings(settings);
        RestoreSession();
    }

    public ObservableCollection<Song> Upcoming { get; } = new();
    public ObservableCollection<Song> HistoryPreview { get; } = new();

    public event EventHandler? TrackChanged;
    public event EventHandler? QueueChanged;
    public event EventHandler? StateChanged;
    public event EventHandler<string>? PlaybackError;
    public event EventHandler? SleepTimerFinished;
    public event EventHandler? HistoryChanged;

    public AudioEngine Engine => _engine;
    public AppSettings Settings => _settings;
    public bool Shuffle => _planner.Shuffle;
    public RepeatMode Repeat => _planner.Repeat;
    public bool IsRepeatOne => _planner.Repeat == RepeatMode.One;
    public bool IsRepeatAll => _planner.Repeat == RepeatMode.All;

    public Song? CurrentSong => _current;
    public bool HasTrack => _current is not null;
    public bool IsPlaying => _isPlaying;
    public bool IsLiked
    {
        get => _isLiked;
        private set => SetProperty(ref _isLiked, value);
    }

    public double Position
    {
        get => _position;
        private set
        {
            if (SetProperty(ref _position, value)) OnPropertyChanged(nameof(PositionText));
        }
    }

    public double Duration
    {
        get => _duration;
        private set
        {
            if (SetProperty(ref _duration, value))
            {
                OnPropertyChanged(nameof(DurationText));
                OnPropertyChanged(nameof(Progress));
            }
        }
    }

    public double Progress => _duration <= 0 ? 0 : Math.Clamp(_position / _duration, 0, 1);
    public string PositionText => Format.Duration(_position);
    public string DurationText => Format.Duration(_duration);

    public double Volume
    {
        get => _volume;
        set
        {
            value = Math.Clamp(value, 0, 1);
            if (!SetProperty(ref _volume, value)) return;
            _engine.Volume = value;
            OnPropertyChanged(nameof(VolumePercent));
            _settings.DefaultVolume = (int)Math.Round(value * 100);
            _store.SaveSettings(_settings);
        }
    }

    public double VolumePercent
    {
        get => _volume * 100;
        set => Volume = value / 100.0;
    }

    public bool IsMuted
    {
        get => _muted;
        set
        {
            if (!SetProperty(ref _muted, value)) return;
            _engine.Muted = value;
            OnPropertyChanged(nameof(VolumeIcon));
        }
    }

    public string VolumeIcon => IsMuted || _volume <= 0.001 ? "IconMute" : "IconVolume";

    public string SleepTimerText
    {
        get
        {
            if (!_sleepActive) return "Off";
            var remaining = _sleepDeadline - DateTime.Now;
            if (remaining <= TimeSpan.Zero) return "0:00";
            return remaining.TotalHours >= 1
                ? $"{(int)remaining.TotalHours}:{remaining.Minutes:00}:{remaining.Seconds:00}"
                : $"{remaining.Minutes}:{remaining.Seconds:00}";
        }
    }

    public bool IsSleepActive => _sleepActive;
    public Song? NextSong => _planner.PeekNext(false);

    public void ApplySettings(AppSettings settings)
    {
        _settings = settings;
        _engine.Volume = settings.DefaultVolume / 100.0;
        _volume = settings.DefaultVolume / 100.0;
        _engine.CrossfadeSeconds = settings.CrossfadeSeconds;
        _engine.Gapless = settings.GaplessPlayback;
        _engine.Speed = settings.PlaybackSpeed;
        _engine.EqualizerEnabled = settings.EqualizerEnabled;
        _engine.SetEqualizerGains(settings.EqualizerGains);
        _engine.SetOutputDevice(settings.OutputDeviceId);
        OnPropertyChanged(nameof(Volume));
        OnPropertyChanged(nameof(VolumePercent));
        OnPropertyChanged(nameof(IsSleepActive));
    }

    private void RestoreSession()
    {
        try
        {
            var snapshot = _store.LoadQueue();
            var last = _store.LoadLastSession();
            var songIds = new List<long>();
            if (snapshot is not null)
            {
                songIds.AddRange(snapshot.SourceSongIds);
                songIds.AddRange(snapshot.UpcomingSongIds);
                if (snapshot.CurrentSongId.HasValue) songIds.Add(snapshot.CurrentSongId.Value);
            }
            if (last.SongId.HasValue) songIds.Add(last.SongId.Value);
            var resolved = _songs.GetByIds(songIds.Distinct()).ToDictionary(s => s.Id);

            if (snapshot is not null && snapshot.CurrentSongId is long currentId && resolved.TryGetValue(currentId, out var currentSong))
            {
                var source = snapshot.SourceSongIds.Where(resolved.ContainsKey).Select(id => resolved[id]).ToList();
                var upcoming = snapshot.UpcomingSongIds.Where(resolved.ContainsKey).Select(id => resolved[id]).ToList();
                _planner.LoadFromRestore(source, currentSong, upcoming, snapshot.Repeat);
                _current = currentSong;
                _isLiked = _library.LikedIds.Contains(currentSong.Id);
            }
            else if (last.SongId is long lastId && resolved.TryGetValue(lastId, out var lastSong))
            {
                _current = lastSong;
                _planner.Load(new[] { lastSong }, lastSong);
                _isLiked = _library.LikedIds.Contains(lastSong.Id);
            }
            if (_current is not null)
            {
                _pendingResume = _current;
                Position = Math.Min(last.PositionSeconds, Math.Max(0, _current.DurationSeconds - 1));
                Duration = _current.DurationSeconds;
                RebuildUpcoming();
            }
        }
        catch
        {
            // A damaged queue state must never stop the app from starting.
        }
    }

    public void PlaySongs(IEnumerable<Song> songs, Song? start = null)
    {
        var list = songs.Where(s => !s.IsMissing).ToList();
        if (list.Count == 0) return;
        var startSong = start is not null ? list.FirstOrDefault(s => s.Id == start.Id) ?? start : list[0];
        _planner.Load(list, startSong);
        RebuildUpcoming();
        StartSong(startSong, 0);
    }

    public void PlaySong(Song song)
    {
        if (song.IsMissing) return;
        if (_planner.Source.All(s => s.Id != song.Id)) _planner.Load(new[] { song }, song);
        else _planner.SetCurrent(song);
        RebuildUpcoming();
        StartSong(song, 0);
    }

    private void StartSong(Song song, double startSeconds)
    {
        try
        {
            _engine.Play(song, startSeconds);
        }
        catch (PlaybackException ex)
        {
            PlaybackError?.Invoke(this, ex.Message);
            if (++_consecutiveErrors <= 2) SkipBrokenTrack();
            return;
        }
        catch (Exception ex)
        {
            PlaybackError?.Invoke(this, "Playback failed: " + ex.Message);
            return;
        }

        _consecutiveErrors = 0;
        _pendingResume = null;
        _current = song;
        _isLiked = _library.LikedIds.Contains(song.Id);
        Duration = song.DurationSeconds > 0 ? song.DurationSeconds : _engine.DurationSeconds;
        Position = startSeconds;
        SetIsPlaying(true);
        _planner.SetCurrent(song);
        OnPropertyChanged(nameof(Shuffle));
        _engine.SetNext(_planner.PeekNext(true));
        try
        {
            _songs.RecordPlay(song.Id, DateTime.UtcNow);
            song.LastPlayed = DateTime.UtcNow;
            song.PlayCount++;
        }
        catch { }
        SaveSession(force: true);
        PersistQueue();
        RebuildUpcoming();
        NotifyTrackChanged();
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    private void SkipBrokenTrack()
    {
        var next = _planner.Next(false);
        if (next is not null) StartSong(next, 0);
        else StopInternal();
    }

    private void OnEngineAdvanced(Song song)
    {
        // The engine already started this track (gapless or crossfade hand-off).
        // AdvanceTo records the finished song in history so Previous steps back correctly.
        _planner.AdvanceTo(song);
        _current = song;
        _isLiked = _library.LikedIds.Contains(song.Id);
        _position = 0;
        _duration = song.DurationSeconds;
        SetIsPlaying(true);
        try
        {
            _songs.RecordPlay(song.Id, DateTime.UtcNow);
            song.LastPlayed = DateTime.UtcNow;
            song.PlayCount++;
        }
        catch { }
        _engine.SetNext(_planner.PeekNext(true));
        RebuildUpcoming();
        PersistQueue();
        NotifyTrackChanged();
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Reloads the planner with the full library (keeping the current song),
    /// so playback can continue instead of dead-ending when a small context
    /// (e.g. a one-song artist or playlist) runs out.</summary>
    private bool LoadLibraryContext()
    {
        try
        {
            var all = _songs.GetAll().Where(s => !s.IsMissing).ToList();
            if (all.Count == 0) return false;
            if (_current is not null && all.Count == 1 && all[0].Id == _current.Id) return false;
            var start = _current is not null ? all.FirstOrDefault(s => s.Id == _current.Id) : null;
            if (start is not null)
            {
                // Rotate the library so playback continues with the songs AFTER the
                // current one (wrapping only at the very end of the library),
                // instead of jumping back to the first library song.
                int idx = all.IndexOf(start);
                var rotated = all.Skip(idx).Concat(all.Take(idx)).ToList();
                _planner.Load(rotated, start);
            }
            else
            {
                _planner.Load(all, null);
            }
            return true;
        }
        catch { return false; }
    }

    private Song? ContinueWithLibrary() => LoadLibraryContext() ? _planner.Next(false) : null;

    private void OnPlaybackEnded()
    {
        if (!_isPlaying) return;
        var next = _planner.Next(true);
        if (next is null) next = ContinueWithLibrary();
        if (next is not null)
        {
            StartSong(next, 0);
        }
        else
        {
            StopInternal();
            Position = Duration;
            SetIsPlaying(false);
            SaveSession(force: true);
        }
    }

    public void TogglePlayPause()
    {
        if (_current is null) return;
        if (_isPlaying)
        {
            _engine.Pause();
            SetIsPlaying(false);
            SaveSession(force: true);
        }
        else if (_engine.CurrentSong is null && _pendingResume is not null)
        {
            var resumeAt = Position;
            StartSong(_pendingResume, resumeAt);
        }
        else if (_engine.CurrentSong is not null)
        {
            _engine.Resume();
            SetIsPlaying(true);
        }
        else
        {
            StartSong(_current, Position);
        }
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private void SetIsPlaying(bool value)
    {
        if (_isPlaying == value) return;
        _isPlaying = value;
        OnPropertyChanged(nameof(IsPlaying));
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Next(bool manual = true)
    {
        if (_current is null) return;
        var next = _planner.Next(automatic: !manual);
        if (next is null) next = ContinueWithLibrary();
        if (next is null)
        {
            StopInternal();
            return;
        }
        StartSong(next, 0);
    }

    public void Previous()
    {
        if (_current is null) return;
        if (Position > 4)
        {
            Seek(0);
            return;
        }
        var previous = _planner.Previous() ?? _planner.PreviousInSource();
        if (previous is not null) StartSong(previous, 0);
        else Seek(0);
    }

    public void Seek(double seconds)
    {
        if (_current is null) return;
        seconds = Math.Clamp(seconds, 0, Math.Max(0, _duration));
        if (_engine.CurrentSong is null)
        {
            _pendingResume = _current;
            Position = seconds;
            return;
        }
        _engine.Seek(seconds);
        Position = seconds;
        SaveSession(force: true);
    }

    public void ToggleShuffle()
    {
        _planner.SetShuffle(!_planner.Shuffle);
        RebuildUpcoming();
        OnPropertyChanged(nameof(Shuffle));
        _engine.SetNext(_planner.PeekNext(true));
        PersistQueue();
    }

    public void CycleRepeat()
    {
        var mode = _planner.Repeat switch
        {
            RepeatMode.Off => RepeatMode.All,
            RepeatMode.All => RepeatMode.One,
            _ => RepeatMode.Off
        };
        _planner.SetRepeat(mode);
        OnPropertyChanged(nameof(Repeat));
        OnPropertyChanged(nameof(IsRepeatOne));
        OnPropertyChanged(nameof(IsRepeatAll));
        PersistQueue();
    }

    public void ToggleLike()
    {
        if (_current is null) return;
        _isLiked = _library.ToggleLike(_current);
        OnPropertyChanged(nameof(IsLiked));
    }

    public bool ToggleLike(Song song) => _library.ToggleLike(song);

    public void PlayNext(Song song)
    {
        _planner.AddNext(song);
        RebuildUpcoming();
        _engine.SetNext(_planner.PeekNext(true));
        PersistQueue();
    }

    public void AddToQueue(Song song)
    {
        _planner.AddToQueue(song);
        RebuildUpcoming();
        PersistQueue();
    }

    public void RemoveFromQueue(int index)
    {
        if (_planner.RemoveUpcomingAt(index))
        {
            RebuildUpcoming();
            _engine.SetNext(_planner.PeekNext(true));
            PersistQueue();
        }
    }

    public void MoveQueueItem(int from, int to)
    {
        if (_planner.MoveUpcoming(from, to))
        {
            RebuildUpcoming();
            _engine.SetNext(_planner.PeekNext(true));
            PersistQueue();
        }
    }

    public void ClearQueue()
    {
        _planner.ClearUpcoming();
        RebuildUpcoming();
        _engine.SetNext(null);
        PersistQueue();
    }

    public void ReshuffleQueue()
    {
        if (!_planner.Shuffle) return;
        _planner.ReshuffleUpcoming();
        RebuildUpcoming();
        _engine.SetNext(_planner.PeekNext(true));
        PersistQueue();
    }

    /// <summary>Replaces the current queue with an explicit list (used by saved queue restore and playlist play-next).</summary>
    public void ReplaceQueue(IEnumerable<Song> songs, Song? start = null)
    {
        var list = songs.Where(s => !s.IsMissing).ToList();
        if (list.Count == 0) return;
        _planner.Load(list, start);
        RebuildUpcoming();
        _engine.SetNext(_planner.PeekNext(true));
        PersistQueue();
    }

    public void SetPlaybackSpeed(double speed)
    {
        _settings.PlaybackSpeed = Math.Clamp(speed, 0.5, 2.0);
        _engine.Speed = _settings.PlaybackSpeed;
        _store.SaveSettings(_settings);
    }

    public void ApplyEqualizer(double[] gains, bool enabled, string presetName)
    {
        _settings.EqualizerGains = (double[])gains.Clone();
        _settings.EqualizerEnabled = enabled;
        _settings.EqualizerPreset = presetName;
        _engine.SetEqualizerGains(gains);
        _engine.EqualizerEnabled = enabled;
        _store.SaveSettings(_settings);
    }

    public void StartSleepTimer(int minutes)
    {
        if (minutes <= 0)
        {
            _sleepActive = false;
            OnPropertyChanged(nameof(IsSleepActive));
            OnPropertyChanged(nameof(SleepTimerText));
            return;
        }
        _sleepActive = true;
        _sleepDeadline = DateTime.Now.AddMinutes(minutes);
        OnPropertyChanged(nameof(IsSleepActive));
        OnPropertyChanged(nameof(SleepTimerText));
    }

    public void StopSleepTimer() => StartSleepTimer(0);

    private void StopInternal()
    {
        _engine.Pause();
        SetIsPlaying(false);
        RebuildUpcoming();
    }

    private void OnTimerTick()
    {
        if (_isPlaying)
        {
            var position = _engine.PositionSeconds;
            var duration = _engine.DurationSeconds;
            if (duration > 0) Duration = duration;
            if (position >= 0) Position = Math.Min(position, Math.Max(0, Duration));
        }

        if (_sleepActive)
        {
            OnPropertyChanged(nameof(SleepTimerText));
            if (DateTime.Now >= _sleepDeadline)
            {
                _sleepActive = false;
                if (_isPlaying) TogglePlayPause();
                OnPropertyChanged(nameof(IsSleepActive));
                OnPropertyChanged(nameof(SleepTimerText));
                SleepTimerFinished?.Invoke(this, EventArgs.Empty);
            }
        }

        if (_current is not null && (DateTime.UtcNow - _lastSessionSave).TotalSeconds > 4)
            SaveSession(force: false);
    }

    public void SaveSession(bool force)
    {
        if (_current is null) return;
        if (!force && (DateTime.UtcNow - _lastSessionSave).TotalSeconds < 4) return;
        _lastSessionSave = DateTime.UtcNow;
        try
        {
            _store.SaveLastSession(new LastSession { SongId = _current.Id, PositionSeconds = Position });
        }
        catch { }
    }

    public void PersistQueue()
    {
        try
        {
            var snapshot = new QueueSnapshot
            {
                CurrentSongId = _current?.Id,
                Shuffle = _planner.Shuffle,
                Repeat = _planner.Repeat,
                UpcomingSongIds = _planner.Upcoming.Select(s => s.Id).ToList(),
                SourceSongIds = _planner.Source.Select(s => s.Id).ToList()
            };
            _store.SaveQueue(snapshot);
        }
        catch { }
    }

    private void RebuildUpcoming()
    {
        Upcoming.Clear();
        foreach (var song in _planner.Upcoming) Upcoming.Add(song);
        QueueChanged?.Invoke(this, EventArgs.Empty);
        OnPropertyChanged(nameof(NextSong));
    }

    private void NotifyTrackChanged()
    {
        OnPropertyChanged(nameof(CurrentSong));
        OnPropertyChanged(nameof(HasTrack));
        OnPropertyChanged(nameof(Duration));
        OnPropertyChanged(nameof(DurationText));
        OnPropertyChanged(nameof(IsLiked));
        OnPropertyChanged(nameof(IsPlaying));
        TrackChanged?.Invoke(this, EventArgs.Empty);
    }

    public void RefreshLikedState()
    {
        _isLiked = _current is not null && _library.LikedIds.Contains(_current.Id);
        OnPropertyChanged(nameof(IsLiked));
    }

    public void NotifyLibraryChanged()
    {
        _isLiked = _current is not null && _library.LikedIds.Contains(_current.Id);
        OnPropertyChanged(nameof(IsLiked));
        RebuildUpcoming();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer.Stop();
        SaveSession(force: true);
        PersistQueue();
    }
}
