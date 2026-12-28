using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using Gta6Launcher.Models;

namespace Gta6Launcher.Services;

/// <summary>
/// Inicia o runtime do BRLauncher direto, sem interface própria, com as mesmas variáveis LARP_*
/// e argumentos do runtime (GPL-3.0-or-later; créditos no README.md).
/// O runtime roda com o nome BRLauncherGame.exe (sem o nome antigo em nenhum arquivo) e mantém o
/// título da janela como "BRLauncher".
/// </summary>
public static class GameRunner
{
    /// <summary>Nome do processo com que o jogo aparece no Windows.</summary>
    public const string GameProcessName = "BRLauncherGame";

    /// <summary>Executável do runtime do BRLauncher (único executável da pasta do runtime).</summary>
    public const string RuntimeExeName = "BRLauncherGame.exe";

    /// <summary>Título da janela do jogo na barra de tarefas / Alt+Tab.</summary>
    public const string WindowTitle = "BRLauncher";

    /// <summary>Marca o runtime próprio do BRLauncher (overlay F9/F10 com logotipo e cores do BRLauncher).</summary>
    public const string RuntimeBrandMarker = "BRLauncher-runtime.brand";

    /// <summary>Conteúdo do marcador de runtime próprio; a atualização do upstream não sobrescreve esse runtime.</summary>
    public const string RuntimeBrandValue = "brlauncher-overlay";

    /// <summary>
    /// Paleta do overlay F9/F10 com as cores do BRLauncher (Theme\Styles.xaml): fundo #05030F,
    /// superfícies #0B0720/#120C2D/#1A123F, borda #2A2060, texto #F5F3FF, apoio #8F88BE,
    /// destaque rosa neon #FF2E9A, bom #3BE08F, aviso #FFC24B e erro #FF4D7D.
    /// </summary>
    public const string OverlayThemeSpec =
        "brlauncher;bg=#05030f;bg-elevated=#0b0720;surface=#120c2d;surface-hover=#1a123f;" +
        "border=#1f1848;border-strong=#2a2060;fg=#f5f3ff;fg-muted=#8f88be;fg-subtle=#6a6396;" +
        "accent=#ff2e9a;accent-fg=#05030f;ok=#3be08f;warn=#ffc24b;danger=#ff4d7d";

