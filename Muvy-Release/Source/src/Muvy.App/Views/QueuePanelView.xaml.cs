using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Muvy.App.ViewModels;
using Muvy.Core.Models;

namespace Muvy.App.Views;

public partial class QueuePanelView : UserControl
{
    private Point _dragStart;
    private int _dragIndex = -1;

    public QueuePanelView() => InitializeComponent();

    private MainViewModel? VM => DataContext as MainViewModel;

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: Song song } || VM is null) return;
        int index = VM.Player.Upcoming.IndexOf(song);
        if (index >= 0) VM.Player.RemoveFromQueue(index);
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        VM?.Player.ClearQueue();
    }

    private void QueueList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(QueueList);
        _dragIndex = -1;
        var item = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);
        if (item is not null) _dragIndex = QueueList.ItemContainerGenerator.IndexFromContainer(item);
        if (FindAncestor<Button>(e.OriginalSource as DependencyObject) is not null) _dragIndex = -1;
    }

    private void QueueList_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragIndex < 0) return;
        var position = e.GetPosition(QueueList);
        if (Math.Abs(position.Y - _dragStart.Y) < 6) return;
        DragDrop.DoDragDrop(QueueList, new DataObject("MuvyQueueIndex", _dragIndex), DragDropEffects.Move);
        _dragIndex = -1;
    }

    private void QueueList_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent("MuvyQueueIndex") ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void QueueList_Drop(object sender, DragEventArgs e)
    {
        if (VM is null || !e.Data.GetDataPresent("MuvyQueueIndex")) return;
        int from = (int)e.Data.GetData("MuvyQueueIndex")!;
        var item = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);
        int to = item is not null ? QueueList.ItemContainerGenerator.IndexFromContainer(item) : VM.Player.Upcoming.Count - 1;
        if (to >= 0 && from != to) VM.Player.MoveQueueItem(from, to);
        e.Handled = true;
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
