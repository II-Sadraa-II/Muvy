using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Muvy.App.Services;
using Muvy.Core.Models;
using Muvy.Infrastructure;

namespace Muvy.App.ViewModels;

public abstract class PageViewModel : ObservableObject
{
    protected PageViewModel(MainViewModel host) => Host = host;
    public MainViewModel Host { get; }
    public virtual string SectionKey => "";
    public abstract string Title { get; }
    public virtual void Refresh() { }
}

// ---------------- Home ----------------

public sealed class HomeViewModel : PageViewModel
{
    public HomeViewModel(MainViewModel host) : base(host)
    {
        ImportCommand = new AsyncRelayCommand(host.ImportFolderAsync);
        ImportFilesCommand = new AsyncRelayCommand(host.ImportFilesAsync);
        CreatePlaylistCommand = new AsyncRelayCommand(host.CreatePlaylistAsync);
        PlayContinueCommand = new RelayCommand(PlayContinue);
        OpenContinueCommand = new RelayCommand(() => Host.IsNowPlayingOpen = true);
        Refresh();
    }

    public override string SectionKey => "home";
    public override string Title => "Home";

    public ObservableCollection<AlbumTileViewModel> RecentAlbums { get; } = new();
    public ObservableCollection<AlbumTileViewModel> RecentlyAddedAlbums { get; } = new();
    public ObservableCollection<AlbumTileViewModel> FavoriteAlbums { get; } = new();
    public ObservableCollection<PlaylistTileViewModel> RecentPlaylists { get; } = new();
    public ObservableCollection<SongItemViewModel> QuickPicks { get; } = new();

    public ICommand ImportCommand { get; }
    public ICommand ImportFilesCommand { get; }
    public ICommand CreatePlaylistCommand { get; }
    public ICommand PlayContinueCommand { get; }
    public ICommand OpenContinueCommand { get; }

    public string Greeting => DateTime.Now.Hour switch
    {
        < 5 => "Good night",
        < 12 => "Good morning",
        < 18 => "Good afternoon",
        _ => "Good evening"
    };

    public string GreetingSubtitle => IsEmpty ? "Bring your music collection to life." : "Here is what is happening in your library.";
    public bool IsEmpty => Host.Library.Songs.Count == 0;
    public bool HasContent => !IsEmpty;
    public string SongCountText => Format.Count(Host.Library.Songs.Count, "song");
    public string AlbumCountText => Format.Count(Host.Library.Albums.Count, "album");
    public string ArtistCountText => Format.Count(Host.Library.Artists.Count, "artist");
    public Song? ContinueSong => Host.Player.CurrentSong;
    public bool HasContinue => ContinueSong is not null;
    public double ContinueProgress => ContinueSong is null || ContinueSong.DurationSeconds <= 0
        ? 0
        : Math.Clamp(Host.Player.Position / ContinueSong.DurationSeconds, 0, 1);

    public override void Refresh()
    {
        RecentAlbums.Clear();
        RecentlyAddedAlbums.Clear();
        FavoriteAlbums.Clear();
        RecentPlaylists.Clear();
        QuickPicks.Clear();

        var recentSongs = Host.Library.GetRecentlyPlayed(40);
        foreach (var album in LibraryGrouping.BuildAlbums(recentSongs)
                     .OrderByDescending(a => a.Songs.Max(s => s.LastPlayed ?? DateTime.MinValue))
                     .Take(8))
            RecentAlbums.Add(new AlbumTileViewModel(Host, album));

        foreach (var album in LibraryGrouping.BuildAlbums(Host.Library.GetRecentlyAdded(60)).Take(8))
            RecentlyAddedAlbums.Add(new AlbumTileViewModel(Host, album));

        var favorite = Host.Library.Albums
            .OrderByDescending(a => a.Songs.Sum(s => s.PlayCount))
            .ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
            .Take(8);
        foreach (var album in favorite) FavoriteAlbums.Add(new AlbumTileViewModel(Host, album));

        foreach (var playlist in Host.Library.Playlists.Take(6))
            RecentPlaylists.Add(new PlaylistTileViewModel(Host, playlist));

        var quick = Host.Library.GetMostPlayed(6);
        if (quick.Count == 0) quick = Host.Library.GetRecentlyAdded(6);
        var context = quick.ToList();
        for (int i = 0; i < quick.Count; i++)
            QuickPicks.Add(new SongItemViewModel(Host, quick[i], context, index: i + 1));

        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(HasContent));
        OnPropertyChanged(nameof(GreetingSubtitle));
        OnPropertyChanged(nameof(SongCountText));
        OnPropertyChanged(nameof(AlbumCountText));
        OnPropertyChanged(nameof(ArtistCountText));
        OnPropertyChanged(nameof(ContinueSong));
        OnPropertyChanged(nameof(HasContinue));
        OnPropertyChanged(nameof(ContinueProgress));
    }

    private void PlayContinue()
    {
        if (Host.Player.CurrentSong is null)
        {
            var recent = Host.Library.GetRecentlyPlayed(1);
            if (recent.Count > 0) Host.PlaySongs(recent, recent[0]);
        }
        else if (Host.Player.IsPlaying) Host.IsNowPlayingOpen = true;
        else Host.Player.TogglePlayPause();
    }
}

// ---------------- Songs / Library / Liked / History ----------------

public sealed class SongsViewModel : PageViewModel
{
    private readonly string _title;
    private readonly string _subtitle;
    private string _searchText = "";
    private string _selectedSort = "Title";
    private string _selectedFilterKind = "All";
    private string _selectedFilterOption = "All";

