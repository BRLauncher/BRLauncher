using System.Windows;
using System.Windows.Media;
using Gta6Launcher.Models;

namespace Gta6Launcher.Services;

/// <summary>
/// Aplica temas de cor no BRLauncher. O tema padrão (Vice Command / Neon Vice) usa roxo profundo
/// com ciano e magenta neon; o acento escolhido pelo usuário colore os destaques e acompanha o overlay.
/// Os pincéis são referenciados por DynamicResource, então trocar a entrada em Application.Resources
/// atualiza o launcher inteiro sem reconstruir layout nem mudar o design.
/// </summary>
public static class ThemeService
{
    public sealed record ThemePreset(
        string Id, string Name, string Description,
        Color Accent, Color AccentSoft, Color GradientEnd, Color GradientSoftStart, Color Glow);

    public static readonly ThemePreset[] Presets =
    [
        new("default", "Vice Command (padrão)", "Neon Vice: roxo profundo + ciano e magenta, o visual padrão do BRLauncher.",
            C("#00E5FF"), C("#7DF9FF"), C("#FF2E9A"), C("#7DF9FF"), C("#00E5FF")),
        new("green",   "Verde",              "Verde neon estilo terminal executivo.",
            C("#39FF88"), C("#A8F5D0"), C("#00E5FF"), C("#8CEBC0"), C("#39FF88")),
        new("cyan",    "Ciano",              "Ciano elétrico + azul.",
            C("#00E5FF"), C("#9CF3FF"), C("#4D8DFF"), C("#6DEEFF"), C("#00E5FF")),
        new("blue",    "Azul",               "Azul vibrante + índigo.",
            C("#4D8DFF"), C("#AFC8FF"), C("#6D7CFF"), C("#7FAEFF"), C("#4D8DFF")),
        new("purple",  "Roxo",               "Violeta + magenta.",
            C("#9B7BFF"), C("#D8B8FF"), C("#FF4FA3"), C("#C492FF"), C("#9B7BFF")),
        new("orange",  "Laranja",            "Laranja quente + âmbar.",
            C("#FF8A3D"), C("#FFC89A"), C("#FFD166"), C("#FFAD70"), C("#FF8A3D")),
        new("red",     "Vermelho",           "Vermelho + rosa.",
            C("#FF5D7E"), C("#FFB0C0"), C("#FF4FA3"), C("#FF7A93"), C("#FF5D7E")),
        new("lime",    "Lima",               "Verde-lima + verde.",
            C("#B8FF3C"), C("#E6FFAD"), C("#39FF88"), C("#CEFF7A"), C("#B8FF3C")),
    ];

    public static ThemePreset Default => Presets[0];

    public static void ApplyFromConfig(LauncherConfig cfg)
    {
        var preset = (cfg.ThemePreset ?? "default").Trim().ToLowerInvariant();
        if (preset == "custom")
        {
            var c = TryParseColor(cfg.ThemeAccent) ?? Default.Accent;
            ApplyCustom(c);
            return;
        }
        ApplyPreset(Presets.FirstOrDefault(x => x.Id.Equals(preset, StringComparison.OrdinalIgnoreCase)) ?? Default);
    }

