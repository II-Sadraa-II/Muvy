using System.Diagnostics;
using System.IO;
using Muvy.Core.Models;
using Muvy.Data;

namespace Muvy.Library;

public sealed class ScanProgress
{
    public string CurrentFile { get; init; } = "";
    public int Processed { get; init; }
    public int Total { get; init; }
    public string Stage { get; init; } = "";
    public int Added { get; init; }
    public int Skipped { get; init; }
    public double Fraction => Total <= 0 ? 0 : Math.Clamp(Processed / (double)Total, 0, 1);
    public string Detail => Total > 0 ? $"{Processed:N0} of {Total:N0}" : $"{Processed:N0} files";
}

public sealed class ScanResult
{
    public int Added { get; set; }
    public int Skipped { get; set; }
    public int Errors { get; set; }
    public int Missing { get; set; }
    public int Duplicates { get; set; }
    public bool Cancelled { get; set; }
    public TimeSpan Duration { get; set; }
    public List<string> ErrorMessages { get; } = new();
    public string Summary => $"{Added} added, {Skipped} unchanged" +
        (Errors > 0 ? $", {Errors} skipped files" : "") +
        (Missing > 0 ? $", {Missing} missing" : "") +
        (Duplicates > 0 ? $", {Duplicates} possible duplicates" : "");
}

/// <summary>Owns the in-memory library view and asynchronous folder scanning.</summary>
public sealed class LibraryService
{
    private readonly SongStore _songs;
    private readonly PlaylistStore _playlists;
    private readonly MusicFolderStore _folders;
    private readonly ArtworkCache _artwork;
    private readonly MetadataReader _metadata;
    private readonly SemaphoreSlim _scanLock = new(1, 1);
    private List<Song> _allSongs = new();
    private List<AlbumGroup> _albums = new();
    private List<ArtistGroup> _artists = new();
    private List<Playlist> _playlistList = new();
    private List<Song> _liked = new();
    private HashSet<long> _likedIds = new();
    private bool _loaded;

    public LibraryService(SongStore songs, PlaylistStore playlists, MusicFolderStore folders, ArtworkCache artwork, MetadataReader metadata)
    {
        _songs = songs;
        _playlists = playlists;
        _folders = folders;
        _artwork = artwork;
        _metadata = metadata;
    }

    public SongStore SongsStore => _songs;
    public PlaylistStore PlaylistStore => _playlists;
    public MusicFolderStore FolderStore => _folders;
    public ArtworkCache Artwork => _artwork;
    public MetadataReader Metadata => _metadata;

    public IReadOnlyList<Song> Songs => _allSongs;
    public IReadOnlyList<AlbumGroup> Albums => _albums;
    public IReadOnlyList<ArtistGroup> Artists => _artists;
    public IReadOnlyList<Playlist> Playlists => _playlistList;
    public IReadOnlyList<Song> LikedSongs => _liked;
    public IReadOnlySet<long> LikedIds => _likedIds;
    public IReadOnlyList<string> MusicFolders => _folders.GetAll();
    public bool IsScanning { get; private set; }
    public bool IsLoaded => _loaded;

    public event EventHandler? LibraryChanged;
    public event EventHandler? PlaylistsChanged;
    public event EventHandler<ScanProgress>? ScanProgressChanged;

    public async Task LoadAsync()
    {
        await Task.Run(LoadCore).ConfigureAwait(false);
        RaiseLibraryChanged();
    }

