using System.IO;

namespace Gta6Launcher.Services;

public sealed class GameSettings
{
    public int FrameRate { get; set; } = 60;
    public string Upscaler { get; set; } = "dlss";
    public string UpscalerMode { get; set; } = "quality";
    public string FrameGenerator { get; set; } = "dlss";
    public string FrameGeneration { get; set; } = "2x";
    public string Reflex { get; set; } = "on";
    public bool FrameWarp { get; set; } = true;
    public bool NeuralRendering { get; set; } = true;
    public string NeuralScale { get; set; } = "75%";
    public bool RayReconstruction { get; set; }
    public bool Hdr { get; set; } = true;
    public bool HeatHaze { get; set; }
    public string TextureDetail { get; set; } = "1 level down";
    public string DirectionalShadow { get; set; } = "high";
    public string Volumetrics { get; set; } = "high";
    public string Water { get; set; } = "medium";
    public string Mirror { get; set; } = "high";
    public string Lighting { get; set; } = "high";
    public string Particle { get; set; } = "high";
    public string Reflection { get; set; } = "high";
    public string Tree { get; set; } = "high";
}

/// <summary>Metadados de um perfil rápido (usados também para gerar a pasta Perfis).</summary>
public sealed record ProfileInfo(string Tag, string FileName, string Title, string Hint);

public static class SettingsService
{
    public const string WeakProfile = "PC Fraco";
    public const string HardcoreProfile = "Hardcore";

    public static readonly ProfileInfo[] Profiles =
    {
        new("Máximo (DLSS 5)", "01-Maximo-DLSS5.ini", "Máximo", "NR 100% · tudo ultra"),
        new("Qualidade (DLSS 5)", "02-Qualidade-DLSS5.ini", "Qualidade", "NR 75% · equilibrado"),
        new("Equilibrado", "03-Equilibrado.ini", "Equilibrado", "NR 50% · mais fps"),
        new("Desempenho", "04-Desempenho.ini", "Desempenho", "NR off · DLSS desempenho"),
        new(WeakProfile, "05-PC-Fraco.ini", "PC Fraco", "tudo no mínimo · RT off · DLSS desempenho · 1920×1080"),
        new(HardcoreProfile, "06-Hardcore.ini", "Hardcore", "tudo no mínimo · DLSS desempenho · 1280×720")
    };

    public static bool IsLowProfile(string? profile) =>
        profile == WeakProfile || profile == HardcoreProfile;

