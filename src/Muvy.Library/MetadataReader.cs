using System.IO;
using System.Text;
using Muvy.Core.Models;
using Muvy.Data;

namespace Muvy.Library;

public sealed class MetadataReadException : Exception
{
    public MetadataReadException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>Reads tags, technical properties, artwork and sidecar lyrics from an audio file.</summary>
public sealed class MetadataReader
{
    private readonly ArtworkCache _artwork;
    private static readonly string[] CoverNames = { "cover", "folder", "front", "album", "artwork" };

    public MetadataReader(ArtworkCache artwork) => _artwork = artwork;

    public Song Read(string path, bool readEmbeddedArtwork = true, bool readFolderArtwork = true)
    {
        var info = new FileInfo(path);
        if (!info.Exists) throw new MetadataReadException("File not found: " + path);
        if (!AudioFormatSupport.IsSupported(path) && !AudioFormatSupport.IsSupportedByTagLib(path))
            throw new MetadataReadException("Unsupported audio format: " + Path.GetExtension(path));

        TagLib.File file;
        try
        {
            file = TagLib.File.Create(path);
        }
        catch (Exception ex)
        {
            throw new MetadataReadException($"Cannot read tags from {Path.GetFileName(path)}", ex);
        }

        using (file)
        {
            var tag = file.Tag;
            var song = new Song
            {
                Path = Path.GetFullPath(path),
                Title = Clean(tag.Title) ?? Path.GetFileNameWithoutExtension(path),
                Artist = Clean(tag.FirstPerformer) ?? Clean(tag.FirstAlbumArtist) ?? "",
                AlbumArtist = Clean(tag.FirstAlbumArtist) ?? Clean(tag.FirstPerformer) ?? "",
                Album = Clean(tag.Album) ?? "",
                Genre = Clean(tag.FirstGenre) ?? "",
                Year = tag.Year > 0 ? (int)tag.Year : 0,
                TrackNumber = tag.Track > 0 ? (int)tag.Track : 0,
                DiscNumber = tag.Disc > 0 ? (int)tag.Disc : 0,
                DurationSeconds = file.Properties.Duration.TotalSeconds,
                Bitrate = file.Properties.AudioBitrate,
                SampleRate = file.Properties.AudioSampleRate,
                Channels = file.Properties.AudioChannels,
                FileSize = info.Length,
                DateAdded = DateTime.UtcNow,
                FileModifiedUtc = info.LastWriteTimeUtc,
                Extension = Path.GetExtension(path).TrimStart('.').ToUpperInvariant()
            };

            var embedded = readEmbeddedArtwork ? tag.Pictures?.FirstOrDefault() : null;
            if (embedded is not null && embedded.Data is not null && embedded.Data.Count > 0)
                song.ArtworkKey = _artwork.Store(embedded.Data.Data, embedded.MimeType);

            if (song.ArtworkKey is null && readFolderArtwork)
                song.ArtworkKey = TryFolderArtwork(info.DirectoryName);

            if (!string.IsNullOrWhiteSpace(tag.Lyrics)) song.Lyrics = tag.Lyrics.Trim();
            else song.Lyrics = TrySidecarLyrics(path);

            return song;
        }
    }

    public string? TryFolderArtwork(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) return null;
        foreach (var name in CoverNames)
        {
            foreach (var extension in new[] { ".jpg", ".jpeg", ".png" })
            {
                var candidate = Path.Combine(directory, name + extension);
                if (!File.Exists(candidate)) continue;
                try
                {
                    var bytes = File.ReadAllBytes(candidate);
                    var mime = extension is ".png" ? "image/png" : "image/jpeg";
                    return _artwork.Store(bytes, mime);
                }
                catch { }
            }
        }
        try
        {
            var file = Directory.GetFiles(directory)
                .Where(f => f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                            f.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                            f.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f.Length).FirstOrDefault();
            if (file is not null)
            {
                var bytes = File.ReadAllBytes(file);
                return _artwork.Store(bytes, file.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? "image/png" : "image/jpeg");
            }
        }
        catch { }
        return null;
    }

    public string? TrySidecarLyrics(string audioPath)
    {
        try
        {
            var withoutExtension = Path.Combine(Path.GetDirectoryName(audioPath) ?? "",
                Path.GetFileNameWithoutExtension(audioPath));
            foreach (var extension in new[] { ".lrc", ".txt" })
            {
                var candidate = withoutExtension + extension;
                if (File.Exists(candidate))
                {
                    var text = File.ReadAllText(candidate, Encoding.UTF8).Trim();
                    if (!string.IsNullOrWhiteSpace(text)) return text;
                }
            }
        }
        catch { }
        return null;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

internal static class AudioFormatSupport
{
    public static readonly string[] Extensions = { ".mp3", ".wav", ".flac", ".aac", ".m4a", ".ogg", ".wma" };

    public static bool IsSupported(string path) =>
        Extensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    public static bool IsSupportedByTagLib(string path) => IsSupported(path);
}

/// <summary>Writes edited tags back to the audio file.</summary>
public static class MetadataWriter
{
    public static void Write(Song song, string title, string artist, string album, string albumArtist,
        string genre, int year, int trackNumber, int discNumber)
    {
        using var file = TagLib.File.Create(song.Path);
        file.Tag.Title = title;
        file.Tag.Performers = string.IsNullOrWhiteSpace(artist) ? Array.Empty<string>() : new[] { artist };
        file.Tag.AlbumArtists = string.IsNullOrWhiteSpace(albumArtist) ? Array.Empty<string>() : new[] { albumArtist };
        file.Tag.Album = album;
        file.Tag.Genres = string.IsNullOrWhiteSpace(genre) ? Array.Empty<string>() : new[] { genre };
        file.Tag.Year = (uint)Math.Max(0, year);
        file.Tag.Track = (uint)Math.Max(0, trackNumber);
        file.Tag.Disc = (uint)Math.Max(0, discNumber);
        file.Save();

        song.Title = title;
        song.Artist = artist;
        song.Album = album;
        song.AlbumArtist = albumArtist;
        song.Genre = genre;
        song.Year = year;
        song.TrackNumber = trackNumber;
        song.DiscNumber = discNumber;
    }
}
