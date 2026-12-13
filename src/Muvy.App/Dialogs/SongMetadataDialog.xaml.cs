using System.Globalization;
using System.Windows;
using Muvy.Core.Models;

namespace Muvy.App.Dialogs;

public partial class SongMetadataDialog : Window
{
    private readonly Song _song;

    public SongMetadataDialog(Song song)
    {
        InitializeComponent();
        _song = song;
        TitleBox.Text = song.Title;
        ArtistBox.Text = song.Artist;
        AlbumBox.Text = song.Album;
        AlbumArtistBox.Text = song.AlbumArtist;
        GenreBox.Text = song.Genre;
        YearBox.Text = song.Year > 0 ? song.Year.ToString(CultureInfo.InvariantCulture) : "";
        TrackBox.Text = song.TrackNumber > 0 ? song.TrackNumber.ToString(CultureInfo.InvariantCulture) : "";
        DiscBox.Text = song.DiscNumber > 0 ? song.DiscNumber.ToString(CultureInfo.InvariantCulture) : "";
        FileInfoText.Text = $"{song.FileName} · {Format.Duration(song.DurationSeconds)} · {Format.FileSize(song.FileSize)} · " +
                            $"{song.Extension} · {song.Bitrate} kbps · {song.SampleRate} Hz · {song.Channels} ch";
        Loaded += (_, _) => TitleBox.Focus();
    }

    public bool WriteTags => WriteTagsBox.IsChecked == true;
    public Song Result { get; private set; } = new();

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var edited = _song.Clone();
        edited.Title = TitleBox.Text.Trim();
        edited.Artist = ArtistBox.Text.Trim();
        edited.Album = AlbumBox.Text.Trim();
        edited.AlbumArtist = AlbumArtistBox.Text.Trim();
        edited.Genre = GenreBox.Text.Trim();
        edited.Year = ParseInt(YearBox.Text);
        edited.TrackNumber = ParseInt(TrackBox.Text);
        edited.DiscNumber = ParseInt(DiscBox.Text);
        if (string.IsNullOrWhiteSpace(edited.Title)) edited.Title = _song.DisplayTitle;
        Result = edited;
        DialogResult = true;
        Close();
    }

    private static int ParseInt(string text) => int.TryParse(text.Trim(), out var value) ? Math.Max(0, value) : 0;

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