    public SongsViewModel(MainViewModel host, string title, string subtitle) : base(host)
    {
        _title = title;
        _subtitle = subtitle;
        PlayAllCommand = new RelayCommand(PlayAll);
        ShufflePlayCommand = new RelayCommand(ShufflePlay);
        ClearHistoryCommand = new AsyncRelayCommand(ClearHistoryAsync);
        RefreshCommand = new RelayCommand(Refresh);
    }

    public override string Title => _title;
    public string Subtitle => _subtitle;
    public ObservableCollection<SongItemViewModel> Rows { get; } = new();
    public ObservableCollection<string> FilterOptions { get; } = new() { "All" };
    public IReadOnlyList<string> SortOptions { get; } = new[] { "Title", "Artist", "Album", "Date added", "Duration" };
    public IReadOnlyList<string> FilterKinds { get; } = new[] { "All", "Artist", "Album", "Genre" };

    public Func<IEnumerable<Song>>? SourceProvider { get; set; }
    public bool ShowFilters { get; set; }
    public bool ShowClearHistory { get; set; }
    public string EmptyText { get; set; } = "No songs found. Import music or change your filters.";
    public ICommand PlayAllCommand { get; }
    public ICommand ShufflePlayCommand { get; }
    public ICommand ClearHistoryCommand { get; }
    public ICommand RefreshCommand { get; }

    public string SearchText
    {
        get => _searchText;
        set { if (SetProperty(ref _searchText, value)) Refresh(); }
    }

    public string SelectedSort
    {
        get => _selectedSort;
        set { if (SetProperty(ref _selectedSort, value)) Refresh(); }
    }

    public string SelectedFilterKind
    {
        get => _selectedFilterKind;
        set
        {
            if (!SetProperty(ref _selectedFilterKind, value)) return;
            RebuildFilterOptions();
            Refresh();
        }
    }

    public string SelectedFilterOption
    {
        get => _selectedFilterOption;
        set { if (SetProperty(ref _selectedFilterOption, value)) Refresh(); }
    }

    public int Count => Rows.Count;
    public string CountText => Format.Count(Rows.Count, "song");
    public string DurationText => Format.LongDuration(TimeSpan.FromSeconds(Rows.Sum(r => r.Song.DurationSeconds)));
    public bool HasRows => Rows.Count > 0;
    public bool ShowEmpty => Rows.Count == 0;

    public override void Refresh()
    {
        var source = (SourceProvider?.Invoke() ?? Host.Library.Songs).Where(s => !s.IsMissing).ToList();

        if (SelectedFilterKind != "All" && SelectedFilterOption != "All")
        {
            source = SelectedFilterKind switch
            {
                "Artist" => source.Where(s => string.Equals(s.DisplayArtist, SelectedFilterOption, StringComparison.CurrentCultureIgnoreCase)).ToList(),
                "Album" => source.Where(s => string.Equals(s.DisplayAlbum, SelectedFilterOption, StringComparison.CurrentCultureIgnoreCase)).ToList(),
                "Genre" => source.Where(s => string.Equals(string.IsNullOrWhiteSpace(s.Genre) ? "No genre" : s.Genre, SelectedFilterOption, StringComparison.CurrentCultureIgnoreCase)).ToList(),
                _ => source
            };
        }

        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            var q = SearchText.Trim();
            source = source.Where(s =>
                s.DisplayTitle.Contains(q, StringComparison.CurrentCultureIgnoreCase) ||
                s.DisplayArtist.Contains(q, StringComparison.CurrentCultureIgnoreCase) ||
                s.DisplayAlbum.Contains(q, StringComparison.CurrentCultureIgnoreCase) ||
                s.Genre.Contains(q, StringComparison.CurrentCultureIgnoreCase)).ToList();
        }

        source = SelectedSort switch
        {
            "Artist" => source.OrderBy(s => s.DisplayArtist, StringComparer.CurrentCultureIgnoreCase).ThenBy(s => s.Album).ToList(),
            "Album" => source.OrderBy(s => s.DisplayAlbum, StringComparer.CurrentCultureIgnoreCase).ThenBy(s => s.DiscNumber).ThenBy(s => s.TrackNumber).ToList(),
            "Date added" => source.OrderByDescending(s => s.DateAdded).ToList(),
            "Duration" => source.OrderByDescending(s => s.DurationSeconds).ToList(),
            _ => source.OrderBy(s => s.DisplayTitle, StringComparer.CurrentCultureIgnoreCase).ToList()
        };

