using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Muvy.App.Services;
using Muvy.App.ViewModels;

namespace Muvy.App.Views;

public partial class NowPlayingView : UserControl
{
    public NowPlayingView()
    {
        InitializeComponent();
        Loaded += NowPlayingView_Loaded;
        Unloaded += NowPlayingView_Unloaded;
    }

    // Gentle ambient "breathing" on the blurred backdrop artwork.
    private void NowPlayingView_Loaded(object sender, RoutedEventArgs e)
    {
        if (!AnimationService.Enabled) return;
        var anim = new DoubleAnimation(1.3, 1.38, TimeSpan.FromSeconds(7))
        {
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever
        };
        BackdropScale.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
        BackdropScale.BeginAnimation(ScaleTransform.ScaleYProperty, anim.Clone());
    }

    private void NowPlayingView_Unloaded(object sender, RoutedEventArgs e)
    {
        BackdropScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        BackdropScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        BackdropScale.ScaleX = 1.3;
        BackdropScale.ScaleY = 1.3;
    }

    private void SeekBar_SeekRequested(object? sender, double seconds)
    {
        if (DataContext is MainViewModel vm) vm.Player.Seek(seconds);
    }
}
