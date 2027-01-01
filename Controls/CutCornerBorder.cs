using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Gta6Launcher.Controls;

/// <summary>
/// Painel/borda com cantos cortados em diagonal (estilo Neon Vice), usado nos templates
/// de cartões, botões e etiquetas. Desenha fundo + borda e recorta o conteúdo.
/// </summary>
public sealed class CutCornerBorder : Decorator
{
    public static readonly DependencyProperty BackgroundProperty = DependencyProperty.Register(
        nameof(Background), typeof(Brush), typeof(CutCornerBorder),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BorderBrushProperty = DependencyProperty.Register(
        nameof(BorderBrush), typeof(Brush), typeof(CutCornerBorder),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BorderThicknessProperty = DependencyProperty.Register(
        nameof(BorderThickness), typeof(double), typeof(CutCornerBorder),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CutSizeProperty = DependencyProperty.Register(
        nameof(CutSize), typeof(double), typeof(CutCornerBorder),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CutTopLeftProperty = DependencyProperty.Register(
        nameof(CutTopLeft), typeof(bool), typeof(CutCornerBorder),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CutTopRightProperty = DependencyProperty.Register(
        nameof(CutTopRight), typeof(bool), typeof(CutCornerBorder),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CutBottomRightProperty = DependencyProperty.Register(
        nameof(CutBottomRight), typeof(bool), typeof(CutCornerBorder),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CutBottomLeftProperty = DependencyProperty.Register(
        nameof(CutBottomLeft), typeof(bool), typeof(CutCornerBorder),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty PaddingProperty = DependencyProperty.Register(
        nameof(Padding), typeof(Thickness), typeof(CutCornerBorder),
        new FrameworkPropertyMetadata(new Thickness(0), FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange));

    public static readonly DependencyProperty ClipContentProperty = DependencyProperty.Register(
        nameof(ClipContent), typeof(bool), typeof(CutCornerBorder),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

    public Brush? Background
    {
        get => (Brush?)GetValue(BackgroundProperty);
        set => SetValue(BackgroundProperty, value);
    }

    public Brush? BorderBrush
    {
        get => (Brush?)GetValue(BorderBrushProperty);
        set => SetValue(BorderBrushProperty, value);
    }

    public double BorderThickness
    {
        get => (double)GetValue(BorderThicknessProperty);
        set => SetValue(BorderThicknessProperty, value);
    }

    public double CutSize
    {
        get => (double)GetValue(CutSizeProperty);
        set => SetValue(CutSizeProperty, value);
    }

    public bool CutTopLeft
    {
        get => (bool)GetValue(CutTopLeftProperty);
        set => SetValue(CutTopLeftProperty, value);
    }

    public bool CutTopRight
    {
        get => (bool)GetValue(CutTopRightProperty);
        set => SetValue(CutTopRightProperty, value);
    }

    public bool CutBottomRight
    {
        get => (bool)GetValue(CutBottomRightProperty);
        set => SetValue(CutBottomRightProperty, value);
    }

    public bool CutBottomLeft
    {
        get => (bool)GetValue(CutBottomLeftProperty);
        set => SetValue(CutBottomLeftProperty, value);
    }

    public Thickness Padding
    {
        get => (Thickness)GetValue(PaddingProperty);
        set => SetValue(PaddingProperty, value);
    }

    public bool ClipContent
    {
        get => (bool)GetValue(ClipContentProperty);
        set => SetValue(ClipContentProperty, value);
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == CutSizeProperty || e.Property == CutTopLeftProperty || e.Property == CutTopRightProperty ||
            e.Property == CutBottomRightProperty || e.Property == CutBottomLeftProperty || e.Property == ClipContentProperty)
            UpdateClip();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        UpdateClip();
    }

    private void UpdateClip()
    {
        if (!ClipContent || ActualWidth <= 0 || ActualHeight <= 0)
        {
            Clip = null;
            return;
        }
        Clip = BuildGeometry(ActualWidth, ActualHeight, 0);
    }

    protected override Size MeasureOverride(Size constraint)
    {
        var pad = Padding;
        var child = Child;
        if (child == null) return new Size(pad.Left + pad.Right, pad.Top + pad.Bottom);
        var cw = Math.Max(0, constraint.Width - pad.Left - pad.Right);
        var ch = Math.Max(0, constraint.Height - pad.Top - pad.Bottom);
        child.Measure(new Size(double.IsInfinity(constraint.Width) ? double.PositiveInfinity : cw,
                               double.IsInfinity(constraint.Height) ? double.PositiveInfinity : ch));
        return new Size(child.DesiredSize.Width + pad.Left + pad.Right, child.DesiredSize.Height + pad.Top + pad.Bottom);
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        var pad = Padding;
        Child?.Arrange(new Rect(pad.Left, pad.Top,
            Math.Max(0, arrangeSize.Width - pad.Left - pad.Right),
            Math.Max(0, arrangeSize.Height - pad.Top - pad.Bottom)));
        return arrangeSize;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        var bg = Background;
        if (bg != null)
        {
            var geo = BuildGeometry(w, h, 0);
            dc.DrawGeometry(bg, null, geo);
        }

        var bb = BorderBrush;
        var bt = BorderThickness;
        if (bb != null && bt > 0)
        {
            var inset = bt / 2.0;
            var geo = BuildGeometry(w, h, inset);
            var pen = new Pen(bb, bt) { LineJoin = PenLineJoin.Miter };
            dc.DrawGeometry(null, pen, geo);
        }
    }

    private Geometry BuildGeometry(double w, double h, double inset)
    {
        double x0 = inset, y0 = inset, x1 = w - inset, y1 = h - inset;
        double c = Math.Min(Math.Max(0, CutSize), Math.Min(w, h) / 2.0);
        if (inset > 0 && c > 0) c = Math.Max(0, c - inset * 0.35);

        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            var start = CutTopLeft ? new Point(x0 + c, y0) : new Point(x0, y0);
            g.BeginFigure(start, true, true);

            g.LineTo(CutTopRight ? new Point(x1 - c, y0) : new Point(x1, y0), true, false);
            if (CutTopRight) g.LineTo(new Point(x1, y0 + c), true, false);

            g.LineTo(CutBottomRight ? new Point(x1, y1 - c) : new Point(x1, y1), true, false);
            if (CutBottomRight) g.LineTo(new Point(x1 - c, y1), true, false);

            g.LineTo(CutBottomLeft ? new Point(x0 + c, y1) : new Point(x0, y1), true, false);
            if (CutBottomLeft) g.LineTo(new Point(x0, y1 - c), true, false);

            g.LineTo(start, true, false);
        }
        geo.Freeze();
        return geo;
    }
}
