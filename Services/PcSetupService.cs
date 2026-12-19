using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Gta6Launcher.Models;

namespace Gta6Launcher.Services;

public enum CheckStatus { Ok, Warn, Bad, Info }

public sealed record SetupCheck(string Id, string Title, string Detail, CheckStatus Status, string? FixLabel = null, bool NeedsAdmin = false);

/// <summary>
/// "PC Setup": os mesmos checks de pcsetup.rs / platform/windows/checks.rs do VODKA (GPL-3.0, skuza-oss/vodka),
/// com correção aplicável quando dá para fazer isso com segurança, mais a preparação offline de shaders.
/// </summary>
public static class PcSetupService
{
    private const string MemoryKey = @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management";
    private const string GpuPrefsKey = @"Software\Microsoft\DirectX\UserGpuPreferences";

    private static readonly (string Exe, string Name)[] Remappers =
    {
        ("ds4windows.exe", "DS4Windows"), ("dsx.exe", "DSX"), ("rewasd.exe", "reWASD"), ("rewasdengine.exe", "reWASD"),
        ("x360ce.exe", "x360ce"), ("joytokey.exe", "JoyToKey"), ("antimicrox.exe", "AntiMicroX")
    };
    private static readonly (string Exe, string Name)[] Overlays = { ("rtss.exe", "RivaTuner Statistics Server"), ("msiafterburner.exe", "MSI Afterburner") };

    private static readonly Regex ReleaseShader = new(@"^[0-9a-fA-F]{16}\.(compute|pixel|vertex|mesh)\.(dxil|views|interface|cbvs|srvs|tsrvs|tuavs)$", RegexOptions.Compiled);

    // ------------------------------------------------------------------
    //  Checks
    // ------------------------------------------------------------------
    public static List<SetupCheck> Run(LauncherConfig cfg, Action<int, string>? progress = null)
    {
        var checks = new List<SetupCheck>();
        // Junta a build com a pasta do executável (ex.: early_xmas) antes de conferir os arquivos do jogo.
        try { GameAssemblyService.EnsureReady(cfg); } catch { /* falha na junção aparece em GameFilesCheck */ }
        progress?.Invoke(6, "Lendo GPU, VRAM e driver NVIDIA...");
        var gpu = SystemInfo.QueryGpu();
        var nvidia = gpu != null && gpu.Name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase);
        var vram = gpu?.TotalGb ?? 0;
        var root = cfg.VodkaRoot;
        var exe = GameRunner.LaunchExe(cfg);
        var hasExe = exe != null && File.Exists(exe);

        // GPU
        checks.Add(gpu == null
            ? new("gpu", "Placa de vídeo", "nvidia-smi não respondeu.", CheckStatus.Info)
            : new("gpu", "Placa de vídeo", $"{gpu.Name} · {vram:0.#} GB", nvidia ? CheckStatus.Ok : CheckStatus.Warn));

        // Driver
        if (gpu != null)
            checks.Add(new("driver", "Driver NVIDIA", $"Driver {gpu.Driver}", nvidia ? CheckStatus.Ok : CheckStatus.Info));

        progress?.Invoke(16, "Verificando preset de VRAM e pagefile do Windows...");
        // Preset por VRAM (recommended_preset do VODKA)
        if (gpu != null && vram > 0 && vram < 11)
        {
            var wantTex = vram < 7 ? "1 level down" : null;
            var tex = CurrentTextureDetail(cfg);
            var ok = cfg.Console == "series-s" && (wantTex == null || tex == wantTex);
            checks.Add(ok
                ? new("preset", "Ajustes para a VRAM", $"Correto para {vram:0} GB: Series S{(wantTex != null ? " e textura 1 nível abaixo" : "")}.", CheckStatus.Ok)
                : new("preset", "Ajustes para a VRAM", $"Recomendado para {vram:0} GB: Series S{(wantTex != null ? " e textura 1 nível abaixo (texturas pretas/borradas em 6 GB)" : "")}. Hoje: console {cfg.Console}, textura {tex}.", CheckStatus.Warn, "Aplicar recomendado"));
        }

        // Pagefile
        checks.Add(PagefileCheck(cfg));

