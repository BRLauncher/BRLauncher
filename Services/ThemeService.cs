using System.Windows;
using System.Windows.Media;
using Gta6Launcher.Models;

namespace Gta6Launcher.Services;

/// <summary>
/// Aplica temas de cor no BRLauncher. O tema padrão (Studio Minimal) usa grafite + ciano elétrico.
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
        new("default", "Studio Minimal (padrão)", "Grafite + ciano elétrico, o visual padrão do BRLauncher.",
            C("#22D3EE"), C("#8BE9F7"), C("#38BDF8"), C("#67E8F9"), C("#22D3EE")),
        new("green",   "Verde",              "Verde estilo terminal executivo.",
            C("#3DD68C"), C("#A8F5D0"), C("#22D3EE"), C("#8CEBC0"), C("#3DD68C")),
        new("cyan",    "Ciano",              "Ciano elétrico + azul.",
            C("#00E5FF"), C("#9CF3FF"), C("#4D8DFF"), C("#6DEEFF"), C("#00E5FF")),
        new("blue",    "Azul",               "Azul vibrante + índigo.",
            C("#4D8DFF"), C("#AFC8FF"), C("#6D7CFF"), C("#7FAEFF"), C("#4D8DFF")),
        new("purple",  "Roxo",               "Violeta + magenta.",
            C("#9B7BFF"), C("#D8B8FF"), C("#FF4FA3"), C("#C492FF"), C("#9B7BFF")),
        new("orange",  "Laranja",            "Laranja quente + âmbar.",
            C("#FF8A3D"), C("#FFC89A"), C("#FFB454"), C("#FFAD70"), C("#FF8A3D")),
        new("red",     "Vermelho",           "Vermelho + rosa.",
            C("#FF5D7E"), C("#FFB0C0"), C("#FF4FA3"), C("#FF7A93"), C("#FF5D7E")),
        new("lime",    "Lima",               "Verde-lima + verde.",
            C("#B8FF3C"), C("#E6FFAD"), C("#3DD68C"), C("#CEFF7A"), C("#B8FF3C")),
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
        SetBrushColor("AccentBrush", accent);
        SetBrushColor("AccentSoftBrush", soft);
        SetBrushColor("PinkBrush", accent);
        // Texto sobre o acento (botão JOGAR etc.): escuro em acentos claros, claro em acentos escuros.
        var luma = 0.2126 * accent.R + 0.7152 * accent.G + 0.0722 * accent.B;
        SetBrushColor("AccentFgBrush", luma > 150 ? C("#06171C") : C("#F4F5F7"));

        SetGradient("AccentGradient", accent, gradEnd);
        SetGradient("AccentGradientSoft", gradSoftStart, accent);

        if (isDefault)
        {
            SetGradientStops("LogoGradient", C("#7FE7F7"), C("#22D3EE"), C("#38BDF8"), C("#0FA8C4"));
            SetGradientStops("HudBorderGradient", C("#22252D"), C("#22252D"), C("#22252D"));
            SetGradientStops("HeroBg", C("#16181D"), C("#14161B"), C("#101114"));
            SetGradientStops("SidebarBg", C("#0C0D10"), C("#0C0D10"));
            SetGradientStops("NavActiveBg", C("#17191F"), C("#17191F"), C("#17191F"));
        }
        else
        {
            SetGradientStops("LogoGradient",
                Blend(accent, Colors.White, 0.55), accent, gradEnd, Blend(accent, C("#0FA8C4"), 0.4));
            SetGradientStops("HudBorderGradient",
                C("#22252D"), C("#22252D"), C("#22252D"));
            SetGradientStops("HeroBg",
                Blend(accent, C("#16181D"), 0.88), Blend(accent, C("#14161B"), 0.90), C("#101114"));
            SetGradientStops("SidebarBg",
                Blend(accent, C("#0C0D10"), 0.94), C("#0C0D10"));
            SetGradientStops("NavActiveBg", C("#17191F"), C("#17191F"), C("#17191F"));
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
