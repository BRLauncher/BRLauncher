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
    public string VodkaRoot { get; set; } = "";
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
    //  Mesmo mapeamento de variáveis de ambiente/argumentos do launcher
    //  oficial do VODKA (GPL-3.0, skuza-oss/vodka), conferido no código-fonte.
    // ------------------------------------------------------------------
    public string DlssPreset { get; set; } = "default";     // default | M L K J E D C B A
    public string DlssInt8 { get; set; } = "off";           // off | auto-precision | auto-performance | m-int8 | m-perf | l-int8 | l-perf
    public double? MipBias { get; set; }
    public int SubrenderWorkers { get; set; }               // 0 = automático; 5..8
    public bool LazyPipelines { get; set; }
    public bool PerfOverlay { get; set; }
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
    //  Atualizações automáticas (página Configurações).
    // ------------------------------------------------------------------
    /// <summary>URL ou caminho do manifesto de atualização do BRLauncher; vazio = Atualizacoes\manifest.json ao lado do exe.</summary>
    public string UpdateFeed { get; set; } = "";
    /// <summary>Verifica atualizações do BRLauncher e do runtime ao abrir e a cada 6 horas.</summary>
    public bool AutoCheckUpdates { get; set; } = true;
    /// <summary>Baixa e aplica sozinho atualizações do runtime VODKA (com o jogo fechado, com backup e SHA-256).</summary>
    public bool AutoInstallRuntimeUpdates { get; set; } = true;
    /// <summary>Ao abrir o launcher, baixa e aplica sozinho uma nova versão do BRLauncher (fecha e reabre).</summary>
    public bool AutoInstallLauncherUpdates { get; set; } = true;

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
                    loaded.Sanitize();
                    var bundledRuntime = Path.Combine(AppContext.BaseDirectory, "Runtime", "VODKA", "vodka.exe");
                    if (File.Exists(bundledRuntime)) loaded.VodkaRoot = Path.GetDirectoryName(bundledRuntime)!;
                    if (string.IsNullOrWhiteSpace(loaded.VodkaRoot) || string.IsNullOrWhiteSpace(loaded.DataDir))
                        loaded.AutoDetect(fillMissingOnly: true);
                    return loaded;
                }
            }
        }
        catch { /* config corrompida: recria */ }

        var cfg = new LauncherConfig();
        cfg.AutoDetect();
        return cfg;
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
            File.WriteAllText(ConfigPath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* não deixa o app cair por causa de I/O */ }
    }

    /// <summary>
    /// Detecta sozinho as pastas do VODKA e o executável do jogo.
    /// O launcher tem configuração própria (config.json); o VODKA é só o motor que roda o jogo.
    /// </summary>
    public void AutoDetect(bool fillMissingOnly = false)
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        // 1) Pasta do runtime: procura ao lado do launcher e no local padrão do VODKA.
        if (!fillMissingOnly || string.IsNullOrWhiteSpace(VodkaRoot))
        {
            var candidates = new[]
            {
                Path.Combine(AppContext.BaseDirectory, "Runtime", "VODKA"),
                Path.Combine(AppContext.BaseDirectory, "VODKA"),
                Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "VODKA")),
                Path.Combine(local, "VODKA")
            };

            foreach (var dir in candidates)
            {
                if (Directory.Exists(dir) && File.Exists(Path.Combine(dir, "vodka.exe")))
                {
                    VodkaRoot = dir;
                    break;
                }
            }
        }

        // 2) Dados e cache padrão (o runtime usa esses diretórios quando LARP_DATA_DIR / LARP_CACHE_DIR são passados).
        if (!fillMissingOnly || string.IsNullOrWhiteSpace(DataDir))
            DataDir = Path.Combine(appData, "app.skuza.vodka", "data");
        if (!fillMissingOnly || string.IsNullOrWhiteSpace(CacheDir))
            CacheDir = Path.Combine(appData, "app.skuza.vodka", "cache");

        // 3) Pasta do jogo: na primeira vez (ou sob pedido) importa do launcher-config.json do VODKA, se existir.
        var vodkaConfig = Path.Combine(appData, "app.skuza.vodka", "launcher-config.json");
        if (!File.Exists(vodkaConfig)) return;

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(vodkaConfig));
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
    private static readonly string[] DlssPresets = { "default", "M", "L", "K", "J", "E", "D", "C", "B", "A" };
    private static readonly string[] DlssInt8Modes = { "off", "auto-precision", "auto-performance", "m-int8", "m-perf", "l-int8", "l-perf" };

    /// <summary>Corrige valores fora da faixa aceita pelo runtime (igual ao Config::load do VODKA).</summary>
    private void Sanitize()
    {
        UpdateFeed = (UpdateFeed ?? "").Trim();
        if (UpdateFeed.Length > 2000) UpdateFeed = UpdateFeed[..2000];
        GameDir = (GameDir ?? "").Trim();
        ExecPackDir = (ExecPackDir ?? "").Trim();
        if (SubrenderWorkers != 0) SubrenderWorkers = Math.Clamp(SubrenderWorkers, 5, 8);
        if (!DlssPresets.Contains(DlssPreset)) DlssPreset = "default";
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
