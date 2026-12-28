using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Gta6Launcher.Services;

namespace Gta6Launcher.Models;

public sealed class LauncherConfig
{
    public string GameDir { get; set; } = "";
    /// <summary>Pasta do pacote de executável (ex.: early_xmas) sobreposto à build antes de jogar; vazio = detectar sozinho perto da build.</summary>
    public string ExecPackDir { get; set; } = "";
    /// <summary>Pasta do runtime do BRLauncher (ex.: ...\BRLauncher\Runtime\BRLauncher, com BRLauncherGame.exe).</summary>
    public string RuntimeRoot { get; set; } = "";

    /// <summary>Compatibilidade: configs antigas guardavam a pasta do runtime na chave "VodkaRoot". Só é lida, nunca gravada.</summary>
    [JsonInclude]
    [JsonPropertyName("VodkaRoot")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    private string? LegacyRuntimeRoot
    {
        get => null;
        set
        {
            if (!string.IsNullOrWhiteSpace(value) && string.IsNullOrWhiteSpace(RuntimeRoot))
                RuntimeRoot = value;
            if (!string.IsNullOrWhiteSpace(value)) _legacyRuntimeRootPresent = true;
        }
    }
    private bool _legacyRuntimeRootPresent;

    public string DataDir { get; set; } = "";
    public string CacheDir { get; set; } = "";
    public string ModsDir { get; set; } = "";
    public string Console { get; set; } = "series-x";
    public string Resolution { get; set; } = "3440x1440";
    public int FrameRate { get; set; } = 60;
    public bool Ultrawide { get; set; } = true;
    public bool Vsync { get; set; }
    public bool AllowTearing { get; set; } = true;
    public bool AsyncCompute { get; set; } = true;
    /// <summary>Eleva o processo apenas para Acima do normal durante a sessão; não fixa afinidade nem usa prioridade Alta.</summary>
    public bool AutoProcessPriority { get; set; } = true;
    public string Rt { get; set; } = "hardware";
    public string Language { get; set; } = "pt-BR";
    public string LastProfile { get; set; } = "Qualidade (DLSS 5)";

    // ------------------------------------------------------------------
    //  Opções avançadas de lançamento (página "Avançado").
    //  Mesmo mapeamento de variáveis de ambiente/argumentos do runtime (GPL-3.0-or-later,
    //  créditos no README.md), conferido no código-fonte.
    // ------------------------------------------------------------------
    /// <summary>Preset do DLSS Super Resolution (LARP_DLSS_PRESET). No runtime 0.9.2: default | J | K | L | M (A–E foram removidos e voltam para default).</summary>
    public string DlssPreset { get; set; } = "default";     // default | M L K J
    /// <summary>Preset do DLSS Ray Reconstruction (LARP_RR_PRESET, runtime 0.9.2+): default (Auto/F, cai para E em driver antigo) | f | e | d. Só vale com ray_reconstruction=on.</summary>
    public string RrPreset { get; set; } = "default";       // default | f | e | d
    public string DlssInt8 { get; set; } = "off";           // off | auto-precision | auto-performance | m-int8 | m-perf | l-int8 | l-perf
    public double? MipBias { get; set; }
    public int SubrenderWorkers { get; set; }               // 0 = automático; 5..8
    public bool LazyPipelines { get; set; }
    public bool PerfOverlay { get; set; } = true;
    public bool HidePipelineBanner { get; set; }
    public bool SkipIntro { get; set; } = true;
    public bool DisableNativeMods { get; set; }
    public bool WeatherFix { get; set; }
    public bool RainFix { get; set; }
    public bool GpuCrashDiagnostics { get; set; }
    public bool UseMfgUnlocker { get; set; } = true;
    public string PsInput { get; set; } = "auto";           // auto | native | sdl
    public bool DsTriggers { get; set; } = true;
    public bool DsHaptics { get; set; } = true;
    public string DsTriggerStrength { get; set; } = "strong"; // strong | medium | weak | off
    public string DsLightbar { get; set; } = "dynamic";
    public long? StreamBudgetMb { get; set; }
    public long? CardBudgetMb { get; set; }
    public long? KeptMipsMb { get; set; }
    public long? DStorageCacheGb { get; set; }
    public string PrepareMode { get; set; } = "full";       // full | balanced | fast

    // ------------------------------------------------------------------
    //  Opções gráficas do runtime 0.9.x (página "Avançado").
    //  Todas desligadas por padrão; runtimes anteriores (0.8.x ou mais antigos) as ignoram.
    // ------------------------------------------------------------------
    /// <summary>Raw reflections (LARP_RR_RAW=1): reflexos sem filtro denoisados pelo DLSS Ray Reconstruction; exige RTX + DLSS + RR e reiniciar o jogo.</summary>
    public bool RawReflections { get; set; }
    /// <summary>Proporção do filtro anisotrópico do runtime 0.9.x (LARP_ANISO): off = padrão do jogo, 2x, 4x, 8x ou 16x (padrão 16x, como no runtime).</summary>
    public string AnisoFilter { get; set; } = "16x";
    /// <summary>Campo antigo ("Desligar filtro anisotrópico 16x"): true vira AnisoFilter = "off" ao carregar; nunca gravado.</summary>
    [JsonInclude]
    [JsonPropertyName("DisableAniso16")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    private bool? LegacyDisableAniso16
    {
        get => null;
        set
        {
            if (value == true) AnisoFilter = "off";
            if (value != null) _legacyAniso16Present = true;
        }
    }
    private bool _legacyAniso16Present;
    /// <summary>Plano de interface ultrawide estilo Series X (LARP_UW_MAP=plane).</summary>
    public bool UltrawidePlane { get; set; }

    // ------------------------------------------------------------------
    //  Atualizações automáticas (página Configurações).
    // ------------------------------------------------------------------
    /// <summary>URL ou caminho do manifesto de atualização do BRLauncher; vazio = Atualizacoes\manifest.json ao lado do exe.</summary>
    public string UpdateFeed { get; set; } = "";
    /// <summary>Verifica atualizações do BRLauncher e do runtime ao abrir e a cada 6 horas.</summary>
    public bool AutoCheckUpdates { get; set; } = true;
    /// <summary>Baixa e aplica sozinho atualizações do runtime do BRLauncher (com o jogo fechado, com backup e SHA-256).</summary>
    public bool AutoInstallRuntimeUpdates { get; set; } = true;
    /// <summary>Ao abrir o launcher, baixa e aplica sozinho uma nova versão do BRLauncher (fecha e reabre).</summary>
    public bool AutoInstallLauncherUpdates { get; set; } = true;

    // ------------------------------------------------------------------
    //  Tema / cores (página Temas). O padrão mantém o visual atual.
    // ------------------------------------------------------------------
    /// <summary>Preset de tema: default, green, cyan, blue, purple, orange, red, custom.</summary>
    public string ThemePreset { get; set; } = "default";
    /// <summary>Cor de destaque personalizada (#RRGGBB) quando o preset é custom.</summary>
    public string ThemeAccent { get; set; } = "#FF2E9A";

    // ------------------------------------------------------------------
    //  Overlay em jogo F9/F10 (página Temas). As cores e o ícone vêm do
    //  runtime próprio do BRLauncher; a cor de destaque segue o tema atual.
    // ------------------------------------------------------------------
    /// <summary>Canto da tela onde o overlay F9 aparece: top-left | top-right | bottom-left | bottom-right.</summary>
    public string OverlayPosition { get; set; } = "top-left";
    /// <summary>Opacidade do painel do overlay (40..100%).</summary>
    public int OverlayOpacity { get; set; } = 80;
    /// <summary>Escala do menu F10 (75..115%).</summary>
    public int OverlayMenuScale { get; set; } = 100;


    /// <summary>Opções de lançamento guardadas quando o perfil PC Fraco é ativado.</summary>
    public LaunchSnapshot? SavedLaunch { get; set; }

    /// <summary>Resultado do último "Escanear PC" (mostrado ao reabrir o launcher).</summary>
    public LastScanInfo? LastScan { get; set; }

    public static string ConfigDir => AppPaths.DataDir;

    public static string ConfigPath => Path.Combine(ConfigDir, "config.json");

    /// <summary>Local antigo (versões anteriores guardavam em %LOCALAPPDATA%\BRLauncher).</summary>
    public static string LegacyConfigPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BRLauncher", "config.json");

    [JsonIgnore]
    public string? GameExe
    {
        get
        {
            if (string.IsNullOrWhiteSpace(GameDir)) return null;
            var dir = GameAssemblyService.ResolveBuildDir(GameDir);
            if (dir == null || !Directory.Exists(dir)) return null;
            try
            {
                var direct = Path.Combine(dir, GameAssemblyService.GameExeName);
                if (File.Exists(direct)) return direct;
                return Directory.GetFiles(dir, "*.exe", SearchOption.TopDirectoryOnly)
                    .FirstOrDefault(f => Path.GetFileName(f).StartsWith("game_", StringComparison.OrdinalIgnoreCase))
                    ?? Directory.GetFiles(dir, "*.exe", SearchOption.TopDirectoryOnly).FirstOrDefault();
            }
            catch { return null; }
        }
    }

    public static LauncherConfig Load()
    {
        try
        {
            MigrateLegacyConfig();

            if (File.Exists(ConfigPath))
            {
                var loaded = JsonSerializer.Deserialize<LauncherConfig>(File.ReadAllText(ConfigPath));
                if (loaded != null)
                {
                    loaded.ExpandPortablePaths();
                    loaded.Sanitize();
                    var changed = loaded.UpgradeLegacyPaths();
                    if (changed || loaded._legacyRuntimeRootPresent || loaded._legacyAniso16Present)
                    {
                        loaded._legacyAniso16Present = false;
                        loaded.Save();
                    }
                    var bundledRuntime = Path.Combine(AppPaths.RuntimeDir, "BRLauncherGame.exe");
                    if (File.Exists(bundledRuntime)) loaded.RuntimeRoot = AppPaths.RuntimeDir;
                    if (string.IsNullOrWhiteSpace(loaded.RuntimeRoot) || string.IsNullOrWhiteSpace(loaded.DataDir) ||
                        string.IsNullOrWhiteSpace(loaded.CacheDir))
                        loaded.AutoDetect(fillMissingOnly: true);
                    return loaded;
                }
            }
        }
        catch { /* config corrompida: recria */ }

        var cfg = new LauncherConfig();
        cfg.UpgradeLegacyPaths();
        cfg.AutoDetect();
        return cfg;
    }

    /// <summary>
    /// Converte caminhos da instalação antiga (Runtime\VODKA, %APPDATA%\app.skuza.vodka) para o
    /// layout próprio do BRLauncher. Devolve true se algum caminho mudou (para regravar o config).
    /// </summary>
    private bool UpgradeLegacyPaths()
    {
        // 1) %APPDATA%\app.skuza.vodka -> %APPDATA%\BRLauncher (rename instantâneo no mesmo volume)
        LegacyMigrationService.EnsureAppData();
        // 2) Runtime\VODKA ao lado do exe -> Runtime\BRLauncher
        LegacyMigrationService.EnsureBundledRuntime();
        // 2b) %LOCALAPPDATA%\VODKA -> %LOCALAPPDATA%\BRLauncherRuntime (instalação local antiga)
        LegacyMigrationService.EnsureLocalRuntime();
        // 2c) nomes antigos em Backups\, Mods\ e Dados\Updates\ (backups, zip em cache etc.)
        LegacyMigrationService.EnsureNeutralDataNames();

        var changed = false;

        // 3) Pasta do runtime configurada (inclusive caminho personalizado ...\Runtime\VODKA)
        if (!string.IsNullOrWhiteSpace(RuntimeRoot))
        {
            var migrated = LegacyMigrationService.TryMigrateRuntime(RuntimeRoot);
            if (!string.IsNullOrWhiteSpace(migrated) && !migrated.Equals(RuntimeRoot, StringComparison.OrdinalIgnoreCase))
            {
                RuntimeRoot = migrated;
                changed = true;
            }
            else if (!Directory.Exists(RuntimeRoot) && File.Exists(Path.Combine(AppPaths.RuntimeDir, "BRLauncherGame.exe")))
            {
                // pasta não existe mais (foi renomeada junto com a instalação)
                RuntimeRoot = AppPaths.RuntimeDir;
                changed = true;
            }
        }
        else if (File.Exists(Path.Combine(AppPaths.RuntimeDir, "BRLauncherGame.exe")))
        {
            RuntimeRoot = AppPaths.RuntimeDir;
            changed = true;
        }

        if (!string.IsNullOrWhiteSpace(RuntimeRoot))
        {
            var defaultMods = Path.Combine(RuntimeRoot, "mods");
            if (string.IsNullOrWhiteSpace(ModsDir) ||
                (!Directory.Exists(ModsDir) && Directory.Exists(defaultMods)))
            {
                if (!defaultMods.Equals(ModsDir, StringComparison.OrdinalIgnoreCase))
                {
                    ModsDir = defaultMods;
                    changed = true;
                }
            }
        }
        if (!string.IsNullOrWhiteSpace(ModsDir))
        {
            var mods = ModsDir;
            if (LegacyMigrationService.TryMapRuntimePath(ref mods) &&
                !mods.Equals(ModsDir, StringComparison.OrdinalIgnoreCase))
            {
                ModsDir = mods;
                changed = true;
            }
        }

        // 4) Dados e cache em %APPDATA%\app.skuza.vodka -> %APPDATA%\BRLauncher
        var dataDir = DataDir;
        if (LegacyMigrationService.TryMapAppDataPath(ref dataDir) &&
            !dataDir.Equals(DataDir, StringComparison.OrdinalIgnoreCase))
        {
            DataDir = dataDir;
            changed = true;
        }
        var cacheDir = CacheDir;
        if (LegacyMigrationService.TryMapAppDataPath(ref cacheDir) &&
            !cacheDir.Equals(CacheDir, StringComparison.OrdinalIgnoreCase))
        {
            CacheDir = cacheDir;
            changed = true;
        }

        return changed;
    }

    /// <summary>Move a config antiga (%LOCALAPPDATA%\BRLauncher\config.json) para Dados\config.json.</summary>
    private static void MigrateLegacyConfig()
    {
        try
        {
            if (File.Exists(ConfigPath) || !File.Exists(LegacyConfigPath)) return;

            Directory.CreateDirectory(ConfigDir);
            File.Copy(LegacyConfigPath, ConfigPath, overwrite: true);
            File.Delete(LegacyConfigPath);

            var oldDir = Path.GetDirectoryName(LegacyConfigPath);
            if (!string.IsNullOrEmpty(oldDir) && Directory.Exists(oldDir) && !Directory.EnumerateFileSystemEntries(oldDir).Any())
                Directory.Delete(oldDir);
        }
        catch { /* se não der para migrar, segue com o local antigo */ }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(ConfigDir);
            // Grava os caminhos em forma portátil (relativos ao launcher ou com
            // %APPDATA%/%LOCALAPPDATA%/%USERPROFILE%) para o config não guardar
            // nomes de usuário/pastas pessoais da máquina.
            var portable = PortableCopy();
            File.WriteAllText(ConfigPath, JsonSerializer.Serialize(portable, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* não deixa o app cair por causa de I/O */ }
    }

    private void ExpandPortablePaths()
    {
        GameDir = AppPaths.ExpandPortablePath(GameDir);
        ExecPackDir = AppPaths.ExpandPortablePath(ExecPackDir);
        RuntimeRoot = AppPaths.ExpandPortablePath(RuntimeRoot);
        DataDir = AppPaths.ExpandPortablePath(DataDir);
        CacheDir = AppPaths.ExpandPortablePath(CacheDir);
        ModsDir = AppPaths.ExpandPortablePath(ModsDir);
        UpdateFeed = AppPaths.ExpandPortableLocation(UpdateFeed);
    }

    private LauncherConfig PortableCopy()
    {
        var copy = (LauncherConfig)MemberwiseClone();
        copy.GameDir = AppPaths.ToPortablePath(GameDir);
        copy.ExecPackDir = AppPaths.ToPortablePath(ExecPackDir);
        copy.RuntimeRoot = AppPaths.ToPortablePath(RuntimeRoot);
        copy.DataDir = AppPaths.ToPortablePath(DataDir);
        copy.CacheDir = AppPaths.ToPortablePath(CacheDir);
        copy.ModsDir = AppPaths.ToPortablePath(ModsDir);
        copy.UpdateFeed = AppPaths.ToPortableLocation(UpdateFeed);
        return copy;
    }

    /// <summary>
    /// Detecta sozinho a pasta do runtime do BRLauncher e o executável do jogo.
    /// O launcher tem configuração própria (config.json); o runtime é o motor que roda o jogo.
    /// </summary>
    public void AutoDetect(bool fillMissingOnly = false)
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        // 1) Pasta do runtime: ao lado do launcher e no local padrão do runtime do BRLauncher.
        if (!fillMissingOnly || string.IsNullOrWhiteSpace(RuntimeRoot))
        {
            var candidates = new[]
            {
                AppPaths.RuntimeDir,
                Path.Combine(AppContext.BaseDirectory, "BRLauncherRuntime"),
                Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "BRLauncherRuntime")),
                Path.Combine(local, LegacyMigrationService.LocalRuntimeDirName)
            };

            foreach (var dir in candidates)
            {
                if (Directory.Exists(dir) && (File.Exists(Path.Combine(dir, "BRLauncherGame.exe")) ||
                                              File.Exists(Path.Combine(dir, LegacyMigrationService.LegacyExeName))))
                {
                    RuntimeRoot = LegacyMigrationService.TryMigrateRuntime(dir) ?? dir;
                    break;
                }
            }
        }

        // 2) Dados e cache padrão (o runtime usa esses diretórios quando LARP_DATA_DIR / LARP_CACHE_DIR são passados).
        if (!fillMissingOnly || string.IsNullOrWhiteSpace(DataDir))
            DataDir = Path.Combine(AppPaths.RoamingDir, "data");
        if (!fillMissingOnly || string.IsNullOrWhiteSpace(CacheDir))
            CacheDir = Path.Combine(AppPaths.RoamingDir, "cache");

        // 3) Pasta do jogo: na primeira vez (ou sob pedido) importa do launcher-config.json do runtime, se existir.
        var runtimeConfig = Path.Combine(AppPaths.RoamingDir, "launcher-config.json");
        if (!File.Exists(runtimeConfig) && File.Exists(Path.Combine(LegacyMigrationService.LegacyAppDataDir, "launcher-config.json")))
            runtimeConfig = Path.Combine(LegacyMigrationService.LegacyAppDataDir, "launcher-config.json");
        if (!File.Exists(runtimeConfig)) return;

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(runtimeConfig));
            if (!doc.RootElement.TryGetProperty("paths", out var paths)) return;

