using System.Globalization;
using System.IO;
using System.Text;
using Gta6Launcher.Models;

namespace Gta6Launcher.Services;

/// <summary>Uma verificação do padrão de teste do PortWatch Lab (requisito obrigatório ou recomendado).</summary>
public sealed record LabCheck(string Label, bool Ok, string Detail, bool Advisory = false);

/// <summary>Avaliação do padrão do PortWatch Lab para a configuração atual.</summary>
public sealed record LabEvaluation(IReadOnlyList<LabCheck> Checks)
{
    public IEnumerable<LabCheck> Hard => Checks.Where(c => !c.Advisory);
    public IEnumerable<LabCheck> Recommendations => Checks.Where(c => c.Advisory);
    public bool Ready => Hard.All(c => c.Ok);
    public int HardOk => Hard.Count(c => c.Ok);
    public int HardTotal => Hard.Count();
    public int AdvisoryOk => Recommendations.Count(c => c.Ok);
    public int AdvisoryTotal => Recommendations.Count();
}

/// <summary>
/// Modo PortWatch Lab: confere e aplica o padrão de teste que o PortWatch Lab (https://portwatch-vi.xyz)
/// aceita para pontuar um build, e monta o resumo do teste para colar no formulário do site.
///
/// Regra do Lab (conferida no motor de pontuação público do site em 28/12/2026):
///  - saída 3840×2160 (4K) com render em 2560×1440: DLSS ou FSR em Qualidade, XeSS em Ultra Qualidade,
///    ou o upscaler do jogo em escala 2/3;
///  - ray tracing ligado;
///  - sem frame generation (DLSS/FSR/XeSS FG, AFMF, Smooth Motion, Lossless Scaling, RSR/NIS);
///  - a nota é 30 (escada até Playable) + 70 × (0,40 × FPS médio ÷ 30 + 0,40 × fidelidade + 0,20 × memória),
///    com a fidelidade cheia a partir de 20 fps e a memória pesando 60% VRAM + 40% RAM.
/// </summary>
public static class PortWatchLabService
{
    public const string OutputResolution = "3840x2160";
    public const int RenderWidth = 2560;
    public const int RenderHeight = 1440;
    public const string StandardUpscaler = "DLSS";
    public const string ExportFileName = "07-PortWatch-Lab.ini";
    public const string ReportFileName = "relatorio-portwatch-lab.txt";
    public const string SiteUrl = "https://portwatch-vi.xyz";
    public const string MinimumRuntimeVersion = "0.9.2";

    /// <summary>Chaves de fidelidade levadas ao máximo (as mesmas que os perfis PC Fraco/Hardcore levam ao mínimo).</summary>
    private static readonly (string Section, string Key, string Value)[] FidelityKeys =
    {
        ("picture", "depth_of_field", "on"),
        ("picture", "motion_blur", "on"),
        ("picture", "draw_scale", "100%"),
        ("picture", "crowd_density", "100%"),
        ("picture", "traffic_density", "100%"),

        ("untested", "global_illumination_quality", "ultra"),
        ("untested", "local_shadow_quality", "ultra"),
        ("untested", "subsurface_scatter_quality", "ultra"),
        ("untested", "tessellation", "ultra"),
        ("untested", "alpha_transmission", "ultra"),
        ("untested", "bvh_quality", "ultra"),
        ("untested", "decal_quality", "ultra"),
        ("untested", "deepsurface_quality", "ultra"),
        ("untested", "directional_screen_space_shadow_quality", "3"),
        ("untested", "world_height_shadow_quality", "3"),
        ("untested", "decoration_resolution_shift", "0"),
        ("untested", "hair_gpu_memory_budget", "ultra"),
        ("untested", "hair_simulation_quality", "ultra"),
        ("untested", "fur_display_quality", "ultra"),
        ("untested", "imposter_quality", "ultra"),
        ("untested", "tree_tessellation_enabled", "on"),
        ("untested", "texture_streaming_quality", "ultra"),
        ("untested", "texture_quality", "ultra"),
        ("untested", "lens_flares_screen_res_div_exponent", "0"),
        ("untested", "ped_max_texture_quality", "ultra"),
        ("untested", "ped_prop_max_texture_quality", "ultra"),
        ("untested", "vehicle_max_texture_quality", "ultra"),
        ("untested", "weapon_max_texture_quality", "ultra"),
        ("untested", "pom_quality", "ultra"),
        ("untested", "ssro_sample_count", "8"),
        ("untested", "rt_directional_shadows", "ultra"),
        ("untested", "rt_local_shadows", "ultra"),
        ("untested", "rt_lod_light_shadows", "on"),
        ("untested", "rt_dynamic_shadows", "on"),
        ("untested", "shadow_alpha_shadow_quality", "ultra"),
        ("untested", "shadow_alpha_tinted_shadows", "on"),
        ("untested", "shadow_grass_shadows", "ultra"),
        ("untested", "shadow_long_shadows", "on"),
        ("untested", "shadow_particle_shadows", "on"),
        ("untested", "shadow_soft_shadows", "ultra"),
        ("untested", "volumetrics_lighting_quality", "ultra"),
        ("untested", "volumetrics_raymarch_resolution_unclamped", "on"),
        ("untested", "water_lighting_quality", "ultra"),
        ("untested", "water_reflection_res_x", "2048"),
        ("untested", "water_reflection_res_y", "1024"),
        ("untested", "water_reflection_ssr", "on"),
        ("untested", "water_simulation_quality", "ultra"),
        ("untested", "water_surface_wave_sim_quality", "ultra"),
        ("untested", "water_tessellation_quality", "ultra"),
        ("untested", "timecycle_quality", "ultra"),
        ("untested", "map_msaa", "on"),
        ("untested", "vrs_enabled", "off"),
        ("untested", "async_compute_enabled", "on"),
    };

