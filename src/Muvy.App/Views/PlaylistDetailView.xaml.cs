using System.Windows;
using System.Windows.Controls;
using Muvy.App.ViewModels;

namespace Muvy.App.Views;

public partial class PlaylistDetailView : UserControl
{
    public PlaylistDetailView()
    {
        InitializeComponent();
        Table.MoveRequested += (from, to) =>
        {
            if (DataContext is PlaylistDetailViewModel vm) vm.MoveTrack(from, to);
        };
    }

    // The "..." button's menu is attached as a ContextMenu, which WPF only opens
    // on right-click by default. Open it on left-click too so the button works.
    private void MoreButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.ContextMenu is not null)
        {
            button.ContextMenu.PlacementTarget = button;
            button.ContextMenu.IsOpen = true;
        }
    }
}
