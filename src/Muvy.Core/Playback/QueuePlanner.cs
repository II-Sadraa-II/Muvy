using Muvy.Core.Models;

namespace Muvy.Core.Playback;

/// <summary>
/// Pure playback ordering logic: upcoming queue, shuffle, repeat and history.
/// Kept free of audio and UI so it can be tested directly.
/// </summary>
public sealed class QueuePlanner
{
    private readonly List<Song> _upcoming = new();
    private readonly List<Song> _source = new();
    private readonly List<Song> _history = new();
    private readonly Random _random;
    private Song? _current;

    public QueuePlanner(int? seed = null)
    {
        _random = seed.HasValue ? new Random(seed.Value) : new Random();
    }

    public Song? Current => _current;
    public IReadOnlyList<Song> Upcoming => _upcoming;
    public IReadOnlyList<Song> History => _history;
    public IReadOnlyList<Song> Source => _source;
    public bool Shuffle { get; private set; }
    public RepeatMode Repeat { get; private set; } = RepeatMode.Off;
    public bool HasNext => _upcoming.Count > 0 || Repeat == RepeatMode.All || (Repeat == RepeatMode.One && _current is not null);

    public void Load(IEnumerable<Song> songs, Song? startSong = null)
    {
        _source.Clear();
        _source.AddRange(songs.Where(s => !s.IsMissing));
        _upcoming.Clear();
        _history.Clear();
        _current = null;

        if (startSong is null)
        {
            _upcoming.AddRange(_source);
            if (Shuffle) ShuffleList(_upcoming);
            return;
        }

        var start = _source.FirstOrDefault(s => s.Id == startSong.Id);
        if (start is null) return;
        _current = start;
        _upcoming.AddRange(_source.Where(s => s.Id != start.Id));
        if (Shuffle) ShuffleList(_upcoming);
    }

    public void LoadFromRestore(IEnumerable<Song> source, Song? current, IEnumerable<Song> upcoming, bool shuffle, RepeatMode repeat)
    {
        _source.Clear();
        _source.AddRange(source.Where(s => !s.IsMissing));
        _current = current;
        _upcoming.Clear();
        _upcoming.AddRange(upcoming.Where(s => s.Id != current?.Id));
        _history.Clear();
        Shuffle = shuffle;
        Repeat = repeat;
    }

    public Song? PeekNext(bool automatic)
    {
        if (automatic && Repeat == RepeatMode.One && _current is not null) return _current;
        if (_upcoming.Count > 0) return _upcoming[0];
        if (Repeat == RepeatMode.All && _source.Count > 0)
        {
            RefillForRepeat();
            return _upcoming.FirstOrDefault();
        }
        return null;
    }

    /// <summary>Move to the next track. Returns null when playback should stop.</summary>
    public Song? Next(bool automatic)
    {
        if (automatic && Repeat == RepeatMode.One && _current is not null)
        {
            return _current;
        }

        Song? next;
        if (_upcoming.Count > 0)
        {
            next = _upcoming[0];
            _upcoming.RemoveAt(0);
        }
        else if (Repeat == RepeatMode.All && _source.Count > 0)
        {
            RefillForRepeat();
            if (_upcoming.Count == 0) return Repeat == RepeatMode.One ? _current : null;
            next = _upcoming[0];
            _upcoming.RemoveAt(0);
        }
        else
        {
            return null;
        }

        if (_current is not null) PushHistory(_current);
        _current = next;
        return next;
    }

    public Song? Previous()
    {
        if (_history.Count == 0) return null;
        var previous = _history[^1];
        _history.RemoveAt(_history.Count - 1);
        if (_current is not null) _upcoming.Insert(0, _current);
        _current = previous;
        return previous;
    }

    /// <summary>Steps back to the last upcoming track (used when there is no history yet,
    /// e.g. right after continuing playback from the full library).</summary>
    public Song? PreviousFromUpcoming()
    {
        if (_upcoming.Count == 0) return null;
        var previous = _upcoming[^1];
        _upcoming.RemoveAt(_upcoming.Count - 1);
        if (_current is not null) _upcoming.Insert(0, _current);
        _current = previous;
        return previous;
    }

    public void SetCurrent(Song song)
    {
        _current = song;
        if (_source.All(s => s.Id != song.Id)) _source.Add(song);
    }

    public void SetShuffle(bool enabled)
    {
        if (Shuffle == enabled) return;
        Shuffle = enabled;
        if (enabled) ShuffleList(_upcoming);
        else
        {
            // Restore source order for the remaining upcoming songs.
            var order = _source.Select((s, i) => (s.Id, i)).ToDictionary(t => t.Id, t => t.i);
            _upcoming.Sort((a, b) => order.GetValueOrDefault(a.Id).CompareTo(order.GetValueOrDefault(b.Id)));
        }
    }

    public void SetRepeat(RepeatMode mode) => Repeat = mode;

    public void AddNext(Song song)
    {
        if (song.IsMissing) return;
        _upcoming.Insert(0, song);
        if (_source.All(s => s.Id != song.Id)) _source.Add(song);
    }

    public void AddToQueue(Song song)
    {
        if (song.IsMissing) return;
        _upcoming.Add(song);
        if (_source.All(s => s.Id != song.Id)) _source.Add(song);
    }

    public bool RemoveUpcomingAt(int index)
    {
        if (index < 0 || index >= _upcoming.Count) return false;
        _upcoming.RemoveAt(index);
        return true;
    }

    public bool MoveUpcoming(int from, int to)
    {
        if (from < 0 || from >= _upcoming.Count || to < 0 || to >= _upcoming.Count) return false;
        var item = _upcoming[from];
        _upcoming.RemoveAt(from);
        _upcoming.Insert(to, item);
        return true;
    }

    public void ClearUpcoming() => _upcoming.Clear();

    public void ReshuffleUpcoming() => ShuffleList(_upcoming);

    private void RefillForRepeat()
    {
        var exclude = _current?.Id;
        _upcoming.AddRange(_source.Where(s => s.Id != exclude));
        if (_upcoming.Count == 0) _upcoming.AddRange(_source);
        if (Shuffle) ShuffleList(_upcoming);
    }

    private void PushHistory(Song song)
    {
        _history.RemoveAll(s => s.Id == song.Id);
        _history.Add(song);
        if (_history.Count > 200) _history.RemoveAt(0);
    }

    private void ShuffleList(List<Song> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = _random.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }
}
