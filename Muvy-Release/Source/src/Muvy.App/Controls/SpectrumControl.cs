using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Muvy.Audio;

namespace Muvy.App.Controls;

/// <summary>48-bar audio spectrum driven by the real playback output.</summary>
public sealed class SpectrumControl : FrameworkElement
{
    public static readonly DependencyProperty EngineProperty = DependencyProperty.Register(
        nameof(Engine), typeof(AudioEngine), typeof(SpectrumControl), new PropertyMetadata(null, OnEngineChanged));

    public static readonly DependencyProperty BarBrushProperty = DependencyProperty.Register(
        nameof(BarBrush), typeof(Brush), typeof(SpectrumControl),
        new FrameworkPropertyMetadata(Brushes.MediumPurple, FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly DispatcherTimer _timer;
    private float[] _smoothed = new float[48];

    public SpectrumControl()
    {
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        _timer.Tick += (_, _) => { Smooth(); InvalidateVisual(); };
        Loaded += (_, _) => _timer.Start();
        Unloaded += (_, _) => _timer.Stop();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) _timer.Start(); else _timer.Stop();
        };
    }

    public AudioEngine? Engine
    {
        get => (AudioEngine?)GetValue(EngineProperty);
        set => SetValue(EngineProperty, value);
    }

    public Brush BarBrush
    {
        get => (Brush)GetValue(BarBrushProperty);
        set => SetValue(BarBrushProperty, value);
    }

    private static void OnEngineChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SpectrumControl control) control.InvalidateVisual();
    }

    private void Smooth()
    {
        var bands = Engine?.Visualizer.Bands;
        for (int i = 0; i < _smoothed.Length; i++)
        {
            var target = bands is not null && i < bands.Length ? bands[i] : 0;
            _smoothed[i] = Math.Max(target, _smoothed[i] * 0.82f);
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth;
        double height = ActualHeight;
        if (width <= 0 || height <= 0) return;
        var barBrush = BarBrush ?? Brushes.MediumPurple;
        int count = _smoothed.Length;
        double gap = Math.Max(2, width / 220);
        double barWidth = Math.Max(2, (width - gap * (count + 1)) / count);
        for (int i = 0; i < count; i++)
        {
            double value = _smoothed[i];
            double barHeight = Math.Max(3, value * height);
            var x = gap + i * (barWidth + gap);
            var y = height - barHeight;
            var brush = barBrush;
            dc.DrawRoundedRectangle(brush, null, new Rect(x, y, barWidth, barHeight), barWidth / 2, barWidth / 2);
        }
    }
}