        Rows.Clear();
        for (int i = 0; i < source.Count; i++)
            Rows.Add(new SongItemViewModel(Host, source[i], source, index: i + 1));

        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(DurationText));
        OnPropertyChanged(nameof(HasRows));
        OnPropertyChanged(nameof(ShowEmpty));
    }

    private void RebuildFilterOptions()
    {
        var previous = SelectedFilterOption;
        FilterOptions.Clear();
        FilterOptions.Add("All");
        IEnumerable<string> values = SelectedFilterKind switch
        {
            "Artist" => Host.Library.Songs.Select(s => s.DisplayArtist),
            "Album" => Host.Library.Songs.Select(s => s.DisplayAlbum),
            "Genre" => Host.Library.Songs.Select(s => string.IsNullOrWhiteSpace(s.Genre) ? "No genre" : s.Genre),
            _ => Array.Empty<string>()
        };
        foreach (var value in values.Distinct(StringComparer.CurrentCultureIgnoreCase).OrderBy(v => v, StringComparer.CurrentCultureIgnoreCase))
            FilterOptions.Add(value);
        SelectedFilterOption = FilterOptions.Contains(previous) ? previous : "All";
        OnPropertyChanged(nameof(SelectedFilterOption));
    }

    private void PlayAll()
    {
        var songs = Rows.Select(r => r.Song).ToList();
        if (songs.Count > 0) Host.PlaySongs(songs);
    }

    private void ShufflePlay()
    {
        var songs = Rows.Select(r => r.Song).ToList();
        if (songs.Count == 0) return;
        if (!Host.Player.Shuffle) Host.Player.ToggleShuffle();
        Host.PlaySongs(songs);
    }

    private async Task ClearHistoryAsync()
    {
        if (!Host.Dialogs.Confirm("Clear listening history", "This removes play counts and history. Your music files are not touched.", "Clear history", "Cancel", danger: true)) return;
        Host.Library.ClearHistory();
        Refresh();
        await Task.CompletedTask;
    }
}

// ---------------- Albums ----------------

public sealed class AlbumsViewModel : PageViewModel
{
    private string _searchText = "";
    private string _sortMode = "A–Z";

    public AlbumsViewModel(MainViewModel host) : base(host)
    {
        Refresh();
    }

    public override string SectionKey => "albums";
    public override string Title => "Albums";
    public ObservableCollection<AlbumTileViewModel> Albums { get; } = new();
    public IReadOnlyList<string> SortOptions { get; } = new[] { "A–Z", "Newest", "Artist" };

    public string SearchText
    {
        get => _searchText;
        set { if (SetProperty(ref _searchText, value)) Refresh(); }
    }

    public string SortMode
    {
        get => _sortMode;
        set { if (SetProperty(ref _sortMode, value)) Refresh(); }
    }

    public string CountText => Format.Count(Albums.Count, "album");
    public bool ShowEmpty => Albums.Count == 0;

    public override void Refresh()
    {
        IEnumerable<AlbumGroup> albums = Host.Library.Albums;
        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            var q = SearchText.Trim();
            albums = albums.Where(a => a.DisplayName.Contains(q, StringComparison.CurrentCultureIgnoreCase) ||
                                       a.DisplayArtist.Contains(q, StringComparison.CurrentCultureIgnoreCase));
        }
        albums = SortMode switch
        {
            "Newest" => albums.OrderByDescending(a => a.Songs.Max(s => s.DateAdded)),
            "Artist" => albums.OrderBy(a => a.DisplayArtist, StringComparer.CurrentCultureIgnoreCase).ThenBy(a => a.Name),
            _ => albums.OrderBy(a => a.DisplayName, StringComparer.CurrentCultureIgnoreCase)
        };
        Albums.Clear();
        foreach (var album in albums) Albums.Add(new AlbumTileViewModel(Host, album));
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(ShowEmpty));
    }
}

public sealed class AlbumDetailViewModel : PageViewModel
{
    private AlbumGroup _album;

    public AlbumDetailViewModel(MainViewModel host, AlbumGroup album) : base(host)
    {
        _album = album;
        PlayCommand = new RelayCommand(() => Host.PlaySongs(_album.Songs));
        ShuffleCommand = new RelayCommand(() =>
        {
            if (!Host.Player.Shuffle) Host.Player.ToggleShuffle();
            Host.PlaySongs(_album.Songs);
        });
        QueueCommand = new RelayCommand(() => { foreach (var song in _album.Songs) Host.AddToQueue(song); });
        ArtistCommand = new RelayCommand(() =>
        {
            var artist = Host.Library.Artists.FirstOrDefault(a => string.Equals(a.DisplayName, _album.DisplayArtist, StringComparison.CurrentCultureIgnoreCase));
            if (artist is not null) Host.OpenArtist(artist);
        });
        Refresh();
    }

    public override string SectionKey => "albums";
    public override string Title => _album.DisplayName;
    public string Artist => _album.DisplayArtist;
    public string Meta => string.Join(" · ", new[]
    {
        _album.Year > 0 ? _album.Year.ToString() : null,
        Format.Count(_album.Songs.Count, "song"),
        Format.LongDuration(TimeSpan.FromSeconds(_album.DurationSeconds))
    }.Where(x => !string.IsNullOrWhiteSpace(x)));
    public ImageSource? Artwork => Host.Artwork.Get(_album.ArtworkKey, 600);
    public ObservableCollection<SongItemViewModel> Rows { get; } = new();
    public ICommand PlayCommand { get; }
    public ICommand ShuffleCommand { get; }
    public ICommand QueueCommand { get; }
    public ICommand ArtistCommand { get; }

    public override void Refresh()
    {
        var fresh = Host.Library.Albums.FirstOrDefault(a => a.Key == _album.Key);
        if (fresh is not null) _album = fresh;
        Rows.Clear();
        for (int i = 0; i < _album.Songs.Count; i++)
            Rows.Add(new SongItemViewModel(Host, _album.Songs[i], _album.Songs, index: i + 1));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Artist));
        OnPropertyChanged(nameof(Meta));
        OnPropertyChanged(nameof(Artwork));
    }
}

// ---------------- Artists ----------------

