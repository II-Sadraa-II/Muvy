using System.IO;
using Muvy.Core.Models;
using Windows.Media;
using Windows.Media.Playback;

namespace Muvy.Infrastructure;

public enum MediaSessionCommand
{
    Play,
    Pause,
    Next,
    Previous,
    Stop
}

/// <summary>
/// Windows media integration: the media keys, the volume-flyout transport controls
/// and the lock screen / game bar now-playing card. A silent MediaPlayer is used only
/// to obtain the system transport object; Muvy's own engine remains the audio source.
/// </summary>
public sealed class MediaSessionService : IDisposable
{
    private MediaPlayer? _player;
    private SystemMediaTransportControls? _smtc;
    private bool _available;

    public event Action<MediaSessionCommand>? CommandReceived;

    public MediaSessionService()
    {
        try
        {
            _player = new MediaPlayer { CommandManager = { IsEnabled = false } };
            _smtc = _player.SystemMediaTransportControls;
            _smtc.IsEnabled = true;
            _smtc.IsPlayEnabled = true;
            _smtc.IsPauseEnabled = true;
            _smtc.IsNextEnabled = true;
            _smtc.IsPreviousEnabled = true;
            _smtc.IsStopEnabled = true;
            _smtc.PlaybackStatus = MediaPlaybackStatus.Closed;
            _smtc.ButtonPressed += OnButtonPressed;
            _available = true;
        }
        catch
        {
            _available = false;
        }
    }

    public bool IsAvailable => _available;

    private void OnButtonPressed(SystemMediaTransportControls sender, SystemMediaTransportControlsButtonPressedEventArgs args)
    {
        var command = args.Button switch
        {
            SystemMediaTransportControlsButton.Play => MediaSessionCommand.Play,
            SystemMediaTransportControlsButton.Pause => MediaSessionCommand.Pause,
            SystemMediaTransportControlsButton.Next => MediaSessionCommand.Next,
            SystemMediaTransportControlsButton.Previous => MediaSessionCommand.Previous,
            SystemMediaTransportControlsButton.Stop => MediaSessionCommand.Stop,
            _ => (MediaSessionCommand?)null
        };
        if (command is not null) CommandReceived?.Invoke(command.Value);
    }

    public void SetTrack(Song? song, string? artworkPath)
    {
        if (!_available || _smtc is null) return;
        try
        {
            if (song is null)
            {
                _smtc.DisplayUpdater.ClearAll();
                _smtc.DisplayUpdater.Update();
                _smtc.PlaybackStatus = MediaPlaybackStatus.Closed;
                return;
            }

            var updater = _smtc.DisplayUpdater;
            updater.Type = MediaPlaybackType.Music;
            updater.AppMediaId = "Muvy";
            updater.MusicProperties.Title = song.DisplayTitle;
            updater.MusicProperties.Artist = song.DisplayArtist;
            updater.MusicProperties.AlbumTitle = song.Album;
            updater.MusicProperties.AlbumArtist = song.AlbumArtist;
            try
            {
                if (!string.IsNullOrWhiteSpace(artworkPath) && File.Exists(artworkPath))
                    updater.Thumbnail = Windows.Storage.Streams.RandomAccessStreamReference.CreateFromUri(new Uri(artworkPath));
                else updater.Thumbnail = null;
            }
            catch { updater.Thumbnail = null; }
            updater.Update();
        }
        catch { }
    }

    public void SetPlaybackState(bool isPlaying)
    {
        if (!_available || _smtc is null) return;
        try { _smtc.PlaybackStatus = isPlaying ? MediaPlaybackStatus.Playing : MediaPlaybackStatus.Paused; }
        catch { }
    }

    public void SetPosition(TimeSpan position, TimeSpan duration)
    {
        if (!_available || _smtc is null) return;
        try
        {
            _smtc.UpdateTimelineProperties(new SystemMediaTransportControlsTimelineProperties
            {
                StartTime = TimeSpan.Zero,
                EndTime = duration,
                Position = position,
                MinSeekTime = TimeSpan.Zero,
                MaxSeekTime = duration
            });
        }
        catch { }
    }

    public void Dispose()
    {
        try
        {
            if (_smtc is not null) _smtc.ButtonPressed -= OnButtonPressed;
            if (_player is not null)
            {
                _player.Dispose();
                _player = null;
            }
        }
        catch { }
        _available = false;
    }
}
