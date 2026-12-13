using System.Windows;
using Muvy.App.Dialogs;
using Muvy.Core.Models;
using Muvy.Data;

namespace Muvy.App.Services;

public sealed record EqualizerResult(double[] Gains, bool Enabled, string PresetName);
public sealed record PlaylistChoice(Playlist? Playlist, bool CreateNew);

/// <summary>All modal dialogs and native file pickers in one place.</summary>
public sealed class DialogService
{
    public Window? Owner { get; set; }

    private Window? Host => Owner ?? Application.Current?.MainWindow;

    private T Show<T>(T dialog) where T : Window
    {
        var host = Host;
        if (host is not null && !ReferenceEquals(host, dialog) && host.IsLoaded) dialog.Owner = host;
        if (AnimationService.Enabled)
        {
            // Entrance: fade + gentle scale-up once the window is shown.
            // (Do not preset local Opacity/scale: a completed animation with
            // FillBehavior.Stop falls back to the local value, which would
            // leave the dialog invisible/scaled after the entrance.)
            var scale = AnimationService.EnsureScale(dialog);
            dialog.Loaded += (_, _) =>
            {
                dialog.BeginAnimation(System.Windows.UIElement.OpacityProperty,
                    AnimationService.Fade(0, 1, 190, AnimationService.SoftEase));
                scale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty,
                    AnimationService.Fade(0.94, 1, 270, AnimationService.PopEase));
                scale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty,
                    AnimationService.Fade(0.94, 1, 270, AnimationService.PopEase));
            };
        }
        dialog.ShowDialog();
        return dialog;
    }

    public string? Prompt(string title, string message, string initial = "", string placeholder = "", bool multiline = false, string okText = "Save")
    {
        var dialog = new InputDialog(title, message, initial, placeholder, multiline, okText);
        Show(dialog);
        return dialog.DialogResult == true ? dialog.Value : null;
    }

    public bool Confirm(string title, string message, string yesText = "Continue", string noText = "Cancel", bool danger = false)
        => Show(new ConfirmDialog(title, message, yesText, noText, true, danger)).DialogResult == true;

    public void Message(string title, string message)
        => Show(new ConfirmDialog(title, message, "OK", "", false));

    public EqualizerResult? EditEqualizer(AppSettings settings, SettingsStore store)
    {
        var dialog = new EqualizerDialog(settings, store);
        Show(dialog);
        return dialog.DialogResult == true ? new EqualizerResult(dialog.Gains, dialog.Enabled, dialog.PresetName) : null;
    }

    public PlaylistChoice? PickPlaylist(IEnumerable<Playlist> playlists)
    {
        var dialog = new PlaylistPickerDialog(playlists);
        Show(dialog);
        return dialog.DialogResult == true ? new PlaylistChoice(dialog.SelectedPlaylist, dialog.CreateNew) : null;
    }

    public IReadOnlyList<Song>? PickSongs(IEnumerable<Song> songs, string title)
    {
        var dialog = new SongPickerDialog(songs, title);
        Show(dialog);
        return dialog.DialogResult == true ? dialog.SelectedSongs : null;
    }

    public (Song Song, bool WriteTags)? EditSong(Song song)
    {
        var dialog = new SongMetadataDialog(song);
        Show(dialog);
        return dialog.DialogResult == true ? (dialog.Result, dialog.WriteTags) : null;
    }

    public void ShowDuplicates(IReadOnlyList<List<Song>> groups) => Show(new DuplicatesDialog(groups));

    public string[] PickAudioFiles()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Import music",
            Filter = "Audio files|*.mp3;*.wav;*.flac;*.aac;*.m4a;*.ogg;*.wma|All files|*.*",
            Multiselect = true
        };
        return dialog.ShowDialog(Host) == true ? dialog.FileNames : Array.Empty<string>();
    }

    public string? PickImage()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Choose playlist artwork",
            Filter = "Images|*.jpg;*.jpeg;*.png;*.webp;*.bmp"
        };
        return dialog.ShowDialog(Host) == true ? dialog.FileName : null;
    }

    public string? PickM3U()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Import M3U playlist",
            Filter = "M3U playlists|*.m3u;*.m3u8|All files|*.*"
        };
        return dialog.ShowDialog(Host) == true ? dialog.FileName : null;
    }

    public string? PickFolder()
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "Choose a music folder. Muvy scans it and all subfolders.",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = false
        };
        return dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK ? dialog.SelectedPath : null;
    }

    public string? SaveFile(string filter, string defaultName)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Save",
            Filter = filter,
            FileName = defaultName
        };
        return dialog.ShowDialog(Host) == true ? dialog.FileName : null;
    }

    public string? OpenFile(string filter, string title)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = title, Filter = filter };
        return dialog.ShowDialog(Host) == true ? dialog.FileName : null;
    }
}
