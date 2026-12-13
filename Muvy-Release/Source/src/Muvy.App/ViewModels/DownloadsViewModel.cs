using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Muvy.App.Services;
using Muvy.Core.Models;
using Muvy.Library;

namespace Muvy.App.ViewModels;

public sealed record DownloadHistoryItem(string Title, string Detail);

/// <summary>Direct-URL downloader: fetches one audio file, then imports it into the library.</summary>
public sealed class DownloadsViewModel : PageViewModel
{
    private readonly AsyncRelayCommand _downloadCommand;
    private readonly RelayCommand _cancelCommand;
    private readonly RelayCommand _playLastCommand;
    private CancellationTokenSource? _cts;
    private string _url = "";
    private string _folder;
    private string _status = "Ready to download";
    private string _detail = "Paste a direct link to an audio file. Muvy saves it and adds it to your library.";
    private double _progressPercent;
    private bool _isDownloading;
    private bool _hasError;
    private string _progressText = "";
    private Song? _lastSong;

    public DownloadsViewModel(MainViewModel host) : base(host)
    {
        _folder = ResolveFolder(host.Settings.DownloadFolder);
        _downloadCommand = new AsyncRelayCommand(DownloadAsync, () => !IsDownloading);
        _cancelCommand = new RelayCommand(Cancel, () => IsDownloading);
        ChooseFolderCommand = new RelayCommand(ChooseFolder);
        OpenFolderCommand = new RelayCommand(OpenFolder);
        _playLastCommand = new RelayCommand(PlayLast, () => _lastSong is not null);
    }

    public override string SectionKey => "downloads";
    public override string Title => "Downloads";

    public ICommand DownloadCommand => _downloadCommand;
    public ICommand CancelCommand => _cancelCommand;
    public ICommand ChooseFolderCommand { get; }
    public ICommand OpenFolderCommand { get; }
    public ICommand PlayLastCommand => _playLastCommand;

    public ObservableCollection<DownloadHistoryItem> RecentDownloads { get; } = new();
    public bool HasRecent => RecentDownloads.Count > 0;

    public string Url
    {
        get => _url;
        set => SetProperty(ref _url, value);
    }

    public string Folder
    {
        get => _folder;
        private set
        {
            if (!SetProperty(ref _folder, value)) return;
            OnPropertyChanged(nameof(FolderDisplay));
        }
    }

    public string FolderDisplay => Folder;

    public string Status
    {
        get => _status;
        private set => SetProperty(ref _status, value);
    }

    public string Detail
    {
        get => _detail;
        private set => SetProperty(ref _detail, value);
    }

    public string ProgressText
    {
        get => _progressText;
        private set => SetProperty(ref _progressText, value);
    }

    public double ProgressPercent
    {
        get => _progressPercent;
        private set => SetProperty(ref _progressPercent, value);
    }

    public bool IsProgressIndeterminate { get; private set; }

    public bool IsDownloading
    {
        get => _isDownloading;
        private set
        {
            if (!SetProperty(ref _isDownloading, value)) return;
            _downloadCommand.NotifyCanExecuteChanged();
            _cancelCommand.NotifyCanExecuteChanged();
            OnPropertyChanged(nameof(IsIdle));
        }
    }

    public bool IsIdle => !IsDownloading;

    public bool HasError
    {
        get => _hasError;
        private set => SetProperty(ref _hasError, value);
    }

    public string LastSongTitle => _lastSong?.DisplayTitle ?? "";

