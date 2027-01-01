using System.Windows;
using System.Windows.Media;

namespace Gta6Launcher.Controls;

/// <summary>Barra segmentada com segmentos inclinados (estilo Neon Vice) usada nas métricas.</summary>
public sealed class SegmentedBar : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(SegmentedBar),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(SegmentedBar),
        new FrameworkPropertyMetadata(100.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(SegmentedBar),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SegmentsProperty = DependencyProperty.Register(
        nameof(Segments), typeof(int), typeof(SegmentedBar),
        new FrameworkPropertyMetadata(14, FrameworkPropertyMetadataOptions.AffectsRender));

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

    public Brush? Fill
    {
        get => (Brush?)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public int Segments
    {
        get => (int)GetValue(SegmentsProperty);
        set => SetValue(SegmentsProperty, value);
    }

    private static readonly Brush TrackFallback = Freeze(new SolidColorBrush(Color.FromArgb(0x47, 0x78, 0x54, 0xD2)));
    private static readonly Brush FillFallback = Freeze(new SolidColorBrush(Color.FromRgb(0x00, 0xE5, 0xFF)));

    private static Brush Freeze(Brush b)
    {
        if (b.CanFreeze) b.Freeze();
        return b;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w <= 1 || h <= 1) return;

        int n = Math.Max(1, Segments);
        const double gap = 2.0;
        double segW = (w - gap * (n - 1)) / n;
        if (segW <= 0.5) return;

        double max = Maximum <= 0 ? 100 : Maximum;
        var pct = Math.Clamp(Value / max, 0, 1);
        int lit = pct <= 0 ? 0 : Math.Min(n, (int)Math.Ceiling(pct * n - 1e-9));

        var track = TrackFallback;
        var fill = Fill ?? FillFallback;
        double skew = h * 0.34;

        for (int i = 0; i < n; i++)
        {
            double x = i * (segW + gap);
            var geo = new StreamGeometry();
            using (var g = geo.Open())
            {
                g.BeginFigure(new Point(x + skew, 0), true, true);
                g.LineTo(new Point(x + segW + skew, 0), true, false);
                g.LineTo(new Point(x + segW, h), true, false);
                g.LineTo(new Point(x, h), true, false);
            }
            geo.Freeze();
            dc.DrawGeometry(i < lit ? fill : track, null, geo);
        }
    }
}