public sealed class ArtistsViewModel : PageViewModel
{
    private string _searchText = "";
    public ArtistsViewModel(MainViewModel host) : base(host) => Refresh();
    public override string SectionKey => "artists";
    public override string Title => "Artists";
    public ObservableCollection<ArtistTileViewModel> Artists { get; } = new();
    public string SearchText
    {
        get => _searchText;
        set { if (SetProperty(ref _searchText, value)) Refresh(); }
    }
    public string CountText => Format.Count(Artists.Count, "artist");
    public bool ShowEmpty => Artists.Count == 0;

    public override void Refresh()
    {
        IEnumerable<ArtistGroup> artists = Host.Library.Artists;
        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            var q = SearchText.Trim();
            artists = artists.Where(a => a.DisplayName.Contains(q, StringComparison.CurrentCultureIgnoreCase));
        }
        Artists.Clear();
        foreach (var artist in artists) Artists.Add(new ArtistTileViewModel(Host, artist));
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(ShowEmpty));
    }
}

public sealed class ArtistDetailViewModel : PageViewModel
{
    private ArtistGroup _artist;
    public ArtistDetailViewModel(MainViewModel host, ArtistGroup artist) : base(host)
    {
        _artist = artist;
        PlayCommand = new RelayCommand(() => Host.PlaySongs(_artist.Songs));
        ShuffleCommand = new RelayCommand(() =>
        {
            if (!Host.Player.Shuffle) Host.Player.ToggleShuffle();
            Host.PlaySongs(_artist.Songs);
        });
        Refresh();
    }

    public override string SectionKey => "artists";
    public override string Title => _artist.DisplayName;
    public string Meta => _artist.Subtitle;
    public ImageSource? Artwork => Host.Artwork.Get(_artist.ArtworkKey, 500);
    public ObservableCollection<AlbumTileViewModel> Albums { get; } = new();
    public ObservableCollection<SongItemViewModel> Rows { get; } = new();
    public ICommand PlayCommand { get; }
    public ICommand ShuffleCommand { get; }

    public override void Refresh()
    {
        var fresh = Host.Library.Artists.FirstOrDefault(a => string.Equals(a.Key, _artist.Key, StringComparison.CurrentCultureIgnoreCase));
        if (fresh is not null) _artist = fresh;
        Albums.Clear();
        foreach (var album in _artist.Albums) Albums.Add(new AlbumTileViewModel(Host, album));
        Rows.Clear();
        var songs = _artist.Songs.ToList();
        for (int i = 0; i < songs.Count; i++)
            Rows.Add(new SongItemViewModel(Host, songs[i], songs, index: i + 1));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Meta));
        OnPropertyChanged(nameof(Artwork));
    }
}

// ---------------- Playlists ----------------

public sealed class PlaylistsViewModel : PageViewModel
{
    public PlaylistsViewModel(MainViewModel host) : base(host)
    {
        CreateCommand = new AsyncRelayCommand(host.CreatePlaylistAsync);
        ImportCommand = new AsyncRelayCommand(host.ImportM3uAsync);
        Refresh();
    }

    public override string SectionKey => "playlists";
    public override string Title => "Playlists";
    public ObservableCollection<PlaylistTileViewModel> Playlists { get; } = new();
    public ICommand CreateCommand { get; }
    public ICommand ImportCommand { get; }
    public bool ShowEmpty => Playlists.Count == 0;
    public string CountText => Format.Count(Playlists.Count, "playlist");

    public override void Refresh()
    {
        Playlists.Clear();
        foreach (var playlist in Host.Library.Playlists) Playlists.Add(new PlaylistTileViewModel(Host, playlist));
        OnPropertyChanged(nameof(ShowEmpty));
        OnPropertyChanged(nameof(CountText));
    }
}

public sealed class PlaylistDetailViewModel : PageViewModel
{
    private Playlist? _playlist;
    private readonly long _playlistId;

    public PlaylistDetailViewModel(MainViewModel host, long playlistId) : base(host)
    {
        _playlistId = playlistId;
        PlayCommand = new RelayCommand(PlayAll);
        ShuffleCommand = new RelayCommand(ShufflePlay);
        AddSongsCommand = new AsyncRelayCommand(() => Host.AddSongsToPlaylistAsync(_playlistId));
        RenameCommand = new AsyncRelayCommand(async () => { if (_playlist is not null) await Host.RenamePlaylistAsync(_playlist); });
        DeleteCommand = new AsyncRelayCommand(async () => { if (_playlist is not null) await Host.DeletePlaylistAsync(_playlist); });
        DuplicateCommand = new AsyncRelayCommand(async () => { if (_playlist is not null) await Host.DuplicatePlaylistAsync(_playlist); });
        ExportCommand = new AsyncRelayCommand(async () => { if (_playlist is not null) await Host.ExportPlaylistAsync(_playlist); });
        ArtworkCommand = new AsyncRelayCommand(async () => { if (_playlist is not null) await Host.EditPlaylistArtworkAsync(_playlist); });
        RemoveArtworkCommand = new AsyncRelayCommand(async () => { if (_playlist is not null) await Host.RemovePlaylistArtworkAsync(_playlist); });
        Refresh();
    }

