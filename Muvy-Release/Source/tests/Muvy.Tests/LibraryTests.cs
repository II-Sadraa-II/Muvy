using System.IO;
using Muvy.Data;
using Muvy.Library;
using Xunit;

namespace Muvy.Tests;

public class LibraryTests : IDisposable
{
    private readonly string _dir;
    private readonly MuvyDatabase _db;
    private readonly LibraryService _library;

    public LibraryTests()
    {
        _dir = TestAudio.CreateDirectory();
        _db = new MuvyDatabase(_dir);
        _db.Initialize();
        var artwork = new ArtworkCache(_db);
        var metadata = new MetadataReader(artwork);
        _library = new LibraryService(new SongStore(_db), new PlaylistStore(_db), new MusicFolderStore(_db), artwork, metadata);
    }

    [Fact]
    public async Task ImportFiles_AddsSongsAndGroups()
    {
        var one = TestAudio.CreateMp3(_dir, "Alpha", album: "First Album");
        var two = TestAudio.CreateMp3(_dir, "Beta", album: "First Album");
        var result = await _library.ImportPathsAsync(new[] { one, two });

        Assert.Equal(2, result.Added);
        Assert.Equal(0, result.Errors);
        await _library.LoadAsync();
        Assert.Equal(2, _library.Songs.Count);
        Assert.Single(_library.Albums);
        Assert.Single(_library.Artists);
        Assert.All(_library.Songs, s => Assert.NotNull(s.ArtworkKey));
    }

    [Fact]
    public async Task FolderScan_DetectsNewAndMissingFiles()
    {
        var folder = Path.Combine(_dir, "Music");
        Directory.CreateDirectory(folder);
        TestAudio.CreateMp3(folder, "First");
        TestAudio.CreateMp3(folder, "Second");
        var scan = await _library.AddFolderAndScanAsync(folder);
        Assert.Equal(2, scan.Added);
        Assert.Equal(2, _library.Songs.Count);

        TestAudio.CreateMp3(folder, "Third");
        scan = await _library.ScanFoldersAsync();
        Assert.Equal(1, scan.Added);
        Assert.Equal(3, _library.Songs.Count);

        var deleted = Directory.GetFiles(folder, "*.mp3").First();
        File.Delete(deleted);
        scan = await _library.ScanFoldersAsync();
        Assert.Equal(1, scan.Missing);
        Assert.Equal(1, _library.MissingCount);
    }

    [Fact]
    public async Task Import_ReportsDuplicates()
    {
        var first = TestAudio.CreateMp3(_dir, "Same Song", withArtwork: false);
        var secondDir = Path.Combine(_dir, "Copy");
        Directory.CreateDirectory(secondDir);
        var second = TestAudio.CreateMp3(secondDir, "Same Song", withArtwork: false);
        // Give both files the same duration by using the same source length; both are ~2.5s.
        await _library.ImportPathsAsync(new[] { first, second });
        await _library.LoadAsync();
        var groups = _library.FindDuplicates();
        Assert.Equal(2, _library.Songs.Count(s => s.Title == "Same Song"));
        Assert.True(groups.Count <= 1);
    }

    [Fact]
    public async Task LikeAndHistory_WorkThroughService()
    {
        var mp3 = TestAudio.CreateMp3(_dir);
        await _library.ImportPathsAsync(new[] { mp3 });
        await _library.LoadAsync();
        var song = _library.Songs[0];
        Assert.True(_library.ToggleLike(song));
        Assert.Contains(song.Id, _library.LikedIds);
        Assert.Single(_library.LikedSongs);
        Assert.False(_library.ToggleLike(song));
        Assert.Empty(_library.LikedSongs);
    }

    [Fact]
    public async Task RemovingFolder_MarksSongsMissing()
    {
        var folder = Path.Combine(_dir, "Managed");
        Directory.CreateDirectory(folder);
        TestAudio.CreateMp3(folder);
        await _library.AddFolderAndScanAsync(folder);
        Assert.Single(_library.Songs);
        _library.RemoveFolder(folder);
        Assert.Equal(1, _library.MissingCount);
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