        progress?.Invoke(30, "Conferindo perfil de shader da NVIDIA e GPU preferida...");
        // Perfil NVIDIA (shader heap)
        if (nvidia && hasExe)
        {
            var code = ProbeNvProfile(root, exe!);
            checks.Add(code switch
            {
                0 => new("nvprofile", "Perfil de shader cache da NVIDIA", "Shader heap elevado para o BRLauncherGame.exe (evita o erro 0x887A0005).", CheckStatus.Ok),
                2 => new("nvprofile", "Perfil de shader cache da NVIDIA", "Heap do driver no padrão (512 MB): placas de 8 GB podem dar 0x887A0005. Precisa de administrador (UAC).", CheckStatus.Warn, "Aplicar perfil (UAC)", true),
                _ => new("nvprofile", "Perfil de shader cache da NVIDIA", "Não foi possível verificar.", CheckStatus.Info)
            });
        }

        // GPU usada pelo processo do jogo (HKCU, sem admin)
        if (nvidia && hasExe)
        {
            var pref = ReadGpuPref(exe!);
            var high = pref.Split(';').Select(p => p.Trim()).FirstOrDefault(p => p.StartsWith("GpuPreference=", StringComparison.OrdinalIgnoreCase)) == "GpuPreference=2";
            checks.Add(high
                ? new("gpupref", "GPU usada pelo jogo (BRLauncherGame.exe)", "Definida como alto desempenho.", CheckStatus.Ok)
                : new("gpupref", "GPU usada pelo jogo (BRLauncherGame.exe)", "Em PC com mais de uma GPU, o Windows pode usar a integrada (lento ou erro 0xC0000409).", CheckStatus.Warn, "Usar GPU de alto desempenho"));
        }

        progress?.Invoke(46, "Lendo HAGS, arquivos do jogo e shaders substituídos...");
        // HAGS
        var hags = SystemInfo.HagsEnabled();
        checks.Add(hags switch
        {
            true => new("hags", "Agendamento de GPU acelerado por hardware", "Ativo.", CheckStatus.Ok),
            false => new("hags", "Agendamento de GPU acelerado por hardware", "Desativado. Ative e reinicie o Windows.", CheckStatus.Warn, "Ativar HAGS (UAC)", true),
            null => new("hags", "Agendamento de GPU acelerado por hardware", "Não foi possível ler.", CheckStatus.Info)
        });

        // Arquivos do jogo
        checks.Add(GameFilesCheck(cfg));

        // shader-replace
        checks.Add(ShaderReplaceCheck(root));

        progress?.Invoke(68, "Verificando remapeadores de controle, overlays e disco...");
        // Remapeadores / overlays
        var procs = Process.GetProcesses().Select(p => { try { return p.ProcessName.ToLowerInvariant() + ".exe"; } catch { return ""; } }).ToHashSet();
        var foundR = Remappers.Where(r => procs.Contains(r.Exe)).Select(r => r.Name).Distinct().ToList();
        checks.Add(foundR.Count == 0
            ? new("remappers", "Remapeadores de controle", "Nenhum aberto.", CheckStatus.Ok)
            : new("remappers", "Remapeadores de controle", $"{string.Join(", ", foundR)} aberto: pode trocar gatilhos/bumpers ou duplicar botões. Feche enquanto joga.", CheckStatus.Warn));
        var foundO = Overlays.Where(o => procs.Contains(o.Exe)).Select(o => o.Name).Distinct().ToList();
        if (foundO.Count > 0)
            checks.Add(new("overlays", "Overlays", $"{string.Join(", ", foundO)} aberto: pode travar a geração de quadros ou custar FPS.", CheckStatus.Warn));

        // Memória e disco
        checks.Add(MemoryDiskCheck(cfg));

        progress?.Invoke(84, "Conferindo modelo DLSS 5 Neural Rendering...");
        // Modelo NR
        checks.Add(SystemInfo.NeuralModelInstalled(root)
            ? new("nrmodel", "Modelo DLSS 5 Neural Rendering", "nvngx_dlssnr.dll instalado.", CheckStatus.Ok)
            : new("nrmodel", "Modelo DLSS 5 Neural Rendering", "nvngx_dlssnr.dll ausente em dlss\\.", CheckStatus.Warn));

