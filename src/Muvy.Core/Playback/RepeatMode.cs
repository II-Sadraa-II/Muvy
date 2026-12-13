namespace Muvy.Core.Playback;

public enum RepeatMode
{
    Off,
    All,
    One
}

public sealed class QueueSnapshot
{
    public List<long> UpcomingSongIds { get; set; } = new();
    public long? CurrentSongId { get; set; }
    public bool Shuffle { get; set; }
    public RepeatMode Repeat { get; set; }
    public List<long> SourceSongIds { get; set; } = new();
}