    /// <summary>O runtime instalado tem o overlay/marca próprios do BRLauncher?</summary>
    public static bool HasCustomOverlay(string? runtimeRoot)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(runtimeRoot)) return false;
            var marker = Path.Combine(runtimeRoot, RuntimeBrandMarker);
            return File.Exists(marker) &&
                   File.ReadAllText(marker).Trim().Equals(RuntimeBrandValue, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    /// <summary>Grava o marcador de runtime com overlay/marca próprios (mantém o arquivo pequeno e sem BOM).</summary>
    public static void MarkCustomOverlay(string runtimeRoot)
    {
        if (string.IsNullOrWhiteSpace(runtimeRoot) || !Directory.Exists(runtimeRoot)) return;
        File.WriteAllText(Path.Combine(runtimeRoot, RuntimeBrandMarker), RuntimeBrandValue + "\n", new System.Text.UTF8Encoding(false));
    }

    private static readonly string[] ProcessNames = { GameProcessName, "game_scarlett_master" };

    /// <summary>Variáveis controladas pelo BRLauncher: limpas antes de cada lançamento (is_managed_larp_env do runtime).</summary>
    public static readonly string[] ManagedVars =
    {
        "LARP_DLSS_PRESET", "LARP_DLSS_INT8", "LARP_DLSS_INT8_DIR", "LARP_MIP_BIAS", "LARP_SUBRENDER_WORKERS",
        "LARP_LAZY_PIPELINES", "LARP_PERF_OVERLAY", "LARP_HIDE_PIPELINE_BANNER", "LARP_WEATHER_FIX", "LARP_RAIN_FIX",
        "LARP_D3D12_DRED", "LARP_NO_MODS", "LARP_MODS_DIR", "LARP_DUALSENSE", "LARP_DS_SDL", "LARP_DS_TRIGGERS",
        "LARP_DS_HAPTICS", "LARP_DS_TRIGGER_STRENGTH", "LARP_DS_LIGHTBAR", "LARP_MFG_UNLOCKER", "LARP_KEPT_MIPS_MB",
        "LARP_DSTORAGE_CACHE_GB", "LARP_VSYNC", "LARP_NO_TEARING", "LARP_ASYNC_COMPUTE", "LARP_ULTRAWIDE", "LARP_RT",
        "LARP_RESOLUTION", "LARP_DATA_DIR", "LARP_CACHE_DIR", "LARP_GAME_DIR", "LARP_GAME_LANGUAGE", "LARP_LOG",
        "LARP_DLSS_PATH", "LARP_STREAMLINE_DIR", "LARP_FSR_PATH", "LARP_XESS_PATH", "LARP_SHADER_REPLACE",
        "LARP_FIRST_PERSON", "LARP_OVERLAY_THEME", "LARP_PANEL_POSITION", "LARP_OVERLAY_OPACITY", "LARP_MENU_SCALE",
        "LARP_RR_RAW", "LARP_RR_PRESET", "LARP_ANISO", "LARP_ANISO_16", "LARP_UW_MAP"
    };

    public static bool IsRunning => ProcessNames.Any(n =>
        Process.GetProcessesByName(n).Any(p => { try { return !p.HasExited; } catch { return false; } }));

    /// <summary>Caminho do executável do runtime do BRLauncher (BRLauncherGame.exe).</summary>
    public static string? RuntimeExe(LauncherConfig cfg) =>
        string.IsNullOrWhiteSpace(cfg.RuntimeRoot) ? null : Path.Combine(cfg.RuntimeRoot, RuntimeExeName);

    /// <summary>
    /// Executável usado para rodar o jogo: BRLauncherGame.exe. Numa instalação antiga que ainda
    /// tenha só o executável com o nome legado, ele é renomeado para BRLauncherGame.exe na hora
    /// (o conteúdo é o mesmo binário do runtime). Se não for possível renomear, usa o que existir.
    /// </summary>
    public static string? LaunchExe(LauncherConfig cfg)
    {
        if (string.IsNullOrWhiteSpace(cfg.RuntimeRoot)) return null;
        var exe = Path.Combine(cfg.RuntimeRoot, RuntimeExeName);
        if (File.Exists(exe)) return exe;

        var legacy = Path.Combine(cfg.RuntimeRoot, LegacyMigrationService.LegacyExeName);
        if (!File.Exists(legacy)) return null;
        try
        {
            File.Move(legacy, exe);
            return exe;
        }
        catch
        {
            return legacy;
        }
    }

    public static (bool Ok, string Error) Start(LauncherConfig cfg)
    {
        if (string.IsNullOrWhiteSpace(cfg.RuntimeRoot))
            return (false, "Pasta do runtime do BRLauncher não configurada.");

        var runtimeExe = LaunchExe(cfg);
        if (runtimeExe == null || !File.Exists(runtimeExe))
            return (false, $"Runtime do BRLauncher não encontrado em:\n{cfg.RuntimeRoot}\n(esperado: {RuntimeExeName})");

        // Junta a build (dados .rpf) com a pasta do executável (ex.: early_xmas): o runtime
        // exige game_scarlett_master.exe na mesma pasta dos dados do jogo. Idempotente: arquivos
        // idênticos não são copiados; o que diferir é copiado com backup em Backups\Jogo_<data>\.
        var assembly = GameAssemblyService.EnsureReady(cfg);
        if (!assembly.Ok)
            return (false, assembly.Message);

        var game = cfg.GameExe;
        if (game == null)
            return (false, $"Executável do jogo não encontrado em:\n{cfg.GameDir}");

        if (IsRunning)
            return (false, "O jogo já está em execução.");

        try
        {
            // garante câmera 1ª pessoa sem conflito (só Kerosene) e menu Kerosene em F4 antes de abrir
            RuntimeTweaksService.Apply(cfg);
            var psi = NewRuntimeStart(cfg);
            ApplyCommon(psi, cfg);

            psi.ArgumentList.Add("run");
            psi.ArgumentList.Add(game);
            psi.ArgumentList.Add("--execute");
            psi.ArgumentList.Add("--console");
            psi.ArgumentList.Add(string.IsNullOrWhiteSpace(cfg.Console) ? "series-x" : cfg.Console);

            if (cfg.StreamBudgetMb is long sb && sb > 0)
            {
                psi.ArgumentList.Add("--stream-budget");
                psi.ArgumentList.Add(sb.ToString(CultureInfo.InvariantCulture));
            }
            if (cfg.CardBudgetMb is long cb && cb > 0)
            {
                psi.ArgumentList.Add("--card-budget");
                psi.ArgumentList.Add(cb.ToString(CultureInfo.InvariantCulture));
            }

            psi.ArgumentList.Add("--");
            if (cfg.SkipIntro) psi.ArgumentList.Add("-skipToIIS");

            var process = Process.Start(psi);
            if (cfg.AutoProcessPriority) _ = Task.Run(() => TuneSessionProcesses());
            _ = Task.Run(() => ApplySessionNameAsync(process));
            return (true, "");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    /// <summary>ProcessStartInfo base para o runtime do BRLauncher (diretório de trabalho e limpeza das variáveis gerenciadas).</summary>
    public static ProcessStartInfo NewRuntimeStart(LauncherConfig cfg)
    {
        var psi = new ProcessStartInfo(LaunchExe(cfg) ?? RuntimeExeName)
        {
            WorkingDirectory = cfg.RuntimeRoot,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var key in ManagedVars) psi.Environment.Remove(key);
        return psi;
    }

    /// <summary>Ambiente comum a "run" e "prepare-shaders" (paths e LARP_* de lançamento).</summary>
    public static void ApplyCommon(ProcessStartInfo psi, LauncherConfig cfg)
    {
        var root = cfg.RuntimeRoot;
        Set(psi, "LARP_LOG", "info");
        // Overlay F9/F10 com as cores do tema atual do BRLauncher (padrão = cores originais do launcher).
        psi.Environment["LARP_OVERLAY_THEME"] = ThemeService.GetOverlayThemeSpec(cfg);
        Set(psi, "LARP_PANEL_POSITION", cfg.OverlayPosition);
        Set(psi, "LARP_OVERLAY_OPACITY", cfg.OverlayOpacity.ToString(CultureInfo.InvariantCulture) + "%");
        Set(psi, "LARP_MENU_SCALE", cfg.OverlayMenuScale.ToString(CultureInfo.InvariantCulture) + "%");
        psi.Environment["NO_COLOR"] = "1";
        if (cfg.GameExe != null) Set(psi, "LARP_GAME_DIR", cfg.GameDir);
        Set(psi, "LARP_DATA_DIR", cfg.DataDir);
        Set(psi, "LARP_CACHE_DIR", cfg.CacheDir);
        Set(psi, "LARP_SHADER_REPLACE", Path.Combine(root, "shader-replace"));
        Set(psi, "LARP_DLSS_PATH", Path.Combine(root, "dlss"));
        Set(psi, "LARP_STREAMLINE_DIR", Path.Combine(root, "streamline"));
        Set(psi, "LARP_FSR_PATH", Path.Combine(root, "fsr"));
        Set(psi, "LARP_XESS_PATH", Path.Combine(root, "xess"));

        var res = cfg.Resolution;
        Set(psi, "LARP_RESOLUTION", string.IsNullOrWhiteSpace(res) || res.Equals("default", StringComparison.OrdinalIgnoreCase) ? null : res);
        Set(psi, "LARP_FRAME_RATE", cfg.FrameRate.ToString(CultureInfo.InvariantCulture));
        psi.Environment["LARP_ULTRAWIDE"] = cfg.Ultrawide ? "1" : "0";
        Set(psi, "LARP_RT", cfg.Rt);
        psi.Environment["LARP_VSYNC"] = cfg.Vsync ? "1" : "0";
        psi.Environment["LARP_NO_TEARING"] = cfg.AllowTearing ? "0" : "1";
        psi.Environment["LARP_ASYNC_COMPUTE"] = cfg.AsyncCompute ? "1" : "0";
        Set(psi, "LARP_GAME_LANGUAGE", string.IsNullOrWhiteSpace(cfg.Language) || cfg.Language.Equals("auto", StringComparison.OrdinalIgnoreCase) ? null : cfg.Language);
        // 1ª pessoa: o override do runtime (F7) e o First Person do Kerosene disputam a mesma câmera;
        // o BRLauncher deixa só o do Kerosene (F12, nativo do jogo) e desliga o do runtime.
        psi.Environment["LARP_FIRST_PERSON"] = "off";

        // ---- DLSS 5 ----
        if (!cfg.DlssPreset.Equals("default", StringComparison.OrdinalIgnoreCase))
            Set(psi, "LARP_DLSS_PRESET", cfg.DlssPreset);
        // 0.9.2: preset próprio do DLSS Ray Reconstruction (só tem efeito com ray_reconstruction=on no settings.ini).
        if (cfg.RrPreset is "f" or "e" or "d") Set(psi, "LARP_RR_PRESET", cfg.RrPreset);
        if (!cfg.DlssInt8.Equals("off", StringComparison.OrdinalIgnoreCase))
        {
            Set(psi, "LARP_DLSS_INT8", cfg.DlssInt8);
            Set(psi, "LARP_DLSS_INT8_DIR", Path.Combine(root, "dlss-int8"));
        }
        if (cfg.MipBias is double mb && double.IsFinite(mb))
            Set(psi, "LARP_MIP_BIAS", mb.ToString("0.###", CultureInfo.InvariantCulture));
        if (cfg.SubrenderWorkers != 0)
            Set(psi, "LARP_SUBRENDER_WORKERS", cfg.SubrenderWorkers.ToString(CultureInfo.InvariantCulture));

        // ---- runtime ----
        psi.Environment["LARP_LAZY_PIPELINES"] = cfg.LazyPipelines ? "1" : "0";
        psi.Environment["LARP_PERF_OVERLAY"] = cfg.PerfOverlay ? "1" : "0";
        if (cfg.HidePipelineBanner) Set(psi, "LARP_HIDE_PIPELINE_BANNER", "1");
        if (cfg.WeatherFix) Set(psi, "LARP_WEATHER_FIX", "1");
        // No runtime 0.9.x a correção de chuva vem ligada por padrão (LARP_RAIN_FIX unset = ligada):
        // envia 1/0 sempre para o check "Correção de chuva" refletir exatamente o que o jogo recebe.
        psi.Environment["LARP_RAIN_FIX"] = cfg.RainFix ? "1" : "0";
        if (cfg.GpuCrashDiagnostics) Set(psi, "LARP_D3D12_DRED", "1");
        if (cfg.KeptMipsMb is long km && km >= 0) Set(psi, "LARP_KEPT_MIPS_MB", km.ToString(CultureInfo.InvariantCulture));
        if (cfg.DStorageCacheGb is long ds && ds >= 0) Set(psi, "LARP_DSTORAGE_CACHE_GB", ds.ToString(CultureInfo.InvariantCulture));

        // ---- gráficos do runtime 0.9.x (ignorados por runtimes antigos) ----
        if (cfg.RawReflections) Set(psi, "LARP_RR_RAW", "1");
        // Proporção do filtro anisotrópico (off = padrão do jogo, 2x/4x/8x/16x): enviada sempre para
        // valer sobre o settings.ini do runtime. LARP_ANISO_16 vai junto (0/1) para runtimes 0.9.1
        // que só conhecem o interruptor antigo de 16x; no runtime novo LARP_ANISO tem prioridade.
        var aniso = cfg.AnisoFilter is ("off" or "2x" or "4x" or "8x" or "16x") ? cfg.AnisoFilter : "16x";
        psi.Environment["LARP_ANISO"] = aniso;
        psi.Environment["LARP_ANISO_16"] = aniso == "off" ? "0" : "1";
        if (cfg.UltrawidePlane) Set(psi, "LARP_UW_MAP", "plane");

        // ---- frame generation / mods ----
        var mfg = Path.Combine(root, "mfg", "MFGUnlocker.dll");
        if (cfg.UseMfgUnlocker && File.Exists(mfg)) Set(psi, "LARP_MFG_UNLOCKER", mfg);
        if (cfg.DisableNativeMods) Set(psi, "LARP_NO_MODS", "1");
        else Set(psi, "LARP_MODS_DIR", cfg.ModsDir);

        // ---- controle PlayStation (DualSense) ----
        switch (cfg.PsInput)
        {
            case "native":
                Set(psi, "LARP_DUALSENSE", "native");
                Set(psi, "LARP_DS_SDL", "0");
                break;
            case "sdl":
                Set(psi, "LARP_DUALSENSE", "auto");
                Set(psi, "LARP_DS_SDL", "1");
                break;
        }
        if (!cfg.DsTriggers) Set(psi, "LARP_DS_TRIGGERS", "0");
        if (!cfg.DsHaptics) Set(psi, "LARP_DS_HAPTICS", "0");
        if (cfg.DsTriggerStrength is "strong" or "medium" or "weak" or "off") Set(psi, "LARP_DS_TRIGGER_STRENGTH", cfg.DsTriggerStrength);
        if (!cfg.DsLightbar.Equals("dynamic", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(cfg.DsLightbar))
            Set(psi, "LARP_DS_LIGHTBAR", cfg.DsLightbar);
    }

    /// <summary>
    /// Melhora a estabilidade de frame sem usar prioridade Alta ou afinidade fixa.
    /// O Windows reverte naturalmente quando os processos terminam.
    /// </summary>
    private static void TuneSessionProcesses()
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            foreach (var name in ProcessNames)
            {
                foreach (var p in Process.GetProcessesByName(name))
                {
                    try
                    {
                        if (p.HasExited) continue;
                        if (p.PriorityClass == ProcessPriorityClass.Normal)
                            p.PriorityClass = ProcessPriorityClass.AboveNormal;
                    }
                    catch { /* acesso negado ou processo já encerrado: não interrompe o jogo */ }
                    finally { p.Dispose(); }
                }
            }
            if (IsRunning) Thread.Sleep(1000); else break;
        }
    }
    /// <summary>
    /// Dá à janela do jogo o título "BRLauncher" (barra de tarefas, Alt+Tab e Gerenciador de
    /// Tarefas). O jogo às vezes recria a janela ou troca o título ao carregar; por isso o nome
    /// é reaplicado a cada ~0,7 s enquanto o processo estiver aberto. É só o título da janela:
    /// não altera o jogo, o runtime nem arquivos.
    /// </summary>
    private static async Task ApplySessionNameAsync(Process? process)
    {
        if (process == null) return;
        try
        {
            while (true)
            {
                process.Refresh();
                if (process.HasExited) break;
                var hwnd = process.MainWindowHandle;
                if (hwnd != IntPtr.Zero && !string.Equals(process.MainWindowTitle, WindowTitle, StringComparison.Ordinal))
                    SetWindowText(hwnd, WindowTitle);
                await Task.Delay(700).ConfigureAwait(false);
            }
        }
        catch { /* processo encerrado ou sem janela: nada a fazer */ }
        finally { try { process.Dispose(); } catch { } }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SetWindowTextW", SetLastError = true)]
    private static extern bool SetWindowText(IntPtr hWnd, string lpString);

    public static void Stop()
    {
        foreach (var name in ProcessNames)
        {
            foreach (var p in Process.GetProcessesByName(name))
            {
                try
                {
                    if (p.HasExited) continue;
                    if (!p.CloseMainWindow()) p.Kill(entireProcessTree: true);
                }
                catch { }
            }
        }
    }

    private static void Set(ProcessStartInfo psi, string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value)) psi.Environment[key] = value;
    }
}