    /// <summary>
    /// Chaves extras (fora dos combos da aba Gráficos) que o perfil PC Fraco leva ao mínimo.
    /// Valores conferidos com a tabela oficial de settings do runtime upstream 0.7.6 (crates/larp-game/settings.rs; GPL-3.0-or-later).
    /// Atenção: tex_lod_scale_lod/slod1..4 têm MÍNIMOS maiores (0.5, 1, 2, 4, 8); valores menores quebravam as texturas distantes.
    /// Nos demais perfis essas chaves voltam ao padrão do runtime (a linha é removida do settings.ini).
    /// </summary>
    private static readonly (string Section, string Key, string Low)[] WeakExtras =
    {
        // [picture] — efeitos e densidade
        ("picture", "depth_of_field", "off"),
        ("picture", "motion_blur", "off"),
        ("picture", "draw_scale", "50%"),
        ("picture", "crowd_density", "25%"),
        ("picture", "traffic_density", "25%"),

        // [untested] — qualidade mínima em tudo que o jogo lê
        ("untested", "global_illumination_quality", "low"),
        ("untested", "local_shadow_quality", "low"),
        ("untested", "subsurface_scatter_quality", "low"),
        ("untested", "tessellation", "low"),
        ("untested", "alpha_transmission", "low"),
        ("untested", "bvh_quality", "low"),
        ("untested", "decal_quality", "low"),
        ("untested", "deepsurface_quality", "low"),
        ("untested", "directional_screen_space_shadow_quality", "0"),
        ("untested", "world_height_shadow_quality", "0"),
        ("untested", "decoration_resolution_shift", "1"),
        ("untested", "hair_gpu_memory_budget", "low"),
        ("untested", "hair_simulation_quality", "low"),
        ("untested", "fur_display_quality", "low"),
        ("untested", "imposter_quality", "low"),
        ("untested", "tree_tessellation_enabled", "off"),
        ("untested", "grass_lod", "0.25"),
        ("untested", "lod_scale", "0.25"),
        ("untested", "tex_lod_scale_global", "0.5"),
        ("untested", "tex_lod_scale_mat_high", "0.5"),
        ("untested", "tex_lod_scale_mat_med", "0.5"),
        ("untested", "tex_lod_scale_mat_low", "0.5"),
        ("untested", "tex_lod_scale_buildings", "0.5"),
        ("untested", "tex_lod_scale_objects", "0.5"),
        ("untested", "tex_lod_scale_hd", "0.5"),
        ("untested", "tex_lod_scale_orphan_hd", "0.5"),
        ("untested", "tex_lod_scale_lod", "0.5"),
        ("untested", "tex_lod_scale_slod1", "1"),
        ("untested", "tex_lod_scale_slod2", "2"),
        ("untested", "tex_lod_scale_slod3", "4"),
        ("untested", "tex_lod_scale_slod4", "8"),
        ("untested", "small_cull_threshold", "2"),
        ("untested", "max_tex_upgrades_per_frame", "2"),
        ("untested", "texture_streaming_quality", "low"),
        ("untested", "lens_flares_screen_res_div_exponent", "4"),
        ("untested", "ped_max_texture_quality", "low"),
        ("untested", "ped_prop_max_texture_quality", "low"),
        ("untested", "vehicle_max_texture_quality", "low"),
        ("untested", "weapon_max_texture_quality", "low"),
        ("untested", "vehicle_lod_bias", "-1"),
        ("untested", "vehicle_hd_count", "0"),
        ("untested", "pom_quality", "low"),
        ("untested", "ssro_sample_count", "1"),
        ("untested", "rt_directional_shadows", "low"),
        ("untested", "rt_local_shadows", "low"),
        ("untested", "rt_lod_light_shadows", "off"),
        ("untested", "rt_dynamic_shadows", "off"),
        ("untested", "shadow_alpha_shadow_quality", "low"),
        ("untested", "shadow_alpha_tinted_shadows", "off"),
        ("untested", "shadow_grass_shadows", "low"),
        ("untested", "shadow_long_shadows", "off"),
        ("untested", "shadow_particle_shadows", "off"),
        ("untested", "shadow_soft_shadows", "low"),
        ("untested", "volumetrics_lighting_quality", "low"),
        ("untested", "volumetrics_raymarch_resolution_unclamped", "off"),
        ("untested", "water_lighting_quality", "low"),
        ("untested", "water_reflection_res_x", "256"),
        ("untested", "water_reflection_res_y", "128"),
        ("untested", "water_reflection_ssr", "off"),
        ("untested", "water_simulation_quality", "low"),
        ("untested", "water_surface_wave_sim_quality", "low"),
        ("untested", "water_tessellation_quality", "low"),
        ("untested", "timecycle_quality", "low"),
        ("untested", "map_msaa", "off"),
        // recursos de desempenho (não são "efeitos": ajudam o PC fraco)
        ("untested", "vrs_enabled", "on"),
        ("untested", "async_compute_enabled", "on")
    };

    public static string FindSettingsPath(string dataDir)
    {
        if (!string.IsNullOrWhiteSpace(dataDir))
        {
            var preferred = Path.Combine(dataDir, "7952987A", "settings.ini");
            if (File.Exists(preferred)) return preferred;

            try
            {
                foreach (var dir in Directory.GetDirectories(dataDir))
                {
                    var candidate = Path.Combine(dir, "settings.ini");
                    if (File.Exists(candidate)) return candidate;
                }
            }
            catch { }

            return preferred;
        }

        return Path.Combine(AppPaths.RoamingDir, "data", "7952987A", "settings.ini");
    }

