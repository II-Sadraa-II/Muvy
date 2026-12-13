using Muvy.Core.Models;
using Muvy.Core.Playback;
using Xunit;

namespace Muvy.Tests;

public class QueuePlannerTests
{
    private static List<Song> Songs(int count = 5) =>
        Enumerable.Range(1, count).Select(i => new Song { Id = i, Title = "Song " + i, Artist = "Artist" }).ToList();

    [Fact]
    public void Load_WithStartSong_PutsOtherSongsInQueue()
    {
        var songs = Songs();
        var planner = new QueuePlanner(seed: 1);
        planner.Load(songs, songs[2]);
        Assert.Equal(3, planner.Current!.Id);
        Assert.Equal(4, planner.Upcoming.Count);
        Assert.DoesNotContain(planner.Upcoming, s => s.Id == 3);
    }

    [Fact]
    public void Next_ReturnsQueueOrderAndTracksHistory()
    {
        var songs = Songs();
        var planner = new QueuePlanner(seed: 1);
        planner.Load(new[] { songs[0], songs[1] }, songs[0]);
        var next = planner.Next(false);
        Assert.Equal(2, next!.Id);
        Assert.Equal(2, planner.Current!.Id);
        var previous = planner.Previous();
        Assert.Equal(1, previous!.Id);
        Assert.Equal(2, planner.Upcoming[0].Id);
    }

    [Fact]
    public void RepeatAll_RefillsQueue()
    {
        var songs = Songs(3);
        var planner = new QueuePlanner(seed: 2);
        planner.Load(songs, songs[0]);
        planner.SetRepeat(RepeatMode.All);
        Assert.Equal(2, planner.Next(false)!.Id);
        Assert.Equal(3, planner.Next(false)!.Id);
        Assert.NotNull(planner.Next(false));
    }

    [Fact]
    public void RepeatOne_OnlyAffectsAutomaticAdvance()
    {
        var songs = Songs(3);
        var planner = new QueuePlanner(seed: 3);
        planner.Load(songs, songs[0]);
        planner.SetRepeat(RepeatMode.One);
        Assert.Equal(1, planner.Next(true)!.Id);
        Assert.Equal(2, planner.Next(false)!.Id);
    }

    [Fact]
    public void Shuffle_KeepsEverySong()
    {
        var songs = Songs(30);
        var planner = new QueuePlanner(seed: 4);
        planner.Load(songs, songs[0]);
        planner.SetShuffle(true);
        var expected = songs.Skip(1).Select(s => s.Id).OrderBy(x => x).ToList();
        var actual = planner.Upcoming.Select(s => s.Id).OrderBy(x => x).ToList();
        Assert.Equal(expected, actual);
        Assert.NotEqual(expected, planner.Upcoming.Select(s => s.Id).ToList());
    }

    [Fact]
    public void QueueEditing_AddRemoveMoveAndClear()
    {
        var songs = Songs(4);
        var planner = new QueuePlanner(seed: 5);
        planner.Load(songs, songs[0]);
        planner.ClearUpcoming();
        planner.AddNext(songs[2]);
        planner.AddToQueue(songs[3]);
        Assert.Equal(3, planner.Upcoming[0].Id);
        Assert.True(planner.MoveUpcoming(0, 1));
        Assert.Equal(4, planner.Upcoming[0].Id);
        Assert.True(planner.RemoveUpcomingAt(0));
        Assert.Single(planner.Upcoming);
        planner.ClearUpcoming();
        Assert.Empty(planner.Upcoming);
    }

    [Fact]
    public void RepeatOff_StopsAtEnd()
    {
        var songs = Songs(2);
        var planner = new QueuePlanner(seed: 6);
        planner.Load(songs, songs[0]);
        Assert.Equal(2, planner.Next(false)!.Id);
        Assert.Null(planner.Next(false));
    }
}