    /// <summary>Chaves de distância/LOD: removidas no padrão do Lab para voltar ao valor do jogo (e não herdar o mínimo dos perfis econômicos).</summary>
    private static readonly (string Section, string Key)[] DistanceKeys =
    {
        ("untested", "grass_lod"),
        ("untested", "lod_scale"),
        ("untested", "tex_lod_scale_global"),
        ("untested", "tex_lod_scale_mat_high"),
        ("untested", "tex_lod_scale_mat_med"),
        ("untested", "tex_lod_scale_mat_low"),
        ("untested", "tex_lod_scale_buildings"),
        ("untested", "tex_lod_scale_objects"),
        ("untested", "tex_lod_scale_hd"),
        ("untested", "tex_lod_scale_orphan_hd"),
        ("untested", "tex_lod_scale_lod"),
        ("untested", "tex_lod_scale_slod1"),
        ("untested", "tex_lod_scale_slod2"),
        ("untested", "tex_lod_scale_slod3"),
        ("untested", "tex_lod_scale_slod4"),
        ("untested", "small_cull_threshold"),
        ("untested", "max_tex_upgrades_per_frame"),
        ("untested", "vehicle_lod_bias"),
        ("untested", "vehicle_hd_count"),
    };

    private static readonly string[] UltraEffects =
    {
        "directional_shadow_quality", "volumetrics_quality", "water_quality", "mirror_quality",
        "lighting_quality", "particle_quality", "reflection_quality", "tree_quality"
    };

    // ------------------------------------------------------------------
    //  Avaliação (somente leitura)
    // ------------------------------------------------------------------

    /// <summary>Lê a escala do upscaler do jogo (scaling_mode) do settings.ini; null se ausente.</summary>
    public static string? ReadScalingMode(string settingsPath)
    {
        try { return string.IsNullOrWhiteSpace(settingsPath) ? null : IniFile.Load(settingsPath).Get("picture", "scaling_mode"); }
        catch { return null; }
    }

    /// <summary>O runtime instalado já tem o suporte necessário para o padrão do Lab (0.9.2+)?</summary>
    public static bool RuntimeSupportsLab(string? runtimeVersion) =>
        Version.TryParse((runtimeVersion ?? "").Trim(), out var v) && v >= new Version(0, 9, 2);

    public static string UpscalerLabel(string? upscaler, string? mode)
    {
        var up = (upscaler ?? "").Trim().ToLowerInvariant();
        var md = (mode ?? "").Trim().ToLowerInvariant();
        var upName = up switch
        {
            "dlss" => "DLSS",
            "fsr" => "FSR",
            "xess" => "XeSS",
            _ => "Upscaler do jogo"
        };
        var modeName = md switch
        {
            "native" => "Native (DLAA)",
            "ultra quality" => "Ultra Qualidade",
            "quality" => "Qualidade",
            "balanced" => "Equilibrado",
            "performance" => "Desempenho",
            "ultra performance" => "Ultra Desempenho",
            _ => md.Length > 0 ? md : "padrão"
        };
        return up is "dlss" or "fsr" or "xess" ? $"{upName} {modeName}" : modeName;
    }

    /// <summary>Linha do upscaler no formato aceito pelo site (DLSS/FSR Quality, XeSS Ultra Quality, upscaler do jogo).</summary>
    public static string UpscalerStandardLine(GameSettings s)
    {
        var up = (s.Upscaler ?? "").Trim().ToLowerInvariant();
        var mode = (s.UpscalerMode ?? "").Trim().ToLowerInvariant();
        return up switch
        {
            "dlss" when mode == "quality" => "DLSS, on Quality",
            "fsr" when mode == "quality" => "FSR, on Quality",
            "xess" when mode == "ultra quality" => "XeSS, on Ultra Quality",
            "off" or "default" or "" => "The game's own upscaler (TSR or similar), at a 67% render scale",
            _ => UpscalerLabel(up, mode)
        };
    }

