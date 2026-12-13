namespace Muvy.Core.Models;

public sealed class Playlist
{
    public long Id { get; set; }
    public string Name { get; set; } = "New playlist";
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    public string? ArtworkPath { get; set; }
    public int TrackCount { get; set; }
    public double DurationSeconds { get; set; }

    public string TrackCountText => Format.Count(TrackCount, "song");
    public string DetailText => $"{TrackCountText} · {Format.LongDuration(TimeSpan.FromSeconds(DurationSeconds))}";
    public string ArtworkKey => string.IsNullOrWhiteSpace(ArtworkPath) ? "" : "pl:" + ArtworkPath;
}