    public static GameSettings Load(string path)
    {
        var ini = IniFile.Load(path);
        return new GameSettings
        {
            FrameRate = int.TryParse(ini.Get("picture", "frame_rate"), out var fr) ? fr : 60,
            Upscaler = ini.Get("picture", "upscaler") ?? "dlss",
            UpscalerMode = ini.Get("picture", "upscaler_mode") ?? "quality",
            FrameGenerator = ini.Get("picture", "frame_generator") ?? "dlss",
            FrameGeneration = ini.Get("picture", "frame_generation") ?? "2x",
            Reflex = ini.Get("picture", "reflex") ?? "on",
            FrameWarp = IsOn(ini.Get("picture", "frame_warp"), true),
            NeuralRendering = IsOn(ini.Get("picture", "neural_rendering"), true),
            NeuralScale = ini.Get("picture", "neural_rendering_scale") ?? "100%",
            RayReconstruction = IsOn(ini.Get("picture", "ray_reconstruction"), false),
            Hdr = IsOn(ini.Get("picture", "hdr"), true),
            HeatHaze = IsOn(ini.Get("picture", "heat_haze"), false),
            TextureDetail = ini.Get("picture", "texture_detail") ?? "full",
            DirectionalShadow = ini.Get("untested", "directional_shadow_quality") ?? "high",
            Volumetrics = ini.Get("untested", "volumetrics_quality") ?? "high",
            Water = ini.Get("untested", "water_quality") ?? "medium",
            Mirror = ini.Get("untested", "mirror_quality") ?? "high",
            Lighting = ini.Get("untested", "lighting_quality") ?? "high",
            Particle = ini.Get("untested", "particle_quality") ?? "high",
            Reflection = ini.Get("untested", "reflection_quality") ?? "high",
            Tree = ini.Get("untested", "tree_quality") ?? "high"
        };
    }

    /// <summary>Salva apenas as chaves editáveis na aba Gráficos (não mexe nas chaves extras do perfil).</summary>
    public static void Save(GameSettings s, string path)
    {
        var ini = IniFile.Load(path);
        WriteMapped(ini, s);
        ini.Save();
    }

    /// <summary>Aplica um perfil no settings.ini e devolve o caminho do backup (ou null).</summary>
    public static string? ApplyProfile(string path, string profile)
    {
        var backup = Backup(path);
        var s = Load(path);
        ApplyToSettings(s, profile);

        var ini = IniFile.Load(path);
        WriteMapped(ini, s);
        WriteExtras(ini, profile);
        ini.Save();

        return backup;
    }

    /// <summary>
    /// Aplica a recomendação do escaneamento: perfil escolhido pelo hardware + troca de upscaler
    /// para FSR/XeSS em placas não-NVIDIA e desligamento do NR quando não há o modelo DLSS 5.
    /// </summary>
    public static string? ApplyTune(string path, TuneRecommendation rec)
    {
        var backup = ApplyProfile(path, rec.Profile);

        if (rec.OverrideUpscaler != null || rec.DisableNeural)
        {
            var s = Load(path);
            if (rec.OverrideUpscaler != null)
            {
                s.Upscaler = rec.OverrideUpscaler;
                s.FrameGenerator = rec.OverrideUpscaler;
            }
            if (rec.DisableNeural) s.NeuralRendering = false;
            s.RayReconstruction = false;
            Save(s, path);
        }

        return backup;
    }