    public static ThemePreset FindPreset(string? id) =>
        Presets.FirstOrDefault(x => x.Id.Equals((id ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) ?? Default;

    public static void ApplyPreset(ThemePreset p)
    {
        ApplyColors(p.Accent, p.AccentSoft, p.GradientEnd, p.GradientSoftStart, p.Glow, isDefault: p.Id == "default");
    }

    public static void ApplyCustom(Color accent)
    {
        var soft = Blend(accent, Colors.White, 0.45);
        var end = Blend(accent, Colors.White, 0.28);
        var softStart = Blend(accent, Colors.White, 0.62);
        ApplyColors(accent, soft, end, softStart, accent, isDefault: false);
    }

    public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    public static Color? TryParseColor(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return null;
        try
        {
            var s = hex.Trim();
            if (!s.StartsWith("#")) s = "#" + s;
            if (s.Length == 7) s = "#FF" + s[1..];
            if (s.Length == 9 && s.StartsWith("#FF", StringComparison.OrdinalIgnoreCase) == false)
                s = "#FF" + s[1..];
            var obj = ColorConverter.ConvertFromString(s);
            if (obj is Color c) return Color.FromRgb(c.R, c.G, c.B);
        }
        catch { }
        return null;
    }

    /// <summary>
    /// Especificação de cores da overlay em jogo (F9/F10) no formato esperado pelo runtime BRLauncher.
    /// Acompanha o tema escolhido no launcher (padrão = cores originais do BRLauncher).
    /// </summary>
    public static string GetOverlayThemeSpec(LauncherConfig cfg)
    {
        var preset = (cfg.ThemePreset ?? "default").Trim().ToLowerInvariant();
        Color accent;
        if (preset == "custom") accent = TryParseColor(cfg.ThemeAccent) ?? Default.Accent;
        else accent = FindPreset(preset).Accent;

        // Base fixa do BRLauncher (legibilidade/contraste) + destaque acompanha o tema.
        var bg = C("#05030f");
        var elevated = C("#0b0720");
        var surface = C("#120c2d");
        var hover = C("#1a123f");
        var border = C("#1f1848");
        var borderStrong = C("#2a2060");
        var fg = C("#f5f3ff");
        var muted = C("#8f88be");
        var subtle = C("#6a6396");
        var ok = C("#3be08f");
        var warn = C("#ffc24b");
        var danger = C("#ff4d7d");

        // Em temas personalizados, dá um leve tom do acento nas superfícies (sem perder contraste).
        if (preset != "default")
        {
            elevated = Blend(accent, elevated, 0.90);
            surface = Blend(accent, surface, 0.88);
            hover = Blend(accent, hover, 0.84);
            borderStrong = Blend(accent, borderStrong, 0.72);
        }

        return "brlauncher;" +
            $"bg={Hx(bg)};bg-elevated={Hx(elevated)};surface={Hx(surface)};surface-hover={Hx(hover)};" +
            $"border={Hx(border)};border-strong={Hx(borderStrong)};fg={Hx(fg)};fg-muted={Hx(muted)};fg-subtle={Hx(subtle)};" +
            $"accent={Hx(accent)};accent-fg={Hx(bg)};ok={Hx(ok)};warn={Hx(warn)};danger={Hx(danger)}";
    }

    private static string Hx(Color c) => $"#{c.R:x2}{c.G:x2}{c.B:x2}";

    private static void ApplyColors(Color accent, Color soft, Color gradEnd, Color gradSoftStart, Color glow, bool isDefault)
    {
        // O magenta PinkBrush é a identidade visual do Neon Vice: fica fixo em #FF2E9A.
        SetBrushColor("AccentBrush", accent);
        SetBrushColor("AccentSoftBrush", soft);
        // Texto sobre o acento (botão JOGAR etc.): escuro em acentos claros, claro em acentos escuros.
        var luma = 0.2126 * accent.R + 0.7152 * accent.G + 0.0722 * accent.B;
        SetBrushColor("AccentFgBrush", luma > 150 ? C("#05181D") : C("#F4F5F7"));

        SetGradient("AccentGradient", accent, gradEnd);
        SetGradient("AccentGradientSoft", gradSoftStart, accent);

        if (isDefault)
        {
            SetGradientStops("LogoGradient", C("#FFE66D"), C("#FF8A3D"), C("#FF2E9A"), C("#E11D74"));
            SetGradientStops("HudBorderGradient", C("#6B8256E4"), C("#6B8256E4"), C("#6B8256E4"));
            SetGradientStops("HeroBg", C("#1A0D36"), C("#0D071E"), C("#0A0516"));
            SetGradientStops("SidebarBg", C("#F20E071E"), C("#F5070410"));
            SetGradientStops("NavActiveBg", C("#4DFF2E9A"), C("#26FF8A3D"), C("#00FF8A3D"));
        }
        else
        {
            SetGradientStops("LogoGradient",
                Blend(accent, Colors.White, 0.55), accent, gradEnd, Blend(accent, C("#E11D74"), 0.4));
            SetGradientStops("HudBorderGradient",
                C("#6B8256E4"), C("#6B8256E4"), C("#6B8256E4"));
            SetGradientStops("HeroBg",
                Blend(accent, C("#1A0D36"), 0.88), Blend(accent, C("#0D071E"), 0.90), C("#0A0516"));
            SetGradientStops("SidebarBg",
                Blend(accent, C("#0E071E"), 0.93), C("#070410"));
            SetGradientStops("NavActiveBg",
                WithAlpha(accent, 0x4D), WithAlpha(Blend(accent, C("#FF8A3D"), 0.45), 0x26), WithAlpha(C("#FF8A3D"), 0x00));
        }
    }

    private static void SetBrushColor(string key, Color color)
    {
        if (Application.Current?.Resources[key] is SolidColorBrush b)
        {
            if (b.IsFrozen)
            {
                var nb = b.Clone();
                nb.Color = color;
                Application.Current.Resources[key] = nb;
            }
            else b.Color = color;
        }
        else if (Application.Current != null)
        {
            Application.Current.Resources[key] = new SolidColorBrush(color);
        }
    }

    private static void SetGradient(string key, Color a, Color b)
    {
        if (Application.Current?.Resources[key] is not LinearGradientBrush g || g.GradientStops.Count < 2) return;
        if (g.IsFrozen)
        {
            var ng = g.Clone();
            ng.GradientStops[0].Color = a;
            ng.GradientStops[ng.GradientStops.Count - 1].Color = b;
            Application.Current.Resources[key] = ng;
        }
        else
        {
            g.GradientStops[0].Color = a;
            g.GradientStops[g.GradientStops.Count - 1].Color = b;
        }
    }

    private static void SetGradientStops(string key, params Color[] colors)
    {
        if (Application.Current?.Resources[key] is not LinearGradientBrush g || g.GradientStops.Count < colors.Length) return;
        if (g.IsFrozen)
        {
            var ng = g.Clone();
            for (int i = 0; i < colors.Length; i++) ng.GradientStops[i].Color = colors[i];
            Application.Current.Resources[key] = ng;
        }
        else
        {
            for (int i = 0; i < colors.Length; i++) g.GradientStops[i].Color = colors[i];
        }
    }

    private static Color Blend(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        byte L(byte x, byte y) => (byte)Math.Round(x + (y - x) * t);
        return Color.FromRgb(L(a.R, b.R), L(a.G, b.G), L(a.B, b.B));
    }

    private static Color WithAlpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

    private static Color C(string hex)
    {
        var c = (Color)ColorConverter.ConvertFromString(hex);
        return c;
    }
}
