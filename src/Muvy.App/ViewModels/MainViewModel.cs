using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Muvy.App.Services;
using Muvy.Core.Models;
using Muvy.Core.Playback;
using Muvy.Infrastructure;
using Muvy.Library;

namespace Muvy.App.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly AppServices _s;
    private readonly Dispatcher _dispatcher;
    private readonly Stack<PageViewModel> _back = new();
    private readonly Stack<PageViewModel> _forward = new();
    private PageViewModel? _currentPage;
    private bool _sidebarCollapsed;
    private bool _queueOpen;
    private bool _nowPlayingOpen;
    private bool _showLyrics;
    private string _globalSearchText = "";
    private ImageSource? _currentArtwork;
    private Brush _nowPlayingBackground = Brushes.Black;
    private string _lyricsText = "";
    private bool _scanning;
    private string _scanStatus = "";
    private double _scanProgress;

    public MainViewModel(AppServices services)
    {
        _s = services;
        _dispatcher = Dispatcher.CurrentDispatcher;
        _sidebarCollapsed = services.Settings.SidebarCollapsed;

        NavigationItems = new ObservableCollection<NavItemViewModel>
        {
            new("home", "Home", "IconHome"),
            new("search", "Search", "IconSearch"),
            new("library", "Your Library", "IconLibrary"),
            new("albums", "Albums", "IconAlbum"),
            new("artists", "Artists", "IconArtist"),
            new("playlists", "Playlists", "IconPlaylist"),
            new("liked", "Liked Songs", "IconHeart"),
            new("history", "Listening History", "IconHistory")
        };
        SettingsNav = new NavItemViewModel("settings", "Settings", "IconSettings");
        SidebarPlaylists = new ObservableCollection<PlaylistTileViewModel>();

        NavigateCommand = new RelayCommand<string>(key => NavigateTo(key ?? "home"));
        BackCommand = new RelayCommand(GoBack, () => _back.Count > 0);
        ForwardCommand = new RelayCommand(GoForward, () => _forward.Count > 0);
        ToggleSidebarCommand = new RelayCommand(ToggleSidebar);
        ToggleQueueCommand = new RelayCommand(() => { IsQueueOpen = !IsQueueOpen; if (IsQueueOpen) IsNowPlayingOpen = false; });
        OpenNowPlayingCommand = new RelayCommand(() => { IsNowPlayingOpen = !IsNowPlayingOpen; if (IsNowPlayingOpen) IsQueueOpen = false; });
        CloseNowPlayingCommand = new RelayCommand(() => IsNowPlayingOpen = false);
        PlayPauseCommand = new RelayCommand(() => Player.TogglePlayPause());
        NextCommand = new RelayCommand(() => Player.Next());
        PreviousCommand = new RelayCommand(() => Player.Previous());
        ToggleShuffleCommand = new RelayCommand(() => Player.ToggleShuffle());
        CycleRepeatCommand = new RelayCommand(() => Player.CycleRepeat());
        ToggleLikeCommand = new RelayCommand(() => Player.ToggleLike());
        ToggleLyricsCommand = new RelayCommand(() => ShowLyrics = !ShowLyrics);
        EditLyricsCommand = new RelayCommand(EditLyrics);
        EqualizerCommand = new RelayCommand(OpenEqualizer);
        SleepTimerCommand = new RelayCommand(OpenSleepTimer);
        SearchCommand = new RelayCommand(Search);
        ImportFilesCommand = new AsyncRelayCommand(ImportFilesAsync);
        ImportFolderCommand = new AsyncRelayCommand(ImportFolderAsync);
        RescanCommand = new AsyncRelayCommand(RescanAsync);
        CreatePlaylistCommand = new AsyncRelayCommand(CreatePlaylistAsync);
        ImportM3uCommand = new AsyncRelayCommand(ImportM3uAsync);
        OpenSettingsCommand = new RelayCommand(() => NavigateTo("settings"));
        VolumeUpCommand = new RelayCommand(() => ChangeVolume(5));
        VolumeDownCommand = new RelayCommand(() => ChangeVolume(-5));
        ToggleMuteCommand = new RelayCommand(() => Player.IsMuted = !Player.IsMuted);
        SeekCommand = new RelayCommand<double>(seconds => Player.Seek(seconds));
        RefreshLibraryCommand = new AsyncRelayCommand(async () => { await Library.RefreshAsync(); });

        Player.TrackChanged += (_, _) => OnTrackChanged();
        Player.StateChanged += (_, _) => UpdateShellState();
        Player.PlaybackError += (_, message) => Dialogs.Message("Playback problem", message);
        Player.SleepTimerFinished += (_, _) => Tray.Notify("Sleep timer", "Playback paused. Sleep well.");
        Player.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PlaybackService.IsLiked)) OnPropertyChanged(nameof(IsCurrentLiked));
            if (e.PropertyName == nameof(PlaybackService.CurrentSong)) OnPropertyChanged(nameof(IsCurrentLiked));
        };

        Library.LibraryChanged += (_, _) => _dispatcher.BeginInvoke(OnLibraryChanged);
        _s.Theme.ThemeChanged += _ => RefreshThemeDependent();

        Tray.ShowRequested += () => Application.Current.MainWindow?.ShowFromTray();
        Tray.PlayPauseRequested += () => _dispatcher.BeginInvoke(() => Player.TogglePlayPause());
        Tray.NextRequested += () => _dispatcher.BeginInvoke(() => Player.Next());
        Tray.PreviousRequested += () => _dispatcher.BeginInvoke(() => Player.Previous());
        Tray.ExitRequested += () => App.RequestExit();
        Hotkeys.Pressed += action => _dispatcher.BeginInvoke(() => HandleHotkey(action));
        Media.CommandReceived += command => _dispatcher.BeginInvoke(() => HandleMediaCommand(command));

        RefreshSidebarPlaylists();
        Navigate(new HomeViewModel(this));
        UpdateNowPlayingMetadata();
        UpdateShellState();
    }

    public AppServices Services => _s;
    public LibraryService Library => _s.Library;
    public PlaylistService Playlists => _s.Playlists;
    public PlaybackService Player => _s.Player;
    public ArtworkService Artwork => _s.Artwork;
    public DialogService Dialogs => _s.Dialogs;
    public Muvy.Data.MuvyDatabase Database => _s.Database;
    public Muvy.Data.SettingsStore SettingsStore => _s.SettingsStore;
    public AppSettings Settings => _s.Settings;
    public ThemeService ThemeService => _s.Theme;
    public TrayIconService Tray => _s.Tray;
    public HotkeyService Hotkeys => _s.Hotkeys;
    public MediaSessionService Media => _s.Media;

    public ObservableCollection<NavItemViewModel> NavigationItems { get; }
    public NavItemViewModel SettingsNav { get; }
    public ObservableCollection<PlaylistTileViewModel> SidebarPlaylists { get; }
    public IReadOnlyList<string> ThemeNames => ThemeService.Themes;

    public ICommand NavigateCommand { get; }
    public ICommand BackCommand { get; }
    public ICommand ForwardCommand { get; }
    public ICommand ToggleSidebarCommand { get; }
    public ICommand ToggleQueueCommand { get; }
    public ICommand OpenNowPlayingCommand { get; }
    public ICommand CloseNowPlayingCommand { get; }
    public ICommand PlayPauseCommand { get; }
    public ICommand NextCommand { get; }
    public ICommand PreviousCommand { get; }
    public ICommand ToggleShuffleCommand { get; }
    public ICommand CycleRepeatCommand { get; }
    public ICommand ToggleLikeCommand { get; }
    public ICommand ToggleLyricsCommand { get; }
    public ICommand EditLyricsCommand { get; }
    public ICommand EqualizerCommand { get; }
    public ICommand SleepTimerCommand { get; }
    public ICommand SearchCommand { get; }
    public ICommand ImportFilesCommand { get; }
    public ICommand ImportFolderCommand { get; }
    public ICommand RescanCommand { get; }
    public ICommand CreatePlaylistCommand { get; }
    public ICommand ImportM3uCommand { get; }
    public ICommand OpenSettingsCommand { get; }
    public ICommand VolumeUpCommand { get; }
    public ICommand VolumeDownCommand { get; }
    public ICommand ToggleMuteCommand { get; }
    public ICommand SeekCommand { get; }
    public ICommand RefreshLibraryCommand { get; }

    public PageViewModel? CurrentPage
    {
        get => _currentPage;
        private set
        {
            if (SetProperty(ref _currentPage, value))
            {
                OnPropertyChanged(nameof(HasBack));
                OnPropertyChanged(nameof(HasForward));
            }
        }
    }

    public bool CanGoBack => _back.Count > 0;
    public bool CanGoForward => _forward.Count > 0;
    public bool HasBack => CanGoBack;
    public bool HasForward => CanGoForward;

    public bool IsSidebarCollapsed
    {
        get => _sidebarCollapsed;
        set
        {
            if (!SetProperty(ref _sidebarCollapsed, value)) return;
            Settings.SidebarCollapsed = value;
            OnPropertyChanged(nameof(SidebarWidth));
            SaveSettings();
        }
    }
    public double SidebarWidth => IsSidebarCollapsed ? 76 : 256;

    public bool IsQueueOpen
    {
        get => _queueOpen;
        set => SetProperty(ref _queueOpen, value);
    }

    public bool IsNowPlayingOpen
    {
        get => _nowPlayingOpen;
        set => SetProperty(ref _nowPlayingOpen, value);
    }

    public bool ShowLyrics
    {
        get => _showLyrics;
        set => SetProperty(ref _showLyrics, value);
    }

    public string GlobalSearchText
    {
        get => _globalSearchText;
        set => SetProperty(ref _globalSearchText, value);
    }

    public string SearchPlaceholder => "Search songs, albums, artists";

    public ImageSource? CurrentArtwork
    {
        get => _currentArtwork;
        private set => SetProperty(ref _currentArtwork, value);
    }

    public Brush NowPlayingBackground
    {
        get => _nowPlayingBackground;
        private set => SetProperty(ref _nowPlayingBackground, value);
    }

    public string LyricsText
    {
        get => _lyricsText;
        private set
        {
            if (SetProperty(ref _lyricsText, value)) OnPropertyChanged(nameof(HasLyrics));
        }
    }

    public bool HasLyrics => !string.IsNullOrWhiteSpace(LyricsText);
    public bool IsCurrentLiked => Player.IsLiked;

    public bool IsScanning
    {
        get => _scanning;
        private set => SetProperty(ref _scanning, value);
    }

    public string ScanStatus
    {
        get => _scanStatus;
        private set => SetProperty(ref _scanStatus, value);
    }

    public double ScanProgressValue
    {
        get => _scanProgress;
        private set => SetProperty(ref _scanProgress, value);
    }

    public string VersionText => "Muvy 1.0.0";

    private void OnTrackChanged()
    {
        UpdateNowPlayingMetadata();
        UpdateShellState();
        if (CurrentPage is HomeViewModel) CurrentPage.Refresh();
    }

    private void UpdateNowPlayingMetadata()
    {
        var song = Player.CurrentSong;
        CurrentArtwork = Artwork.Get(song?.ArtworkKey, 700);
        var fallback = Application.Current.TryFindResource("AccentColor") is Color c ? c : Color.FromRgb(124, 92, 252);
        var color = Artwork.GetDominantColor(song?.ArtworkKey, fallback);
        var dark = Color.FromRgb((byte)(color.R * 0.62), (byte)(color.G * 0.62), (byte)(color.B * 0.62));
        var deeper = Color.FromRgb((byte)(color.R * 0.18), (byte)(color.G * 0.18), (byte)(color.B * 0.2));
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1)
        };
        brush.GradientStops.Add(new GradientStop(dark, 0));
        brush.GradientStops.Add(new GradientStop(deeper, 1));
        brush.Freeze();
        NowPlayingBackground = brush;

        var song2 = Player.CurrentSong;
        string lyrics = "";
        if (song2 is not null)
        {
            lyrics = song2.Lyrics ?? "";
            if (string.IsNullOrWhiteSpace(lyrics))
            {
                try { lyrics = Library.Metadata.TrySidecarLyrics(song2.Path) ?? ""; } catch { }
            }
        }
        LyricsText = lyrics;
        OnPropertyChanged(nameof(IsCurrentLiked));
    }

    private void UpdateShellState()
    {
        var song = Player.CurrentSong;
        Tray.ShowTrack(song?.DisplayTitle, song?.DisplayArtist, Player.IsPlaying);
        Media.SetTrack(song, Artwork.ResolvePath(song?.ArtworkKey));
        Media.SetPlaybackState(Player.IsPlaying);
        if (Player.IsPlaying && Settings.ShowNotifications && Settings.NotifyOnTrackChange && song is not null)
            Tray.Notify(song.DisplayTitle, song.DisplayArtist);
    }

    private void RefreshThemeDependent()
    {
        _dispatcher.BeginInvoke(() =>
        {
            UpdateNowPlayingMetadata();
            RefreshSidebarPlaylists();
            OnPropertyChanged(nameof(ThemeNames));
        });
    }

    private void OnLibraryChanged()
    {
        if (IsScanning) return;
        RefreshSidebarPlaylists();
        Player.NotifyLibraryChanged();
        CurrentPage?.Refresh();
        UpdateNowPlayingMetadata();
    }

    public void RefreshSidebarPlaylists()
    {
        SidebarPlaylists.Clear();
        foreach (var playlist in Playlists.GetAll().Take(30))
            SidebarPlaylists.Add(new PlaylistTileViewModel(this, playlist));
    }

    public void RefreshPages()
    {
        RefreshSidebarPlaylists();
        CurrentPage?.Refresh();
    }

    private void SaveSettings()
    {
        try { SettingsStore.SaveSettings(Settings); } catch { }
    }

    // ---------- Navigation ----------

    public void NavigateTo(string key)
    {
        switch (key)
        {
            case "home": Navigate(new HomeViewModel(this)); break;
            case "search": Navigate(new SearchViewModel(this, GlobalSearchText)); break;
            case "library": Navigate(new SongsViewModel(this, "Your Library", "Every song in your local collection") { ShowFilters = true }); break;
            case "albums": Navigate(new AlbumsViewModel(this)); break;
            case "artists": Navigate(new ArtistsViewModel(this)); break;
            case "playlists": Navigate(new PlaylistsViewModel(this)); break;
            case "liked": Navigate(new SongsViewModel(this, "Liked Songs", "The songs you love, saved offline")
                { SourceProvider = () => Library.LikedSongs, EmptyText = "Songs you like will appear here." }); break;
            case "history": Navigate(new SongsViewModel(this, "Listening History", "Recently played tracks, newest first")
                { SourceProvider = () => Library.Songs.Where(s => s.LastPlayed.HasValue).OrderByDescending(s => s.LastPlayed), ShowClearHistory = true }); break;
            case "settings": Navigate(new SettingsViewModel(this)); break;
            default: Navigate(new HomeViewModel(this)); break;
        }
    }

    public void Navigate(PageViewModel page)
    {
        if (CurrentPage is not null) _back.Push(CurrentPage);
        _forward.Clear();
        SetPage(page);
    }

    private void SetPage(PageViewModel page)
    {
        // Navigating always collapses the expanded Now Playing overlay back
        // to the player bar, so the new page is fully visible.
        if (_nowPlayingOpen) IsNowPlayingOpen = false;
        CurrentPage = page;
        page.Refresh();
        UpdateNavSelection(page.SectionKey);
        if (page is SearchViewModel && !string.IsNullOrWhiteSpace(GlobalSearchText))
            page.Refresh();
        OnPropertyChanged(nameof(HasBack));
        OnPropertyChanged(nameof(HasForward));
        (BackCommand as RelayCommand)?.NotifyCanExecuteChanged();
        (ForwardCommand as RelayCommand)?.NotifyCanExecuteChanged();
    }

    public void GoBack()
    {
        if (_back.Count == 0) return;
        if (CurrentPage is not null) _forward.Push(CurrentPage);
        SetPage(_back.Pop());
    }

    public void GoForward()
    {
        if (_forward.Count == 0) return;
        if (CurrentPage is not null) _back.Push(CurrentPage);
        SetPage(_forward.Pop());
    }

    private void UpdateNavSelection(string section)
    {
        foreach (var item in NavigationItems) item.IsSelected = item.Key == section;
        SettingsNav.IsSelected = section == "settings";
    }

    public void OpenAlbum(AlbumGroup album) => Navigate(new AlbumDetailViewModel(this, album));

    public void OpenAlbumForSong(Song song)
    {
        var album = Library.Albums.FirstOrDefault(a => a.Songs.Any(s => s.Id == song.Id));
        if (album is not null) OpenAlbum(album);
    }

    public void OpenArtist(ArtistGroup artist) => Navigate(new ArtistDetailViewModel(this, artist));

    public void OpenArtistForSong(Song song)
    {
        var artist = Library.Artists.FirstOrDefault(a => a.Songs.Any(s => s.Id == song.Id));
        if (artist is not null) OpenArtist(artist);
    }

    public void OpenPlaylist(long playlistId) => Navigate(new PlaylistDetailViewModel(this, playlistId));

    public void OpenPlaylist(Playlist playlist) => OpenPlaylist(playlist.Id);

    public void Search()
    {
        var query = GlobalSearchText.Trim();
        Navigate(new SearchViewModel(this, query));
    }

    // ---------- Playback helpers ----------

    public void PlaySongs(IEnumerable<Song> songs, Song? start = null) => Player.PlaySongs(songs, start);

    public void PlayPlaylist(long playlistId)
    {
        var songs = Playlists.GetTracks(playlistId);
        if (songs.Count == 0) return;
        Player.PlaySongs(songs);
    }

    public void PlayNext(Song song) => Player.PlayNext(song);
    public void AddToQueue(Song song) => Player.AddToQueue(song);

    public void ToggleLike(Song song)
    {
        Player.ToggleLike(song);
        OnPropertyChanged(nameof(IsCurrentLiked));
    }

    public void ChangeVolume(double delta)
    {
        Player.VolumePercent = Math.Clamp(Player.VolumePercent + delta, 0, 100);
        if (Player.IsMuted && delta > 0) Player.IsMuted = false;
    }

    private void ToggleSidebar()
    {
        IsSidebarCollapsed = !IsSidebarCollapsed;
        OnPropertyChanged(nameof(SidebarWidth));
    }

    // ---------- Library actions ----------

    public async Task ImportFilesAsync()
    {
        var files = Dialogs.PickAudioFiles();
        if (files.Length == 0) return;
        await RunScanAsync(async progress => await Library.ImportPathsAsync(files, progress), "Import finished");
    }

    public async Task ImportFolderAsync()
    {
        var folder = Dialogs.PickFolder();
        if (string.IsNullOrWhiteSpace(folder)) return;
        await RunScanAsync(async progress => await Library.AddFolderAndScanAsync(folder, progress), "Folder added");
    }

    public async Task RescanAsync()
    {
        if (Library.MusicFolders.Count == 0)
        {
            Dialogs.Message("No music folders", "Add a music folder first. Muvy will scan it and remember it for next time.");
            return;
        }
        await RunScanAsync(async progress => await Library.ScanFoldersAsync(progress), "Library rescanned");
    }

    private async Task RunScanAsync(Func<IProgress<ScanProgress>, Task<ScanResult>> action, string finishedTitle)
    {
        if (Player is null) return;
        if (IsScanning) return;
        IsScanning = true;
        ScanStatus = "Preparing scan…";
        ScanProgressValue = 0;
        var progress = new Progress<ScanProgress>(p =>
        {
            ScanStatus = $"{p.Stage} · {p.Detail}";
            ScanProgressValue = p.Fraction * 100;
        });
        try
        {
            var result = await Task.Run(() => action(progress));
            IsScanning = false;
            ScanStatus = "";
            var extra = result is not null && result.ErrorMessages.Count > 0
                ? "\n\nSome files could not be read:\n" + string.Join("\n", result.ErrorMessages.Take(5))
                : "";
            Dialogs.Message(finishedTitle, result?.Summary + extra);
            RefreshSidebarPlaylists();
            CurrentPage?.Refresh();
        }
        catch (Exception ex)
        {
            IsScanning = false;
            Dialogs.Message("Scan failed", ex.Message);
        }
    }

    public async Task EditSongAsync(Song song)
    {
        var edited = Dialogs.EditSong(song);
        if (edited is null) return;
        try
        {
            await Library.SaveSongMetadataAsync(song, edited.Value.Song, edited.Value.WriteTags);
            CurrentPage?.Refresh();
        }
        catch (Exception ex)
        {
            Dialogs.Message("Could not save details", ex.Message);
        }
    }

    public async Task RemoveFromLibraryAsync(Song song)
    {
        if (!Dialogs.Confirm("Remove from library", $"Remove “{song.DisplayTitle}” from Muvy? The audio file on disk is not deleted.", "Remove", "Keep")) return;
        await Library.RemoveSongAsync(song);
        RefreshSidebarPlaylists();
        CurrentPage?.Refresh();
    }

    // ---------- Playlists ----------

    public async Task CreatePlaylistAsync()
    {
        var name = Dialogs.Prompt("New playlist", "Give your playlist a name.", "My playlist", "Playlist name", okText: "Create");
        if (name is null) return;
        var playlist = Playlists.Create(string.IsNullOrWhiteSpace(name) ? "New playlist" : name);
        RefreshSidebarPlaylists();
        OpenPlaylist(playlist.Id);
        await Task.CompletedTask;
    }

    public async Task AddSongToPlaylistAsync(Song song)
    {
        var choice = Dialogs.PickPlaylist(Playlists.GetAll());
        if (choice is null) return;
        Playlist? playlist = choice.Playlist;
        if (choice.CreateNew)
        {
            var name = Dialogs.Prompt("New playlist", "Name the playlist that will receive this song.", "My playlist", "Playlist name", okText: "Create");
            if (name is null) return;
            playlist = Playlists.Create(string.IsNullOrWhiteSpace(name) ? "My playlist" : name);
        }
        if (playlist is null) return;
        Playlists.AddSongs(playlist.Id, new[] { song });
        RefreshSidebarPlaylists();
        CurrentPage?.Refresh();
        Tray.Notify("Added to playlist", $"{song.DisplayTitle} → {playlist.Name}");
        await Task.CompletedTask;
    }

    public async Task AddSongsToPlaylistAsync(long playlistId)
    {
        var existing = Playlists.GetTracks(playlistId).Select(s => s.Id).ToHashSet();
        var candidates = Library.Songs.Where(s => !s.IsMissing && !existing.Contains(s.Id)).ToList();
        if (candidates.Count == 0)
        {
            Dialogs.Message("Nothing to add", "Every song in your library is already in this playlist.");
            return;
        }
        var picked = Dialogs.PickSongs(candidates, "Add songs to playlist");
        if (picked is null || picked.Count == 0) return;
        Playlists.AddSongs(playlistId, picked);
        RefreshSidebarPlaylists();
        CurrentPage?.Refresh();
        await Task.CompletedTask;
    }

    public async Task RemoveFromPlaylistAsync(long playlistId, Song song)
    {
        var tracks = Playlists.GetTracks(playlistId);
        int index = tracks.FindIndex(s => s.Id == song.Id);
        if (index < 0) return;
        Playlists.RemoveAt(playlistId, index);
        RefreshSidebarPlaylists();
        CurrentPage?.Refresh();
        await Task.CompletedTask;
    }

    public void MovePlaylistTrack(long playlistId, int from, int to)
    {
        Playlists.Move(playlistId, from, to);
        (CurrentPage as PlaylistDetailViewModel)?.Refresh();
    }

    public async Task RenamePlaylistAsync(Playlist playlist)
    {
        var name = Dialogs.Prompt("Rename playlist", "Enter a new name.", playlist.Name, "Playlist name");
        if (string.IsNullOrWhiteSpace(name)) return;
        Playlists.Rename(playlist.Id, name);
        RefreshSidebarPlaylists();
        (CurrentPage as PlaylistDetailViewModel)?.Refresh();
        await Task.CompletedTask;
    }

    public async Task DeletePlaylistAsync(Playlist playlist)
    {
        if (!Dialogs.Confirm("Delete playlist", $"Delete “{playlist.Name}”? Songs stay in your library.", "Delete", "Cancel", danger: true)) return;
        Playlists.Delete(playlist.Id);
        RefreshSidebarPlaylists();
        NavigateTo("playlists");
        await Task.CompletedTask;
    }

    public async Task DuplicatePlaylistAsync(Playlist playlist)
    {
        var copy = Playlists.Duplicate(playlist.Id);
        RefreshSidebarPlaylists();
        OpenPlaylist(copy.Id);
        await Task.CompletedTask;
    }

    public async Task ExportPlaylistAsync(Playlist playlist)
    {
        var path = Dialogs.SaveFile("M3U playlist|*.m3u", Sanitize(playlist.Name) + ".m3u");
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            Playlists.ExportM3U(playlist.Id, path);
            Dialogs.Message("Playlist exported", "Saved to:\n" + path);
        }
        catch (Exception ex)
        {
            Dialogs.Message("Export failed", ex.Message);
        }
        await Task.CompletedTask;
    }

    public async Task EditPlaylistArtworkAsync(Playlist playlist)
    {
        var image = Dialogs.PickImage();
        if (string.IsNullOrWhiteSpace(image)) return;
        try
        {
            Playlists.SetArtworkFromFile(playlist.Id, image);
            Artwork.Clear();
            RefreshSidebarPlaylists();
            (CurrentPage as PlaylistDetailViewModel)?.Refresh();
        }
        catch (Exception ex)
        {
            Dialogs.Message("Could not set artwork", ex.Message);
        }
        await Task.CompletedTask;
    }

    public async Task RemovePlaylistArtworkAsync(Playlist playlist)
    {
        Playlists.RemoveArtwork(playlist.Id);
        Artwork.Clear();
        RefreshSidebarPlaylists();
        (CurrentPage as PlaylistDetailViewModel)?.Refresh();
        await Task.CompletedTask;
    }

    public async Task ImportM3uAsync()
    {
        var path = Dialogs.PickM3U();
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            var (playlist, matched, missing) = Playlists.ImportM3U(path);
            RefreshSidebarPlaylists();
            if (playlist is not null) OpenPlaylist(playlist.Id);
            Dialogs.Message("Playlist imported", $"{matched} songs matched in your library." +
                (missing > 0 ? $"\n{missing} file paths were not found in your library." : ""));
        }
        catch (Exception ex)
        {
            Dialogs.Message("Import failed", ex.Message);
        }
        await Task.CompletedTask;
    }

    private static string Sanitize(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name;
    }

    // ---------- Lyrics, EQ, timer, database ----------

    private void EditLyrics()
    {
        var song = Player.CurrentSong;
        if (song is null) return;
        var text = Dialogs.Prompt("Lyrics", $"Add lyrics for “{song.DisplayTitle}”. These are stored locally.", LyricsText, "Paste lyrics here", multiline: true, okText: "Save lyrics");
        if (text is null) return;
        try
        {
            Library.SongsStore.SaveLyrics(song.Id, string.IsNullOrWhiteSpace(text) ? null : text);
            song.Lyrics = string.IsNullOrWhiteSpace(text) ? null : text;
            LyricsText = song.Lyrics ?? "";
            Tray.Notify("Lyrics saved", song.DisplayTitle);
        }
        catch (Exception ex)
        {
            Dialogs.Message("Could not save lyrics", ex.Message);
        }
    }

    private void OpenEqualizer()
    {
        var result = Dialogs.EditEqualizer(Settings, SettingsStore);
        if (result is null) return;
        Player.ApplyEqualizer(result.Gains, result.Enabled, result.PresetName);
    }

    private void OpenSleepTimer()
    {
        if (Player.IsSleepActive)
        {
            if (Dialogs.Confirm("Sleep timer", $"Playback will pause in {Player.SleepTimerText}.", "Turn off", "Keep timer"))
                Player.StopSleepTimer();
            return;
        }
        var text = Dialogs.Prompt("Sleep timer", "Pause playback after this many minutes.", "30", "Minutes", okText: "Start");
        if (text is null) return;
        if (!int.TryParse(text, out var minutes) || minutes <= 0 || minutes > 600)
        {
            Dialogs.Message("Invalid time", "Enter a number of minutes between 1 and 600.");
            return;
        }
        Player.StartSleepTimer(minutes);
        Tray.Notify("Sleep timer set", $"Playback will pause in {minutes} minutes.");
        OnPropertyChanged(nameof(Player));
    }

    public void OpenDataFolder()
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", "\"" + Database.DataDirectory + "\"") { UseShellExecute = true }); }
        catch { }
    }

    public void BackupDatabase()
    {
        var path = Dialogs.SaveFile("Muvy backup|*.db", $"muvy-backup-{DateTime.Now:yyyyMMdd}.db");
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            Database.Backup(path);
            Dialogs.Message("Backup complete", "Your library database was saved to:\n" + path);
        }
        catch (Exception ex)
        {
            Dialogs.Message("Backup failed", ex.Message);
        }
    }

    public void ClearArtworkCache()
    {
        if (!Dialogs.Confirm("Clear artwork cache", "Artwork will be extracted again on the next scan. Your music files are not touched.", "Clear cache", "Cancel")) return;
        try
        {
            _s.ArtworkCache.Clear();
            Artwork.Clear();
            Dialogs.Message("Cache cleared", "Artwork cache removed.");
            CurrentPage?.Refresh();
        }
        catch (Exception ex)
        {
            Dialogs.Message("Could not clear cache", ex.Message);
        }
    }

    public void FindDuplicates()
    {
        var groups = Library.FindDuplicates();
        Dialogs.ShowDuplicates(groups);
    }

    public async Task SaveSettingsAsync()
    {
        SaveSettings();
        Player.ApplySettings(Settings);
        await Task.CompletedTask;
    }

    public void HandleHotkey(HotkeyAction action)
    {
        switch (action)
        {
            case HotkeyAction.PlayPause: Player.TogglePlayPause(); break;
            case HotkeyAction.Next: Player.Next(); break;
            case HotkeyAction.Previous: Player.Previous(); break;
            case HotkeyAction.VolumeUp: ChangeVolume(5); break;
            case HotkeyAction.VolumeDown: ChangeVolume(-5); break;
        }
    }

    private void HandleMediaCommand(MediaSessionCommand command)
    {
        switch (command)
        {
            case MediaSessionCommand.Play:
                if (!Player.IsPlaying) Player.TogglePlayPause();
                break;
            case MediaSessionCommand.Pause:
                if (Player.IsPlaying) Player.TogglePlayPause();
                break;
            case MediaSessionCommand.Next: Player.Next(); break;
            case MediaSessionCommand.Previous: Player.Previous(); break;
            case MediaSessionCommand.Stop: if (Player.IsPlaying) Player.TogglePlayPause(); break;
        }
    }

    public void ApplyHotkeySetting(bool enabled) => Hotkeys.Enable(enabled);

    public void Shutdown()
    {
        try { Player.Dispose(); } catch { }
        try { SettingsStore.SaveSettings(Settings); } catch { }
    }
}
