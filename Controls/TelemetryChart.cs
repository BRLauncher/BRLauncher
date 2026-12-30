using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Gta6Launcher.Controls;

/// <summary>
/// Gráfico de linha/área para telemetria ao vivo (FPS). Desenhado direto no DrawingContext,
/// sem bibliotecas externas, usando as cores do tema (Stroke) e a paleta do BRLauncher.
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

    private static readonly Typeface Mono = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Brush Muted = Freeze(new SolidColorBrush(Color.FromRgb(0x7D, 0x82, 0x8F)));
    private static readonly Brush Grid = Freeze(new SolidColorBrush(Color.FromArgb(0x44, 0x22, 0x25, 0x2D)));
    private static readonly Brush GridSoft = Freeze(new SolidColorBrush(Color.FromArgb(0x22, 0x22, 0x25, 0x2D)));
    private static readonly Brush Warn = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xB4, 0x54)));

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

        var strokeBrush = Stroke ?? Brushes.Cyan;
        var color = strokeBrush is SolidColorBrush scb ? scb.Color : Color.FromRgb(0x22, 0xD3, 0xEE);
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

            // grade horizontal (4 faixas) + verticais suaves (6 colunas)
            if (ShowGrid)
            {
                var pen = new Pen(Grid, 1);
                for (int i = 0; i <= 4; i++)
                {
                    var y = Math.Round(plot.Top + plot.Height * i / 4.0) + 0.5;
                    dc.DrawLine(pen, new Point(plot.Left, y), new Point(plot.Right, y));
                }
                var vpen = new Pen(GridSoft, 1);
                for (int i = 0; i <= 6; i++)
                {
                    var x = Math.Round(plot.Left + plot.Width * i / 6.0) + 0.5;
                    dc.DrawLine(vpen, new Point(x, plot.Top), new Point(x, plot.Bottom));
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

            // linha de referência (ex.: 60 FPS)
            if (TargetValue > 0 && TargetValue < max)
            {
                var ty = plot.Bottom - TargetValue / max * plot.Height;
                var dash = new Pen(Warn, 1) { DashStyle = new DashStyle(new double[] { 4, 4 }, 0) };
                dc.DrawLine(dash, new Point(plot.Left, ty), new Point(plot.Right, ty));
                DrawText(dc, Format(TargetValue), new Point(plot.Right - 2, ty - 12), Warn, 8.5, dpiScale, rightAlign: true);
            }

            // pontos (mais recente à direita; a janela tem Capacity amostras)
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
                Color.FromArgb(0x66, color.R, color.G, color.B),
                Color.FromArgb(0x00, color.R, color.G, color.B), 90);
            areaBrush.Freeze();
            dc.DrawGeometry(areaBrush, null, areaGeo);

            var glow = new Pen(new SolidColorBrush(Color.FromArgb(0x33, color.R, color.G, color.B)), 6)
            {
                LineJoin = PenLineJoin.Round,
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            glow.Freeze();
            dc.DrawGeometry(null, glow, lineGeo);

            var linePen = new Pen(strokeBrush, 2)
            {
                LineJoin = PenLineJoin.Round,
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            dc.DrawGeometry(null, linePen, lineGeo);

            if (ShowLastDot && pts.Length > 0)
            {
                var last = pts[^1];
                var halo = new SolidColorBrush(Color.FromArgb(0x44, color.R, color.G, color.B));
                halo.Freeze();
                dc.DrawEllipse(halo, null, last, 6.5, 6.5);
                dc.DrawEllipse(strokeBrush, null, last, 3.2, 3.2);
                dc.DrawEllipse(Brushes.White, null, last, 1.2, 1.2);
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
                // um único ponto: pequeno traço horizontal para aparecer na linha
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
