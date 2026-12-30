using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Gta6Launcher.Services;

namespace Gta6Launcher.Controls;

/// <summary>
/// Gráfico de barras agrupadas "Qualidade × FPS relativo" para os perfis rápidos do BRLauncher.
/// Cada perfil tem duas barras: qualidade (índice 0–100, na cor do perfil) e FPS relativo
/// (multiplicador estimado em relação ao perfil Desempenho = 1,0×, em ciano do tema).
/// </summary>
public sealed class ProfileQualityChart : FrameworkElement
{
    public static readonly DependencyProperty MetricsProperty = DependencyProperty.Register(
        nameof(Metrics), typeof(IReadOnlyList<ProfileQualityMetric>), typeof(ProfileQualityChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FpsBrushProperty = DependencyProperty.Register(
        nameof(FpsBrush), typeof(Brush), typeof(ProfileQualityChart),
        new FrameworkPropertyMetadata(Brushes.Cyan, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<ProfileQualityMetric>? Metrics
    {
        get => (IReadOnlyList<ProfileQualityMetric>?)GetValue(MetricsProperty);
        set => SetValue(MetricsProperty, value);
    }

    public Brush FpsBrush
    {
        get => (Brush)GetValue(FpsBrushProperty);
        set => SetValue(FpsBrushProperty, value);
    }

    private static readonly Typeface Mono = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Typeface Label = new(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Brush Muted = Freeze(new SolidColorBrush(Color.FromRgb(0x7D, 0x82, 0x8F)));
    private static readonly Brush Text = Freeze(new SolidColorBrush(Color.FromRgb(0xF4, 0xF5, 0xF7)));
    private static readonly Brush Baseline = Freeze(new SolidColorBrush(Color.FromArgb(0x99, 0x2A, 0x2E, 0x38)));
    private static readonly Brush Grid = Freeze(new SolidColorBrush(Color.FromArgb(0x40, 0x22, 0x25, 0x2D)));
    private static readonly Brush ActiveFill = Freeze(new SolidColorBrush(Color.FromArgb(0x14, 0x22, 0xD3, 0xEE)));
    private static readonly Brush ActiveBorder = Freeze(new SolidColorBrush(Color.FromArgb(0xB3, 0x22, 0xD3, 0xEE)));

    private static Brush Freeze(Brush b)
    {
        if (b.CanFreeze) b.Freeze();
        return b;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w <= 4 || h <= 4) return;

        var dpiRaw = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var dpi = dpiRaw <= 0 ? 1.0 : dpiRaw;
        var fpsBrush = FpsBrush ?? Brushes.Cyan;
        var fpsColor = fpsBrush is SolidColorBrush fsb ? fsb.Color : Color.FromRgb(0x22, 0xD3, 0xEE);

        var metrics = Metrics;
        if (metrics == null || metrics.Count == 0)
        {
            DrawText(dc, "Sem dados de perfis.", new Point(w / 2, h / 2 - 7), Muted, 11, dpi, center: true);
            return;
        }

        const double top = 24;
        const double bottomLabel = 42;
        const double sides = 8;
        var plotTop = top;
        var plotBottom = Math.Max(plotTop + 20, h - bottomLabel);
        var plotHeight = plotBottom - plotTop;
        var groupW = (w - sides * 2) / metrics.Count;
        var barW = Math.Clamp(groupW * 0.20, 10, 30);
        var barGap = Math.Clamp(barW * 0.24, 3, 8);
        var maxFps = metrics.Max(m => m.FpsFactor);
        if (maxFps <= 0) maxFps = 1;

        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
        try
        {
            // linhas de referência suaves (25%, 50%, 75%, 100% da altura)
            var gridPen = new Pen(Grid, 1);
            for (int i = 1; i <= 4; i++)
            {
                var y = Math.Round(plotTop + plotHeight * (1 - i / 4.0)) + 0.5;
                dc.DrawLine(gridPen, new Point(sides, y), new Point(w - sides, y));
            }

            for (int i = 0; i < metrics.Count; i++)
            {
                var m = metrics[i];
                var center = sides + groupW * (i + 0.5);
                var maxBarH = plotHeight - 20; // espaço para o rótulo de valor acima da barra
                var baseY = plotBottom;

                if (m.Active)
                {
                    var box = new Rect(center - groupW * 0.44, plotTop - 18, groupW * 0.88, plotBottom - plotTop + bottomLabel - 6);
                    dc.DrawRoundedRectangle(ActiveFill, new Pen(ActiveBorder, 1), box, 8, 8);
                    DrawText(dc, "ATIVO", new Point(center, plotTop - 15), ActiveBorder, 8.5, dpi, center: true, bold: true);
                }

                // barra de qualidade (cor do perfil)
                var qH = Math.Max(2, plotHeight * Math.Clamp(m.Quality / 100.0, 0, 1) * 0.9);
                var qX = center - barGap / 2 - barW;
                var qRect = new Rect(qX, baseY - qH, barW, qH);
                var qColor = m.Color;
                var qLight = Lighten(qColor, 0.35);
                var qBrush = new LinearGradientBrush(qLight, qColor, 90);
                qBrush.Freeze();
                dc.DrawRoundedRectangle(qBrush, null, qRect, 3, 3);
                DrawText(dc, m.Quality.ToString("0", CultureInfo.InvariantCulture), new Point(qX + barW / 2, baseY - qH - 15), Frozen(qLight), 10, dpi, center: true);

                // barra de FPS relativo (ciano do tema)
                var fH = Math.Max(2, plotHeight * Math.Clamp(m.FpsFactor / maxFps, 0, 1) * 0.9);
                var fX = center + barGap / 2;
                var fRect = new Rect(fX, baseY - fH, barW, fH);
                var fTop = Lighten(fpsColor, 0.4);
                var fBrush = new LinearGradientBrush(fTop, fpsColor, 90);
                fBrush.Freeze();
                dc.DrawRoundedRectangle(fBrush, null, fRect, 3, 3);
                DrawText(dc, m.FpsFactor.ToString("0.00", CultureInfo.InvariantCulture).Replace('.', ',') + "×",
                    new Point(fX + barW / 2, baseY - fH - 15), Frozen(fTop), 9.5, dpi, center: true);

                // linha de base
                dc.DrawLine(new Pen(Baseline, 1), new Point(center - groupW * 0.42, baseY + 0.5), new Point(center + groupW * 0.42, baseY + 0.5));

                // nome do perfil + resumo (resolução interna e preset)
                var nameBrush = m.Active ? ActiveBorder : Frozen(Lighten(qColor, 0.55));
                DrawText(dc, m.ShortName, new Point(center, baseY + 7), nameBrush, 11.5, dpi, center: true, label: true);
                DrawText(dc, m.Subtitle, new Point(center, baseY + 22), Muted, 8.5, dpi, center: true);
            }
        }
        finally
        {
            dc.Pop();
        }
    }

    private static Brush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private static Color Lighten(Color c, double amount)
    {
        byte L(byte v) => (byte)Math.Clamp((int)Math.Round(v + (255 - v) * amount), 0, 255);
        return Color.FromRgb(L(c.R), L(c.G), L(c.B));
    }

    private static void DrawText(DrawingContext dc, string text, Point origin, Brush brush, double size, double dpi,
        bool center = false, bool bold = false, bool label = false)
    {
        if (string.IsNullOrEmpty(text)) return;
        var face = label ? Label : (bold ? new Typeface(Mono.FontFamily, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal) : Mono);
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, brush, dpi);
        var x = center ? origin.X - ft.Width / 2 : origin.X;
        dc.DrawText(ft, new Point(x, origin.Y));
    }
}
