using System.Windows;
using System.Windows.Media;

namespace Gta6Launcher.Controls;

/// <summary>Anel de progresso circular (verificações do Início) com gradiente verde → ciano.</summary>
public sealed class RingProgress : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(RingProgress),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(RingProgress),
        new FrameworkPropertyMetadata(6.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ThicknessProperty = DependencyProperty.Register(
        nameof(Thickness), typeof(double), typeof(RingProgress),
        new FrameworkPropertyMetadata(7.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StartColorProperty = DependencyProperty.Register(
        nameof(StartColor), typeof(Color), typeof(RingProgress),
        new FrameworkPropertyMetadata(Color.FromRgb(0x39, 0xFF, 0x88), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty EndColorProperty = DependencyProperty.Register(
        nameof(EndColor), typeof(Color), typeof(RingProgress),
        new FrameworkPropertyMetadata(Color.FromRgb(0x00, 0xE5, 0xFF), FrameworkPropertyMetadataOptions.AffectsRender));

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

    public double Thickness
    {
        get => (double)GetValue(ThicknessProperty);
        set => SetValue(ThicknessProperty, value);
    }

    public Color StartColor
    {
        get => (Color)GetValue(StartColorProperty);
        set => SetValue(StartColorProperty, value);
    }

    public Color EndColor
    {
        get => (Color)GetValue(EndColorProperty);
        set => SetValue(EndColorProperty, value);
    }

    private static readonly Brush Track = Freeze(new SolidColorBrush(Color.FromArgb(0x4D, 0x8C, 0x64, 0xE6)));

    private static Brush Freeze(Brush b)
    {
        if (b.CanFreeze) b.Freeze();
        return b;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w <= 2 || h <= 2) return;

        double t = Math.Max(1, Thickness);
        double size = Math.Min(w, h);
        double r = (size - t) / 2.0 - 0.5;
        if (r <= 1) return;
        var center = new Point(w / 2.0, h / 2.0);

        dc.DrawEllipse(null, new Pen(Track, t), center, r, r);

        double max = Maximum <= 0 ? 1 : Maximum;
        double frac = Math.Clamp(Value / max, 0, 1);
        if (frac <= 0.0001) return;

        var brush = new LinearGradientBrush(StartColor, EndColor, new Point(0.15, 0.05), new Point(0.9, 0.95));
        brush.Freeze();

        if (frac >= 0.9995)
        {
            dc.DrawEllipse(null, new Pen(brush, t), center, r, r);
            return;
        }

        double angle = frac * Math.PI * 2.0;
        var start = new Point(center.X, center.Y - r);
        var end = new Point(center.X + r * Math.Sin(angle), center.Y - r * Math.Cos(angle));

        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(start, false, false);
            g.ArcTo(end, new Size(r, r), 0, frac > 0.5, SweepDirection.Clockwise, true, false);
        }
        geo.Freeze();
        var pen = new Pen(brush, t) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        dc.DrawGeometry(null, pen, geo);
    }
}
