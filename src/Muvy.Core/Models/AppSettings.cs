namespace Muvy.Core.Models;

public sealed class AppSettings
{
    // Appearance
    public string Theme { get; set; } = "Midnight";
    public bool SidebarCollapsed { get; set; }
    public bool AnimationsEnabled { get; set; } = true;
    public bool ShowListArtwork { get; set; } = true;
    public bool ShowNowPlayingArtwork { get; set; } = true;

    // Playback
    public string? OutputDeviceId { get; set; }
    public string? OutputDeviceName { get; set; }
    public int DefaultVolume { get; set; } = 80;
    public double CrossfadeSeconds { get; set; }
    public double PlaybackSpeed { get; set; } = 1.0;
    public bool GaplessPlayback { get; set; } = true;
    public bool EqualizerEnabled { get; set; } = true;
    public string EqualizerPreset { get; set; } = "Flat";
    public double[] EqualizerGains { get; set; } = new double[10];
    public int SleepTimerMinutes { get; set; }

    // Library
    public bool RescanOnStartup { get; set; }
    public bool ReadEmbeddedArtwork { get; set; } = true;
    public bool UseFolderArtwork { get; set; } = true;
    public bool WatchFolders { get; set; } = true;
    public int ArtworkCacheLimitMb { get; set; } = 500;

    // Application
    public bool StartWithWindows { get; set; }
    public bool MinimizeToTray { get; set; } = true;
    public bool CloseToTray { get; set; }
    public bool ShowNotifications { get; set; } = true;
    public bool NotifyOnTrackChange { get; set; } = true;
    public bool GlobalHotkeysEnabled { get; set; } = true;
    public bool FirstRunComplete { get; set; }

    public AppSettings Clone()
    {
        var clone = (AppSettings)MemberwiseClone();
        clone.EqualizerGains = (double[])EqualizerGains.Clone();
        return clone;
    }

    public void Normalize()
    {
        if (EqualizerGains is null || EqualizerGains.Length != 10) EqualizerGains = new double[10];
        CrossfadeSeconds = Math.Clamp(CrossfadeSeconds, 0, 12);
        DefaultVolume = Math.Clamp(DefaultVolume, 0, 100);
        PlaybackSpeed = Math.Clamp(PlaybackSpeed, 0.5, 2.0);
        ArtworkCacheLimitMb = Math.Clamp(ArtworkCacheLimitMb, 50, 5000);
        var themes = new[] { "Midnight", "Aurora", "Pure", "Emerald", "Glass", "Crimson Noir", "Arctic Wave", "Royal Gold", "Sunset Ember", "Deep Ocean" };
        if (!themes.Contains(Theme)) Theme = "Midnight";
    }
}