    private static (bool Ok, string Detail) CheckUpscaler(GameSettings s, string? scalingMode)
    {
        var up = (s.Upscaler ?? "").Trim().ToLowerInvariant();
        var mode = (s.UpscalerMode ?? "").Trim().ToLowerInvariant();
        var scale = (scalingMode ?? "").Trim().ToLowerInvariant();

        if (up is "dlss" or "fsr" || up == "xess")
        {
            var want = up == "xess" ? "ultra quality" : "quality";
            var ok = mode == want;
            var factor = up == "xess" ? 0.77 : 2.0 / 3.0;
            var rw = (int)Math.Round(3840 * factor);
            var rh = (int)Math.Round(2160 * factor);
            var detail = ok
                ? $"{UpscalerLabel(up, mode)} · render {rw}×{rh} em saída 3840×2160"
                : $"{UpscalerLabel(up, mode)} (o Lab exige {(up == "xess" ? "XeSS Ultra Qualidade" : "Qualidade")})";
            return (ok, detail);
        }

        // Upscaler do jogo (TAAU): precisa da escala 2/3 para render 2560×1440 em saída 4K.
        var gameOk = scale == "2/3";
        return (gameOk,
            gameOk
                ? "Upscaler do jogo em 2/3 · render 2560×1440 em saída 3840×2160"
                : $"Upscaler do jogo com escala '{scale}' (o Lab exige 2/3 = 2560×1440)");
    }

    /// <summary>Avalia a configuração atual contra o padrão do PortWatch Lab.</summary>
    public static LabEvaluation Evaluate(LauncherConfig cfg, GameSettings s, string? runtimeVersion, string? scalingMode = null)
    {
        var checks = new List<LabCheck>();

        // ---- requisitos obrigatórios (a regra do Lab recusa o envio sem eles; runtime 0.9.2+ é o que o BRLauncher distribui) ----
        var rtOk = RuntimeSupportsLab(runtimeVersion);
        checks.Add(new LabCheck("Runtime BRLauncher 0.9.2 ou mais novo", rtOk,
            rtOk ? $"BRLauncher {runtimeVersion}" : $"versão {runtimeVersion ?? "?"} (esperado {MinimumRuntimeVersion}+)"));

        var res = (cfg.Resolution ?? "").Trim().Replace('×', 'x').ToLowerInvariant();
        var outOk = res == OutputResolution;
        checks.Add(new LabCheck("Saída 3840×2160 (4K)", outOk,
            outOk ? "LARP_RESOLUTION=3840x2160" : $"LARP_RESOLUTION={(string.IsNullOrWhiteSpace(cfg.Resolution) ? "default" : cfg.Resolution)} (ajuste em Configurações → Resolução)"));

        var (upOk, upDetail) = CheckUpscaler(s, scalingMode);
        checks.Add(new LabCheck("Render 2560×1440 (DLSS/FSR Qualidade, XeSS Ultra Qualidade ou jogo em 2/3)", upOk, upDetail));

        var rtOn = string.Equals((cfg.Rt ?? "").Trim(), "hardware", StringComparison.OrdinalIgnoreCase);
        checks.Add(new LabCheck("Ray tracing ligado", rtOn,
            rtOn ? "LARP_RT=hardware (DXR)" : $"LARP_RT={(string.IsNullOrWhiteSpace(cfg.Rt) ? "?" : cfg.Rt)} (o Lab só aceita testes com RT ligado)"));

        var fgOff = string.Equals((s.FrameGeneration ?? "").Trim(), "off", StringComparison.OrdinalIgnoreCase);
        var noMfg = !cfg.UseMfgUnlocker;
        var noFg = fgOff && noMfg;
        checks.Add(new LabCheck("Sem Frame Generation", noFg,
            noFg
                ? "frame_generation=off · MFG-Unlocker desligado"
                : $"frame_generation={(fgOff ? "off" : s.FrameGeneration)} · MFG-Unlocker={(noMfg ? "desligado" : "ligado")} (desligue os dois)"));

        // ---- recomendados (não bloqueiam o envio, mas ajudam a nota) ----
        var classic = !s.NeuralRendering && !s.FrameWarp;
        checks.Add(new LabCheck("Caminho DLSS clássico: DLSS 5 (Neural Rendering) e Frame Warp desligados", classic,
            classic ? "neural_rendering=off · frame_warp=off" : $"neural_rendering={(s.NeuralRendering ? "on" : "off")} · frame_warp={(s.FrameWarp ? "on" : "off")}", Advisory: true));

        var effectsOk = string.Equals((s.TextureDetail ?? "").Trim(), "full", StringComparison.OrdinalIgnoreCase) &&
                        AllUltra(s);
        checks.Add(new LabCheck("Fidelidade alta: texturas completas e efeitos no ultra", effectsOk,
            effectsOk ? "texture_detail=full · 8 efeitos em ultra" : $"texture_detail={s.TextureDetail} · efeitos {EffectsSummary(s)}", Advisory: true));

        var vsyncOk = !cfg.Vsync;
        checks.Add(new LabCheck("VSync desligado (FPS médio sem trava de 60/75 Hz)", vsyncOk,
            vsyncOk ? "LARP_VSYNC=0" : "LARP_VSYNC=1", Advisory: true));

        var anisoOk = string.Equals((cfg.AnisoFilter ?? "").Trim(), "16x", StringComparison.OrdinalIgnoreCase);
        checks.Add(new LabCheck("Filtro anisotrópico 16x", anisoOk,
            $"LARP_ANISO={cfg.AnisoFilter}{(anisoOk ? "" : " (16x é o padrão do runtime 0.9.x)")}", Advisory: true));

        var overlayOk = cfg.PerfOverlay;
        checks.Add(new LabCheck("Overlay F9 ligado (FPS, frametime, VRAM e RAM na evidência)", overlayOk,
            overlayOk ? "LARP_PERF_OVERLAY=1" : "LARP_PERF_OVERLAY=0", Advisory: true));

        var capOk = cfg.FrameRate >= 60;
        checks.Add(new LabCheck("Limite de FPS em 60 ou 120", capOk,
            $"LARP_FRAME_RATE={cfg.FrameRate}", Advisory: true));

        var cleanOk = cfg.DisableNativeMods;
        checks.Add(new LabCheck("Mods nativos desligados durante o teste", cleanOk,
            cleanOk ? "LARP_NO_MODS=1" : "mods nativos ligados (teste sem mods para o Lab)", Advisory: true));

        return new LabEvaluation(checks);
    }