        progress?.Invoke(93, $"{checks.Count} verificações executadas — consolidando resultado...");
        return checks;
    }

    private static SetupCheck PagefileCheck(LauncherConfig cfg)
    {
        var pf = SystemInfo.GetPagefile();
        var mem = SystemInfo.GetMemory();
        var ramMb = (long)(mem.PhysTotalGb * 1024);
        var wanted = Math.Max(16 * 1024L, 36 * 1024L - ramMb);
        var sysDrive = Environment.GetEnvironmentVariable("SystemDrive") ?? "C:";
        var free = FreeGb(sysDrive + "\\");
        var title = "Pagefile do Windows";

        if (pf.InitialMb == 0 && pf.MaxMb == 0)
        {
            if (free is double f && f < 20)
                return new("pagefile", title, $"Gerenciado pelo sistema, mas só {f:0.#} GB livres em {sysDrive}: o Windows precisa de ~20 GB livres para crescer o pagefile (erro 1455).", CheckStatus.Warn);
            return new("pagefile", title, "Gerenciado pelo sistema: o Windows cresce quando o jogo precisa.", CheckStatus.Ok);
        }
        if (pf.MaxMb >= wanted)
            return new("pagefile", title, $"Personalizado, até {pf.MaxMb / 1024} GB.", CheckStatus.Ok);
        return new("pagefile", title, $"Personalizado e pequeno (até {pf.MaxMb / 1024} GB; commit limite ~{(ramMb + pf.MaxMb) / 1024} GB). Pode dar erro 1455 / 0xC0000409.", CheckStatus.Bad, "Deixar gerenciado pelo Windows (UAC)", true);
    }

    private static SetupCheck GameFilesCheck(LauncherConfig cfg)
    {
        var exe = cfg.GameExe;
        if (exe == null) return new("gamefiles", "Arquivos do jogo", "Escolha a pasta do jogo em Configurações.", CheckStatus.Info);
        try
        {
            var header = new byte[64];
            using (var fs = File.OpenRead(exe)) fs.ReadExactly(header);
            if (!(header[0] == 'M' && header[1] == 'Z'))
                return new("gamefiles", "Arquivos do jogo", $"{Path.GetFileName(exe)} sem cabeçalho MZ válido. Verifique a pasta do jogo.", CheckStatus.Bad);
        }
        catch (Exception ex)
        {
            return new("gamefiles", "Arquivos do jogo", "Não foi possível ler o executável: " + ex.Message, CheckStatus.Bad);
        }
        var dir = Path.GetDirectoryName(exe)!;
        var missing = new[] { "appdata0.rpf", Path.Combine("data", "ttdb", "graphics", "ttdb_graphics.ttpf") }
            .Where(p => !File.Exists(Path.Combine(dir, p))).ToList();
        return missing.Count == 0
            ? new("gamefiles", "Arquivos do jogo", "Executável e arquivos essenciais encontrados.", CheckStatus.Ok)
            : new("gamefiles", "Arquivos do jogo", "Faltam: " + string.Join(", ", missing), CheckStatus.Bad);
    }

    private static SetupCheck ShaderReplaceCheck(string root)
    {
        if (string.IsNullOrWhiteSpace(root)) return new("shaders", "Shaders substituídos (shader-replace)", "Pasta do VODKA não configurada.", CheckStatus.Info);
        var dir = Path.Combine(root, "shader-replace");
        if (!Directory.Exists(dir)) return new("shaders", "Shaders substituídos (shader-replace)", "Pasta shader-replace ausente ao lado do vodka.exe: extraia o arquivo vodka-win64.zip completo.", CheckStatus.Bad);
        try
        {
            int release = 0, foreign = 0;
            foreach (var f in Directory.EnumerateFiles(dir))
            {
                var n = Path.GetFileName(f);
                if (ReleaseShader.IsMatch(n)) release++;
                else if (n.EndsWith(".dxil", StringComparison.OrdinalIgnoreCase)) foreign++;
            }
            if (release == 0) return new("shaders", "Shaders substituídos (shader-replace)", "Nenhum shader oficial encontrado: reinstale o pacote shader-replace.", CheckStatus.Bad);
            return foreign == 0
                ? new("shaders", "Shaders substituídos (shader-replace)", $"{release} shaders oficiais.", CheckStatus.Ok)
                : new("shaders", "Shaders substituídos (shader-replace)", $"{release} shaders oficiais + {foreign} de outros pacotes (Victory/LarpCity misturados podem causar pipelines faltando).", CheckStatus.Warn);
        }
        catch (Exception ex) { return new("shaders", "Shaders substituídos (shader-replace)", ex.Message, CheckStatus.Info); }
    }

    private static SetupCheck MemoryDiskCheck(LauncherConfig cfg)
    {
        var mem = SystemInfo.GetMemory();
        var notes = new List<string>();
        var status = CheckStatus.Ok;
        if (mem.PhysTotalGb < 15) { status = CheckStatus.Warn; notes.Add($"{mem.PhysTotalGb:0} GB RAM: precisa de 16 GB ou mais; mantenha o pagefile gerenciado e feche apps."); }
        else notes.Add($"{mem.PhysTotalGb:0} GB RAM.");
        if (FreeGb(cfg.CacheDir) is double free)
        {
            if (free < 20) { status = CheckStatus.Warn; notes.Add($"Só {free:0} GB livres no disco do cache de shaders: mantenha 20 GB livres."); }
            else notes.Add($"{free:0} GB livres no disco do cache.");
        }
        return new("memory", "Memória e disco", string.Join(" ", notes), status);
    }

    // ------------------------------------------------------------------
    //  Correções
    // ------------------------------------------------------------------
    public static (bool Ok, string Message) ApplyFix(string id, LauncherConfig cfg)
    {
        try
        {
            switch (id)
            {
                case "pagefile":
                {
                    var drive = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:").TrimEnd('\\', '/');
                    var r = RunElevatedScript($"Set-ItemProperty -Path '{MemoryKey}' -Name PagingFiles -Type MultiString -Value '{drive}\\pagefile.sys 0 0'");
                    return r.Ok ? (true, "Pagefile definido como gerenciado pelo sistema. Reinicie o Windows para aplicar.") : (false, "Cancelado ou falhou (UAC).");
                }
                case "hags":
                {
                    var r = RunElevatedScript("Set-ItemProperty -Path 'HKLM:\\SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers' -Name HwSchMode -Type DWord -Value 2");
                    return r.Ok ? (true, "Agendamento de GPU acelerado ativado. Reinicie o Windows para aplicar.") : (false, "Cancelado ou falhou (UAC).");
                }
                case "nvprofile":
                {
                    var exe = GameRunner.LaunchExe(cfg);
                    if (exe == null || !File.Exists(exe)) return (false, "vodka.exe não encontrado.");
                    var r = RunElevatedScript($"Start-Process -FilePath '{Q(exe)}' -ArgumentList 'nvprofile' -WorkingDirectory '{Q(cfg.VodkaRoot)}' -Verb RunAs -Wait");
                    var code = ProbeNvProfile(cfg.VodkaRoot, exe);
                    return code == 0 ? (true, "Perfil NVIDIA aplicado.") : (!r.Ok ? (false, "Cancelado ou falhou (UAC).") : (false, "O perfil NVIDIA ainda não está aplicado."));
                }
                case "gpupref":
                {
                    var exe = GameRunner.LaunchExe(cfg);
                    if (exe == null || !File.Exists(exe)) return (false, "vodka.exe não encontrado.");
                    var value = HighPerformanceValue(ReadGpuPref(exe));
                    using var key = Registry.CurrentUser.CreateSubKey(GpuPrefsKey, writable: true);
                    key.SetValue(exe, value, RegistryValueKind.String);
                    // mantém também o vodka.exe original configurado, caso o jogo rode por ele em algum fallback
                    var original = GameRunner.VodkaExe(cfg);
                    if (!string.IsNullOrWhiteSpace(original) && !string.Equals(original, exe, StringComparison.OrdinalIgnoreCase))
                        key.SetValue(original, value, RegistryValueKind.String);
                    return (true, "BRLauncherGame.exe agora usa a GPU de alto desempenho.");
                }
                case "preset":
                {
                    var gpu = SystemInfo.QueryGpu();
                    var vram = gpu?.TotalGb ?? 0;
                    cfg.Console = "series-s";
                    var path = SettingsService.FindSettingsPath(cfg.DataDir);
                    if (vram < 7 && File.Exists(path))
                    {
                        var s = SettingsService.Load(path);
                        s.TextureDetail = "1 level down";
                        SettingsService.Save(s, path);
                    }
                    cfg.Save();
                    return (true, "Console Series S" + (vram < 7 ? " e textura 1 nível abaixo aplicados." : " aplicado."));
                }
            }
            return (false, "Nada para aplicar.");
        }
        catch (Exception ex) { return (false, ex.Message); }
    }

    // ------------------------------------------------------------------
    //  Preparação offline de shaders (prepare-shaders / fallback translate)
    // ------------------------------------------------------------------
    public static ShaderPrepRun StartShaderPrep(LauncherConfig cfg, string mode, Action<string> onLine, Action<bool, string, bool> onDone)
    {
        if (string.IsNullOrWhiteSpace(cfg.VodkaRoot) || !File.Exists(Path.Combine(cfg.VodkaRoot, "vodka.exe")))
            throw new InvalidOperationException("vodka.exe não encontrado.");
        var assembly = GameAssemblyService.EnsureReady(cfg);
        if (!assembly.Ok) throw new InvalidOperationException(assembly.Message);
        if (cfg.GameExe == null) throw new InvalidOperationException("Executável do jogo não encontrado.");

        var shaders = Path.Combine(cfg.CacheDir, "shaders");
        Directory.CreateDirectory(shaders);

        return new ShaderPrepRun(cfg, mode, onLine, onDone);
    }

    internal static Process StartVodka(LauncherConfig cfg, string sub, string gameDir, string mode)
    {
        var psi = GameRunner.NewVodkaStart(cfg);
        GameRunner.ApplyCommon(psi, cfg);
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        psi.StandardOutputEncoding = Encoding.UTF8;
        psi.StandardErrorEncoding = Encoding.UTF8;
        psi.ArgumentList.Add(sub);
        psi.ArgumentList.Add(gameDir);
        if (sub == "prepare-shaders")
        {
            if (mode == "full") { psi.ArgumentList.Add("--pipelines"); }
            else if (mode == "balanced") { psi.ArgumentList.Add("--prepare-mode"); psi.ArgumentList.Add("balanced"); }
        }
        return Process.Start(psi) ?? throw new InvalidOperationException("Não foi possível iniciar o BRLauncherGame.exe.");
    }

    // ------------------------------------------------------------------
    //  Helpers
    // ------------------------------------------------------------------
    private static string CurrentTextureDetail(LauncherConfig cfg)
    {
        var path = SettingsService.FindSettingsPath(cfg.DataDir);
        return File.Exists(path) ? SettingsService.Load(path).TextureDetail : "full";
    }

    internal static int ProbeNvProfile(string root, string exe)
    {
        try
        {
            var psi = new ProcessStartInfo(exe) { WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            psi.ArgumentList.Add("nvprofile");
            using var p = Process.Start(psi);
            if (p == null) return -1;
            _ = p.StandardOutput.ReadToEndAsync();
            _ = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(30000)) { try { p.Kill(true); } catch { } return -1; }
            return p.ExitCode;
        }
        catch { return -1; }
    }

    private static string ReadGpuPref(string exe)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(GpuPrefsKey);
            return key?.GetValue(exe) as string ?? "";
        }
        catch { return ""; }
    }

    private static string HighPerformanceValue(string current)
    {
        var parts = current.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Trim())
            .Where(p => !p.StartsWith("GpuPreference=", StringComparison.OrdinalIgnoreCase))
            .ToList();
        parts.Add("GpuPreference=2");
        return string.Join(';', parts) + ";";
    }

    private static double? FreeGb(string path)
    {
        try
        {
            var dir = path;
            while (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) dir = Path.GetDirectoryName(dir.TrimEnd('\\', '/'));
            if (string.IsNullOrEmpty(dir)) return null;
            var root = Path.GetPathRoot(dir);
            if (string.IsNullOrEmpty(root)) return null;
            return new DriveInfo(root).AvailableFreeSpace / (1024.0 * 1024 * 1024);
        }
        catch { return null; }
    }

    private static string Q(string s) => s.Replace("'", "''");

    /// <summary>Roda um script em PowerShell elevado (um UAC). Usa -EncodedCommand no launcher para não brigar com aspas.</summary>
    private static (bool Ok, int Code) RunElevatedScript(string body)
    {
        var file = Path.Combine(Path.GetTempPath(), "brlauncher-setup-" + Guid.NewGuid().ToString("N") + ".ps1");
        try
        {
            File.WriteAllText(file, body, new UTF8Encoding(true));
            var launcher =
                "try { $p = Start-Process powershell.exe -Verb RunAs -WindowStyle Hidden -Wait -PassThru -ErrorAction Stop " +
                "-ArgumentList '-NoProfile','-NonInteractive','-ExecutionPolicy','Bypass','-File','" + Q(file) + "' } catch { exit 1223 }; if (-not $p) { exit 1223 }; exit $p.ExitCode";
            var enc = Convert.ToBase64String(Encoding.Unicode.GetBytes(launcher));
            var psi = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe"))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-NonInteractive");
            psi.ArgumentList.Add("-EncodedCommand");
            psi.ArgumentList.Add(enc);
            using var p = Process.Start(psi);
            if (p == null) return (false, -1);
            if (!p.WaitForExit(180000)) { try { p.Kill(true); } catch { } return (false, -1); }
            return (p.ExitCode == 0, p.ExitCode);
        }
        finally { try { File.Delete(file); } catch { } }
    }
}

