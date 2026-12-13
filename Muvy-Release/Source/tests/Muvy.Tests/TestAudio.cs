using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NAudio.Wave;
using TagLib;

namespace Muvy.Tests;

/// <summary>Creates real audio files with metadata and artwork for integration tests.</summary>
public static class TestAudio
{
    public static string CreateDirectory()
    {
        var dir = Path.Combine(Path.GetTempPath(), "muvy-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static string CreateWave(string directory, string name = "tone.wav", double seconds = 2.5)
    {
        var path = Path.Combine(directory, name);
        var format = new WaveFormat(44100, 16, 2);
        using var writer = new WaveFileWriter(path, format);
        int frames = (int)(format.SampleRate * seconds);
        for (int i = 0; i < frames; i++)
        {
            double t = i / (double)format.SampleRate;
            short sample = (short)(Math.Sin(2 * Math.PI * 440 * t) * 12000);
            writer.WriteSample(sample / 32768f);
            writer.WriteSample(sample / 32768f);
        }
        return path;
    }

    public static string CreateMp3(string directory, string? tagTitle = "Test Song", string artist = "Muvy Tester",
        string album = "Signal Garden", bool withArtwork = true, double seconds = 2.5)
    {
        var wav = CreateWave(directory, Guid.NewGuid().ToString("N") + ".wav", seconds);
        var mp3 = Path.Combine(directory, "song-" + Guid.NewGuid().ToString("N")[..6] + ".mp3");
        try
        {
            using var reader = new WaveFileReader(wav);
            MediaFoundationEncoder.EncodeToMp3(reader, mp3, 192000);
        }
        finally
        {
            try { System.IO.File.Delete(wav); } catch { }
        }
        using (var file = TagLib.File.Create(mp3))
        {
            file.Tag.Title = tagTitle;
            file.Tag.Performers = new[] { artist };
            file.Tag.AlbumArtists = new[] { artist };
            file.Tag.Album = album;
            file.Tag.Genres = new[] { "Test" };
            file.Tag.Year = 2026;
            file.Tag.Track = 1;
            if (withArtwork)
            {
                var png = CreatePngBytes();
                file.Tag.Pictures = new IPicture[] { new Picture(new ByteVector(png)) { MimeType = "image/png", Type = PictureType.FrontCover } };
            }
            file.Save();
        }
        return mp3;
    }

    public static string CreateFlac(string directory)
    {
        var wav = CreateWave(directory, Guid.NewGuid().ToString("N") + ".wav");
        var flac = Path.Combine(directory, "song-" + Guid.NewGuid().ToString("N")[..6] + ".flac");
        using (var reader = new WaveFileReader(wav))
            MediaFoundationEncoder.EncodeToFlac(reader, flac);
        System.IO.File.Delete(wav);
        using var file = TagLib.File.Create(flac);
        file.Tag.Title = "Flac Tone";
        file.Tag.Performers = new[] { "Muvy Tester" };
        file.Tag.Album = "Lossless";
        file.Save();
        return flac;
    }

    public static string CreateM4a(string directory)
    {
        var wav = CreateWave(directory, Guid.NewGuid().ToString("N") + ".wav");
        var m4a = Path.Combine(directory, "song-" + Guid.NewGuid().ToString("N")[..6] + ".m4a");
        using (var reader = new WaveFileReader(wav))
            MediaFoundationEncoder.EncodeToAac(reader, m4a, 160000);
        System.IO.File.Delete(wav);
        return m4a;
    }

    public static string CreateWma(string directory)
    {
        var wav = CreateWave(directory, Guid.NewGuid().ToString("N") + ".wav");
        var wma = Path.Combine(directory, "song-" + Guid.NewGuid().ToString("N")[..6] + ".wma");
        using (var reader = new WaveFileReader(wav))
            MediaFoundationEncoder.EncodeToWma(reader, wma, 160000);
        System.IO.File.Delete(wav);
        return wma;
    }

    public static byte[] CreatePngBytes()
    {
        const int size = 64;
        var pixels = new byte[size * size * 4];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int i = (y * size + x) * 4;
                pixels[i] = (byte)(60 + x * 3);
                pixels[i + 1] = (byte)(20 + y * 2);
                pixels[i + 2] = (byte)(150 + (x + y));
                pixels[i + 3] = 255;
            }
        }
        var bitmap = BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, pixels, size * 4);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
