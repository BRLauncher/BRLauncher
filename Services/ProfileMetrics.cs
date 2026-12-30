using System.Globalization;
using System.Windows.Media;

namespace Gta6Launcher.Services;

/// <summary>Métricas relativas de um perfil usadas no gráfico Qualidade × FPS (estimativa, não é FPS medido).</summary>
public sealed record ProfileQualityMetric(
    string Tag, string ShortName, string Subtitle, double Quality, double FpsFactor, Color Color, bool Active);

/// <summary>
/// Calcula índices relativos comparando os 6 perfis rápidos entre si:
/// - Qualidade (0–100): peso da resolução interna (NR%/DLSS) e dos presets de efeitos;
/// - FPS relativo (×): inverso da carga de pixels (com custo do NR e dos efeitos), normalizado
///   pelo perfil Desempenho = 1,00×.
/// São estimativas para comparar perfis, não medições de FPS do jogo.
/// </summary>
public static class ProfileMetrics
{
    private const int BaseWidth = 3440;
    private const int BaseHeight = 1440;

    public static IReadOnlyList<ProfileQualityMetric> Build(string? activeProfile)
    {
        var raws = new List<(ProfileInfo Info, double Pixels, double Effects, double Cost, Color Color)>();
        foreach (var p in SettingsService.Profiles)
        {
            var s = SettingsService.SettingsForProfile(p.Tag);
            int outW = BaseWidth, outH = BaseHeight;
            if (p.Tag == SettingsService.WeakProfile) { outW = 1920; outH = 1080; }
            else if (p.Tag == SettingsService.HardcoreProfile) { outW = 1280; outH = 720; }

            double scale;
            if (s.NeuralRendering)
            {
                var pct = 75.0;
                var txt = (s.NeuralScale ?? "").Trim().TrimEnd('%');
                if (double.TryParse(txt, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)) pct = parsed;
                scale = Math.Clamp(pct / 100.0, 0.1, 1.0);
            }
            else
            {
                scale = s.UpscalerMode.ToLowerInvariant() switch
                {
                    "native" => 1.0,
                    "ultra quality" => 0.77,
                    "quality" => 2.0 / 3.0,
                    "balanced" => 0.58,
                    "performance" => 0.50,
                    "ultra performance" => 1.0 / 3.0,
                    _ => 0.50
                };
            }

            var px = (outW * scale) * (outH * scale);
            double effectsSum = Level(s.TextureDetail) + Level(s.DirectionalShadow) + Level(s.Volumetrics) +
                                Level(s.Water) + Level(s.Mirror) + Level(s.Lighting) +
                                Level(s.Particle) + Level(s.Reflection) + Level(s.Tree);
            var effects = Math.Clamp(effectsSum / 36.0, 0, 1);
            var cost = px * (s.NeuralRendering ? 1.08 : 1.0) * (0.80 + 0.20 * effects);
            raws.Add((p, px, effects, Math.Max(1, cost), ColorFor(p.Tag)));
        }

        var maxPx = raws.Max(r => r.Pixels);
        var baseline = raws.FirstOrDefault(r => r.Info.Tag == "Desempenho").Cost;
        if (baseline <= 0) baseline = raws.Min(r => r.Cost);

        var result = new List<ProfileQualityMetric>(raws.Count);
        foreach (var r in raws)
        {
            var quality = Math.Clamp(0.70 * Math.Sqrt(r.Pixels / maxPx) * 100.0 + 0.30 * r.Effects * 100.0, 0, 100);
            var fps = Math.Sqrt(baseline / r.Cost);
            var (rw, rh) = ((int)Math.Round(Math.Sqrt(r.Pixels * (16.0 / 9.0))), (int)Math.Round(Math.Sqrt(r.Pixels * (9.0 / 16.0))));
            var tier = r.Effects >= 0.9 ? "Ultra" : r.Effects >= 0.62 ? "Alto" : r.Effects >= 0.45 ? "Médio" : "Baixo";
            var subtitle = $"{rw}×{rh} · {tier}";
            var active = string.Equals(r.Info.Tag, activeProfile, StringComparison.OrdinalIgnoreCase);
            result.Add(new ProfileQualityMetric(r.Info.Tag, r.Info.Title, subtitle, quality, fps, r.Color, active));
        }
        return result;
    }

    private static double Level(string? value)
    {
        var v = (value ?? "").Trim().ToLowerInvariant();
        return v switch
        {
            "ultra" => 4,
            "high" => 3,
            "medium" => 2,
            "low" => 1,
            "full" => 4,
            "1 level down" => 3,
            "2 levels down" => 2,
            _ => 2
        };
    }

    private static Color ColorFor(string tag) => tag switch
    {
        // Cores dos pontos dos perfis no Início (paleta Studio Minimal).
        "Máximo (DLSS 5)" => Color.FromRgb(0xFF, 0x4F, 0xA3),
        "Qualidade (DLSS 5)" => Color.FromRgb(0x22, 0xD3, 0xEE),
        "Equilibrado" => Color.FromRgb(0x9B, 0x7B, 0xFF),
        "Desempenho" => Color.FromRgb(0x3D, 0xD6, 0x8C),
        SettingsService.WeakProfile => Color.FromRgb(0xFF, 0xB4, 0x54),
        SettingsService.HardcoreProfile => Color.FromRgb(0xFF, 0x5D, 0x7E),
        _ => Color.FromRgb(0x22, 0xD3, 0xEE)
    };

    /// <summary>Conferência offline do gráfico de perfis (usada pelo --selftest).</summary>
    public static (bool Ok, string Detail) SelfTest()
    {
        var all = Build("Qualidade (DLSS 5)");
        var problems = new List<string>();
        if (all.Count != SettingsService.Profiles.Length) problems.Add("quantidade de perfis");
        if (all.Any(m => m.Quality < 0 || m.Quality > 100 || m.FpsFactor <= 0)) problems.Add("faixa dos índices");
        if (all.Count(m => m.Active) != 1 || !all.First(m => m.Active).Tag.StartsWith("Qualidade", StringComparison.Ordinal))
            problems.Add("perfil ativo");
        var max = all.First(m => m.Tag == "Máximo (DLSS 5)");
        var perf = all.First(m => m.Tag == "Desempenho");
        var hard = all.First(m => m.Tag == SettingsService.HardcoreProfile);
        if (max.Quality < all.Max(m => m.Quality) - 0.001) problems.Add("Máximo deveria ter a maior qualidade");
        if (hard.FpsFactor <= perf.FpsFactor) problems.Add("Hardcore deveria ter FPS relativo maior que Desempenho");
        if (Math.Abs(perf.FpsFactor - 1.0) > 0.02) problems.Add("Desempenho deveria ser 1,00×");
        if (problems.Count > 0) return (false, "falhou: " + string.Join(", ", problems));
        return (true, $"6 perfis · qualidade {string.Join("/", all.Select(m => m.Quality.ToString("0", CultureInfo.InvariantCulture)))} · FPS relativo {string.Join("/", all.Select(m => m.FpsFactor.ToString("0.00", CultureInfo.InvariantCulture)))}×");
    }
}