    private async Task DownloadAsync()
    {
        if (IsDownloading) return;
        HasError = false;
        Url = Url.Trim();

        if (!Uri.TryCreate(Url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            Status = "Enter a link";
            Detail = "Use a direct http or https link to an audio file.";
            HasError = true;
            return;
        }

        _lastSong = null;
        OnPropertyChanged(nameof(LastSongTitle));
        _playLastCommand.NotifyCanExecuteChanged();
        IsProgressIndeterminate = true;
        OnPropertyChanged(nameof(IsProgressIndeterminate));
        ProgressPercent = 0;
        ProgressText = "Connecting…";
        Status = "Downloading";
        Detail = "Starting the download. Muvy saves it to the folder below.";
        IsDownloading = true;
        _cts = new CancellationTokenSource();

        try
        {
            var progress = new Progress<DownloadProgress>(p =>
            {
                if (p.TotalBytes is > 0)
                {
                    IsProgressIndeterminate = false;
                    OnPropertyChanged(nameof(IsProgressIndeterminate));
                    ProgressPercent = p.Fraction * 100;
                    ProgressText = $"{Format.FileSize(p.BytesReceived)} of {Format.FileSize(p.TotalBytes.Value)} · {Format.FileSize((long)p.BytesPerSecond)}/s";
                }
                else
                {
                    ProgressText = $"{Format.FileSize(p.BytesReceived)} · {Format.FileSize((long)p.BytesPerSecond)}/s";
                }
            });

            var result = await Host.Downloads.DownloadAsync(Url, Folder, progress, _cts.Token);
            ProgressPercent = 100;
            IsProgressIndeterminate = false;
            OnPropertyChanged(nameof(IsProgressIndeterminate));
            ProgressText = Format.FileSize(result.Bytes);

            Host.Settings.DownloadFolder = Folder;
            Host.SettingsStore.SaveSettings(Host.Settings);

            Status = "Adding to your library";
            Detail = result.FileName;
            var scan = await Host.Library.ImportPathsAsync(new[] { result.FilePath });
            _lastSong = Host.Library.Songs.FirstOrDefault(s =>
                string.Equals(s.Path, result.FilePath, StringComparison.OrdinalIgnoreCase));
            OnPropertyChanged(nameof(LastSongTitle));
            _playLastCommand.NotifyCanExecuteChanged();

            if (scan.Errors > 0 || _lastSong is null)
            {
                Status = "Downloaded, but Muvy could not read it";
                Detail = $"{result.FileName} is saved in {Folder}, but it is not a valid audio file.";
                HasError = true;
            }
            else
            {
                Status = "Added to your library";
                Detail = $"{result.FileName} · {Format.FileSize(result.Bytes)}";
                HasError = false;
                if (Host.Settings.ShowNotifications)
                    Host.Tray.Notify("Download complete", result.FileName);
            }

            RecentDownloads.Insert(0, new DownloadHistoryItem(result.FileName, $"{Format.FileSize(result.Bytes)} · {Folder}"));
            OnPropertyChanged(nameof(HasRecent));
            Url = "";
        }
        catch (OperationCanceledException)
        {
            Status = "Download cancelled";
            Detail = "No file was added to your library.";
            ProgressPercent = 0;
            ProgressText = "";
        }
        catch (DownloadException ex)
        {
            Status = "Download failed";
            Detail = ex.Message;
            HasError = true;
            ProgressPercent = 0;
            ProgressText = "";
        }
        catch (Exception ex)
        {
            Status = "Download failed";
            Detail = "Muvy could not finish the download: " + ex.Message;
            HasError = true;
            ProgressPercent = 0;
            ProgressText = "";
        }
        finally
        {
            IsDownloading = false;
            _cts?.Dispose();
            _cts = null;
            IsProgressIndeterminate = false;
            OnPropertyChanged(nameof(IsProgressIndeterminate));
        }
    }

    private void Cancel()
    {
        if (!IsDownloading) return;
        Status = "Cancelling…";
        try { _cts?.Cancel(); } catch { }
    }

    private void ChooseFolder()
    {
        var picked = Host.Dialogs.PickFolder();
        if (string.IsNullOrWhiteSpace(picked)) return;
        Folder = picked;
        Host.Settings.DownloadFolder = picked;
        Host.SettingsStore.SaveSettings(Host.Settings);
        Detail = "Downloads will be saved to this folder.";
    }

    private void OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Folder}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Host.Dialogs.Message("Could not open folder", ex.Message);
        }
    }

    private void PlayLast()
    {
        if (_lastSong is null) return;
        Host.PlaySongs(new[] { _lastSong }, _lastSong);
    }

    private static string ResolveFolder(string? configured)
    {
        if (!string.IsNullOrWhiteSpace(configured)) return configured;
        var music = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
        if (string.IsNullOrWhiteSpace(music))
            music = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Music");
        return Path.Combine(music, "Muvy Downloads");
    }
}
