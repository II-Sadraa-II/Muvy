using System.IO;
using Muvy.Audio;
using Muvy.Core.Models;
using Muvy.Data;
using Muvy.Library;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using Xunit;

namespace Muvy.Tests;

public class MetadataAndAudioTests : IDisposable
{
    private readonly string _dir;
    private readonly MuvyDatabase _db;
    private readonly ArtworkCache _cache;
    private readonly MetadataReader _reader;

    public MetadataAndAudioTests()
    {
        _dir = TestAudio.CreateDirectory();
        _db = new MuvyDatabase(_dir);
        _db.Initialize();
        _cache = new ArtworkCache(_db);
        _reader = new MetadataReader(_cache);
    }

    [Fact]
    public void Mp3_ReadsTagsDurationAndEmbeddedArtwork()
    {
        var mp3 = TestAudio.CreateMp3(_dir);
        var song = _reader.Read(mp3);
        Assert.Equal("Test Song", song.Title);
        Assert.Equal("Muvy Tester", song.Artist);
        Assert.Equal("Signal Garden", song.Album);
        Assert.Equal("Test", song.Genre);
        Assert.Equal(2026, song.Year);
        Assert.InRange(song.DurationSeconds, 2.0, 4.0);
        Assert.True(song.Bitrate > 0);
        Assert.Equal(2, song.Channels);
        Assert.NotNull(song.ArtworkKey);
        var path = _cache.ResolvePath(song.ArtworkKey);
        Assert.NotNull(path);
        Assert.True(new FileInfo(path!).Length > 100);
    }

    [Fact]
    public void Mp3_WithoutArtwork_HasNoArtworkKey_WhenFolderArtworkIsOff()
    {
        var mp3 = TestAudio.CreateMp3(_dir, withArtwork: false);
        var song = _reader.Read(mp3, readEmbeddedArtwork: false, readFolderArtwork: false);
        Assert.Null(song.ArtworkKey);
    }

    [Fact]
    public void SidecarLyrics_AreLoaded()
    {
        var mp3 = TestAudio.CreateMp3(_dir, "With Lyrics");
        File.WriteAllText(Path.ChangeExtension(mp3, ".lrc"), "[00:01]First line\n[00:02]Second line");
        var song = _reader.Read(mp3);
        Assert.Contains("First line", song.Lyrics);
    }

    [Fact]
    public void FolderArtwork_IsPickedUp()
    {
        var mp3 = TestAudio.CreateMp3(_dir, withArtwork: false);
        File.WriteAllBytes(Path.Combine(_dir, "cover.jpg"), TestAudio.CreatePngBytes());
        var song = _reader.Read(mp3, readEmbeddedArtwork: false, readFolderArtwork: true);
        Assert.NotNull(song.ArtworkKey);
    }

    [Fact]
    public void MetadataReader_RejectsUnsupportedAndCorruptFiles()
    {
        var text = Path.Combine(_dir, "notes.txt");
        File.WriteAllText(text, "not music");
        Assert.Throws<MetadataReadException>(() => _reader.Read(text));

        var corrupt = Path.Combine(_dir, "broken.mp3");
        File.WriteAllBytes(corrupt, new byte[] { 1, 2, 3, 4, 5, 6, 7 });
        Assert.Throws<MetadataReadException>(() => _reader.Read(corrupt));
    }

    [Theory]
    [InlineData("mp3")]
    [InlineData("wav")]
    [InlineData("flac")]
    [InlineData("m4a")]
    [InlineData("wma")]
    public void SupportedFormats_DecodeToFloatStereo(string format)
    {
        var path = format switch
        {
            "mp3" => TestAudio.CreateMp3(_dir),
            "wav" => TestAudio.CreateWave(_dir),
            "flac" => TestAudio.CreateFlac(_dir),
            "m4a" => TestAudio.CreateM4a(_dir),
            "wma" => TestAudio.CreateWma(_dir),
            _ => throw new ArgumentOutOfRangeException(nameof(format))
        };
        using var track = new DecodedTrack(path);
        Assert.Equal(44100, track.SourceFormat.SampleRate);
        Assert.InRange(track.Duration.TotalSeconds, 1.5, 4);
        var buffer = new float[4410];
        int read = track.Read(buffer);
        Assert.True(read > 0);
        Assert.True(buffer.Any(s => Math.Abs(s) > 0.001f));
    }

    [Fact]
    public void OggVorbis_Decodes()
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Assets", "tone.ogg");
        Assert.True(File.Exists(source), "OGG test asset missing: " + source);
        using var track = new DecodedTrack(source);
        Assert.InRange(track.Duration.TotalSeconds, 1.5, 3.5);
        var buffer = new float[4410];
        Assert.True(track.Read(buffer) > 0);
        Assert.True(buffer.Any(s => Math.Abs(s) > 0.001f));
    }

    [Fact]
    public void DecodedTrack_RejectsCorruptAudio()
    {
        var corrupt = Path.Combine(_dir, "corrupt.wav");
        File.WriteAllBytes(corrupt, new byte[] { 0, 1, 2, 3 });
        Assert.ThrowsAny<Exception>(() => new DecodedTrack(corrupt).Dispose());
    }

    [Fact]
    public void Equalizer_ChangesActualSamples()
    {
        var tone = new SignalGenerator(44100, 2) { Frequency = 1000, Gain = 0.25, Type = SignalGeneratorType.Sin };
        var eq = new EqualizerProvider(tone) { Enabled = true };
        eq.SetGains(new double[] { 0, 0, 0, 0, 0, 12, 0, 0, 0, 0 });
        var buffer = new float[4410];
        eq.Read(buffer);
        double boosted = Math.Sqrt(buffer.Skip(2000).Select(s => s * s).Average());

        eq.SetGains(new double[10]);
        var flatBuffer = new float[4410];
        eq.Read(flatBuffer);
        double flat = Math.Sqrt(flatBuffer.Skip(2000).Select(s => s * s).Average());

        Assert.True(boosted > flat * 1.5, $"Expected boost, got {boosted} vs {flat}");
    }

    [Fact]
    public void Visualizer_ReportsEnergy()
    {
        var tone = new SignalGenerator(44100, 2) { Frequency = 800, Gain = 0.5, Type = SignalGeneratorType.Sin };
        var tap = new VisualizerTap(tone);
        var buffer = new float[2048];
        for (int i = 0; i < 8; i++) tap.Read(buffer);
        Assert.True(tap.Bands.Max() > 0.01f);
    }

    [Fact]
    public void SpeedProvider_ChangesRate()
    {
        var tone = new SignalGenerator(44100, 2) { Frequency = 440, Gain = 0.3 };
        var speed = new SpeedProvider(tone) { Speed = 1.5 };
        var buffer = new float[4410];
        Assert.True(speed.Read(buffer) > 0);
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
