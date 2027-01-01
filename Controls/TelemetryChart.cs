using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Gta6Launcher.Controls;

/// <summary>
/// Gráfico de linha/área para telemetria ao vivo (FPS). Desenhado direto no DrawingContext,
/// sem bibliotecas externas, no visual Neon Vice: grade violeta, meta ciano tracejada,
/// curva magenta → âmbar → dourado e preenchimento em degradê.
/// </summary>
public sealed class TelemetryChart : FrameworkElement
{
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
        nameof(Values), typeof(IReadOnlyList<double>), typeof(TelemetryChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Brush), typeof(TelemetryChart),
        new FrameworkPropertyMetadata(Brushes.Cyan, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ShowGridProperty = DependencyProperty.Register(
        nameof(ShowGrid), typeof(bool), typeof(TelemetryChart),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ShowLabelsProperty = DependencyProperty.Register(
        nameof(ShowLabels), typeof(bool), typeof(TelemetryChart),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ShowLastDotProperty = DependencyProperty.Register(
        nameof(ShowLastDot), typeof(bool), typeof(TelemetryChart),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TargetValueProperty = DependencyProperty.Register(
        nameof(TargetValue), typeof(double), typeof(TelemetryChart),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MaxValueProperty = DependencyProperty.Register(
        nameof(MaxValue), typeof(double), typeof(TelemetryChart),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CapacityProperty = DependencyProperty.Register(
        nameof(Capacity), typeof(int), typeof(TelemetryChart),
        new FrameworkPropertyMetadata(60, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty EmptyTextProperty = DependencyProperty.Register(
        nameof(EmptyText), typeof(string), typeof(TelemetryChart),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<double>? Values
    {
        get => (IReadOnlyList<double>?)GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public Brush Stroke
    {
        get => (Brush)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    public bool ShowGrid
    {
        get => (bool)GetValue(ShowGridProperty);
        set => SetValue(ShowGridProperty, value);
    }

    public bool ShowLabels
    {
        get => (bool)GetValue(ShowLabelsProperty);
        set => SetValue(ShowLabelsProperty, value);
    }

    public bool ShowLastDot
    {
        get => (bool)GetValue(ShowLastDotProperty);
        set => SetValue(ShowLastDotProperty, value);
    }

    public double TargetValue
    {
        get => (double)GetValue(TargetValueProperty);
        set => SetValue(TargetValueProperty, value);
    }

    public double MaxValue
    {
        get => (double)GetValue(MaxValueProperty);
        set => SetValue(MaxValueProperty, value);
    }

    public int Capacity
    {
        get => (int)GetValue(CapacityProperty);
        set => SetValue(CapacityProperty, value);
    }

    public string EmptyText
    {
        get => (string)GetValue(EmptyTextProperty);
        set => SetValue(EmptyTextProperty, value);
    }

    private static readonly Typeface Mono = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Color MutedColor = Color.FromRgb(0x9D, 0x8B, 0xD0);
    private static readonly Brush Muted = Freeze(new SolidColorBrush(MutedColor));
    private static readonly Brush Grid = Freeze(new SolidColorBrush(Color.FromArgb(0x47, 0x8C, 0x64, 0xE6)));
    private static readonly Brush GridSoft = Freeze(new SolidColorBrush(Color.FromArgb(0x26, 0x8C, 0x64, 0xE6)));
    private static readonly Brush TargetCyan = Freeze(new SolidColorBrush(Color.FromArgb(0xB3, 0x00, 0xE5, 0xFF)));
    private static readonly Brush TargetText = Freeze(new SolidColorBrush(Color.FromRgb(0x7D, 0xEB, 0xFF)));
    private static readonly Brush DotGold = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xD1, 0x66)));
    private static readonly Brush DotRing = Freeze(new SolidColorBrush(Color.FromRgb(0x0C, 0x06, 0x20)));
    private static readonly Brush Magenta = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0x2E, 0x9A)));

    private static Brush Freeze(Brush b)
    {
        if (b.CanFreeze) b.Freeze();
        return b;
    }

    private static Color FirstColor(Brush? brush)
    {
        if (brush is SolidColorBrush s) return s.Color;
        if (brush is GradientBrush g && g.GradientStops.Count > 0) return g.GradientStops[0].Color;
        return Color.FromRgb(0xFF, 0x2E, 0x9A);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w <= 2 || h <= 2) return;

        var strokeBrush = Stroke ?? Magenta;
        var lineColor = FirstColor(strokeBrush);
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var dpiScale = dpi <= 0 ? 1.0 : dpi;

        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
        try
        {
            double left = ShowLabels ? 34 : 2;
            double bottom = ShowLabels ? 16 : 2;
            double top = 4;
            double right = 4;
            var plot = new Rect(left, top, Math.Max(2, w - left - right), Math.Max(2, h - top - bottom));

            var values = Values;
            var count = values?.Count ?? 0;
            double dataMax = 0;
            for (int i = 0; i < count; i++)
            {
                var v = values![i];
                if (double.IsFinite(v) && v > dataMax) dataMax = v;
            }

            double max = MaxValue > 0 ? MaxValue : NiceMax(dataMax);
            if (max <= 0) max = 60;

            // grade horizontal (3 linhas) + verticais suaves quando há eixo
            if (ShowGrid)
            {
                var pen = new Pen(Grid, 1);
                for (int i = 1; i <= 3; i++)
                {
                    var y = Math.Round(plot.Top + plot.Height * i / 4.0) + 0.5;
                    dc.DrawLine(pen, new Point(plot.Left, y), new Point(plot.Right, y));
                }
                if (ShowLabels)
                {
                    var vpen = new Pen(GridSoft, 1);
                    for (int i = 0; i <= 6; i++)
                    {
                        var x = Math.Round(plot.Left + plot.Width * i / 6.0) + 0.5;
                        dc.DrawLine(vpen, new Point(x, plot.Top), new Point(x, plot.Bottom));
                    }
                }
            }

            if (ShowLabels)
            {
                DrawText(dc, Format(max), new Point(plot.Left - 6, plot.Top - 1), Muted, 9, dpiScale, rightAlign: true);
                DrawText(dc, Format(max / 2), new Point(plot.Left - 6, plot.Top + plot.Height / 2 - 6), Muted, 9, dpiScale, rightAlign: true);
                DrawText(dc, "0", new Point(plot.Left - 6, plot.Bottom - 11), Muted, 9, dpiScale, rightAlign: true);
                DrawText(dc, "-60 s", new Point(plot.Left, plot.Bottom + 2), Muted, 8.5, dpiScale);
                DrawText(dc, "agora", new Point(plot.Right, plot.Bottom + 2), Muted, 8.5, dpiScale, rightAlign: true);
            }

            if (count == 0)
            {
                var empty = EmptyText;
                if (!string.IsNullOrWhiteSpace(empty))
                    DrawText(dc, empty, new Point(plot.Left + plot.Width / 2, plot.Top + plot.Height / 2 - 7), Muted, 11, dpiScale, center: true);
                return;
            }

            // linha de referência (ex.: 60 FPS) em ciano tracejado
            if (TargetValue > 0 && TargetValue < max)
            {
                var ty = plot.Bottom - TargetValue / max * plot.Height;
                var dash = new Pen(TargetCyan, 1) { DashStyle = new DashStyle(new double[] { 4, 4 }, 0) };
                dc.DrawLine(dash, new Point(plot.Left, ty), new Point(plot.Right, ty));
                if (ShowLabels)
                    DrawText(dc, $"meta {Format(TargetValue)} FPS", new Point(plot.Right - 2, ty - 12), TargetText, 8.5, dpiScale, rightAlign: true);
            }

            var capacity = Math.Max(2, Capacity);
            var pts = new Point[count];
            var startSlot = Math.Max(0, capacity - count);
            for (int i = 0; i < count; i++)
            {
                var v = values![i];
                if (!double.IsFinite(v)) v = 0;
                v = Math.Clamp(v, 0, max);
                var slot = startSlot + i;
                var x = plot.Left + plot.Width * slot / (capacity - 1.0);
                var y = plot.Bottom - v / max * plot.Height;
                pts[i] = new Point(x, y);
            }

            var lineGeo = BuildCurve(pts, closed: false, plot.Bottom);
            var areaGeo = BuildCurve(pts, closed: true, plot.Bottom);

            var areaBrush = new LinearGradientBrush(
                Color.FromArgb(0x66, 0xFF, 0xB4, 0x54),
                Color.FromArgb(0x00, 0xFF, 0x2E, 0x9A), 90);
            areaBrush.Freeze();
            dc.DrawGeometry(areaBrush, null, areaGeo);

            var glow = new Pen(new SolidColorBrush(Color.FromArgb(0x40, lineColor.R, lineColor.G, lineColor.B)), 6)
            {
                LineJoin = PenLineJoin.Round,
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            glow.Freeze();
            dc.DrawGeometry(null, glow, lineGeo);

            var linePen = new Pen(strokeBrush, 2.4)
            {
                LineJoin = PenLineJoin.Round,
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            dc.DrawGeometry(null, linePen, lineGeo);

            if (ShowLastDot && pts.Length > 0)
            {
                var last = pts[^1];
                var halo = new SolidColorBrush(Color.FromArgb(0x55, lineColor.R, lineColor.G, lineColor.B));
                halo.Freeze();
                dc.DrawEllipse(halo, null, last, 7.0, 7.0);
                var dotPen = new Pen(DotRing, 2);
                dotPen.Freeze();
                dc.DrawEllipse(DotGold, dotPen, last, 3.6, 3.6);
            }
        }
        finally
        {
            dc.Pop();
        }
    }

    private static StreamGeometry BuildCurve(Point[] pts, bool closed, double bottom)
    {
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            if (closed)
            {
                g.BeginFigure(new Point(pts[0].X, bottom), isFilled: true, isClosed: true);
                g.LineTo(pts[0], false, false);
            }
            else
            {
                g.BeginFigure(pts[0], isFilled: false, isClosed: false);
            }

            if (pts.Length == 1)
            {
                g.LineTo(new Point(pts[0].X, pts[0].Y), true, true);
            }
            else if (pts.Length == 2)
            {
                g.LineTo(pts[1], true, true);
            }
            else
            {
                for (int i = 1; i < pts.Length - 1; i++)
                {
                    var mid = new Point((pts[i].X + pts[i + 1].X) / 2, (pts[i].Y + pts[i + 1].Y) / 2);
                    g.QuadraticBezierTo(pts[i], mid, true, true);
                }
                g.LineTo(pts[^1], true, true);
            }

            if (closed)
            {
                g.LineTo(new Point(pts[^1].X, bottom), false, false);
            }
        }
        geo.Freeze();
        return geo;
    }

    private static void DrawText(DrawingContext dc, string text, Point origin, Brush brush, double size, double dpi,
        bool rightAlign = false, bool center = false)
    {
        if (string.IsNullOrEmpty(text)) return;
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, size, brush, dpi);
        var x = origin.X;
        if (rightAlign) x -= ft.Width;
        else if (center) x -= ft.Width / 2;
        dc.DrawText(ft, new Point(x, origin.Y));
    }

    private static string Format(double v) => v >= 100 ? v.ToString("0", CultureInfo.InvariantCulture) : v.ToString("0.#", CultureInfo.InvariantCulture);

    private static double NiceMax(double dataMax)
    {
        if (dataMax <= 0) return 60;
        double[] steps = { 30, 60, 90, 120, 144, 165, 240, 360, 480, 600 };
        foreach (var s in steps)
            if (dataMax * 1.12 <= s) return s;
        return Math.Ceiling(dataMax * 1.15 / 60.0) * 60.0;
    }
}
