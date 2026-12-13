using System.IO;
using System.Text;
using Muvy.Core.Models;
using Muvy.Data;

namespace Muvy.Library;

/// <summary>Playlist operations including custom artwork and M3U import/export.</summary>
public sealed class PlaylistService
{
    private readonly PlaylistStore _store;
    private readonly SongStore _songs;
    private readonly ArtworkCache _artwork;

    public PlaylistService(PlaylistStore store, SongStore songs, ArtworkCache artwork)
    {
        _store = store;
        _songs = songs;
        _artwork = artwork;
    }

    public List<Playlist> GetAll() => _store.GetAll();
    public Playlist? Get(long id) => _store.Get(id);
    public List<Song> GetTracks(long id) => _store.GetTracks(id);

    public Playlist Create(string name) => _store.Create(name);

    public void Rename(long id, string name) => _store.Rename(id, name);

    public void Delete(long id)
    {
        var playlist = _store.Get(id);
        if (playlist is not null) _artwork.DeletePlaylistArtwork(playlist.ArtworkPath);
        _store.Delete(id);
    }

    public Playlist Duplicate(long id) => _store.Get(_store.Duplicate(id)) ?? _store.Create("New playlist");

    public void AddSongs(long playlistId, IEnumerable<Song> songs) =>
        _store.AddSongs(playlistId, songs.Select(s => s.Id).Distinct());

    public void AddSongIds(long playlistId, IEnumerable<long> ids) => _store.AddSongs(playlistId, ids);

    public void RemoveAt(long playlistId, int index) => _store.RemoveAt(playlistId, index);

    public void Move(long playlistId, int from, int to) => _store.Move(playlistId, from, to);

    public void Clear(long playlistId) => _store.Clear(playlistId);

    public string? SetArtworkFromFile(long playlistId, string imagePath)
    {
        var title = _store.Get(playlistId);
        if (title?.ArtworkPath is not null) _artwork.DeletePlaylistArtwork(title.ArtworkPath);
        var stored = _artwork.ImportPlaylistArtwork(imagePath);
        _store.SetArtwork(playlistId, stored);
        return stored;
    }

    public void RemoveArtwork(long playlistId)
    {
        var playlist = _store.Get(playlistId);
        if (playlist?.ArtworkPath is not null) _artwork.DeletePlaylistArtwork(playlist.ArtworkPath);
        _store.SetArtwork(playlistId, null);
    }

    public void ExportM3U(long playlistId, string targetPath)
    {
        var playlist = _store.Get(playlistId) ?? throw new InvalidOperationException("Playlist not found.");
        var tracks = _store.GetTracks(playlistId);
        var builder = new StringBuilder();
        builder.AppendLine("#EXTM3U");
        builder.AppendLine($"#PLAYLIST:{playlist.Name}");
        foreach (var song in tracks)
        {
            builder.AppendLine($"#EXTINF:{(int)Math.Round(song.DurationSeconds)},{song.DisplayArtist} - {song.DisplayTitle}");
            builder.AppendLine(song.Path);
        }
        File.WriteAllText(targetPath, builder.ToString(), new UTF8Encoding(false));
    }

    /// <summary>Imports an M3U/M3U8 file. Returns the new playlist and how many tracks matched.</summary>
    public (Playlist? Playlist, int Matched, int Missing) ImportM3U(string path)
    {
        var lines = File.ReadAllLines(path);
        var known = _songs.GetAll().ToDictionary(s => s.Path, StringComparer.OrdinalIgnoreCase);
        var directory = Path.GetDirectoryName(Path.GetFullPath(path)) ?? "";
        var matchedIds = new List<long>();
        int missing = 0;

        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith('#')) continue;
            string full;
            try
            {
                full = Path.IsPathRooted(line) ? line : Path.GetFullPath(Path.Combine(directory, line));
            }
            catch { missing++; continue; }

            if (known.TryGetValue(full, out var song)) matchedIds.Add(song.Id);
            else missing++;
        }

        var playlist = _store.Create(Path.GetFileNameWithoutExtension(path));
        if (matchedIds.Count > 0) _store.AddSongs(playlist.Id, matchedIds.Distinct());
        return (_store.Get(playlist.Id), matchedIds.Distinct().Count(), missing);
    }

    public List<Song> ResolveM3U(string path)
    {
        var result = new List<Song>();
        var known = _songs.GetAll().ToDictionary(s => s.Path, StringComparer.OrdinalIgnoreCase);
        var directory = Path.GetDirectoryName(Path.GetFullPath(path)) ?? "";
        foreach (var raw in File.ReadAllLines(path))
        {
            var line = raw.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith('#')) continue;
            try
            {
                var full = Path.IsPathRooted(line) ? line : Path.GetFullPath(Path.Combine(directory, line));
                if (known.TryGetValue(full, out var song)) result.Add(song);
            }
            catch { }
        }
        return result;
    }
}