    private void LoadCore()
    {
        _allSongs = _songs.GetAll().OrderBy(s => s.DisplayArtist, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(s => s.Album, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(s => s.DiscNumber).ThenBy(s => s.TrackNumber).ThenBy(s => s.DisplayTitle, StringComparer.CurrentCultureIgnoreCase).ToList();
        _albums = LibraryGrouping.BuildAlbums(_allSongs);
        _artists = LibraryGrouping.BuildArtists(_allSongs, _albums);
        _playlistList = _playlists.GetAll();
        _liked = _songs.GetLikedSongs();
        _likedIds = _songs.GetLikedIds();
        _loaded = true;
    }

    public void RaiseLibraryChanged() => LibraryChanged?.Invoke(this, EventArgs.Empty);
    public void RaisePlaylistsChanged() => PlaylistsChanged?.Invoke(this, EventArgs.Empty);

    public async Task<ScanResult> AddFolderAndScanAsync(string folder, IProgress<ScanProgress>? progress = null, CancellationToken ct = default)
    {
        _folders.Add(folder);
        LoadCore();
        return await ScanFoldersAsync(progress, ct).ConfigureAwait(false);
    }

    public void RemoveFolder(string folder)
    {
        _folders.Remove(folder);
        var under = _songs.GetUnderFolder(folder);
        if (under.Count > 0) _songs.MarkMissing(under.Select(s => s.Id), true);
        LoadCore();
        RaiseLibraryChanged();
    }

    /// <summary>Scans every music folder, imports new or changed files and marks missing files.</summary>
    public async Task<ScanResult> ScanFoldersAsync(IProgress<ScanProgress>? progress = null, CancellationToken ct = default)
    {
        if (!await _scanLock.WaitAsync(0, ct).ConfigureAwait(false))
            return new ScanResult { Skipped = 1, Cancelled = true };

        IsScanning = true;
        var result = new ScanResult();
        var stopwatch = Stopwatch.StartNew();
        try
        {
            result = await Task.Run(() => ScanFoldersCore(progress, ct), ct).ConfigureAwait(false);
            LoadCore();
            RaiseLibraryChanged();
        }
        catch (OperationCanceledException)
        {
            result.Cancelled = true;
        }
        finally
        {
            stopwatch.Stop();
            result.Duration = stopwatch.Elapsed;
            IsScanning = false;
            _scanLock.Release();
        }
        return result;
    }

    private ScanResult ScanFoldersCore(IProgress<ScanProgress>? progress, CancellationToken ct)
    {
        var result = new ScanResult();
        var folders = _folders.GetAll();
        var files = new List<string>();
        foreach (var folder in folders)
        {
            if (!Directory.Exists(folder)) continue;
            try
            {
                files.AddRange(Directory.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories)
                    .Where(f => AudioFormatSupport.IsSupported(f)));
            }
            catch (Exception ex)
            {
                result.Errors++;
                result.ErrorMessages.Add(folder + ": " + ex.Message);
            }
        }

        var existing = _songs.GetAll().ToDictionary(s => s.Path, StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var duplicateKeys = BuildDuplicateKeys(existing.Values);
        int processed = 0;

        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            processed++;
            seen.Add(Path.GetFullPath(file));
            if (processed % 5 == 0 || processed == files.Count)
                progress?.Report(new ScanProgress
                {
                    CurrentFile = Path.GetFileName(file),
                    Processed = processed,
                    Total = files.Count,
                    Stage = "Reading music files",
                    Added = result.Added,
                    Skipped = result.Skipped
                });

            var info = new FileInfo(file);
            if (!info.Exists) continue;
            if (existing.TryGetValue(Path.GetFullPath(file), out var known) &&
                known.FileModifiedUtc.HasValue &&
                Math.Abs((known.FileModifiedUtc.Value - info.LastWriteTimeUtc).TotalSeconds) < 1)
            {
                result.Skipped++;
                if (known.IsMissing) _songs.MarkMissing(new[] { known.Id }, false);
                continue;
            }

            try
            {
                var song = _metadata.Read(file);
                if (known is not null)
                {
                    song.Id = known.Id;
                    song.DateAdded = known.DateAdded;
                    song.LastPlayed = known.LastPlayed;
                    song.PlayCount = known.PlayCount;
                }
                _songs.Upsert(song);
                result.Added++;
                var key = DuplicateKey(song);
                if (!string.IsNullOrEmpty(key) && !duplicateKeys.Add(key)) result.Duplicates++;
            }
            catch (Exception ex)
            {
                result.Errors++;
                if (result.ErrorMessages.Count < 50) result.ErrorMessages.Add(Path.GetFileName(file) + ": " + ex.Message);
            }
        }

        // Detect files that disappeared from managed folders.
        foreach (var song in existing.Values)
        {
            ct.ThrowIfCancellationRequested();
            bool inManagedFolder = folders.Any(f => song.Path.StartsWith(f.TrimEnd('\\', '/') + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
            if (inManagedFolder && !seen.Contains(song.Path))
            {
                _songs.MarkMissing(new[] { song.Id }, true);
                result.Missing++;
            }
        }
        return result;
    }

    /// <summary>Imports specific files (or folders) chosen by the user.</summary>
    public async Task<ScanResult> ImportPathsAsync(IEnumerable<string> paths, IProgress<ScanProgress>? progress = null, CancellationToken ct = default)
    {
        if (!await _scanLock.WaitAsync(0, ct).ConfigureAwait(false))
            return new ScanResult { Cancelled = true };
        IsScanning = true;
        var result = new ScanResult();
        var stopwatch = Stopwatch.StartNew();
        try
        {
            result = await Task.Run(() =>
            {
                var files = new List<string>();
                foreach (var path in paths)
                {
                    if (Directory.Exists(path))
                        files.AddRange(Directory.EnumerateFiles(path, "*.*", SearchOption.AllDirectories)
                            .Where(f => AudioFormatSupport.IsSupported(f)));
                    else if (File.Exists(path) && AudioFormatSupport.IsSupported(path))
                        files.Add(path);
                }

                var res = new ScanResult();
                var existing = _songs.GetAll().ToDictionary(s => s.Path, StringComparer.OrdinalIgnoreCase);
                var duplicateKeys = BuildDuplicateKeys(existing.Values);
                int processed = 0;
                foreach (var file in files.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    ct.ThrowIfCancellationRequested();
                    processed++;
                    progress?.Report(new ScanProgress
                    {
                        CurrentFile = Path.GetFileName(file),
                        Processed = processed,
                        Total = files.Count,
                        Stage = "Importing music",
                        Added = res.Added,
                        Skipped = res.Skipped
                    });
                    if (existing.ContainsKey(Path.GetFullPath(file))) { res.Skipped++; continue; }
                    try
                    {
                        var song = _metadata.Read(file);
                        _songs.Upsert(song);
                        res.Added++;
                        var key = DuplicateKey(song);
                        if (!string.IsNullOrEmpty(key) && !duplicateKeys.Add(key)) res.Duplicates++;
                    }
                    catch (Exception ex)
                    {
                        res.Errors++;
                        if (res.ErrorMessages.Count < 50) res.ErrorMessages.Add(Path.GetFileName(file) + ": " + ex.Message);
                    }
                }
                return res;
            }, ct).ConfigureAwait(false);

            LoadCore();
            RaiseLibraryChanged();
        }
        catch (OperationCanceledException)
        {
            result.Cancelled = true;
        }
        finally
        {
            stopwatch.Stop();
            result.Duration = stopwatch.Elapsed;
            IsScanning = false;
            _scanLock.Release();
        }
        return result;
    }

    public bool ToggleLike(Song song)
    {
        bool liked = _songs.ToggleLike(song.Id);
        if (liked) _likedIds.Add(song.Id); else _likedIds.Remove(song.Id);
        _liked = _songs.GetLikedSongs();
        RaiseLibraryChanged();
        return liked;
    }

    public Song? GetSong(long id) => _allSongs.FirstOrDefault(s => s.Id == id) ?? _songs.GetById(id);

    public async Task SaveSongMetadataAsync(Song song, Song edited, bool writeToFile)
    {
        await Task.Run(() =>
        {
            if (writeToFile && File.Exists(song.Path))
                MetadataWriter.Write(song, edited.Title, edited.Artist, edited.Album, edited.AlbumArtist,
                    edited.Genre, edited.Year, edited.TrackNumber, edited.DiscNumber);
            _songs.UpdateMetadata(song);
            _songs.SaveLyrics(song.Id, song.Lyrics);
        }).ConfigureAwait(false);
        LoadCore();
        RaiseLibraryChanged();
    }

    public async Task RemoveSongAsync(Song song)
    {
        await Task.Run(() =>
        {
            _songs.Delete(song.Id);
            _playlists.RemoveSongFromAll(song.Id);
        }).ConfigureAwait(false);
        LoadCore();
        RaiseLibraryChanged();
    }

    public List<List<Song>> FindDuplicates()
    {
        var groups = _allSongs.Where(s => !s.IsMissing)
            .GroupBy(DuplicateKey)
            .Where(g => !string.IsNullOrEmpty(g.Key) && g.Count() > 1)
            .Select(g => g.OrderBy(s => s.Path).ToList())
            .OrderByDescending(g => g[0].FileSize)
            .ToList();
        return groups;
    }

    public List<Song> GetRecentlyPlayed(int limit) => _songs.GetRecentlyPlayed(limit);
    public List<Song> GetRecentlyAdded(int limit) => _songs.GetRecentlyAdded(limit);
    public List<Song> GetMostPlayed(int limit) => _songs.GetMostPlayed(limit);
    public List<(Song Song, DateTime PlayedUtc)> GetHistory(int limit) => _songs.GetHistory(limit);
    public void ClearHistory() => _songs.ClearHistory();
    public int MissingCount => _songs.CountMissing();

    public void RefreshNow()
    {
        LoadCore();
        RaiseLibraryChanged();
    }

    public async Task RefreshAsync()
    {
        await Task.Run(LoadCore).ConfigureAwait(false);
        RaiseLibraryChanged();
    }

    public long BackUpDatabase(string target) => 0; // provided by App through MuvyDatabase

    private static string DuplicateKey(Song song)
    {
        if (string.IsNullOrWhiteSpace(song.Title)) return "";
        var seconds = (int)Math.Round(song.DurationSeconds);
        return $"{song.DisplayArtist.Trim().ToLowerInvariant()}\u001f{song.Title.Trim().ToLowerInvariant()}\u001f{seconds}";
    }

    private static HashSet<string> BuildDuplicateKeys(IEnumerable<Song> songs)
    {
        var set = new HashSet<string>();
        foreach (var song in songs) set.Add(DuplicateKey(song));
        return set;
    }
}
