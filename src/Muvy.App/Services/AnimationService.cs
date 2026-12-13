using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Muvy.App.Services;

/// <summary>
/// Central motion helpers. Only Opacity/RenderTransform are animated (GPU-friendly,
/// no layout thrash), with eased durations tuned to feel smooth at 60fps.
/// All entry points no-op when the user disabled animations in Settings.
/// </summary>
public static class AnimationService
{
    public static Func<bool> IsEnabled { get; set; } = () => true;
    public static bool Enabled => IsEnabled();

    public static readonly IEasingFunction StandardEase = new CubicEase { EasingMode = EasingMode.EaseOut };
    public static readonly IEasingFunction SoftEase = new QuarticEase { EasingMode = EasingMode.EaseOut };
    public static readonly IEasingFunction PopEase = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 };

    public static DoubleAnimation Fade(double from, double to, int ms, IEasingFunction? ease = null, int delayMs = 0)
        => new(from, to, TimeSpan.FromMilliseconds(ms))
        {
            EasingFunction = ease ?? StandardEase,
            BeginTime = delayMs > 0 ? TimeSpan.FromMilliseconds(delayMs) : null
        };

    public static DoubleAnimation Slide(double from, double to, int ms, IEasingFunction? ease = null, int delayMs = 0)
        => Fade(from, to, ms, ease, delayMs);

    /// <summary>Returns the element's ScaleTransform, installing/wrapping one if needed.</summary>
    public static ScaleTransform EnsureScale(FrameworkElement el, double initial = 1)
    {
        el.RenderTransformOrigin = new Point(0.5, 0.5);
        if (el is Window)
        {
            // Window rejects most transforms at assignment time (only MatrixTransform /
            // matrix-only groups pass its coerce). Assign a matrix-only group first,
            // then add the scale child afterwards — coerce does not re-run on mutation.
            if (el.RenderTransform is TransformGroup existingGroup)
            {
                foreach (var child in existingGroup.Children)
                    if (child is ScaleTransform found) return found;
                var addedScale = new ScaleTransform(initial, initial);
                existingGroup.Children.Add(addedScale);
                return addedScale;
            }
            var windowGroup = new TransformGroup();
            if (el.RenderTransform is Transform current) windowGroup.Children.Add(current);
            el.RenderTransform = windowGroup;
            var windowScale = new ScaleTransform(initial, initial);
            windowGroup.Children.Add(windowScale);
            return windowScale;
        }
        switch (el.RenderTransform)
        {
            case ScaleTransform st:
                return st;
            case TransformGroup group:
                foreach (var child in group.Children)
                    if (child is ScaleTransform existing) return existing;
                var added = new ScaleTransform(initial, initial);
                group.Children.Add(added);
                return added;
            case null:
                var created = new ScaleTransform(initial, initial);
                el.RenderTransform = created;
                return created;
            default:
                // Preserve any existing transform (e.g. a Window's default MatrixTransform —
                // Window only accepts TransformGroup replacements) and append our scale.
                var wrapped = new TransformGroup();
                wrapped.Children.Add(el.RenderTransform);
                var s = new ScaleTransform(initial, initial);
                wrapped.Children.Add(s);
                el.RenderTransform = wrapped;
                return s;
        }
    }

    /// <summary>Returns the element's TranslateTransform, installing/wrapping one if needed.</summary>
    public static TranslateTransform EnsureTranslate(FrameworkElement el)
    {
        el.RenderTransformOrigin = new Point(0.5, 0.5);
        if (el is Window)
        {
            if (el.RenderTransform is TransformGroup existingGroup)
            {
                foreach (var child in existingGroup.Children)
                    if (child is TranslateTransform found) return found;
                var addedTranslate = new TranslateTransform();
                existingGroup.Children.Add(addedTranslate);
                return addedTranslate;
            }
            var windowGroup = new TransformGroup();
            if (el.RenderTransform is Transform current) windowGroup.Children.Add(current);
            el.RenderTransform = windowGroup;
            var windowTranslate = new TranslateTransform();
            windowGroup.Children.Add(windowTranslate);
            return windowTranslate;
        }
        switch (el.RenderTransform)
        {
            case TranslateTransform tt:
                return tt;
            case TransformGroup group:
                foreach (var child in group.Children)
                    if (child is TranslateTransform existing) return existing;
                var added = new TranslateTransform();
                group.Children.Add(added);
                return added;
            case null:
                var created = new TranslateTransform();
                el.RenderTransform = created;
                return created;
            default:
                var wrapped = new TransformGroup();
                wrapped.Children.Add(el.RenderTransform);
                var t = new TranslateTransform();
                wrapped.Children.Add(t);
                el.RenderTransform = wrapped;
                return t;
        }
    }

    /// <summary>Scale + fade entrance (dialogs, artwork, overlays).</summary>
    public static void PopIn(FrameworkElement el, double fromScale = 0.92, int ms = 280, double fromOpacity = 0)
    {
        if (!Enabled) return;
        // Local scale stays 1: the animation's From value provides the entrance
        // offset, and FillBehavior.Stop correctly returns to the local 1 afterwards.
        var scale = EnsureScale(el);
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, Fade(fromScale, 1, ms, PopEase));
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, Fade(fromScale, 1, ms, PopEase));
        el.BeginAnimation(UIElement.OpacityProperty, Fade(fromOpacity, 1, Math.Min(ms, 200), SoftEase));
    }

    /// <summary>Fade + rise entrance.</summary>
    public static void FadeSlideIn(UIElement el, double fromY = 10, int ms = 300, int delayMs = 0)
    {
        if (!Enabled || el is not FrameworkElement fe) return;
        var translate = EnsureTranslate(fe);
        translate.BeginAnimation(TranslateTransform.YProperty, Slide(fromY, 0, ms, SoftEase, delayMs));
        el.BeginAnimation(UIElement.OpacityProperty, Fade(0, 1, ms, SoftEase, delayMs));
    }

    /// <summary>Quick scale bounce (play/pause toggle, like button).</summary>
    public static void Bounce(FrameworkElement el, double peak = 1.15, int ms = 220)
    {
        if (!Enabled) return;
        var scale = EnsureScale(el);
        var frames = new DoubleAnimationUsingKeyFrames();
        frames.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        frames.KeyFrames.Add(new EasingDoubleKeyFrame(peak, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms * 0.4)))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
        frames.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        });
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, frames);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, frames.Clone());
    }

    /// <summary>
    /// Cascades the direct children of the first panel found under <paramref name="root"/>:
    /// each eligible child fades/rises with a small stagger. Children with their own
    /// opacity or transform are left alone so bound values are never fought.
    /// </summary>
    public static void StaggerIn(DependencyObject root, int maxItems = 16, int staggerMs = 24)
    {
        if (!Enabled) return;
        var panel = FindFirstPanel(root, 0);
        if (panel is null) return;

        int delay = 0, animated = 0;
        foreach (var child in LogicalChildren(panel))
        {
            if (animated >= maxItems) break;
            if (child is not FrameworkElement fe) continue;
            if (fe.Visibility != Visibility.Visible) continue;
            if (fe.RenderTransform is not null) continue;
            if (fe.GetValue(UIElement.OpacityProperty) is double op && op != 1.0) continue;
            delay += staggerMs;
            FadeSlideIn(fe, 12, 320, delay);
            animated++;
        }
    }

    private static Panel? FindFirstPanel(DependencyObject node, int depth)
    {
        if (depth > 8) return null;
        if (node is Panel panel) return panel;
        int count = VisualTreeHelper.GetChildrenCount(node);
        for (int i = 0; i < count; i++)
        {
            var found = FindFirstPanel(VisualTreeHelper.GetChild(node, i), depth + 1);
            if (found is not null) return found;
        }
        return null;
    }

    private static IEnumerable<DependencyObject> LogicalChildren(DependencyObject parent)
    {
        int count = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
            yield return VisualTreeHelper.GetChild(parent, i);
    }

    // ---- Toggle switch thumb slide ----------------------------------------------------
    // The ToggleSwitch template's thumb position is driven by setters (resting state);
    // this class handler animates Margin on Checked/Unchecked. It is safe when a bound
    // CheckBox fires before its template is applied (FindName returns null -> skip).

    private static bool _toggleAnimationsRegistered;

    public static void RegisterToggleAnimations()
    {
        if (_toggleAnimationsRegistered) return;
        _toggleAnimationsRegistered = true;
        EventManager.RegisterClassHandler(typeof(CheckBox), CheckBox.CheckedEvent, new RoutedEventHandler(OnToggleChanged));
        EventManager.RegisterClassHandler(typeof(CheckBox), CheckBox.UncheckedEvent, new RoutedEventHandler(OnToggleChanged));
    }

    private static void OnToggleChanged(object sender, RoutedEventArgs e)
    {
        if (!Enabled || sender is not CheckBox cb) return;
        if (cb.Template?.FindName("thumb", cb) is not FrameworkElement thumb) return;
        double to = cb.IsChecked == true ? 21 : 3;
        double from = cb.IsChecked == true ? 3 : 21;
        var anim = new ThicknessAnimation(new Thickness(from, 0, 0, 0), new Thickness(to, 0, 0, 0), TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        thumb.BeginAnimation(FrameworkElement.MarginProperty, anim);
    }

    // ---- Smooth mouse-wheel scrolling -------------------------------------------------

    private sealed class ScrollAnimation
    {
        public required ScrollViewer Viewer;
        public double From;
        public double To;
        public long StartedAt;
        public int DurationMs = 170;
    }

    private static readonly Dictionary<ScrollViewer, ScrollAnimation> ScrollAnimations = new();
    private static bool _scrollTicking;

    /// <summary>Animates a ScrollViewer offset to an absolute target with eased motion.</summary>
    public static void SmoothScrollTo(ScrollViewer viewer, double targetOffset)
    {
        targetOffset = Math.Clamp(targetOffset, 0, Math.Max(0, viewer.ScrollableHeight));
        var anim = new ScrollAnimation
        {
            Viewer = viewer,
            From = viewer.VerticalOffset,
            To = targetOffset,
            StartedAt = Stopwatch.GetTimestamp()
        };
        ScrollAnimations[viewer] = anim;
        if (!_scrollTicking)
        {
            _scrollTicking = true;
            CompositionTarget.Rendering += OnScrollTick;
        }
    }

    private static void OnScrollTick(object? sender, EventArgs e)
    {
        if (ScrollAnimations.Count == 0)
        {
            CompositionTarget.Rendering -= OnScrollTick;
            _scrollTicking = false;
            return;
        }

        var now = Stopwatch.GetTimestamp();
        var finished = new List<ScrollViewer>();
        foreach (var (viewer, anim) in ScrollAnimations)
        {
            double t = (now - anim.StartedAt) / (double)Stopwatch.Frequency * 1000.0 / anim.DurationMs;
            if (t >= 1)
            {
                viewer.ScrollToVerticalOffset(anim.To);
                finished.Add(viewer);
            }
            else
            {
                double eased = 1 - Math.Pow(1 - t, 3); // cubic ease-out
                viewer.ScrollToVerticalOffset(anim.From + (anim.To - anim.From) * eased);
            }
        }
        foreach (var viewer in finished) ScrollAnimations.Remove(viewer);
        if (ScrollAnimations.Count == 0)
        {
            CompositionTarget.Rendering -= OnScrollTick;
            _scrollTicking = false;
        }
    }
}
