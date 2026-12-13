using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using Muvy.Core.Models;

namespace Muvy.App.Dialogs;

public sealed class SongPickItem : ObservableObject
{
    private bool _isSelected;
    public SongPickItem(Song song) => Song = song;
    public Song Song { get; }
    public string SearchText => (Song.DisplayTitle + " " + Song.DisplayArtist + " " + Song.Album).ToLowerInvariant();
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

public partial class SongPickerDialog : Window
{
    private readonly List<SongPickItem> _all = new();
    private readonly ObservableCollection<SongPickItem> _visible = new();

    public SongPickerDialog(IEnumerable<Song> songs, string title)
    {
        InitializeComponent();
        TitleText.Text = title;
        SubtitleText.Text = "Pick the tracks to add. The playlist keeps its current order.";
        foreach (var song in songs) _all.Add(new SongPickItem(song));
        SongsList.ItemsSource = _visible;
        RefreshVisible();
        _all.ForEach(item => item.PropertyChanged += (_, _) => UpdateCount());
        UpdateCount();
    }

    public IReadOnlyList<Song> SelectedSongs => _all.Where(i => i.IsSelected).Select(i => i.Song).ToList();

    private void RefreshVisible()
    {
        var query = SearchBox.Text.Trim().ToLowerInvariant();
        _visible.Clear();
        foreach (var item in _all.Where(i => query.Length == 0 || i.SearchText.Contains(query)).Take(500)) _visible.Add(item);
        UpdateCount();
    }

    private void UpdateCount() => CountText.Text = $"{_all.Count(i => i.IsSelected)} selected";

    private void Search_Changed(object sender, System.Windows.Controls.TextChangedEventArgs e) => RefreshVisible();

    private void SelectAll_Click(object sender, RoutedEventArgs e)
    {
        bool select = SelectAllBox.IsChecked == true;
        foreach (var item in _visible) item.IsSelected = select;
        UpdateCount();
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        if (!_all.Any(i => i.IsSelected))
        {
            MessageBox.Show(this, "Select at least one song.", "Muvy", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
