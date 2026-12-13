using Muvy.Audio;
using Muvy.Core.Models;
using Muvy.Data;
using Muvy.Infrastructure;
using Muvy.Library;

namespace Muvy.App.Services;

/// <summary>Composition root. One instance for the life of the process.</summary>
public sealed class AppServices : IDisposable
{
    private AppServices()
    {
        Database = new MuvyDatabase();
        Database.Initialize();
        SettingsStore = new SettingsStore(Database);
        Settings = SettingsStore.LoadSettings();
        Songs = new SongStore(Database);
        PlaylistStore = new PlaylistStore(Database);
        FolderStore = new MusicFolderStore(Database);
        ArtworkCache = new ArtworkCache(Database);
        Metadata = new MetadataReader(ArtworkCache);
        Library = new LibraryService(Songs, PlaylistStore, FolderStore, ArtworkCache, Metadata);
        Playlists = new PlaylistService(PlaylistStore, Songs, ArtworkCache);
        Artwork = new ArtworkService(ArtworkCache);
        Engine = new AudioEngine();
        Player = new PlaybackService(Engine, SettingsStore, Songs, Library, Settings);
        Theme = new ThemeService();
        Dialogs = new DialogService();
        AnimationService.IsEnabled = () => Settings.AnimationsEnabled;
        Tray = new TrayIconService(null);
        Hotkeys = new HotkeyService();
        Media = new MediaSessionService();
        Theme.Apply(Settings.Theme);
    }

    public MuvyDatabase Database { get; }
    public SettingsStore SettingsStore { get; }
    public AppSettings Settings { get; }
    public SongStore Songs { get; }
    public PlaylistStore PlaylistStore { get; }
    public MusicFolderStore FolderStore { get; }
    public ArtworkCache ArtworkCache { get; }
    public MetadataReader Metadata { get; }
    public LibraryService Library { get; }
    public PlaylistService Playlists { get; }
    public ArtworkService Artwork { get; }
    public AudioEngine Engine { get; }
    public PlaybackService Player { get; }
    public ThemeService Theme { get; }
    public DialogService Dialogs { get; }
    public TrayIconService Tray { get; }
    public HotkeyService Hotkeys { get; }
    public MediaSessionService Media { get; }

    public static AppServices Create() => new();

    public void Dispose()
    {
        try { Player.Dispose(); } catch { }
        try { Media.Dispose(); } catch { }
        try { Hotkeys.Dispose(); } catch { }
        try { Tray.Dispose(); } catch { }
        try { Engine.Dispose(); } catch { }
        try { SettingsStore.SaveSettings(Settings); } catch { }
    }
}
