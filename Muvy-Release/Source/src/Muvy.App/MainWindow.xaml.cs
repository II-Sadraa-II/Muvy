using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Muvy.App.Services;
using Muvy.App.ViewModels;
using Muvy.Data;

namespace Muvy.App;

public partial class MainWindow : Window
{
    private readonly AppServices _services;
    private readonly MainViewModel _viewModel;
    private bool _allowClose;
    private bool _placementRestored;
    private bool _trayHintShown;

    public MainWindow(AppServices services, MainViewModel viewModel)
    {
        InitializeComponent();
        _services = services;
        _viewModel = viewModel;
        DataContext = viewModel;
        Loaded += MainWindow_Loaded;
        Closing += MainWindow_Closing;
        StateChanged += MainWindow_StateChanged;
        viewModel.PropertyChanged += ViewModel_PropertyChanged;
        _services.Player.PropertyChanged += Player_PropertyChanged;
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) CloseOverlays(); };
        PreviewMouseWheel += MainWindow_PreviewMouseWheel;
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        RestorePlacement();
        _services.Dialogs.Owner = this;
        _services.Tray.ShowTrack(_viewModel.Player.CurrentSong?.DisplayTitle, _viewModel.Player.CurrentSong?.DisplayArtist, false);
    }

    public void AttachIntegration()
    {
        _services.Hotkeys.Attach(this);
        _services.Hotkeys.Enable(_services.Settings.GlobalHotkeysEnabled);
        _services.Dialogs.Owner = this;
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!AnimationService.Enabled) return;
        if (e.PropertyName == nameof(MainViewModel.CurrentPage))
        {
            AnimatePage();
        }
        else if (e.PropertyName == nameof(MainViewModel.IsQueueOpen) && _viewModel.IsQueueOpen)
        {
            var translate = AnimationService.EnsureTranslate(QueuePanelHost);
            translate.BeginAnimation(TranslateTransform.XProperty,
                AnimationService.Slide(56, 0, 300, AnimationService.SoftEase));
            QueuePanelHost.BeginAnimation(OpacityProperty,
                AnimationService.Fade(0, 1, 240, AnimationService.SoftEase));
        }
        else if (e.PropertyName == nameof(MainViewModel.IsNowPlayingOpen) && _viewModel.IsNowPlayingOpen)
        {
            AnimationService.PopIn(NowPlayingHost, 0.985, 320);
        }
    }

    private void Player_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!AnimationService.Enabled) return;
        if (e.PropertyName == nameof(PlaybackService.CurrentSong))
        {
            AnimationService.PopIn(PlayerArtwork, 0.85, 340);
            AnimationService.FadeSlideIn(PlayerTrackText, 8, 300);
        }
        else if (e.PropertyName == nameof(PlaybackService.IsPlaying))
        {
            AnimationService.Bounce(PlayerPlayButton, 1.14, 230);
        }
        else if (e.PropertyName == nameof(PlaybackService.IsLiked) && _services.Player.IsLiked)
        {
            AnimationService.Bounce(LikeButton, 1.3, 260);
        }
    }

    private void AnimatePage()
    {
        PageHost.BeginAnimation(OpacityProperty,
            AnimationService.Fade(0, 1, 340, AnimationService.SoftEase));
        PageTranslate.BeginAnimation(TranslateTransform.YProperty,
            AnimationService.Slide(16, 0, 340, AnimationService.SoftEase));
        PageScale.BeginAnimation(ScaleTransform.ScaleXProperty,
            AnimationService.Fade(0.997, 1, 340, AnimationService.SoftEase));
        PageScale.BeginAnimation(ScaleTransform.ScaleYProperty,
            AnimationService.Fade(0.997, 1, 340, AnimationService.SoftEase));
        ScheduleStagger();
    }

    private void ScheduleStagger()
    {
        if (PageContent.Content is not UIElement content) return;
        EventHandler handler = null!;
        handler = (_, _) =>
        {
            PageContent.LayoutUpdated -= handler;
            if (!AnimationService.Enabled || !ReferenceEquals(PageContent.Content, content)) return;
            AnimationService.StaggerIn(content);
        };
        PageContent.LayoutUpdated += handler;
    }

    private void MainWindow_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (!AnimationService.Enabled) return;
        if (Mouse.DirectlyOver is not DependencyObject source) return;

        ScrollViewer? viewer = null;
        for (DependencyObject? cur = source; cur is not null; cur = VisualTreeHelper.GetParent(cur))
        {
            if (cur is TextBoxBase || cur is Slider || cur is Controls.SeekBar || cur is ComboBox) return;
            if (cur.GetType().Name == "Popup") return;
            if (cur is ScrollViewer sv) { viewer = sv; break; }
            if (cur is Window) break;
        }
        if (viewer is null) return;

        double delta = -e.Delta / 120.0 * 56.0;
        double target = viewer.VerticalOffset + delta;
        // At the edge of this scroller, let the event bubble to any outer scroller.
        if (target < -0.01 || target > viewer.ScrollableHeight + 0.01) return;

        e.Handled = true;
        AnimationService.SmoothScrollTo(viewer, target);
    }

    private void CloseOverlays()
    {
        _viewModel.IsQueueOpen = false;
        _viewModel.IsNowPlayingOpen = false;
    }

    private void SeekBar_SeekRequested(object? sender, double seconds) => _viewModel.Player.Seek(seconds);

    private void GlobalSearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            _viewModel.SearchCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            _viewModel.GlobalSearchText = "";
            Keyboard.ClearFocus();
        }
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space && Keyboard.FocusedElement is not System.Windows.Controls.TextBox)
        {
            _viewModel.Player.TogglePlayPause();
            e.Handled = true;
        }
        else if (e.Key == Key.F && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            GlobalSearchBox.Focus();
            GlobalSearchBox.SelectAll();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && (_viewModel.IsNowPlayingOpen || _viewModel.IsQueueOpen))
        {
            CloseOverlays();
            e.Handled = true;
        }
        else if (e.Key == Key.MediaPlayPause) { _viewModel.Player.TogglePlayPause(); e.Handled = true; }
        else if (e.Key == Key.MediaNextTrack) { _viewModel.Player.Next(); e.Handled = true; }
        else if (e.Key == Key.MediaPreviousTrack) { _viewModel.Player.Previous(); e.Handled = true; }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            e.Handled = true;
        }
    }

    private void Minimize_Click(object sender, RoutedEventArgs e)
    {
        if (_services.Settings.MinimizeToTray)
        {
            HideToTray();
        }
        else
        {
            WindowState = WindowState.Minimized;
        }
    }

    private void Maximize_Click(object sender, RoutedEventArgs e) => ToggleMaximize();

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void MainWindow_StateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Maximized)
            MaxHeight = SystemParameters.WorkArea.Height + 12;
        else if (WindowState == WindowState.Normal)
            MaxHeight = double.PositiveInfinity;

        if (WindowState == WindowState.Minimized && _services.Settings.MinimizeToTray)
            HideToTray();
    }

    public void HideToTray()
    {
        SavePlacement();
        Hide();
        if (!_trayHintShown && _services.Settings.ShowNotifications)
        {
            _trayHintShown = true;
            _services.Tray.Notify("Muvy is still running", "Playback continues in the background. Open Muvy from the tray icon.");
        }
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        SavePlacement();
        if (App.IsExiting) return;
        if (_services.Settings.CloseToTray && !_allowClose)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }
        _viewModel.Shutdown();
        _allowClose = true;
        App.RequestExit();
    }

    private void RestorePlacement()
    {
        if (_placementRestored) return;
        _placementRestored = true;
        try
        {
            var placement = _services.SettingsStore.LoadWindow();
            if (!double.IsNaN(placement.Width) && placement.Width >= MinWidth) Width = placement.Width;
            if (!double.IsNaN(placement.Height) && placement.Height >= MinHeight) Height = placement.Height;
            if (!double.IsNaN(placement.Left) && !double.IsNaN(placement.Top))
            {
                var virtualLeft = SystemParameters.VirtualScreenLeft;
                var virtualTop = SystemParameters.VirtualScreenTop;
                var virtualRight = virtualLeft + SystemParameters.VirtualScreenWidth;
                var virtualBottom = virtualTop + SystemParameters.VirtualScreenHeight;
                if (placement.Left >= virtualLeft - 40 && placement.Left < virtualRight - 120 &&
                    placement.Top >= virtualTop - 20 && placement.Top < virtualBottom - 120)
                {
                    Left = placement.Left;
                    Top = placement.Top;
                    WindowStartupLocation = WindowStartupLocation.Manual;
                }
            }
            if (placement.Maximized) WindowState = WindowState.Maximized;
        }
        catch { }
    }

    private void SavePlacement()
    {
        try
        {
            var placement = _services.SettingsStore.LoadWindow();
            if (WindowState == WindowState.Normal)
            {
                placement.Left = Left;
                placement.Top = Top;
                placement.Width = Width;
                placement.Height = Height;
            }
            placement.Maximized = WindowState == WindowState.Maximized;
            _services.SettingsStore.SaveWindow(placement);
        }
        catch { }
    }
}