/// <summary>Execução de "prepare-shaders" com fallback automático para "translate" (como should_translate do runner.rs).</summary>
public sealed class ShaderPrepRun
{
    private readonly LauncherConfig _cfg;
    private readonly string _mode;
    private readonly Action<string> _onLine;
    private readonly Action<bool, string, bool> _onDone;
    private readonly StringBuilder _all = new();
    private Process? _proc;
    private bool _canceled;
    private bool _compat;

    public ShaderPrepRun(LauncherConfig cfg, string mode, Action<string> onLine, Action<bool, string, bool> onDone)
    {
        _cfg = cfg; _mode = mode; _onLine = onLine; _onDone = onDone;
        StartFirst();
    }

    public bool IsRunning { get { try { return _proc != null && !_proc.HasExited; } catch { return false; } } }

    public void Cancel()
    {
        _canceled = true;
        try { if (_proc != null && !_proc.HasExited) _proc.Kill(entireProcessTree: true); } catch { }
    }

    private void StartFirst()
    {
        try
        {
            _onLine($"> BRLauncherGame.exe prepare-shaders \"{_cfg.GameDir}\" ({ModeLabel(_mode)})");
            _proc = PcSetupService.StartVodka(_cfg, "prepare-shaders", _cfg.GameDir, _mode);
            Hook(_proc, fallbackAllowed: _mode != "balanced");
        }
        catch (Exception ex)
        {
            _onDone(false, "Falha ao iniciar: " + ex.Message, false);
        }
    }

