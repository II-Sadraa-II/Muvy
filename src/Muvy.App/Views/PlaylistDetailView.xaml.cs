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
}
