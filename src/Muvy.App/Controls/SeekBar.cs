using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Muvy.App.Controls;

/// <summary>A lightweight seek bar that does not fight the playback timer.</summary>
public sealed class SeekBar : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(SeekBar),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(SeekBar),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(
        nameof(TrackBrush), typeof(Brush), typeof(SeekBar),
        new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FillBrushProperty = DependencyProperty.Register(
        nameof(FillBrush), typeof(Brush), typeof(SeekBar),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    private bool _dragging;
    private double _dragValue;

    public SeekBar()
    {
        Cursor = Cursors.Hand;
        Height = 20;
        MouseLeftButtonDown += OnDown;
        MouseMove += OnMove;
        MouseLeftButtonUp += OnUp;
        LostMouseCapture += (_, _) => { _dragging = false; InvalidateVisual(); };
        MouseEnter += (_, _) => InvalidateVisual();
        MouseLeave += (_, _) => InvalidateVisual();
    }

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public Brush TrackBrush
    {
        get => (Brush)GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    public Brush FillBrush
    {
        get => (Brush)GetValue(FillBrushProperty);
        set => SetValue(FillBrushProperty, value);
    }

    public event EventHandler<double>? SeekRequested;

    private double DisplayValue => _dragging ? _dragValue : Value;

    private double ValueFromX(double x)
    {
        if (ActualWidth <= 0) return 0;
        return Math.Clamp(x / ActualWidth, 0, 1) * Math.Max(0, Maximum);
    }

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        _dragging = true;
        _dragValue = ValueFromX(e.GetPosition(this).X);
        CaptureMouse();
        InvalidateVisual();
        e.Handled = true;
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        if (!_dragging) return;
        _dragValue = ValueFromX(e.GetPosition(this).X);
        InvalidateVisual();
    }

    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        ReleaseMouseCapture();
        var target = _dragValue;
        InvalidateVisual();
        SeekRequested?.Invoke(this, target);
        e.Handled = true;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var width = ActualWidth;
        var height = ActualHeight;
        if (width <= 0 || height <= 0) return;
        bool hover = IsMouseOver || _dragging;
        double barHeight = hover ? 6 : 4;
        double y = (height - barHeight) / 2;
        var track = new Rect(0, y, width, barHeight);
        dc.DrawRoundedRectangle(TrackBrush, null, track, barHeight / 2, barHeight / 2);
        double max = Math.Max(0.0001, Maximum);
        double fraction = Math.Clamp(DisplayValue / max, 0, 1);
        if (fraction > 0)
        {
            var fill = new Rect(0, y, Math.Max(barHeight, width * fraction), barHeight);
            dc.DrawRoundedRectangle(FillBrush, null, fill, barHeight / 2, barHeight / 2);
        }
        if (hover)
        {
            double thumbX = Math.Clamp(width * fraction, 6, width - 6);
            dc.DrawEllipse(FillBrush, null, new Point(thumbX, height / 2), 6, 6);
        }
    }
}