    private void StartFallback()
    {
        try
        {
            _compat = true;
            _onLine("> Esta versão do runtime não conhece prepare-shaders: usando o modo de compatibilidade (translate).");
            _proc = PcSetupService.StartVodka(_cfg, "translate", _cfg.GameDir, _mode);
            Hook(_proc, fallbackAllowed: false);
        }
        catch (Exception ex)
        {
            _onDone(false, "Falha ao iniciar o fallback: " + ex.Message, true);
        }
    }

    private void Hook(Process p, bool fallbackAllowed)
    {
        p.OutputDataReceived += (_, e) => { if (e.Data != null) Emit(e.Data); };
        p.ErrorDataReceived += (_, e) => { if (e.Data != null) Emit(e.Data); };
        p.EnableRaisingEvents = true;
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        p.Exited += (_, _) =>
        {
            var exit = -1;
            try { exit = p.ExitCode; } catch { }
            if (_canceled) { _onDone(false, "Preparação cancelada.", _compat); return; }
            if (exit != 0 && fallbackAllowed && LooksLikeUnknownPrepare())
            {
                StartFallback();
                return;
            }
            var ok = exit == 0;
            var msg = ok
                ? (_compat ? "Tradução de shaders concluída em modo de compatibilidade." : "Shaders preparados offline.")
                : $"O BRLauncherGame.exe terminou com código {exit}.";
            _onDone(ok, msg, _compat);
        };
    }

    private void Emit(string line)
    {
        lock (_all)
        {
            _all.AppendLine(line);
            if (_all.Length > 400_000) _all.Remove(0, _all.Length - 300_000);
        }
        _onLine(line);
    }

    private bool LooksLikeUnknownPrepare()
    {
        lock (_all)
        {
            var t = _all.ToString().ToLowerInvariant();
            return (t.Contains("prepare-shaders") && (t.Contains("unrecognized subcommand") || t.Contains("unknown command") || t.Contains("unknown subcommand")))
                   || (t.Contains("--prepare-mode") && t.Contains("unexpected argument"))
                   || t.Contains("unexpected argument");
        }
    }

    private static string ModeLabel(string m) => m switch { "fast" => "rápido", "balanced" => "balanceado", _ => "completo" };
}
