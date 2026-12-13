using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Muvy.Library;
using Xunit;

namespace Muvy.Tests;

public class DownloadTests : IDisposable
{
    private readonly string _dir;

    public DownloadTests() => _dir = TestAudio.CreateDirectory();

    [Fact]
    public async Task Download_SavesSupportedFileAndReportsProgress()
    {
        var wav = TestAudio.CreateWave(_dir);
        var destination = Path.Combine(_dir, "downloads");
        var body = await File.ReadAllBytesAsync(wav);
        await using var server = new MiniHttpServer(body, "audio/wav");
        using var service = new DownloadService();
        var reports = new List<DownloadProgress>();
        var result = await service.DownloadAsync(server.UrlFor("/tone.wav"), destination, new SyncProgress(reports));

        Assert.Equal("tone.wav", result.FileName);
        Assert.True(File.Exists(result.FilePath));
        Assert.Equal(body.Length, new FileInfo(result.FilePath).Length);
        Assert.Equal(body.Length, result.Bytes);
        Assert.NotEmpty(reports);
        Assert.Equal(1, reports[^1].Fraction);
    }

    [Fact]
    public async Task Download_UsesContentTypeWhenUrlHasNoExtension()
    {
        var bytes = new byte[2048];
        new Random(1).NextBytes(bytes);
        await using var server = new MiniHttpServer(bytes, "audio/mpeg");
        using var service = new DownloadService();
        var result = await service.DownloadAsync(server.UrlFor("/stream?id=42"), _dir);
        Assert.Equal(".mp3", Path.GetExtension(result.FilePath));
        Assert.True(File.Exists(result.FilePath));
    }

    [Fact]
    public async Task Download_RejectsHtmlPage()
    {
        var html = Encoding.UTF8.GetBytes("<html><body>not music</body></html>");
        await using var server = new MiniHttpServer(html, "text/html");
        using var service = new DownloadService();
        var ex = await Assert.ThrowsAsync<DownloadException>(() => service.DownloadAsync(server.UrlFor("/listen"), _dir));
        Assert.Contains("web page", ex.Message);
        Assert.Empty(Directory.GetFiles(_dir));
    }

    [Fact]
    public async Task Download_RejectsUnsupportedFile()
    {
        await using var server = new MiniHttpServer(new byte[512], "application/zip");
        using var service = new DownloadService();
        await Assert.ThrowsAsync<DownloadException>(() => service.DownloadAsync(server.UrlFor("/archive.zip"), _dir));
    }

    [Fact]
    public async Task Download_DoesNotOverwriteExistingFile()
    {
        var body = await File.ReadAllBytesAsync(TestAudio.CreateWave(_dir));
        await using var server = new MiniHttpServer(body, "audio/wav");
        using var service = new DownloadService();
        var first = await service.DownloadAsync(server.UrlFor("/song.wav"), _dir);
        var second = await service.DownloadAsync(server.UrlFor("/song.wav"), _dir);
        Assert.Equal("song.wav", first.FileName);
        Assert.Equal("song (1).wav", second.FileName);
        Assert.NotEqual(first.FilePath, second.FilePath);
    }

    [Fact]
    public async Task Download_BadUrlThrows()
    {
        using var service = new DownloadService();
        await Assert.ThrowsAsync<DownloadException>(() => service.DownloadAsync("not a link", _dir));
    }

    [Fact]
    public async Task Download_CancelledTokenLeavesNoFile()
    {
        await using var server = new MiniHttpServer(new byte[4096], "audio/wav");
        using var service = new DownloadService();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.DownloadAsync(server.UrlFor("/cancelled.wav"), _dir, null, cts.Token));
        Assert.Empty(Directory.GetFiles(_dir));
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    private sealed class SyncProgress : IProgress<DownloadProgress>
    {
        private readonly List<DownloadProgress> _items;
        public SyncProgress(List<DownloadProgress> items) => _items = items;
        public void Report(DownloadProgress value) => _items.Add(value);
    }

    /// <summary>A tiny HTTP server built on TcpListener so tests need no URL ACL or network access.</summary>
    private sealed class MiniHttpServer : IAsyncDisposable
    {
        private readonly TcpListener _listener;
        private readonly byte[] _body;
        private readonly string _contentType;
        private readonly CancellationTokenSource _cts = new();
        private readonly Task _loop;

        public MiniHttpServer(byte[] body, string contentType)
        {
            _body = body;
            _contentType = contentType;
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            _loop = Task.Run(AcceptLoop);
        }

        public string UrlFor(string path) => $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}{path}";

        private async Task AcceptLoop()
        {
            while (!_cts.IsCancellationRequested)
            {
                TcpClient client;
                try { client = await _listener.AcceptTcpClientAsync(_cts.Token); }
                catch { break; }
                _ = Task.Run(async () =>
                {
                    using (client)
                    {
                        var stream = client.GetStream();
                        using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
                        string? line;
                        while (!string.IsNullOrEmpty(line = await reader.ReadLineAsync())) { }
                        var header = $"HTTP/1.1 200 OK\r\nContent-Type: {_contentType}\r\nContent-Length: {_body.Length}\r\nConnection: close\r\n\r\n";
                        var headerBytes = Encoding.ASCII.GetBytes(header);
                        await stream.WriteAsync(headerBytes);
                        await stream.WriteAsync(_body);
                        await stream.FlushAsync();
                    }
                });
            }
        }

        public async ValueTask DisposeAsync()
        {
            _cts.Cancel();
            _listener.Stop();
            try { await _loop; } catch { }
            _cts.Dispose();
        }
    }
}
