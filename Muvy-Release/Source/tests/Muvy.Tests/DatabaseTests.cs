using System.IO;
using Muvy.Core.Models;
using Muvy.Core.Playback;
using Muvy.Data;
using Xunit;

namespace Muvy.Tests;

public class DatabaseTests : IDisposable
{
    private readonly string _dir;
    private readonly MuvyDatabase _db;
    private readonly SongStore _songs;
    private readonly PlaylistStore _playlists;
    private readonly SettingsStore _settings;

    public DatabaseTests()
    {
        _dir = TestAudio.CreateDirectory();
        _db = new MuvyDatabase(_dir);
        _db.Initialize();
        _songs = new SongStore(_db);
        _playlists = new PlaylistStore(_db);
        _settings = new SettingsStore(_db);
    }

    private Song NewSong(string title, string artist = "Tester", double duration = 120)
    {
        var path = Path.Combine(_dir, title.Replace(' ', '_') + ".mp3");
        return new Song
        {
            Path = path,
            Title = title,
            Artist = artist,
            Album = "Album",
            AlbumArtist = artist,
            DurationSeconds = duration,
            Bitrate = 320,
            FileSize = 123456,
            SampleRate = 44100,
            Channels = 2,
            DateAdded = DateTime.UtcNow,
            Extension = "MP3"
        };
    }

    [Fact]
    public void Songs_RoundTripMetadata()
    {
        var song = NewSong("First Song");
        var id = _songs.Upsert(song);
        Assert.True(id > 0);
        var loaded = _songs.GetById(id)!;
        Assert.Equal("First Song", loaded.Title);
        Assert.Equal("Tester", loaded.Artist);
        Assert.Equal(120, loaded.DurationSeconds);
        Assert.Equal(2, loaded.Channels);
    }

    [Fact]
    public void Songs_UpsertDoesNotDuplicatePaths()
    {
        var song = NewSong("Same File");
        _songs.Upsert(song);
        song.Title = "Renamed";
        _songs.Upsert(song);
        Assert.Single(_songs.GetAll());
        Assert.Equal("Renamed", _songs.GetAll()[0].Title);
    }

    [Fact]
    public void Playlists_PersistOrderingAndCounts()
    {
        var a = _songs.Upsert(NewSong("A"));
        var b = _songs.Upsert(NewSong("B"));
        var c = _songs.Upsert(NewSong("C"));
        var playlist = _playlists.Create("Road trip");
        _playlists.AddSongs(playlist.Id, new[] { a, b, c });
        _playlists.Move(playlist.Id, 0, 2);

        var reopened = new PlaylistStore(new MuvyDatabase(_dir));
        var loaded = reopened.GetTracks(playlist.Id);
        Assert.Equal(new[] { "B", "C", "A" }, loaded.Select(s => s.Title));
        var summary = reopened.Get(playlist.Id)!;
        Assert.Equal(3, summary.TrackCount);
        Assert.Equal(360, summary.DurationSeconds);
    }

    [Fact]
    public void Playlists_RemoveAndDuplicate()
    {
        var a = _songs.Upsert(NewSong("A"));
        var b = _songs.Upsert(NewSong("B"));
        var playlist = _playlists.Create("Copy me");
        _playlists.AddSongs(playlist.Id, new[] { a, b });
        _playlists.RemoveAt(playlist.Id, 0);
        Assert.Single(_playlists.GetTracks(playlist.Id));
        var copyId = _playlists.Duplicate(playlist.Id);
        Assert.NotEqual(playlist.Id, copyId);
        Assert.Single(_playlists.GetTracks(copyId));
        Assert.Contains("copy", _playlists.Get(copyId)!.Name, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void LikesAndHistory_ArePersisted()
    {
        var id = _songs.Upsert(NewSong("Liked"));
        Assert.True(_songs.ToggleLike(id));
        Assert.True(_songs.IsLiked(id));
        Assert.Single(_songs.GetLikedSongs());
        Assert.False(_songs.ToggleLike(id));
        Assert.Empty(_songs.GetLikedSongs());

        _songs.RecordPlay(id, DateTime.UtcNow);
        Assert.Single(_songs.GetHistory());
        Assert.Single(_songs.GetRecentlyPlayed());
        Assert.Equal(1, _songs.GetById(id)!.PlayCount);
        _songs.ClearHistory();
        Assert.Empty(_songs.GetHistory());
        Assert.Empty(_songs.GetRecentlyPlayed());
    }

    [Fact]
    public void Settings_ThemeAndQueueSurviveRestart()
    {
        var settings = _settings.LoadSettings();
        settings.Theme = "Emerald";
        settings.CrossfadeSeconds = 4.5;
        settings.EqualizerGains[3] = 6;
        settings.OutputDeviceId = "device-1";
        _settings.SaveSettings(settings);

        var storage = new SettingsStore(new MuvyDatabase(_dir));
        var loaded = storage.LoadSettings();
        Assert.Equal("Emerald", loaded.Theme);
        Assert.Equal(4.5, loaded.CrossfadeSeconds);
        Assert.Equal(6, loaded.EqualizerGains[3]);
        Assert.Equal("device-1", loaded.OutputDeviceId);

        storage.SaveQueue(new QueueSnapshot
        {
            CurrentSongId = 7,
            Shuffle = true,
            Repeat = RepeatMode.All,
            UpcomingSongIds = new List<long> { 8, 9 },
            SourceSongIds = new List<long> { 7, 8, 9 }
        });
        var queue = new SettingsStore(new MuvyDatabase(_dir)).LoadQueue()!;
        Assert.Equal(7, queue.CurrentSongId);
        Assert.True(queue.Shuffle);
        Assert.Equal(RepeatMode.All, queue.Repeat);
        Assert.Equal(new long[] { 8, 9 }, queue.UpcomingSongIds);
    }

    [Fact]
    public void Database_BackupCreatesUsableCopy()
    {
        _songs.Upsert(NewSong("Backup song"));
        var backupPath = Path.Combine(_dir, "backup.db");
        _db.Backup(backupPath);
        Assert.True(File.Exists(backupPath));
        var backupDb = new MuvyDatabase(Path.Combine(_dir, "restore-test"));
        backupDb.Initialize();
        backupDb.Restore(backupPath);
        Assert.Single(new SongStore(backupDb).GetAll());
    }

    [Fact]
    public void MissingSongs_AreFlaggedAndExcludedFromCounts()
    {
        var id = _songs.Upsert(NewSong("Gone"));
        _songs.MarkMissing(new[] { id }, true);
        Assert.Equal(1, _songs.CountMissing());
        Assert.Equal(0, _songs.Count());
        Assert.Empty(_songs.GetRecentlyAdded());
    }

    public void Dispose()
    {
        try
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(_dir, true);
        }
        catch { }
    }
}
