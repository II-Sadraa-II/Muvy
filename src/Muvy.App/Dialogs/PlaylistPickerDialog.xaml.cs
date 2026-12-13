using System.Windows;
using System.Windows.Controls;
using Muvy.Core.Models;

namespace Muvy.App.Dialogs;

public partial class PlaylistPickerDialog : Window
{
    public PlaylistPickerDialog(IEnumerable<Playlist> playlists)
    {
        InitializeComponent();
        PlaylistList.ItemsSource = playlists.ToList();
        PlaylistList.DisplayMemberPath = "Name";
        PlaylistList.MouseDoubleClick += (_, _) => Confirm();
        PlaylistList.Loaded += (_, _) =>
        {
            if (PlaylistList.Items.Count > 0) PlaylistList.SelectedIndex = 0;
        };
    }

    public Playlist? SelectedPlaylist { get; private set; }
    public bool CreateNew { get; private set; }

    private void Add_Click(object sender, RoutedEventArgs e) => Confirm();

    private void Confirm()
    {
        if (PlaylistList.SelectedItem is not Playlist playlist)
        {
            MessageBox.Show(this, "Choose a playlist first, or create a new one.", "Muvy", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        SelectedPlaylist = playlist;
        DialogResult = true;
        Close();
    }

    private void New_Click(object sender, RoutedEventArgs e)
    {
        CreateNew = true;
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