    public override string SectionKey => "playlists";
    public override string Title => _playlist?.Name ?? "Playlist";
    public Playlist? Playlist => _playlist;
    public ObservableCollection<SongItemViewModel> Rows { get; } = new();
    public ICommand PlayCommand { get; }
    public ICommand ShuffleCommand { get; }
    public ICommand AddSongsCommand { get; }
    public ICommand RenameCommand { get; }
    public ICommand DeleteCommand { get; }
    public ICommand DuplicateCommand { get; }
    public ICommand ExportCommand { get; }
    public ICommand ArtworkCommand { get; }
    public ICommand RemoveArtworkCommand { get; }
    public ImageSource? Artwork => _playlist?.ArtworkPath is not null
        ? Host.Artwork.Get("pl:" + _playlist.ArtworkPath, 500)
        : Host.Artwork.Get(Rows.FirstOrDefault()?.Song.ArtworkKey, 500);
    public string Meta => _playlist?.DetailText ?? "";
    public bool ShowEmpty => Rows.Count == 0;
    public long PlaylistId => _playlistId;

    public override void Refresh()
    {
        _playlist = Host.Playlists.Get(_playlistId);
        var tracks = Host.Playlists.GetTracks(_playlistId);
        Rows.Clear();
        for (int i = 0; i < tracks.Count; i++)
            Rows.Add(new SongItemViewModel(Host, tracks[i], tracks, playlistId: _playlistId, index: i + 1));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Playlist));
        OnPropertyChanged(nameof(Artwork));
        OnPropertyChanged(nameof(Meta));
        OnPropertyChanged(nameof(ShowEmpty));
    }

    public void MoveTrack(int from, int to) => Host.MovePlaylistTrack(_playlistId, from, to);

    private void PlayAll()
    {
        var songs = Rows.Select(r => r.Song).ToList();
        if (songs.Count > 0) Host.PlaySongs(songs);
    }

    private void ShufflePlay()
    {
        var songs = Rows.Select(r => r.Song).ToList();
        if (songs.Count == 0) return;
        if (!Host.Player.Shuffle) Host.Player.ToggleShuffle();
        Host.PlaySongs(songs);
    }
}

// ---------------- Search ----------------

public sealed class SearchViewModel : PageViewModel
{
    private string _query;

    public SearchViewModel(MainViewModel host, string query = "") : base(host)
    {
        _query = query;
        Refresh();
    }

    public override string SectionKey => "search";
    public override string Title => "Search";

    public string Query
    {
        get => _query;
        set { if (SetProperty(ref _query, value)) Refresh(); }
    }

    public ObservableCollection<SongItemViewModel> Songs { get; } = new();
    public ObservableCollection<AlbumTileViewModel> Albums { get; } = new();
    public ObservableCollection<ArtistTileViewModel> Artists { get; } = new();
    public ObservableCollection<PlaylistTileViewModel> Playlists { get; } = new();

    public bool HasQuery => !string.IsNullOrWhiteSpace(Query);
    public bool HasSongs => Songs.Count > 0;
    public bool HasAlbums => Albums.Count > 0;
    public bool HasArtists => Artists.Count > 0;
    public bool HasPlaylists => Playlists.Count > 0;
    public bool HasResults => HasSongs || HasAlbums || HasArtists || HasPlaylists;
    public string ResultCountText => HasQuery ? $"{Songs.Count + Albums.Count + Artists.Count + Playlists.Count} results" : "Browse your library";

    public override void Refresh()
    {
        Songs.Clear();
        Albums.Clear();
        Artists.Clear();
        Playlists.Clear();

        if (!HasQuery)
        {
            foreach (var album in Host.Library.Albums.Take(12)) Albums.Add(new AlbumTileViewModel(Host, album));
            foreach (var artist in Host.Library.Artists.Take(12)) Artists.Add(new ArtistTileViewModel(Host, artist));
        }
        else
        {
            var q = Query.Trim();
            var songs = Host.Library.Songs.Where(s =>
                s.DisplayTitle.Contains(q, StringComparison.CurrentCultureIgnoreCase) ||
                s.DisplayArtist.Contains(q, StringComparison.CurrentCultureIgnoreCase) ||
                s.DisplayAlbum.Contains(q, StringComparison.CurrentCultureIgnoreCase) ||
                s.Genre.Contains(q, StringComparison.CurrentCultureIgnoreCase)).Take(30).ToList();
            for (int i = 0; i < songs.Count; i++) Songs.Add(new SongItemViewModel(Host, songs[i], songs, index: i + 1));

            foreach (var album in Host.Library.Albums.Where(a => a.DisplayName.Contains(q, StringComparison.CurrentCultureIgnoreCase) ||
                                                                 a.DisplayArtist.Contains(q, StringComparison.CurrentCultureIgnoreCase)).Take(8))
                Albums.Add(new AlbumTileViewModel(Host, album));

            foreach (var artist in Host.Library.Artists.Where(a => a.DisplayName.Contains(q, StringComparison.CurrentCultureIgnoreCase)).Take(8))
                Artists.Add(new ArtistTileViewModel(Host, artist));

            foreach (var playlist in Host.Library.Playlists.Where(p => p.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase)))
                Playlists.Add(new PlaylistTileViewModel(Host, playlist));
        }

        OnPropertyChanged(nameof(HasQuery));
        OnPropertyChanged(nameof(HasSongs));
        OnPropertyChanged(nameof(HasAlbums));
        OnPropertyChanged(nameof(HasArtists));
        OnPropertyChanged(nameof(HasPlaylists));
        OnPropertyChanged(nameof(HasResults));
        OnPropertyChanged(nameof(ResultCountText));
    }
}

// ---------------- Settings ----------------