    /// <summary>Copia o settings.ini atual para Backups\ antes de sobrescrever (mantém os 20 últimos).</summary>
    public static string? Backup(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            Directory.CreateDirectory(AppPaths.BackupsDir);
            var dest = Path.Combine(AppPaths.BackupsDir, $"settings_{DateTime.Now:yyyyMMdd-HHmmss_fff}.ini");
            File.Copy(path, dest, overwrite: true);

            foreach (var old in Directory.GetFiles(AppPaths.BackupsDir, "settings_*.ini")
                         .OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal).Skip(20))
            {
                try { File.Delete(old); } catch { }
            }
            return dest;
        }
        catch { return null; }
    }

    /// <summary>Gera (ou recria) a pasta Perfis\ com um .ini pronto para cada perfil.</summary>
    public static void ExportProfileFiles(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            foreach (var p in Profiles)
            {
                var file = Path.Combine(dir, p.FileName);
                var tmp = file + ".tmp";
                File.WriteAllText(tmp, BuildProfileIni(p));
                File.Move(tmp, file, overwrite: true);
            }
        }
        catch { /* pasta somente leitura: segue sem os arquivos de referência */ }
    }

    public static string BuildProfileIni(ProfileInfo p)
    {
        var ini = IniFile.Empty(Path.Combine(AppPaths.ProfilesDir, p.FileName));
        var s = new GameSettings();
        ApplyToSettings(s, p.Tag);
        WriteMapped(ini, s);
        WriteExtras(ini, p.Tag);

        var header = new List<string>
        {
            $"; BRLauncher — perfil {p.Title} ({p.Hint})",
            "; Gerado automaticamente pelo BRLauncher (recriado a cada abertura).",
            "; Para usar sem o launcher, copie este arquivo sobre o settings.ini do runtime do BRLauncher:",
            ";   %APPDATA%\\BRLauncher\\data\\7952987A\\settings.ini",
        };
        if (p.Tag == WeakProfile)
        {
            header.Add("; O perfil PC Fraco também ajusta o lançamento no BRLauncher:");
            header.Add(";   console series-s · LARP_RT=off · LARP_RESOLUTION=1920x1080 · LARP_ULTRAWIDE=0");
        }
        else if (p.Tag == HardcoreProfile)
        {
            header.Add("; O perfil Hardcore também ajusta o lançamento no BRLauncher:");
            header.Add(";   console series-s · LARP_RT=off · LARP_RESOLUTION=1280x720 · LARP_ULTRAWIDE=0");
        }

        return string.Join(Environment.NewLine, header) + Environment.NewLine + Environment.NewLine
               + ini.ToText() + Environment.NewLine;
    }

    /// <summary>Configurações efetivas de um perfil (usadas pelos gráficos de qualidade × FPS).</summary>
    public static GameSettings SettingsForProfile(string profile)
    {
        var s = new GameSettings();
        ApplyToSettings(s, profile);
        return s;
    }

    private static void ApplyToSettings(GameSettings s, string profile)
    {
        // Chaves que não são "qualidade" e sim opções de imagem/geração: cada perfil define o seu.
        switch (profile)
        {
            case "Máximo (DLSS 5)":
                s.Upscaler = "dlss";
                s.UpscalerMode = "quality";
                s.FrameGenerator = "dlss";
                s.FrameGeneration = "2x";
                s.Reflex = "on";
                s.NeuralRendering = true;
                s.NeuralScale = "100%";
                s.RayReconstruction = false;
                s.FrameWarp = true;
                s.Hdr = true;
                s.HeatHaze = false;
                s.TextureDetail = "full";
                s.DirectionalShadow = "ultra";
                s.Volumetrics = "ultra";
                s.Water = "high";
                s.Mirror = "ultra";
                s.Lighting = "ultra";
                s.Particle = "ultra";
                s.Reflection = "ultra";
                s.Tree = "ultra";
                break;

            case "Equilibrado":
                s.Upscaler = "dlss";
                s.UpscalerMode = "quality";
                s.FrameGenerator = "dlss";
                s.FrameGeneration = "2x";
                s.Reflex = "on";
                s.NeuralRendering = true;
                s.NeuralScale = "50%";
                s.RayReconstruction = false;
                s.FrameWarp = true;
                s.Hdr = true;
                s.HeatHaze = false;
                s.TextureDetail = "1 level down";
                s.DirectionalShadow = "high";
                s.Volumetrics = "medium";
                s.Water = "medium";
                s.Mirror = "high";
                s.Lighting = "high";
                s.Particle = "medium";
                s.Reflection = "high";
                s.Tree = "high";
                break;

            case "Desempenho":
                s.Upscaler = "dlss";
                s.UpscalerMode = "performance";
                s.FrameGenerator = "dlss";
                s.FrameGeneration = "2x";
                s.Reflex = "on";
                s.NeuralRendering = false;
                s.NeuralScale = "50%";
                s.RayReconstruction = false;
                s.FrameWarp = true;
                s.Hdr = true;
                s.HeatHaze = false;
                s.TextureDetail = "1 level down";
                s.DirectionalShadow = "high";
                s.Volumetrics = "low";
                s.Water = "low";
                s.Mirror = "medium";
                s.Lighting = "medium";
                s.Particle = "medium";
                s.Reflection = "medium";
                s.Tree = "medium";
                break;

            case HardcoreProfile:
                // Modo extremo: resolução 1280×720 no launcher + DLSS Desempenho, tudo no mínimo.
                // Correção de texturas bugadas: texturas 1 nível abaixo (igual ao PC Fraco / preset
                // Performance do runtime) e DLSS Desempenho (640×360); "2 levels down" + Ultra Desempenho
                // (427×240) deixavam as texturas borradas/piscando.
                s.Upscaler = "dlss";
                s.UpscalerMode = "performance";
                s.FrameGenerator = "dlss";
                s.FrameGeneration = "2x";
                s.Reflex = "on";
                s.NeuralRendering = false;
                s.NeuralScale = "25%";
                s.RayReconstruction = false;
                s.FrameWarp = false;
                s.Hdr = false;
                s.HeatHaze = false;
                s.TextureDetail = "1 level down";
                s.DirectionalShadow = "low";
                s.Volumetrics = "low";
                s.Water = "low";
                s.Mirror = "low";
                s.Lighting = "low";
                s.Particle = "low";
                s.Reflection = "low";
                s.Tree = "low";
                break;

            case WeakProfile:
                // Mínimo possível de efeitos: NR/RR/RT/HDR/heat haze/frame warp desligados,
                // DLSS Performance + FG 2x, texturas 1 nível abaixo (como o preset Performance do runtime) e tudo em low/off.
                s.Upscaler = "dlss";
                s.UpscalerMode = "performance";
                s.FrameGenerator = "dlss";
                s.FrameGeneration = "2x";
                s.Reflex = "on";
                s.NeuralRendering = false;
                s.NeuralScale = "25%";
                s.RayReconstruction = false;
                s.FrameWarp = false;
                s.Hdr = false;
                s.HeatHaze = false;
                s.TextureDetail = "1 level down";
                s.DirectionalShadow = "low";
                s.Volumetrics = "low";
                s.Water = "low";
                s.Mirror = "low";
                s.Lighting = "low";
                s.Particle = "low";
                s.Reflection = "low";
                s.Tree = "low";
                break;

            default: // Qualidade (DLSS 5)
                s.Upscaler = "dlss";
                s.UpscalerMode = "quality";
                s.FrameGenerator = "dlss";
                s.FrameGeneration = "2x";
                s.Reflex = "on";
                s.NeuralRendering = true;
                s.NeuralScale = "75%";
                s.RayReconstruction = false;
                s.FrameWarp = true;
                s.Hdr = true;
                s.HeatHaze = false;
                s.TextureDetail = "1 level down";
                s.DirectionalShadow = "high";
                s.Volumetrics = "high";
                s.Water = "medium";
                s.Mirror = "high";
                s.Lighting = "high";
                s.Particle = "high";
                s.Reflection = "high";
                s.Tree = "high";
                break;
        }
    }

    internal static void WriteMapped(IniFile ini, GameSettings s)
    {
        ini.Set("picture", "frame_rate", s.FrameRate.ToString());
        ini.Set("picture", "upscaler", s.Upscaler);
        ini.Set("picture", "upscaler_mode", s.UpscalerMode);
        ini.Set("picture", "frame_generator", s.FrameGenerator);
        ini.Set("picture", "frame_generation", s.FrameGeneration);
        ini.Set("picture", "reflex", s.Reflex);
        ini.Set("picture", "neural_rendering", s.NeuralRendering ? "on" : "off");
        ini.Set("picture", "neural_rendering_scale", s.NeuralScale);
        ini.Set("picture", "ray_reconstruction", s.RayReconstruction ? "on" : "off");
        ini.Set("picture", "frame_warp", s.FrameWarp ? "on" : "off");
        ini.Set("picture", "hdr", s.Hdr ? "on" : "off");
        ini.Set("picture", "heat_haze", s.HeatHaze ? "on" : "off");
        ini.Set("picture", "texture_detail", s.TextureDetail);
        ini.Set("untested", "directional_shadow_quality", s.DirectionalShadow);
        ini.Set("untested", "volumetrics_quality", s.Volumetrics);
        ini.Set("untested", "water_quality", s.Water);
        ini.Set("untested", "mirror_quality", s.Mirror);
        ini.Set("untested", "lighting_quality", s.Lighting);
        ini.Set("untested", "particle_quality", s.Particle);
        ini.Set("untested", "reflection_quality", s.Reflection);
        ini.Set("untested", "tree_quality", s.Tree);
    }

    private static void WriteExtras(IniFile ini, string profile)
    {
        var weak = IsLowProfile(profile);
        foreach (var (section, key, low) in WeakExtras)
            ini.Set(section, key, weak ? low : null);
    }

    private static bool IsOn(string? value, bool fallback) =>
        value == null ? fallback : value.Trim().Equals("on", StringComparison.OrdinalIgnoreCase);
}
