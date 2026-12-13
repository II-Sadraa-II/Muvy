using System.Diagnostics;
using System.IO;
using Muvy.Audio;
using Muvy.Core.Models;
using Xunit;
using Xunit.Abstractions;

namespace Muvy.Tests;

[Collection("Playback")]
public class PlaybackEngineTests : IDisposable
{
    private readonly string _dir;
    private readonly ITestOutputHelper _output;

    public PlaybackEngineTests(ITestOutputHelper output)
    {
        _output = output;
        _dir = TestAudio.CreateDirectory();
    }

    [Fact]
    public void Engine_PlaysAndPausesRealAudio()
    {
        var devices = AudioDevices.List();
        _output.WriteLine($"Audio endpoints: {devices.Count} ({string.Join("; ", devices.Select(d => d.Name))})");
        if (devices.Count == 0)
            return; // No output device on this machine; decode tests still cover the pipeline.

        var mp3 = TestAudio.CreateMp3(_dir, "Playback Test", seconds: 6);
        var song = new Song
        {
            Id = 42,
            Path = mp3,
            Title = "Playback Test",
            Artist = "Muvy Tester",
            DurationSeconds = 6
        };

        using var engine = new AudioEngine { Volume = 0.05, Gapless = true };
        engine.Play(song);
        var stopwatch = Stopwatch.StartNew();
        while (stopwatch.ElapsedMilliseconds < 2500 && engine.PositionSeconds < 0.3)
            Thread.Sleep(100);

        Assert.Equal("Playback Test", engine.CurrentSong?.Title);
        Assert.True(engine.PositionSeconds > 0.2, $"Playback did not advance: {engine.PositionSeconds:0.00}s");
        Assert.True(engine.DurationSeconds > 1);
        Assert.True(engine.IsPlaying);

        engine.Seek(1.5);
        Thread.Sleep(150);
        Assert.True(engine.PositionSeconds >= 1.3);

        engine.Pause();
        Thread.Sleep(250);
        Assert.False(engine.IsPlaying);
        _output.WriteLine($"Advanced to {engine.PositionSeconds:0.00}s on {devices.FirstOrDefault(d => d.IsDefault)?.Name}");
    }

    [Fact]
    public void Engine_RejectsMissingFile()
    {
        using var engine = new AudioEngine();
        var song = new Song { Id = 1, Path = Path.Combine(_dir, "missing.mp3"), Title = "Missing" };
        Assert.Throws<PlaybackException>(() => engine.Play(song));
    }

    [Fact]
    public void Engine_CrossfadePreloadDoesNotThrow()
    {
        if (AudioDevices.List().Count == 0) return;
        var first = TestAudio.CreateMp3(_dir, "First", seconds: 4);
        var second = TestAudio.CreateMp3(_dir, "Second", seconds: 4);
        using var engine = new AudioEngine { Volume = 0.02, CrossfadeSeconds = 2, Gapless = true };
        engine.Play(new Song { Id = 1, Path = first, Title = "First", DurationSeconds = 4 });
        engine.SetNext(new Song { Id = 2, Path = second, Title = "Second", DurationSeconds = 4 });
        Thread.Sleep(300);
        Assert.True(engine.IsPlaying);
    }

    [Fact]
    public void AudioDevices_EnumerationDoesNotThrow()
    {
        var devices = AudioDevices.List();
        Assert.NotNull(devices);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }
}
