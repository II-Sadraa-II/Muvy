using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Muvy.Core.Models;
using Muvy.Data;

namespace Muvy.App.Services;

/// <summary>Loads cached album artwork and derives theme colours from it.</summary>
public sealed class ArtworkService
{
    private readonly ArtworkCache _cache;
    private readonly Dictionary<string, BitmapImage?> _images = new();
    private readonly Dictionary<string, Color?> _colors = new();

    public ArtworkService(ArtworkCache cache) => _cache = cache;

    public string? ResolvePath(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        if (key.StartsWith("pl:", StringComparison.OrdinalIgnoreCase))
        {
            var raw = key[3..];
            return File.Exists(raw) ? raw : null;
        }
        return _cache.ResolvePath(key);
    }

    public ImageSource? Get(string? key, int decodeWidth = 320)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        var cacheKey = key + "@" + decodeWidth;
        if (_images.TryGetValue(cacheKey, out var cached)) return cached;
        var path = ResolvePath(key);
        if (path is null)
        {
            _images[cacheKey] = null;
            return null;
        }
        try
        {
            var image = new BitmapImage();
            using (var stream = File.OpenRead(path))
            {
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.DecodePixelWidth = decodeWidth;
                image.StreamSource = stream;
                image.EndInit();
            }
            image.Freeze();
            _images[cacheKey] = image;
            return image;
        }
        catch
        {
            _images[cacheKey] = null;
            return null;
        }
    }

    public ImageSource? GetForSong(Song? song, int width = 320) => Get(song?.ArtworkKey, width);

    public Color GetDominantColor(string? artworkKey, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(artworkKey)) return fallback;
        if (_colors.TryGetValue(artworkKey, out var cached)) return cached ?? fallback;
        var path = ResolvePath(artworkKey);
        if (path is null) { _colors[artworkKey] = null; return fallback; }
        try
        {
            var image = new BitmapImage();
            using (var stream = File.OpenRead(path))
            {
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.DecodePixelWidth = 32;
                image.StreamSource = stream;
                image.EndInit();
            }
            image.Freeze();
            var converted = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
            int stride = converted.PixelWidth * 4;
            var pixels = new byte[stride * converted.PixelHeight];
            converted.CopyPixels(pixels, stride, 0);

            double r = 0, g = 0, b = 0, weight = 0;
            for (int i = 0; i + 3 < pixels.Length; i += 4)
            {
                byte pb = pixels[i], pg = pixels[i + 1], pr = pixels[i + 2], pa = pixels[i + 3];
                if (pa < 40) continue;
                double max = Math.Max(pr, Math.Max(pg, pb));
                double min = Math.Min(pr, Math.Min(pg, pb));
                double saturation = max <= 0 ? 0 : (max - min) / max;
                double w = 0.25 + saturation * saturation * 2.5 + max / 512.0;
                if (max < 12) continue;
                r += pr * w;
                g += pg * w;
                b += pb * w;
                weight += w;
            }
            if (weight <= 0) { _colors[artworkKey] = null; return fallback; }
            var color = Color.FromRgb((byte)Math.Clamp(r / weight, 0, 255), (byte)Math.Clamp(g / weight, 0, 255), (byte)Math.Clamp(b / weight, 0, 255));
            // Keep the derived colour rich but usable as a backdrop.
            var boosted = Boost(color);
            _colors[artworkKey] = boosted;
            return boosted;
        }
        catch
        {
            _colors[artworkKey] = null;
            return fallback;
        }
    }

    public static Color Boost(Color color)
    {
        double r = color.R / 255.0, g = color.G / 255.0, b = color.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b));
        if (max < 0.30)
        {
            double scale = 0.42 / Math.Max(0.01, max);
            r = Math.Min(1, r * scale);
            g = Math.Min(1, g * scale);
            b = Math.Min(1, b * scale);
        }
        return Color.FromRgb((byte)(r * 255), (byte)(g * 255), (byte)(b * 255));
    }

    public void Clear()
    {
        _images.Clear();
        _colors.Clear();
    }
}
