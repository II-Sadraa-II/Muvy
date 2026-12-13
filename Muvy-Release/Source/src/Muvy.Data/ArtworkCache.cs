using System.IO;
using System.Security.Cryptography;
using Muvy.Core.Models;

namespace Muvy.Data;

/// <summary>Content-addressed artwork cache on disk. Only artwork is copied, never audio.</summary>
public sealed class ArtworkCache
{
    private readonly MuvyDatabase _db;
    private static readonly string[] KnownExtensions = { ".jpg", ".jpeg", ".png", ".webp", ".bmp", ".gif" };

    public ArtworkCache(MuvyDatabase db) => _db = db;

    public string DirectoryPath => _db.ArtworkDirectory;

    /// <summary>Stores artwork bytes and returns the cache key (hash + extension).</summary>
    public string? Store(byte[]? bytes, string? mimeType)
    {
        if (bytes is null || bytes.Length < 64) return null;
        var hash = Convert.ToHexString(SHA1.HashData(bytes)).ToLowerInvariant();
        var extension = ExtensionFromMime(mimeType);
        var path = Path.Combine(_db.ArtworkDirectory, hash + extension);
        if (!File.Exists(path))
        {
            try { File.WriteAllBytes(path, bytes); }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }
        return hash + extension;
    }

    public string? FindExistingKey(byte[] bytes, string? mimeType)
    {
        var hash = Convert.ToHexString(SHA1.HashData(bytes)).ToLowerInvariant();
        var extension = ExtensionFromMime(mimeType);
        return File.Exists(Path.Combine(_db.ArtworkDirectory, hash + extension)) ? hash + extension : null;
    }

    public string? ResolvePath(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        var safe = Path.GetFileName(key);
        var path = Path.Combine(_db.ArtworkDirectory, safe);
        return File.Exists(path) ? path : null;
    }

    public string? GetPathForSong(Song song) => ResolvePath(song.ArtworkKey);

    public (long Bytes, int Files) GetStats()
    {
        try
        {
            var files = Directory.GetFiles(_db.ArtworkDirectory);
            return (files.Sum(f => new FileInfo(f).Length), files.Length);
        }
        catch { return (0, 0); }
    }

    public void Clear()
    {
        try
        {
            foreach (var file in Directory.GetFiles(_db.ArtworkDirectory))
                File.Delete(file);
        }
        catch (IOException) { }
    }

    public void TrimToLimit(int megabytes)
    {
        try
        {
            var files = Directory.GetFiles(_db.ArtworkDirectory).Select(f => new FileInfo(f)).OrderByDescending(f => f.LastWriteTimeUtc).ToList();
            long total = files.Sum(f => f.Length);
            long limit = (long)megabytes * 1024 * 1024;
            foreach (var file in files.AsEnumerable().Reverse())
            {
                if (total <= limit) break;
                total -= file.Length;
                try { file.Delete(); } catch { }
            }
        }
        catch { }
    }

    public string? ImportPlaylistArtwork(string sourcePath)
    {
        try
        {
            var extension = Path.GetExtension(sourcePath).ToLowerInvariant();
            if (!KnownExtensions.Contains(extension)) extension = ".jpg";
            var name = $"pl_{Guid.NewGuid():N}{extension}";
            var target = Path.Combine(_db.PlaylistArtworkDirectory, name);
            File.Copy(sourcePath, target, true);
            return target;
        }
        catch { return null; }
    }

    public void DeletePlaylistArtwork(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            if (Path.GetFullPath(path).StartsWith(Path.GetFullPath(_db.PlaylistArtworkDirectory), StringComparison.OrdinalIgnoreCase))
                File.Delete(path);
        }
        catch { }
    }

    private static string ExtensionFromMime(string? mime) => mime?.ToLowerInvariant() switch
    {
        "image/png" => ".png",
        "image/webp" => ".webp",
        "image/bmp" => ".bmp",
        "image/gif" => ".gif",
        _ => ".jpg"
    };
}
