using System.Collections;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Muvy.App.ViewModels;

namespace Muvy.App.Controls;

public partial class SongTable : UserControl
{
    public static readonly DependencyProperty ItemsSourceProperty = DependencyProperty.Register(
        nameof(ItemsSource), typeof(IEnumerable), typeof(SongTable), new PropertyMetadata(null));

    public static readonly DependencyProperty ShowIndexProperty = DependencyProperty.Register(
        nameof(ShowIndex), typeof(bool), typeof(SongTable), new PropertyMetadata(true));

    public static readonly DependencyProperty ShowAlbumProperty = DependencyProperty.Register(
        nameof(ShowAlbum), typeof(bool), typeof(SongTable), new PropertyMetadata(true));

    public static readonly DependencyProperty EmptyTextProperty = DependencyProperty.Register(
        nameof(EmptyText), typeof(string), typeof(SongTable), new PropertyMetadata("No songs here yet."));

    public static readonly DependencyProperty AllowDragDropProperty = DependencyProperty.Register(
        nameof(AllowDragDrop), typeof(bool), typeof(SongTable), new PropertyMetadata(false));

    private Point _dragStart;
    private int _dragIndex = -1;

    public SongTable()
    {
        InitializeComponent();
    }

    public IEnumerable? ItemsSource
    {
        get => (IEnumerable?)GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    public bool ShowIndex
    {
        get => (bool)GetValue(ShowIndexProperty);
        set => SetValue(ShowIndexProperty, value);
    }

    public bool ShowAlbum
    {
        get => (bool)GetValue(ShowAlbumProperty);
        set => SetValue(ShowAlbumProperty, value);
    }

    public string EmptyText
    {
        get => (string)GetValue(EmptyTextProperty);
        set => SetValue(EmptyTextProperty, value);
    }

    public bool AllowDragDrop
    {
        get => (bool)GetValue(AllowDragDropProperty);
        set => SetValue(AllowDragDropProperty, value);
    }

    public event Action<int, int>? MoveRequested;

    private void SongsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (FindAncestor<Button>(e.OriginalSource as DependencyObject) is not null) return;
        var item = FindAncestor<ListViewItem>(e.OriginalSource as DependencyObject);
        if (item?.DataContext is SongItemViewModel vm) vm.PlayCommand.Execute(null);
    }

    private void SongsList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(SongsList);
        _dragIndex = -1;
        if (!AllowDragDrop) return;
        var item = FindAncestor<ListViewItem>(e.OriginalSource as DependencyObject);
        if (item is not null) _dragIndex = SongsList.ItemContainerGenerator.IndexFromContainer(item);
        if (FindAncestor<Button>(e.OriginalSource as DependencyObject) is not null) _dragIndex = -1;
    }

    private void SongsList_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!AllowDragDrop || e.LeftButton != MouseButtonState.Pressed || _dragIndex < 0) return;
        var position = e.GetPosition(SongsList);
        if (Math.Abs(position.Y - _dragStart.Y) < 8 && Math.Abs(position.X - _dragStart.X) < 8) return;
        DragDrop.DoDragDrop(SongsList, new DataObject("MuvySongIndex", _dragIndex), DragDropEffects.Move);
        _dragIndex = -1;
    }

    private void SongsList_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent("MuvySongIndex") ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void SongsList_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent("MuvySongIndex")) return;
        int from = (int)e.Data.GetData("MuvySongIndex")!;
        var item = FindAncestor<ListViewItem>(e.OriginalSource as DependencyObject);
        int to = item is not null ? SongsList.ItemContainerGenerator.IndexFromContainer(item) : (ItemsSource?.Cast<object>().Count() ?? 1) - 1;
        if (to >= 0 && from != to) MoveRequested?.Invoke(from, to);
        e.Handled = true;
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

    private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T match) return match;
            current = current is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }
        return null;
    }
}