public sealed class ThemeOptionViewModel : ObservableObject
{
    private bool _isSelected;
    public ThemeOptionViewModel(string name, string description, string background, string accent, string surface, SettingsViewModel settings)
    {
        Name = name;
        Description = description;
        Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(background));
        Accent = new SolidColorBrush((Color)ColorConverter.ConvertFromString(accent));
        Surface = new SolidColorBrush((Color)ColorConverter.ConvertFromString(surface));
        Settings = settings;
    }
    public string Name { get; }
    public string Description { get; }
    public Brush Background { get; }
    public Brush Accent { get; }
    public Brush Surface { get; }
    public SettingsViewModel Settings { get; }
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (!SetProperty(ref _isSelected, value) || !value) return;
            Settings.SelectTheme(Name);
        }
    }
}

public sealed record AudioDeviceOption(string? Id, string Name)
{
    public override string ToString() => Name;
}

public sealed class SettingsViewModel : PageViewModel
{
    private readonly AppSettings _settings;
    private AudioDeviceOption? _selectedDevice;
    private bool _suppress;

    public SettingsViewModel(MainViewModel host) : base(host)
    {
        _settings = host.Settings;
        ThemeOptions = new ObservableCollection<ThemeOptionViewModel>
        {
            new("Midnight", "Dark charcoal surfaces with a soft violet accent.", "#0E0E10", "#7C5CFC", "#18181D", this),
            new("Aurora", "Purple and electric blue neon on deep night.", "#0A0714", "#9B5CFF", "#1A1231", this),
            new("Pure", "Bright, clean and minimal for daylight listening.", "#FBFBFD", "#5B4BF5", "#FFFFFF", this),
            new("Emerald", "Dark forest greens with a luminous emerald accent.", "#08130F", "#2ED08A", "#102820", this),
            new("Glass", "Translucent layered panels with a cool violet glow.", "#1B1B2B", "#8B7BFF", "#3D23233A", this),
            new("Crimson Noir", "Obsidian black with a bold crimson accent. Cinematic and dramatic.", "#101012", "#DC3545", "#19191D", this),
            new("Arctic Wave", "Deep navy blues with an ice-blue accent. Clean and futuristic.", "#0B1424", "#69CFFF", "#14243A", this),
            new("Royal Gold", "Obsidian and charcoal with champagne gold. Luxury and elegance.", "#111111", "#D6B66D", "#1C1B19", this),
            new("Sunset Ember", "Warm charcoal and brown with a burnt-orange glow. Atmospheric sunset tones.", "#171311", "#E87532", "#251A16", this),
            new("Deep Ocean", "Deep navy-teal depths with a turquoise accent. Underwater calm.", "#081820", "#25C6B5", "#102B32", this)
        };
        UpdateThemeSelection();

        Folders = new ObservableCollection<string>();
        Devices = new ObservableCollection<AudioDeviceOption>();
        AddFolderCommand = new AsyncRelayCommand(AddFolderAsync);
        RemoveFolderCommand = new AsyncRelayCommand<string>(RemoveFolderAsync);
        RescanCommand = new AsyncRelayCommand(host.RescanAsync);
        ImportFilesCommand = new AsyncRelayCommand(host.ImportFilesAsync);
        ClearCacheCommand = new RelayCommand(host.ClearArtworkCache);
        FindDuplicatesCommand = new RelayCommand(host.FindDuplicates);
        EqualizerCommand = new RelayCommand(() => { host.EqualizerCommand.Execute(null); Refresh(); });
        SleepTimerCommand = new RelayCommand(() => { host.SleepTimerCommand.Execute(null); OnPropertyChanged(nameof(SleepTimerText)); });
        BackupCommand = new RelayCommand(host.BackupDatabase);
        RestoreCommand = new RelayCommand(RestoreDatabase);
        OpenDataFolderCommand = new RelayCommand(host.OpenDataFolder);
        ResetSettingsCommand = new RelayCommand(ResetSettings);
        RefreshDevicesCommand = new RelayCommand(RefreshDevices);
        _startWithWindows = StartupService.IsEnabled();
        Refresh();
    }

    public override string SectionKey => "settings";
    public override string Title => "Settings";
    public AppSettings Settings => _settings;
    public ObservableCollection<ThemeOptionViewModel> ThemeOptions { get; }
    public ObservableCollection<string> Folders { get; }
    public ObservableCollection<AudioDeviceOption> Devices { get; }

    public ICommand AddFolderCommand { get; }
    public ICommand RemoveFolderCommand { get; }
    public ICommand RescanCommand { get; }
    public ICommand ImportFilesCommand { get; }
    public ICommand ClearCacheCommand { get; }
    public ICommand FindDuplicatesCommand { get; }
    public ICommand EqualizerCommand { get; }
    public ICommand SleepTimerCommand { get; }
    public ICommand BackupCommand { get; }
    public ICommand RestoreCommand { get; }
    public ICommand OpenDataFolderCommand { get; }
    public ICommand ResetSettingsCommand { get; }
    public ICommand RefreshDevicesCommand { get; }

