namespace Muvy.Core.Models;

/// <summary>A single audio file in the user's local library.</summary>
public sealed class Song
{
    public long Id { get; set; }
    public string Path { get; set; } = "";
    public string Title { get; set; } = "";
    public string Artist { get; set; } = "";
    public string Album { get; set; } = "";
    public string AlbumArtist { get; set; } = "";
    public string Genre { get; set; } = "";
    public int Year { get; set; }
    public int TrackNumber { get; set; }
    public int DiscNumber { get; set; }
    public double DurationSeconds { get; set; }
    public int Bitrate { get; set; }
    public long FileSize { get; set; }
    public int SampleRate { get; set; }
    public int Channels { get; set; }
    public string? ArtworkKey { get; set; }
    public DateTime DateAdded { get; set; }
    public DateTime? LastPlayed { get; set; }
    public int PlayCount { get; set; }
    public bool IsMissing { get; set; }
    public string Extension { get; set; } = "";
    public string? Lyrics { get; set; }
    public DateTime? FileModifiedUtc { get; set; }

    public string DisplayTitle => string.IsNullOrWhiteSpace(Title) ? System.IO.Path.GetFileNameWithoutExtension(Path) : Title;
    public string DisplayArtist => string.IsNullOrWhiteSpace(Artist) ? "Unknown artist" : Artist;
    public string DisplayAlbum => string.IsNullOrWhiteSpace(Album) ? "Unknown album" : Album;
    public string DurationText => Format.Duration(DurationSeconds);
    public string FileName => System.IO.Path.GetFileName(Path);

    public Song Clone() => (Song)MemberwiseClone();
}
