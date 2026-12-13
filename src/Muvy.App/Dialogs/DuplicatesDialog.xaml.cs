using System.Windows;
using Muvy.Core.Models;

namespace Muvy.App.Dialogs;

public sealed class DuplicateGroupView
{
    public string Title { get; init; } = "";
    public List<DuplicateSongView> Songs { get; init; } = new();
}

public sealed class DuplicateSongView
{
    public string FileName { get; init; } = "";
    public string Path { get; init; } = "";
    public string SizeText { get; init; } = "";
}

public partial class DuplicatesDialog : Window
{
    public DuplicatesDialog(IReadOnlyList<List<Song>> groups)
    {
        InitializeComponent();
        if (groups.Count == 0)
        {
            SummaryText.Text = "No duplicates found. Every track in your library looks unique.";
            return;
        }
        SummaryText.Text = $"{groups.Count} groups share the same artist, title and length. You can keep both copies or remove the ones you do not need from the library.";
        GroupsList.ItemsSource = groups.Select(group => new DuplicateGroupView
        {
            Title = $"{group[0].DisplayTitle} — {group[0].DisplayArtist}",
            Songs = group.Select(s => new DuplicateSongView
            {
                FileName = s.FileName,
                Path = s.Path,
                SizeText = Format.FileSize(s.FileSize)
            }).ToList()
        }).ToList();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