    public string SelectedTheme => _settings.Theme;
    public bool SidebarCollapsed
    {
        get => Host.IsSidebarCollapsed;
        set
        {
            if (Host.IsSidebarCollapsed == value) return;
            Host.IsSidebarCollapsed = value;
            OnPropertyChanged();
        }
    }
    public bool AnimationsEnabled
    {
        get => _settings.AnimationsEnabled;
        set { _settings.AnimationsEnabled = value; OnPropertyChanged(); Save(); }
    }
    public bool ShowListArtwork
    {
        get => _settings.ShowListArtwork;
        set { _settings.ShowListArtwork = value; OnPropertyChanged(); Save(); }
    }
    public bool ShowNowPlayingArtwork
    {
        get => _settings.ShowNowPlayingArtwork;
        set { _settings.ShowNowPlayingArtwork = value; OnPropertyChanged(); Save(); }
    }
    public double CrossfadeSeconds
    {
        get => _settings.CrossfadeSeconds;
        set
        {
            _settings.CrossfadeSeconds = Math.Round(Math.Clamp(value, 0, 12), 1);
            Host.Services.Engine.CrossfadeSeconds = _settings.CrossfadeSeconds;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CrossfadeText));
            Save();
        }
    }
    public string CrossfadeText => _settings.CrossfadeSeconds <= 0 ? "Off" : $"{_settings.CrossfadeSeconds:0.#} s";
    public double DefaultVolume
    {
        get => _settings.DefaultVolume;
        set
        {
            _settings.DefaultVolume = (int)Math.Round(Math.Clamp(value, 0, 100));
            Host.Player.Volume = _settings.DefaultVolume / 100.0;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DefaultVolumeText));
            Save();
        }
    }
    public string DefaultVolumeText => $"{_settings.DefaultVolume}%";
    public double PlaybackSpeed
    {
        get => _settings.PlaybackSpeed;
        set
        {
            _settings.PlaybackSpeed = Math.Round(Math.Clamp(value, 0.5, 2.0), 2);
            Host.Player.SetPlaybackSpeed(_settings.PlaybackSpeed);
            OnPropertyChanged();
            OnPropertyChanged(nameof(PlaybackSpeedText));
            Save();
        }
    }
    public string PlaybackSpeedText => $"{_settings.PlaybackSpeed:0.00}×";
    public bool GaplessPlayback
    {
        get => _settings.GaplessPlayback;
        set { _settings.GaplessPlayback = value; Host.Services.Engine.Gapless = value; OnPropertyChanged(); Save(); }
    }
    public bool EqualizerEnabled
    {
        get => _settings.EqualizerEnabled;
        set { _settings.EqualizerEnabled = value; Host.Services.Engine.EqualizerEnabled = value; OnPropertyChanged(); Save(); }
    }
    public string EqualizerSummary => $"{_settings.EqualizerPreset}" + (_settings.EqualizerEnabled ? " · on" : " · bypassed");
    public bool RescanOnStartup
    {
        get => _settings.RescanOnStartup;
        set { _settings.RescanOnStartup = value; OnPropertyChanged(); Save(); }
    }
    public bool ReadEmbeddedArtwork
    {
        get => _settings.ReadEmbeddedArtwork;
        set { _settings.ReadEmbeddedArtwork = value; OnPropertyChanged(); Save(); }
    }
    public bool UseFolderArtwork
    {
        get => _settings.UseFolderArtwork;
        set { _settings.UseFolderArtwork = value; OnPropertyChanged(); Save(); }
    }
    public int ArtworkCacheLimitMb
    {
        get => _settings.ArtworkCacheLimitMb;
        set { _settings.ArtworkCacheLimitMb = Math.Clamp(value, 50, 5000); OnPropertyChanged(); Save(); }
    }
    public bool MinimizeToTray
    {
        get => _settings.MinimizeToTray;
        set { _settings.MinimizeToTray = value; OnPropertyChanged(); Save(); }
    }
    public bool CloseToTray
    {
        get => _settings.CloseToTray;
        set { _settings.CloseToTray = value; OnPropertyChanged(); Save(); }
    }
    public bool ShowNotifications
    {
        get => _settings.ShowNotifications;
        set { _settings.ShowNotifications = value; OnPropertyChanged(); Save(); }
    }
    public bool NotifyOnTrackChange
    {
        get => _settings.NotifyOnTrackChange;
        set { _settings.NotifyOnTrackChange = value; OnPropertyChanged(); Save(); }
    }
    public bool GlobalHotkeysEnabled
    {
        get => _settings.GlobalHotkeysEnabled;
        set
        {
            _settings.GlobalHotkeysEnabled = value;
            Host.ApplyHotkeySetting(value);
            OnPropertyChanged();
            Save();
        }
    }
    private bool _startWithWindows;
    public bool StartWithWindows
    {
        get => _startWithWindows;
        set
        {
            if (!SetProperty(ref _startWithWindows, value)) return;
            if (value && !StartupService.SetEnabled(true))
            {
                _startWithWindows = false;
                OnPropertyChanged();
                Host.Dialogs.Message("Start with Windows", "This option needs the installed Muvy.exe. Install Muvy with the setup file to enable it.");
                return;
            }
            if (!value) StartupService.SetEnabled(false);
            _settings.StartWithWindows = value;
            Save();
        }
    }

    public string LibrarySummary => $"{Format.Count(Host.Library.Songs.Count, "song")} · {Format.Count(Host.Library.Albums.Count, "album")} · {Format.Count(Host.Library.Artists.Count, "artist")}";
    public string MissingText => Host.Library.MissingCount == 0 ? "All files found" : $"{Host.Library.MissingCount} missing files";
    public string CacheText
    {
        get
        {
            var (bytes, files) = Host.Services.ArtworkCache.GetStats();
            return $"{Format.FileSize(bytes)} · {files} images";
        }
    }
    public string DatabaseText => $"{Format.FileSize(Host.Database.GetFileSize())} · {Format.FileSize(new FileInfo(Host.Database.DatabasePath).Length)}";
    public string SleepTimerText => Host.Player.IsSleepActive ? Host.Player.SleepTimerText : "Off";
    public string VersionText => Host.VersionText;
    public string AppFolder => Host.Database.DataDirectory;

    public void SelectTheme(string name)
    {
        if (_settings.Theme == name) return;
        _settings.Theme = name;
        Host.Services.Theme.Apply(name);
        Save();
        UpdateThemeSelection();
        OnPropertyChanged(nameof(SelectedTheme));
    }

    private void UpdateThemeSelection()
    {
        _suppress = true;
        foreach (var option in ThemeOptions) option.IsSelected = string.Equals(option.Name, _settings.Theme, StringComparison.OrdinalIgnoreCase);
        _suppress = false;
    }

    public override void Refresh()
    {
        Folders.Clear();
        foreach (var folder in Host.Library.MusicFolders) Folders.Add(folder);
        RefreshDevices();
        OnPropertyChanged(nameof(LibrarySummary));
        OnPropertyChanged(nameof(MissingText));
        OnPropertyChanged(nameof(CacheText));
        OnPropertyChanged(nameof(DatabaseText));
        OnPropertyChanged(nameof(SleepTimerText));
        OnPropertyChanged(nameof(EqualizerSummary));
        OnPropertyChanged(nameof(SelectedTheme));
        OnPropertyChanged(nameof(StartWithWindows));
        UpdateThemeSelection();
    }

    public void RefreshDevices()
    {
        var previous = _settings.OutputDeviceId;
        Devices.Clear();
        Devices.Add(new AudioDeviceOption(null, "System default"));
        foreach (var device in Muvy.Audio.AudioDevices.List())
            Devices.Add(new AudioDeviceOption(device.Id, device.Name + (device.IsDefault ? " (default)" : "")));
        _suppress = true;
        _selectedDevice = Devices.FirstOrDefault(d => string.Equals(d.Id, previous, StringComparison.OrdinalIgnoreCase)) ?? Devices[0];
        _suppress = false;
        OnPropertyChanged(nameof(SelectedDevice));
    }

    public AudioDeviceOption? SelectedDevice
    {
        get => _selectedDevice;
        set
        {
            if (value is null || _suppress) { _selectedDevice = value; OnPropertyChanged(); return; }
            _selectedDevice = value;
            _settings.OutputDeviceId = value.Id;
            _settings.OutputDeviceName = value.Name;
            Host.Services.Engine.SetOutputDevice(value.Id);
            OnPropertyChanged();
            Save();
        }
    }

    private void Save()
    {
        try { Host.SettingsStore.SaveSettings(_settings); } catch { }
    }

    private async Task AddFolderAsync()
    {
        await Host.ImportFolderAsync();
        Refresh();
    }

    private async Task RemoveFolderAsync(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return;
        if (!Host.Dialogs.Confirm("Remove music folder", $"Stop scanning “{folder}”? Existing songs remain in your library.", "Remove folder", "Cancel")) return;
        Host.Library.RemoveFolder(folder);
        Refresh();
        await Task.CompletedTask;
    }

    private void RestoreDatabase()
    {
        var path = Host.Dialogs.OpenFile("Muvy backup|*.db", "Restore Muvy backup");
        if (string.IsNullOrWhiteSpace(path)) return;
        if (!Host.Dialogs.Confirm("Restore database", "This replaces your current library, playlists and settings with the backup. Muvy will restart.", "Restore and restart", "Cancel", danger: true)) return;
        try
        {
            Host.Shutdown();
            Host.Database.Restore(path);
            var exe = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exe)) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = true });
            App.RequestExit();
        }
        catch (Exception ex)
        {
            Host.Dialogs.Message("Restore failed", ex.Message);
        }
    }

    private void ResetSettings()
    {
        if (!Host.Dialogs.Confirm("Reset settings", "Restore Muvy's default settings? Your library and playlists stay untouched.", "Reset settings", "Cancel", danger: true)) return;
        var defaults = new AppSettings { SidebarCollapsed = _settings.SidebarCollapsed };
        _settings.Theme = defaults.Theme;
        _settings.AnimationsEnabled = defaults.AnimationsEnabled;
        _settings.ShowListArtwork = defaults.ShowListArtwork;
        _settings.ShowNowPlayingArtwork = defaults.ShowNowPlayingArtwork;
        _settings.OutputDeviceId = null;
        _settings.DefaultVolume = defaults.DefaultVolume;
        _settings.CrossfadeSeconds = 0;
        _settings.PlaybackSpeed = 1;
        _settings.GaplessPlayback = true;
        _settings.EqualizerEnabled = true;
        _settings.EqualizerPreset = "Flat";
        _settings.EqualizerGains = new double[10];
        _settings.RescanOnStartup = false;
        _settings.ReadEmbeddedArtwork = true;
        _settings.UseFolderArtwork = true;
        _settings.ArtworkCacheLimitMb = 500;
        _settings.StartWithWindows = false;
        _settings.MinimizeToTray = true;
        _settings.CloseToTray = false;
        _settings.ShowNotifications = true;
        _settings.NotifyOnTrackChange = true;
        _settings.GlobalHotkeysEnabled = true;
        StartupService.SetEnabled(false);
        _startWithWindows = false;
        OnPropertyChanged(nameof(StartWithWindows));
        Save();
        Host.Services.Theme.Apply(_settings.Theme);
        Host.Player.ApplySettings(_settings);
        Host.ApplyHotkeySetting(true);
        UpdateThemeSelection();
        Refresh();
    }
}