    private static bool AllUltra(GameSettings s) =>
        new[]
        {
            s.DirectionalShadow, s.Volumetrics, s.Water, s.Mirror,
            s.Lighting, s.Particle, s.Reflection, s.Tree
        }.All(v => string.Equals((v ?? "").Trim(), "ultra", StringComparison.OrdinalIgnoreCase));

    private static string EffectsSummary(GameSettings s)
    {
        var vals = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["sombras"] = s.DirectionalShadow, ["volumétricos"] = s.Volumetrics, ["água"] = s.Water, ["espelhos"] = s.Mirror,
            ["luz"] = s.Lighting, ["partículas"] = s.Particle, ["reflexos"] = s.Reflection, ["árvores"] = s.Tree
        };
        var low = vals.Where(kv => !string.Equals((kv.Value ?? "").Trim(), "ultra", StringComparison.OrdinalIgnoreCase))
                      .Select(kv => $"{kv.Key}={kv.Value}");
        var text = string.Join(", ", low);
        return text.Length > 80 ? text[..77] + "..." : text;
    }

    // ------------------------------------------------------------------
    //  Aplicação do padrão (settings.ini + config)
    // ------------------------------------------------------------------

    private static GameSettings LabGameSettings() => new()
    {
        FrameRate = 60,
        Upscaler = "dlss",
        UpscalerMode = "quality",
        FrameGenerator = "dlss",
        FrameGeneration = "off",
        Reflex = "on",
        FrameWarp = false,
        NeuralRendering = false,
        NeuralScale = "100%",
        RayReconstruction = false,
        Hdr = false,
        HeatHaze = false,
        TextureDetail = "full",
        DirectionalShadow = "ultra",
        Volumetrics = "ultra",
        Water = "ultra",
        Mirror = "ultra",
        Lighting = "ultra",
        Particle = "ultra",
        Reflection = "ultra",
        Tree = "ultra"
    };

    private static void WriteLabIni(IniFile ini, GameSettings s)
    {
        SettingsService.WriteMapped(ini, s);
        // Escala do upscaler do jogo (TAAU): 2/3 = 2560×1440 em saída 4K. Com DLSS/FSR/XeSS quem manda é o modo do upscaler.
        ini.Set("picture", "scaling_mode", "2/3");
        foreach (var (section, key, value) in FidelityKeys) ini.Set(section, key, value);
        foreach (var (section, key) in DistanceKeys) ini.Set(section, key, null);
    }

    /// <summary>Texto do perfil de referência Perfis\07-PortWatch-Lab.ini.</summary>
    public static string BuildLabIniText()
    {
        var ini = IniFile.Empty(ExportFileName);
        WriteLabIni(ini, LabGameSettings());
        var header = new List<string>
        {
            "; BRLauncher — perfil PortWatch Lab (1440p → 4K · RT ligado · sem Frame Generation)",
            "; Gerado automaticamente pelo BRLauncher (recriado a cada abertura).",
            "; Padrão de teste do PortWatch Lab: saída 3840×2160, render 2560×1440 (DLSS Qualidade),",
            "; RT ligado, sem Frame Generation, DLSS 5/Frame Warp desligados, texturas completas e efeitos no ultra.",
            "; O botão 'Aplicar padrão do Lab' (página Avançado) também ajusta o lançamento no BRLauncher:",
            ";   console series-x · LARP_RT=hardware · LARP_RESOLUTION=3840x2160 · LARP_ULTRAWIDE=0",
            ";   LARP_VSYNC=0 · MFG-Unlocker desligado · LARP_ANISO=16x · overlay F9 ligado",
            "; Requisitos do Lab conferidos no motor de pontuação do site: saída 4K, render 1440p via DLSS/FSR Qualidade,",
            "; XeSS Ultra Qualidade ou upscaler do jogo em 67%, RT ligado, sem frame generation e evidência em 4K.",
        };
        return string.Join(Environment.NewLine, header) + Environment.NewLine + Environment.NewLine
               + ini.ToText() + Environment.NewLine;
    }

    /// <summary>Grava Perfis\07-PortWatch-Lab.ini (referência; não substitui os 6 perfis rápidos).</summary>
    public static bool ExportLabProfile(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, ExportFileName);
            var tmp = file + ".tmp";
            File.WriteAllText(tmp, BuildLabIniText(), new UTF8Encoding(false));
            File.Move(tmp, file, overwrite: true);
            return true;
        }
        catch { return false; }
    }

    /// <summary>
    /// Aplica o padrão do PortWatch Lab: ajusta o lançamento no config (4K, Series X, RT hardware, VSync off,
    /// MFG-Unlocker off, aniso 16x, overlay F9 on) e o settings.ini (DLSS Qualidade, FG off, DLSS 5/Frame Warp off,
    /// texturas completas, efeitos e chaves de fidelidade no máximo). Faz backup do settings.ini antes.
    /// </summary>
    public static (bool Ok, string Message, string? Backup) ApplyStandard(LauncherConfig cfg, string settingsPath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(settingsPath) || !File.Exists(settingsPath))
                return (false,
                    "settings.ini do runtime não encontrado" +
                    (string.IsNullOrWhiteSpace(settingsPath) ? "." : $":\n{settingsPath}\nAbra o jogo uma vez para o runtime criar o arquivo."),
                    null);

            var backup = SettingsService.Backup(settingsPath); // null se não existir (já checado acima)

            // ---- config do launcher (LARP_* de lançamento) ----
            cfg.Console = "series-x";
            cfg.Resolution = OutputResolution;
            cfg.Ultrawide = false;
            cfg.Rt = "hardware";
            cfg.Vsync = false;
            cfg.AllowTearing = true;
            cfg.AsyncCompute = true;
            cfg.UseMfgUnlocker = false;
            cfg.RawReflections = false;
            cfg.AnisoFilter = "16x";
            cfg.UltrawidePlane = false;
            cfg.PerfOverlay = true;
            if (cfg.FrameRate < 60) cfg.FrameRate = 120;

            // ---- settings.ini do runtime ----
            var ini = IniFile.Load(settingsPath);
            WriteLabIni(ini, LabGameSettings());
            ini.Save();

            var msg = "Padrão do Lab aplicado: saída 3840×2160, DLSS Qualidade (render 2560×1440), RT ligado, sem Frame Generation, " +
                      "DLSS 5/Frame Warp desligados, texturas completas e efeitos no ultra" +
                      (backup != null ? $" · backup: Backups\\{Path.GetFileName(backup)}" : "");
            return (true, msg, backup);
        }
        catch (Exception ex)
        {
            return (false, "Falha ao aplicar o padrão do Lab: " + ex.Message, null);
        }
    }

    // ------------------------------------------------------------------
    //  Resumo para o relatório do Lab
    // ------------------------------------------------------------------

    public static string LauncherVersion() =>
        typeof(PortWatchLabService).Assembly.GetName().Version?.ToString(3) ?? "?";

    /// <summary>Monta o texto pronto para colar no formulário do PortWatch Lab (e guardar em Dados\relatorio-portwatch-lab.txt).</summary>
    public static string BuildReport(LauncherConfig cfg, GameSettings s, LabEvaluation eval, HardwareProfile? hw, string? runtimeVersion, DateTime now)
    {
        var sb = new StringBuilder();
        var inv = CultureInfo.InvariantCulture;

        sb.AppendLine("RELATÓRIO DE TESTE — PORTWATCH LAB · BRLAUNCHER");
        sb.AppendLine($"Gerado em {now.ToString("dd/MM/yyyy HH:mm", inv)} pelo BRLauncher {LauncherVersion()}");
        sb.AppendLine();

        sb.AppendLine("RUNTIME");
        sb.AppendLine($"  BRLauncher {runtimeVersion ?? "?"} (BRLauncherGame.exe) — runtime próprio do BRLauncher com overlay F9/F10 e marca BRLauncher");
        sb.AppendLine();

        sb.AppendLine("HARDWARE");
        if (hw != null)
        {
            var drv = string.IsNullOrWhiteSpace(hw.Driver) ? "" : $" · driver {hw.Driver}";
            sb.AppendLine($"  GPU: {hw.GpuName} · {HardwareProfile.Gb(hw.VramGb)} GB de VRAM{drv}");
            sb.AppendLine($"  CPU: {hw.CpuName} · {hw.Threads} threads · RAM {HardwareProfile.Gb(hw.RamGb)} GB");
            if (!string.IsNullOrWhiteSpace(hw.ScreenRes))
                sb.AppendLine($"  Tela: {hw.ScreenRes.Replace('x', '×')}{(hw.RefreshHz > 0 ? $" @ {hw.RefreshHz} Hz" : "")}");
        }
        else
        {
            sb.AppendLine("  (não foi possível ler o hardware)");
        }
        sb.AppendLine();

        sb.AppendLine("CONFIGURAÇÃO USADA");
        var res = string.IsNullOrWhiteSpace(cfg.Resolution) ? "default" : cfg.Resolution.Replace('x', '×');
        sb.AppendLine($"  Saída: {res} · console {cfg.Console} · ultrawide {(cfg.Ultrawide ? "ligado" : "desligado")}");
        sb.AppendLine($"  Upscaler: {UpscalerLabel(s.Upscaler, s.UpscalerMode)} ({UpscalerStandardLine(s)})");
        var rtOn = string.Equals((cfg.Rt ?? "").Trim(), "hardware", StringComparison.OrdinalIgnoreCase);
        sb.AppendLine($"  Ray tracing: {(rtOn ? "Ligado (LARP_RT=hardware, DXR)" : $"DESLIGADO (LARP_RT={cfg.Rt})")}");
        var fgOff = string.Equals((s.FrameGeneration ?? "").Trim(), "off", StringComparison.OrdinalIgnoreCase);
        sb.AppendLine($"  Frame Generation: {(fgOff ? "Desligado" : s.FrameGeneration)} (gerador {s.FrameGenerator}) · MFG-Unlocker {(cfg.UseMfgUnlocker ? "ligado" : "desligado")}");
        sb.AppendLine($"  DLSS 5 / Neural Rendering: {(s.NeuralRendering ? $"ligado ({s.NeuralScale})" : "desligado")} · Frame Warp: {(s.FrameWarp ? "ligado" : "desligado")} · Ray Reconstruction: {(s.RayReconstruction ? "ligado" : "desligado")} · Raw reflections: {(cfg.RawReflections ? "ligado" : "desligado")}");
        sb.AppendLine($"  Presets DLSS: Super Resolution {cfg.DlssPreset} · Ray Reconstruction {cfg.RrPreset} · DLSS INT8 {cfg.DlssInt8} · INT8 mip bias {(cfg.MipBias?.ToString("0.###", inv) ?? "padrão")}");
        sb.AppendLine($"  Qualidade: texturas {s.TextureDetail} · sombras {s.DirectionalShadow} · volumétricos {s.Volumetrics} · água {s.Water} · reflexos {s.Reflection} · espelhos {s.Mirror} · iluminação {s.Lighting} · partículas {s.Particle} · árvores {s.Tree}");
        sb.AppendLine($"  Filtro anisotrópico: {cfg.AnisoFilter} · limite de FPS: {cfg.FrameRate} · VSync: {(cfg.Vsync ? "ligado" : "desligado")} · overlay F9: {(cfg.PerfOverlay ? "ligado" : "desligado")}");
        sb.AppendLine($"  Mods nativos: {(cfg.DisableNativeMods ? "desligados (LARP_NO_MODS=1)" : "ligados")} · HDR: {(s.Hdr ? "ligado" : "desligado")}");
        sb.AppendLine();

        sb.AppendLine($"CONFERÊNCIA DO PADRÃO DO LAB — {eval.HardOk}/{eval.HardTotal} requisitos · {eval.AdvisoryOk}/{eval.AdvisoryTotal} recomendados");
        foreach (var c in eval.Hard)
            sb.AppendLine($"  [{(c.Ok ? "OK" : "FALTA")}] {c.Label} — {c.Detail}");
        foreach (var c in eval.Recommendations)
            sb.AppendLine($"  [{(c.Ok ? "OK" : "REC")}] {c.Label} — {c.Detail}");
        sb.AppendLine();

        sb.AppendLine("CAMPOS PARA O FORMULÁRIO DO LAB (" + SiteUrl + ")");
        sb.AppendLine($"  Build/executável: BRLauncher {runtimeVersion ?? "?"} (BRLauncherGame.exe)");
        sb.AppendLine($"  Upscaler: {UpscalerStandardLine(s)}");
        sb.AppendLine($"  Frame generation: {(fgOff ? "none" : s.FrameGeneration)}");
        sb.AppendLine($"  Ray tracing: {(rtOn ? "on" : "off")}");
        sb.AppendLine("  FPS médio: ___   FPS mínimo: ___   FPS máximo: ___");
        sb.AppendLine("  VRAM (GB): ___   RAM (GB): ___");
        sb.AppendLine("  Minutos jogados: ___   Crashes: ___");
        sb.AppendLine("  Evidência: captura em 3840×2160 com a overlay F9 do BRLauncher (FPS, frametime, VRAM e RAM); o Lab dá 4× mais peso a um log de frame-time do que a números digitados.");
        sb.AppendLine();

        sb.AppendLine("COMO A NOTA DO LAB É CALCULADA");
        sb.AppendLine("  Nota = 30 (escada até Playable) + 70 × (0,40 × min(FPS médio ÷ 30, 1) + 0,40 × fidelidade + 0,20 × memória)");
        sb.AppendLine("  Fidelidade: 0 a 1 comparada ao Xbox Series X (cheia a partir de 20 fps; proporcional abaixo disso)");
        sb.AppendLine("  Memória: 60% VRAM (cheia até 8 GB; 0,8 em 10 GB; 0,6 em 12 GB; 0,3 em 16 GB) + 40% RAM (cheia até 16 GB; 0,7 em 24 GB; 0,4 em 32 GB)");
        sb.AppendLine("  Padrão obrigatório: 3840×2160 de saída, render 2560×1440 (DLSS/FSR Qualidade, XeSS Ultra Qualidade ou upscaler do jogo em 2/3), RT ligado e sem frame generation de nenhum tipo.");
        sb.AppendLine("  Objetivo: FPS médio ≥ 30 no PC de referência (RTX 4070 / Ryzen 7 7700X) com fidelidade perto de 1,0 — acima de 30 fps não soma pontos de desempenho.");
        return sb.ToString();
    }

    /// <summary>Grava o resumo em Dados\relatorio-portwatch-lab.txt e devolve o caminho (ou null em caso de erro).</summary>
    public static string? WriteReport(string text)
    {
        try
        {
            var dir = AppPaths.DataDir;
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, ReportFileName);
            File.WriteAllText(path, text, new UTF8Encoding(false));
            return path;
        }
        catch { return null; }
    }

    // ------------------------------------------------------------------
    //  Conferência offline (--selftest), sem gravar nada em disco
    // ------------------------------------------------------------------

    public static (bool Ok, string Detail) SelfTest()
    {
        var problems = new List<string>();
        var goodCfg = new LauncherConfig
        {
            Resolution = OutputResolution, Ultrawide = false, Console = "series-x", Rt = "hardware",
            Vsync = false, UseMfgUnlocker = false, AnisoFilter = "16x", PerfOverlay = true,
            FrameRate = 120, RawReflections = false, DisableNativeMods = true
        };
        var goodGame = LabGameSettings();

        var okEval = Evaluate(goodCfg, goodGame, "0.9.2");
        if (!okEval.Ready) problems.Add($"configuração padrão deveria passar ({okEval.HardOk}/{okEval.HardTotal}: {string.Join("; ", okEval.Hard.Where(c => !c.Ok).Select(c => c.Label))})");
        if (okEval.AdvisoryOk != okEval.AdvisoryTotal)
            problems.Add($"recomendados deveriam passar ({string.Join("; ", okEval.Recommendations.Where(c => !c.Ok).Select(c => c.Label))})");

        // XeSS Ultra Qualidade e upscaler do jogo em 2/3 também são aceitos pelo Lab (cópias: não alterar goodGame).
        var xess = Copy(goodGame); xess.Upscaler = "xess"; xess.UpscalerMode = "ultra quality";
        if (!Evaluate(goodCfg, xess, "0.9.2").Ready) problems.Add("XeSS Ultra Qualidade deveria passar");
        var game = Copy(goodGame); game.Upscaler = "off"; game.UpscalerMode = "default";
        if (!Evaluate(goodCfg, game, "0.9.2", "2/3").Ready) problems.Add("upscaler do jogo em 2/3 deveria passar");
        if (Evaluate(goodCfg, game, "0.9.2", "3/4").Ready) problems.Add("upscaler do jogo em 3/4 não deveria passar");

        // Fora do padrão: FG 2x, MFG-Unlocker, resolução 1440p, RT off, DLSS Desempenho, runtime antigo.
        var fg = Copy(goodGame); fg.FrameGeneration = "2x";
        if (Evaluate(goodCfg, fg, "0.9.2").Ready) problems.Add("Frame Generation 2x não deveria passar");
        var mfg = new LauncherConfig { Resolution = OutputResolution, Rt = "hardware", UseMfgUnlocker = true };
        if (Evaluate(mfg, goodGame, "0.9.2").Ready) problems.Add("MFG-Unlocker ligado não deveria passar");
        var res = new LauncherConfig { Resolution = "3440x1440", Rt = "hardware", UseMfgUnlocker = false };
        if (Evaluate(res, goodGame, "0.9.2").Ready) problems.Add("saída 3440x1440 não deveria passar");
        var rt = new LauncherConfig { Resolution = OutputResolution, Rt = "off", UseMfgUnlocker = false };
        if (Evaluate(rt, goodGame, "0.9.2").Ready) problems.Add("RT off não deveria passar");
        var perf = Copy(goodGame); perf.UpscalerMode = "performance";
        if (Evaluate(goodCfg, perf, "0.9.2").Ready) problems.Add("DLSS Desempenho não deveria passar");
        if (Evaluate(goodCfg, goodGame, "0.9.1").Ready) problems.Add("runtime 0.9.1 não deveria passar");
        if (RuntimeSupportsLab("1.0.0") != true || RuntimeSupportsLab("0.9.2") != true || RuntimeSupportsLab(null) != false)
            problems.Add("comparação de versão do runtime");
        // goodGame não pode ter sido alterado pelos testes acima (o relatório abaixo depende dele).
        if (!Evaluate(goodCfg, goodGame, "0.9.2").Ready) problems.Add("goodGame foi alterado durante o autoteste");

        // Reescreve um settings.ini no estado do perfil Hardcore e confere que o padrão do Lab o deixa pronto.
        var tmpIni = Path.Combine(Path.GetTempPath(), $"brlauncher-lab-selftest-{Guid.NewGuid():N}.ini");
        try
        {
            File.WriteAllText(tmpIni, SettingsService.BuildProfileIni(SettingsService.Profiles.First(p => p.Tag == SettingsService.HardcoreProfile)));
            var ini = IniFile.Load(tmpIni);
            WriteLabIni(ini, LabGameSettings());
            ini.Save();
            var after = SettingsService.Load(tmpIni);
            var afterEval = Evaluate(goodCfg, after, "0.9.2", ReadScalingMode(tmpIni));
            if (!afterEval.Ready)
                problems.Add($"padrão do Lab não deixou o settings.ini pronto ({string.Join("; ", afterEval.Hard.Where(c => !c.Ok).Select(c => c.Label))})");
            var afterText = File.ReadAllText(tmpIni);
            if (!afterText.Contains("scaling_mode = 2/3", StringComparison.Ordinal) || ReadScalingMode(tmpIni) != "2/3")
                problems.Add("scaling_mode do Lab não foi gravado");
            if (afterText.Contains("tex_lod_scale_global", StringComparison.Ordinal) || afterText.Contains("grass_lod", StringComparison.Ordinal) ||
                afterText.Contains("vrs_enabled = on", StringComparison.Ordinal))
                problems.Add("chaves do perfil econômico continuaram no settings.ini do Lab");
        }
        finally { try { File.Delete(tmpIni); } catch { } }

        // Perfil de referência (Perfis\07-PortWatch-Lab.ini) com as chaves do padrão e sem o nome antigo.
        var iniText = BuildLabIniText();
        foreach (var needle in new[]
                 {
                     "upscaler = dlss", "upscaler_mode = quality", "frame_generation = off", "neural_rendering = off",
                     "frame_warp = off", "texture_detail = full", "directional_shadow_quality = ultra",
                     "water_reflection_res_x = 2048", "rt_directional_shadows = ultra", "vrs_enabled = off"
                 })
            if (!iniText.Contains(needle, StringComparison.Ordinal)) problems.Add($"perfil do Lab sem '{needle}'");
        if (!iniText.Contains("3840×2160", StringComparison.Ordinal) || !iniText.Contains("PortWatch Lab", StringComparison.Ordinal))
            problems.Add("cabeçalho do perfil do Lab incompleto");
        foreach (var needle in new[] { "frame_rate = 60", "scaling_mode = 2/3", "reflex = on", "ray_reconstruction = off" })
            if (!iniText.Contains(needle, StringComparison.Ordinal)) problems.Add($"perfil do Lab sem '{needle}'");

        // Resumo do relatório: precisa trazer runtime, padrão, hardware e os campos do formulário.
        var hw = new HardwareProfile { GpuName = "Placa Teste", VramGb = 16, CpuName = "CPU Teste", Threads = 16, RamGb = 32, ScreenRes = "3440x1440", RefreshHz = 120 };
        var report = BuildReport(goodCfg, goodGame, okEval, hw, "0.9.2", new DateTime(2026, 12, 28, 21, 30, 0));
        foreach (var needle in new[]
                 {
                     "BRLauncher 0.9.2", "Placa Teste", "3840×2160", "DLSS, on Quality", "Frame generation: none",
                     "Ray tracing: on", "FPS médio", "VRAM (GB)", "60% VRAM", "30 (escada", "portwatch-vi.xyz"
                 })
            if (!report.Contains(needle, StringComparison.Ordinal)) problems.Add($"relatório sem '{needle}'");

        if (problems.Count > 0) return (false, "falhou: " + string.Join(", ", problems));
        return (true,
            $"padrão {okEval.HardOk}/{okEval.HardTotal} obrigatórios + {okEval.AdvisoryOk}/{okEval.AdvisoryTotal} recomendados · " +
            $"{iniText.Split('\n').Length} linhas no perfil 07-PortWatch-Lab.ini · relatório com {report.Split('\n').Length} linhas · " +
            "settings.ini do Hardcore reescrito para o Lab: pronto · recusas (FG 2x, MFG, 1440p, RT off, DLSS Desempenho, 0.9.1) OK");

        static GameSettings Copy(GameSettings g) => new()
        {
            FrameRate = g.FrameRate, Upscaler = g.Upscaler, UpscalerMode = g.UpscalerMode,
            FrameGenerator = g.FrameGenerator, FrameGeneration = g.FrameGeneration, Reflex = g.Reflex,
            FrameWarp = g.FrameWarp, NeuralRendering = g.NeuralRendering, NeuralScale = g.NeuralScale,
            RayReconstruction = g.RayReconstruction, Hdr = g.Hdr, HeatHaze = g.HeatHaze,
            TextureDetail = g.TextureDetail, DirectionalShadow = g.DirectionalShadow, Volumetrics = g.Volumetrics,
            Water = g.Water, Mirror = g.Mirror, Lighting = g.Lighting, Particle = g.Particle,
            Reflection = g.Reflection, Tree = g.Tree
        };
    }
}
