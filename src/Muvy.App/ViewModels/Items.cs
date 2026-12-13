using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Muvy.App.Services;
using Muvy.Core.Models;

namespace Muvy.App.ViewModels;

public sealed class NavItemViewModel : ObservableObject
{
    private bool _isSelected;
    public NavItemViewModel(string key, string label, string iconKey)
    {
        Key = key;
        Label = label;
        Icon = Application.Current.TryFindResource(iconKey) as Geometry ?? Geometry.Empty;
    }
    public string Key { get; }
    public string Label { get; }
    public Geometry Icon { get; }
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

public sealed class AlbumTileViewModel : ObservableObject
{
    public AlbumTileViewModel(MainViewModel host, AlbumGroup album)
    {
        Host = host;
        Album = album;
        Artwork = host.Artwork.Get(album.ArtworkKey, 360);
        OpenCommand = new RelayCommand(() => host.OpenAlbum(album));
        PlayCommand = new RelayCommand(() => host.PlaySongs(album.Songs));
    }

    public MainViewModel Host { get; }
    public AlbumGroup Album { get; }
    public string Title => Album.DisplayName;
    public string Subtitle => Album.Subtitle;
    public string CountText => Format.Count(Album.Songs.Count, "song");
    public ImageSource? Artwork { get; }
    public ICommand OpenCommand { get; }
    public ICommand PlayCommand { get; }
}

public sealed class ArtistTileViewModel : ObservableObject
{
    public ArtistTileViewModel(MainViewModel host, ArtistGroup artist)
    {
        Host = host;
        Artist = artist;
        Artwork = host.Artwork.Get(artist.ArtworkKey, 360);
        OpenCommand = new RelayCommand(() => host.OpenArtist(artist));
        PlayCommand = new RelayCommand(() => host.PlaySongs(artist.Songs));
    }

    public MainViewModel Host { get; }
    public ArtistGroup Artist { get; }
    public string Title => Artist.DisplayName;
    public string Subtitle => Artist.Subtitle;
    public ImageSource? Artwork { get; }
    public ICommand OpenCommand { get; }
    public ICommand PlayCommand { get; }
}

public sealed class PlaylistTileViewModel : ObservableObject
{
    public PlaylistTileViewModel(MainViewModel host, Playlist playlist)
    {
        Host = host;
        Playlist = playlist;
        Artwork = host.Artwork.Get(playlist.ArtworkKey, 360);
        OpenCommand = new RelayCommand(() => host.OpenPlaylist(playlist.Id));
        PlayCommand = new RelayCommand(() => host.PlayPlaylist(playlist.Id));
    }

    public MainViewModel Host { get; }
    public Playlist Playlist { get; }
    public long Id => Playlist.Id;
    public string Title => Playlist.Name;
    public string Subtitle => Playlist.DetailText;
    public ImageSource? Artwork { get; }
    public ICommand OpenCommand { get; }
    public ICommand PlayCommand { get; }
}

public sealed class SongItemViewModel : ObservableObject
{
    private bool _isLiked;
    private readonly MainViewModel _host;

    public SongItemViewModel(MainViewModel host, Song song, IReadOnlyList<Song> context, long? playlistId = null, int index = 0)
    {
        _host = host;
        Song = song;
        Context = context;
        PlaylistId = playlistId;
        Index = index;
        _isLiked = host.Library.LikedIds.Contains(song.Id);
        PlayCommand = new RelayCommand(() => host.PlaySongs(Context, Song));
        PlayNextCommand = new RelayCommand(() => host.PlayNext(Song));
        AddToQueueCommand = new RelayCommand(() => host.AddToQueue(Song));
        ToggleLikeCommand = new RelayCommand(ToggleLike);
        AddToPlaylistCommand = new AsyncRelayCommand(() => host.AddSongToPlaylistAsync(Song));
        EditCommand = new AsyncRelayCommand(() => host.EditSongAsync(Song));
        OpenFolderCommand = new RelayCommand(OpenFolder);
        GoToAlbumCommand = new RelayCommand(() => host.OpenAlbumForSong(Song));
        GoToArtistCommand = new RelayCommand(() => host.OpenArtistForSong(Song));
        RemoveFromPlaylistCommand = new AsyncRelayCommand(RemoveFromPlaylist);
        RemoveFromLibraryCommand = new AsyncRelayCommand(() => host.RemoveFromLibraryAsync(Song));

        WeakEventManager<PlaybackService, System.ComponentModel.PropertyChangedEventArgs>.AddHandler(
            host.Player, nameof(System.ComponentModel.INotifyPropertyChanged.PropertyChanged), OnPlayerChanged);
    }

    public Song Song { get; }
    public IReadOnlyList<Song> Context { get; }
    public long? PlaylistId { get; }
    public int Index { get; set; }
    public string Number => Index > 0 ? Index.ToString() : "";
    public string Title => Song.DisplayTitle;
    public string Artist => Song.DisplayArtist;
    public string Album => Song.DisplayAlbum;
    public string Duration => Song.DurationText;
    public string Details => $"{Song.DisplayArtist} · {Song.DisplayAlbum}";
    public string PlayedText => Song.LastPlayed is null ? "" : Relative(Song.LastPlayed.Value);
    public ImageSource? Artwork => _host.Artwork.Get(Song.ArtworkKey, 96);
    public bool IsCurrent => _host.Player.CurrentSong?.Id == Song.Id;
    public bool IsPlayingThis => IsCurrent && _host.Player.IsPlaying;
    public bool ShowNumber => PlaylistId.HasValue;

    public bool IsLiked
    {
        get => _isLiked;
        private set => SetProperty(ref _isLiked, value);
    }

    public ICommand PlayCommand { get; }
    public ICommand PlayNextCommand { get; }
    public ICommand AddToQueueCommand { get; }
    public ICommand ToggleLikeCommand { get; }
    public ICommand AddToPlaylistCommand { get; }
    public ICommand EditCommand { get; }
    public ICommand OpenFolderCommand { get; }
    public ICommand GoToAlbumCommand { get; }
    public ICommand GoToArtistCommand { get; }
    public ICommand RemoveFromPlaylistCommand { get; }
    public ICommand RemoveFromLibraryCommand { get; }

    private void OnPlayerChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PlaybackService.CurrentSong) or nameof(PlaybackService.IsPlaying))
        {
            OnPropertyChanged(nameof(IsCurrent));
            OnPropertyChanged(nameof(IsPlayingThis));
        }
        else if (e.PropertyName == nameof(PlaybackService.IsLiked))
        {
            IsLiked = _host.Library.LikedIds.Contains(Song.Id);
        }
    }

    private void ToggleLike()
    {
        _host.ToggleLike(Song);
        IsLiked = _host.Library.LikedIds.Contains(Song.Id);
    }

    private void OpenFolder()
    {
        try
        {
            if (System.IO.File.Exists(Song.Path))
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{Song.Path}\"") { UseShellExecute = true });
        }
        catch { }
    }

    private async Task RemoveFromPlaylist()
    {
        if (PlaylistId is long id) await _host.RemoveFromPlaylistAsync(id, Song);
    }

    private static string Relative(DateTime utc)
    {
        var span = DateTime.UtcNow - utc;
        if (span.TotalMinutes < 1) return "just now";
        if (span.TotalMinutes < 60) return $"{(int)span.TotalMinutes} min ago";
        if (span.TotalHours < 24) return $"{(int)span.TotalHours} hr ago";
        if (span.TotalDays < 7) return $"{(int)span.TotalDays} d ago";
        return utc.ToLocalTime().ToString("MMM d");
    }
}