            if (!fillMissingOnly || string.IsNullOrWhiteSpace(GameDir))
            {
                var gameDir = Str(paths, "gameDir");
                if (!string.IsNullOrWhiteSpace(gameDir) && Directory.Exists(gameDir))
                    GameDir = gameDir;
            }

            if (!fillMissingOnly)
            {
                var mods = Str(paths, "modsDir");
                if (!string.IsNullOrWhiteSpace(mods)) ModsDir = mods;
            }
        }
        catch { /* mantém o que já temos */ }
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static readonly string[] DlssPresets = { "default", "M", "L", "K", "J" };
    private static readonly string[] RrPresets = { "default", "f", "e", "d" };
    private static readonly string[] DlssInt8Modes = { "off", "auto-precision", "auto-performance", "m-int8", "m-perf", "l-int8", "l-perf" };

    /// <summary>Corrige valores fora da faixa aceita pelo runtime (igual ao Config::load do upstream).</summary>
    internal void Sanitize()
    {
        ThemePreset = (ThemePreset ?? "default").Trim().ToLowerInvariant();
        if (ThemePreset is not ("default" or "custom" or "green" or "cyan" or "blue" or "purple" or "orange" or "red" or "lime"))
            ThemePreset = "default";
        ThemeAccent = (ThemeAccent ?? "#FF2E9A").Trim();
        if (ThemeAccent.Length > 16) ThemeAccent = "#FF2E9A";
        OverlayPosition = (OverlayPosition ?? "top-left").Trim().ToLowerInvariant();
        if (OverlayPosition is not ("top-left" or "top-right" or "bottom-left" or "bottom-right"))
            OverlayPosition = "top-left";
        OverlayOpacity = OverlayOpacity <= 0 ? 80 : Math.Clamp(OverlayOpacity, 40, 100);
        OverlayMenuScale = OverlayMenuScale <= 0 ? 100 : Math.Clamp(OverlayMenuScale, 75, 115);
        UpdateFeed = (UpdateFeed ?? "").Trim();
        if (UpdateFeed.Length > 2000) UpdateFeed = UpdateFeed[..2000];
        GameDir = (GameDir ?? "").Trim();
        ExecPackDir = (ExecPackDir ?? "").Trim();
        RuntimeRoot = (RuntimeRoot ?? "").Trim();
        DataDir = (DataDir ?? "").Trim();
        CacheDir = (CacheDir ?? "").Trim();
        ModsDir = (ModsDir ?? "").Trim();
        if (SubrenderWorkers != 0) SubrenderWorkers = Math.Clamp(SubrenderWorkers, 5, 8);
        DlssPreset = (DlssPreset ?? "default").Trim();
        if (!DlssPreset.Equals("default", StringComparison.OrdinalIgnoreCase)) DlssPreset = DlssPreset.ToUpperInvariant();
        // A–E foram removidos do Super Resolution no runtime 0.9.2 (o motor volta para Auto).
        if (!DlssPresets.Contains(DlssPreset)) DlssPreset = "default";
        RrPreset = (RrPreset ?? "default").Trim().ToLowerInvariant();
        RrPreset = RrPreset switch
        {
            "f" or "6" or "auto" => "f",
            "e" or "5" => "e",
            "d" or "4" => "d",
            _ => RrPresets.Contains(RrPreset) ? RrPreset : "default"
        };
        if (!DlssInt8Modes.Contains(DlssInt8)) DlssInt8 = "off";
        if (MipBias is double b && (!double.IsFinite(b) || b < -16 || b > 16)) MipBias = null;
        if (PrepareMode is not ("full" or "balanced" or "fast")) PrepareMode = "full";
        if (PsInput is not ("auto" or "native" or "sdl")) PsInput = "auto";
        if (DsTriggerStrength is not ("strong" or "medium" or "weak" or "off")) DsTriggerStrength = "strong";
        if (string.IsNullOrWhiteSpace(DsLightbar)) DsLightbar = "dynamic";
        if (StreamBudgetMb is <= 0) StreamBudgetMb = null;
        if (CardBudgetMb is <= 0) CardBudgetMb = null;
        if (KeptMipsMb is < 0) KeptMipsMb = null;
        if (DStorageCacheGb is < 0) DStorageCacheGb = null;
        AnisoFilter = (AnisoFilter ?? "16x").Trim().ToLowerInvariant();
        AnisoFilter = AnisoFilter switch
        {
            "off" or "0" or "false" or "no" => "off",
            "2" => "2x", "4" => "4x", "8" => "8x",
            "on" or "1" or "true" or "yes" or "16" => "16x",
            _ => AnisoFilter is ("2x" or "4x" or "8x" or "16x") ? AnisoFilter : "16x"
        };
    }
}

/// <summary>Resumo salvo do escaneamento automático do PC.</summary>
public sealed class LastScanInfo
{
    public string Date { get; set; } = "";
    public string Hardware { get; set; } = "";
    public string Applied { get; set; } = "";
    public string Profile { get; set; } = "";
    public string Details { get; set; } = "";
}

/// <summary>Retrato das opções de lançamento (usado para voltar ao normal depois do perfil PC Fraco).</summary>
public sealed class LaunchSnapshot
{
    public string Console { get; set; } = "series-x";
    public string Resolution { get; set; } = "3440x1440";
    public bool Ultrawide { get; set; } = true;
    public string Rt { get; set; } = "hardware";

    public static LaunchSnapshot Capture(LauncherConfig c) => new()
    {
        Console = c.Console,
        Resolution = c.Resolution,
        Ultrawide = c.Ultrawide,
        Rt = c.Rt
    };

    public void RestoreTo(LauncherConfig c)
    {
        if (!string.IsNullOrWhiteSpace(Console)) c.Console = Console;
        if (!string.IsNullOrWhiteSpace(Resolution)) c.Resolution = Resolution;
        if (!string.IsNullOrWhiteSpace(Rt)) c.Rt = Rt;
        c.Ultrawide = Ultrawide;
    }
}
