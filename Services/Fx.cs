using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace Gta6Launcher.Services;

/// <summary>
/// Efeitos 3D "falsos" (perspectiva por skew + escala + elevação) para elementos 2D:
///  - AttachTilt: o cartão inclina seguindo o mouse (como se tivesse perspectiva 3D),
///    levanta levemente e volta sozinho ao sair.
///  - PlayEnter: transição de página com slide + skew + fade (ease-out).
/// Um único ticker compartilhado roda só enquanto há animação ativa.
/// </summary>
public static class Fx
{
    private sealed class Item
    {
        public FrameworkElement El = null!;
        public double MaxDeg;
        public double Lift;
        public double CurX, CurY, TgtX, TgtY;   // -1..1 (mouse) e 0/1 (hover)
        public double CurH, TgtH;
        public int IntroLeft, IntroTotal;
        public double IntroOff, IntroSkew, IntroScale;
        public bool IntroOpacity;
    }

    private static readonly List<Item> Items = new();
    private static readonly Dictionary<FrameworkElement, Item> Map = new();
    private static DispatcherTimer? _timer;
    private static bool _running;

    public static void AttachTilt(FrameworkElement el, double maxDeg = 5.0, double lift = 26.0)
    {
        if (Map.ContainsKey(el)) return;

        el.RenderTransformOrigin = new Point(0.5, 0.5);
        var item = new Item { El = el, MaxDeg = maxDeg, Lift = lift };
        Map[el] = item;
        Items.Add(item);

        el.MouseMove += (_, e) =>
        {
            if (item.MaxDeg <= 0) return;
            var w = Math.Max(1, el.ActualWidth);
            var h = Math.Max(1, el.ActualHeight);
            var p = e.GetPosition(el);
            item.TgtX = Math.Clamp(p.X / w * 2 - 1, -1, 1);
            item.TgtY = Math.Clamp(p.Y / h * 2 - 1, -1, 1);
            item.TgtH = 1;
            EnsureRunning();
        };

        el.MouseLeave += (_, _) =>
        {
            item.TgtX = item.TgtY = 0;
            item.TgtH = 0;
            EnsureRunning();
        };
    }

    public static void PlayEnter(FrameworkElement el, double fromDeg = 8, int frames = 18)
    {
        if (!Map.TryGetValue(el, out var item))
        {
            item = new Item { El = el };
            Map[el] = item;
            Items.Add(item);
        }

        el.RenderTransformOrigin = new Point(0.5, 0.5);
        item.IntroTotal = Math.Max(1, frames);
        item.IntroLeft = item.IntroTotal;
        item.IntroOff = 46;
        item.IntroSkew = fromDeg;
        item.IntroScale = 0.018;
        item.IntroOpacity = true;
        item.CurX = item.CurY = item.CurH = item.TgtX = item.TgtY = item.TgtH = 0;
        el.Opacity = 0;
        EnsureRunning();
    }

    private static void EnsureRunning()
    {
        if (_timer == null)
        {
            _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) };
            _timer.Tick += (_, _) => Tick();
        }
        if (_running) return;
        _running = true;
        _timer.Start();
    }

    private static void Tick()
    {
        var busy = false;

        foreach (var it in Items)
        {
            double introT = 1, offX = 0, skewIntro = 0, scaleIntro = 0;
            double? opacity = null;

            if (it.IntroLeft > 0)
            {
                it.IntroLeft--;
                var t = 1 - it.IntroLeft / (double)it.IntroTotal;
                var e = 1 - Math.Pow(1 - t, 3);
                introT = e;
                offX = it.IntroOff * (1 - e);
                skewIntro = it.IntroSkew * (1 - e);
                scaleIntro = it.IntroScale * (1 - e);
                if (it.IntroOpacity) opacity = 0.08 + 0.92 * e;
                busy = true;
            }

            const double k = 0.20;
            it.CurX += (it.TgtX - it.CurX) * k;
            it.CurY += (it.TgtY - it.CurY) * k;
            it.CurH += (it.TgtH - it.CurH) * k;

            var settled =
                Math.Abs(it.TgtX - it.CurX) < 0.002 &&
                Math.Abs(it.TgtY - it.CurY) < 0.002 &&
                Math.Abs(it.TgtH - it.CurH) < 0.003;

            if (settled)
            {
                it.CurX = it.TgtX;
                it.CurY = it.TgtY;
                it.CurH = it.TgtH;
            }
            else busy = true;

            // perspectiva "falsa": skew proporcional ao cursor + escala/zoom no hover + elevação
            var skewY = it.CurX * it.MaxDeg - skewIntro;
            var skewX = -it.CurY * it.MaxDeg * 0.72;
            var scale = 1.0 + 0.020 * it.CurH - scaleIntro;
            var ty = -it.Lift * 0.28 * it.CurH;
            var tx = offX;

            var idle = settled && it.IntroLeft <= 0 && opacity == null;
            if (idle && Math.Abs(skewX) < 0.01 && Math.Abs(skewY) < 0.01 &&
                Math.Abs(scale - 1) < 0.0005 && Math.Abs(tx) < 0.01 && Math.Abs(ty) < 0.01)
            {
                if (it.El.RenderTransform != null) it.El.RenderTransform = null;
                if (it.El.Opacity < 1) it.El.Opacity = 1;
                continue;
            }

            var group = new TransformGroup();
            group.Children.Add(new ScaleTransform(scale, scale));
            group.Children.Add(new SkewTransform(skewX, skewY));
            group.Children.Add(new TranslateTransform(tx, ty));
            it.El.RenderTransform = group;

            if (opacity.HasValue) it.El.Opacity = opacity.Value;
            else if (it.El.Opacity < 1 && it.IntroLeft <= 0) it.El.Opacity = 1;
        }

        if (!busy)
        {
            _running = false;
            _timer?.Stop();
        }
    }
}
