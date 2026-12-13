using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;

namespace Muvy.Library;

public sealed record DownloadProgress(long BytesReceived, long? TotalBytes, double BytesPerSecond)
{
    public double Fraction => TotalBytes is > 0 ? Math.Clamp(BytesReceived / (double)TotalBytes.Value, 0, 1) : 0;
}

public sealed record DownloadResult(string FilePath, string FileName, long Bytes);

public sealed class DownloadException : Exception
{
    public DownloadException(string message) : base(message) { }
    public DownloadException(string message, Exception inner) : base(message, inner) { }
}

/// <summary>Downloads a direct audio URL to a folder. No scraping or service-specific logic.</summary>
public sealed class DownloadService : IDisposable
{
    public static readonly string[] SupportedExtensions = { ".mp3", ".wav", ".flac", ".aac", ".m4a", ".ogg", ".wma" };

    private readonly HttpClient _http;
    private readonly bool _ownsClient;

    public DownloadService(HttpClient? client = null)
    {
        _ownsClient = client is null;
        _http = client ?? new HttpClient();
        _http.Timeout = Timeout.InfiniteTimeSpan;
        if (_http.DefaultRequestHeaders.UserAgent.Count == 0)
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("Muvy/1.0 (local music player)");
    }

    public async Task<DownloadResult> DownloadAsync(
        string url,
        string folder,
        IProgress<DownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!Uri.TryCreate((url ?? "").Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new DownloadException("Enter a valid http or https link.");

        if (string.IsNullOrWhiteSpace(folder))
            throw new DownloadException("Choose a folder for the download.");

        try
        {
            Directory.CreateDirectory(folder);
        }
        catch (Exception ex)
        {
            throw new DownloadException("Muvy cannot write to that folder. Choose another folder.", ex);
        }

        using var response = await _http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
            throw new DownloadException($"The server returned {(int)response.StatusCode} {response.ReasonPhrase}.");

        var mediaType = response.Content.Headers.ContentType?.MediaType?.ToLowerInvariant() ?? "";
        if (mediaType is "text/html" or "application/xhtml+xml")
            throw new DownloadException("This link points to a web page, not an audio file. Use a direct audio link.");

        var extension = ResolveExtension(uri, mediaType);
        if (extension is null)
            throw new DownloadException("This link is not a supported audio file. Use a direct MP3, WAV, FLAC, AAC, M4A, OGG or WMA link.");

        var baseName = ResolveFileName(response.Content.Headers.ContentDisposition, uri);
        var targetPath = UniquePath(folder, baseName, extension);
        var fileName = Path.GetFileName(targetPath);
        var partialPath = targetPath + ".part";
        long total = response.Content.Headers.ContentLength ?? -1;
        long received = 0;
        var stopwatch = Stopwatch.StartNew();
        var lastReport = TimeSpan.Zero;

        try
        {
            await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            await using (var destination = new FileStream(partialPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    received += read;
                    if (progress is not null && (stopwatch.Elapsed - lastReport).TotalMilliseconds >= 120)
                    {
                        lastReport = stopwatch.Elapsed;
                        progress.Report(new DownloadProgress(received, total > 0 ? total : null,
                            received / Math.Max(0.2, stopwatch.Elapsed.TotalSeconds)));
                    }
                }
            }

            if (received == 0)
                throw new DownloadException("The download was empty. Check the link and try again.");

            File.Move(partialPath, targetPath, overwrite: false);
            progress?.Report(new DownloadProgress(received, total > 0 ? total : received,
                received / Math.Max(0.2, stopwatch.Elapsed.TotalSeconds)));
            return new DownloadResult(targetPath, fileName, received);
        }
        catch (OperationCanceledException)
        {
            TryDelete(partialPath);
            throw;
        }
        catch (DownloadException)
        {
            TryDelete(partialPath);
            throw;
        }
        catch (Exception ex)
        {
            TryDelete(partialPath);
            throw new DownloadException("The download failed. Check the link and your connection.", ex);
        }
    }

    private static string? ResolveExtension(Uri uri, string mediaType)
    {
        var fromUrl = Path.GetExtension(uri.AbsolutePath).ToLowerInvariant();
        if (SupportedExtensions.Contains(fromUrl)) return fromUrl;

        return mediaType switch
        {
            "audio/mpeg" or "audio/mp3" => ".mp3",
            "audio/wav" or "audio/wave" or "audio/x-wav" => ".wav",
            "audio/flac" or "audio/x-flac" => ".flac",
            "audio/aac" or "audio/aacp" => ".aac",
            "audio/mp4" or "audio/m4a" or "audio/x-m4a" => ".m4a",
            "audio/ogg" or "application/ogg" or "audio/vorbis" => ".ogg",
            "audio/x-ms-wma" or "audio/wma" => ".wma",
            _ => null
        };
    }

    private static string ResolveFileName(ContentDispositionHeaderValue? disposition, Uri uri)
    {
        var name = disposition?.FileNameStar ?? disposition?.FileName;
        if (!string.IsNullOrWhiteSpace(name))
        {
            name = name.Trim().Trim('"');
            name = Path.GetFileName(name);
            if (!string.IsNullOrWhiteSpace(name)) return name;
        }

        try
        {
            name = Uri.UnescapeDataString(Path.GetFileName(uri.AbsolutePath));
        }
        catch
        {
            name = "";
        }
        return string.IsNullOrWhiteSpace(name) ? "Muvy download" : name;
    }

    private static string UniquePath(string folder, string requestedName, string extension)
    {
        var stem = Path.GetFileNameWithoutExtension(requestedName);
        if (string.IsNullOrWhiteSpace(stem)) stem = "Muvy download";
        stem = Sanitize(stem);
        if (stem.Length > 120) stem = stem[..120].TrimEnd();

        var candidate = Path.Combine(folder, stem + extension);
        int counter = 1;
        while (File.Exists(candidate))
            candidate = Path.Combine(folder, $"{stem} ({counter++}){extension}");
        return candidate;
    }

    private static string Sanitize(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = name.Select(c => invalid.Contains(c) ? '_' : c).ToArray();
        var result = new string(chars).Trim().TrimEnd('.');
        return string.IsNullOrWhiteSpace(result) ? "Muvy download" : result;
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    public void Dispose()
    {
        if (_ownsClient) _http.Dispose();
    }
}
