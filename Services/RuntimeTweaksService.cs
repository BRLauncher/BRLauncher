using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Gta6Launcher.Models;

namespace Gta6Launcher.Services;

/// <summary>
/// Ajustes de compatibilidade que o BRLauncher aplica antes de abrir o jogo (com o jogo fechado):
///
/// 1) Câmera 1ª pessoa: o runtime tem um toggle próprio em F7 ([picture] first_person /
///    LARP_FIRST_PERSON) e o Kerosene tem o dele (visão nativa do jogo, F12). As duas mexem na
///    MESMA câmera — a doc do Kerosene (KNOWN-LIMITS.md) avisa: "use one of the two: while the runtime's
///    is on, this one can't turn it off". Com o override do runtime ativo a volta para a 3ª pessoa
///    falha. Aqui o override do runtime fica desligado (first_person=off + LARP_FIRST_PERSON=off) e
///    só o Kerosene controla a câmera, com tecla explícita e valendo também em veículos.
///
/// 2) Menu do Kerosene: menu_key=F4 (o runtime reserva F5–F10; F7 era o toggle de 1ª pessoa).
///
/// 3) F9 exclusivo da overlay do BRLauncher: o Menyoo usa F9 por padrão para o Free Cam/
///    Object Spooner (freecam.detached_cam_hotkey). Esse atalho é desligado (NONE) nos
///    menyooConfig.ini do runtime para F9 acionar somente a overlay de desempenho.
///
/// Nunca toca em WheelBridge.ini nem em BRLauncherGame.exe. Antes de mudar qualquer arquivo, guarda uma
/// cópia em Backups\. Arquivos ausentes (mod não instalado) são ignorados.
/// </summary>
public static class RuntimeTweaksService
{
    public const string KeroseneMenuKey = "F4";
    public const string KeroseneFirstPersonKey = "F12";
    public const string MenyooDetachedCamDisabled = "NONE";
    /// <summary>Tecla HOME no formato do ReShade (tecla,ctrl,shift,alt) — VK_HOME = 0x24 = 36.</summary>
    public const string ReshadeHomeKey = "36,0,0,0";

    private static readonly Regex MenyooDetachedCamLine = new(
        @"^([ \t]*detached_cam_hotkey[ \t]*=[ \t]*)([^\r\n;]*?)([ \t]*;[^\r\n]*)?(?=\r?$)",
        RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.Compiled);

    private static readonly (string Key, string Value)[] KeroseneWanted =
    {
        ("menu_key", KeroseneMenuKey),
        ("first_person_key", KeroseneFirstPersonKey),
        ("first_person_vehicles", "1"),
    };

    /// <summary>Aplica os ajustes (silencioso e tolerante a falhas: nunca impede o launcher de abrir).</summary>
    public static void Apply(LauncherConfig cfg)
    {
        try { ApplyGameSettings(cfg); }
        catch (Exception ex) { UpdateService.Log("tweaks settings.ini do jogo: " + ex.Message); }
        try { ApplyKeroseneSettings(cfg); }
        catch (Exception ex) { UpdateService.Log("tweaks Kerosene: " + ex.Message); }
        try { ApplyMenyooSettings(cfg); }
        catch (Exception ex) { UpdateService.Log("tweaks Menyoo: " + ex.Message); }
        try { ApplyReshadeHomeKey(cfg); }
        catch (Exception ex) { UpdateService.Log("tweaks ReShade: " + ex.Message); }
    }

    // ------------------------------------------------------------------
    //  ReShade: overlay sempre em HOME
    // ------------------------------------------------------------------

    /// <summary>
    /// Garante a tecla HOME (VK_HOME = 36, formato tecla,ctrl,shift,alt) no ReShade.ini de todos os
    /// lugares usados pelo launcher/jogo: Runtime\BRLauncher, %LOCALAPPDATA%\BRLauncherRuntime,
    /// pasta do BRLauncher, build do jogo e build\bin. O ReShade 6.x lê [INPUT] KeyOverlay; a chave
    /// antiga em [OVERLAY] é removida. Faz backup em Backups\ antes de alterar qualquer arquivo.
    /// </summary>
    private static void ApplyReshadeHomeKey(LauncherConfig cfg)
    {
        foreach (var path in EnumerateReshadeInis(cfg))
        {
            var ini = IniFile.Load(path);
            var inputKey = ini.Get("INPUT", "KeyOverlay")?.Trim();
            var legacyKey = ini.Get("OVERLAY", "KeyOverlay");
            var inputOk = string.Equals(inputKey, ReshadeHomeKey, StringComparison.OrdinalIgnoreCase);
            if (inputOk && legacyKey == null) continue;

            BackupReshadeIni(path);
            if (legacyKey != null) ini.Set("OVERLAY", "KeyOverlay", null);
            ini.Set("INPUT", "KeyOverlay", ReshadeHomeKey);
            ini.Save();
            UpdateService.Log($"tweaks: ReShade.ini em {Path.GetDirectoryName(path)} com [INPUT] KeyOverlay={ReshadeHomeKey} (HOME).");
        }
    }

    private static IEnumerable<string> EnumerateReshadeInis(LauncherConfig cfg)
    {
        var candidates = new List<string?>();
        if (!string.IsNullOrWhiteSpace(cfg.RuntimeRoot))
        {
            candidates.Add(Path.Combine(cfg.RuntimeRoot, "ReShade.ini"));
            candidates.Add(Path.Combine(cfg.RuntimeRoot, "bin", "ReShade.ini"));
        }
        candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BRLauncherRuntime", "ReShade.ini"));
        candidates.Add(Path.Combine(AppPaths.Root, "ReShade.ini"));

        var gameDirs = new List<string>();
        if (!string.IsNullOrWhiteSpace(cfg.GameDir))
        {
            gameDirs.Add(cfg.GameDir);
            var resolved = GameAssemblyService.ResolveBuildDir(cfg.GameDir);
            if (!string.IsNullOrWhiteSpace(resolved) && !resolved.Equals(cfg.GameDir, StringComparison.OrdinalIgnoreCase))
                gameDirs.Add(resolved);
        }
        if (!string.IsNullOrWhiteSpace(cfg.ExecPackDir)) gameDirs.Add(cfg.ExecPackDir);
        foreach (var dir in gameDirs)
        {
            candidates.Add(Path.Combine(dir, "ReShade.ini"));
            candidates.Add(Path.Combine(dir, "bin", "ReShade.ini"));
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var found = new List<string>();
        foreach (var raw in candidates)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            string full;
            try { full = Path.GetFullPath(raw); } catch { continue; }
            if (seen.Add(full) && File.Exists(full)) found.Add(full);
        }
        return found;
    }

    private static void BackupReshadeIni(string path)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.BackupsDir);
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss_fff");
            var parent = Path.GetFileName(Path.GetDirectoryName(path) ?? "ReShade");
            var backup = Path.Combine(AppPaths.BackupsDir, $"ReShade-{parent}-{stamp}.ini");
            for (int n = 2; File.Exists(backup); n++)
                backup = Path.Combine(AppPaths.BackupsDir, $"ReShade-{parent}-{stamp}_{n}.ini");
            File.Copy(path, backup, overwrite: false);
        }
        catch { /* sem backup ainda assim aplica */ }
    }

    private static void ApplyGameSettings(LauncherConfig cfg)
    {
        var path = SettingsService.FindSettingsPath(cfg.DataDir);
        ApplyFirstPersonOff(path, backup: true);

        // Modelo usado pelo runtime para perfis novos (evita que um perfil futuro volte com F7 ligado).
        if (!string.IsNullOrWhiteSpace(cfg.DataDir))
        {
            var template = Path.Combine(cfg.DataDir, "00000000", "settings.ini");
            if (!path.Equals(template, StringComparison.OrdinalIgnoreCase)) ApplyFirstPersonOff(template, backup: false);
        }
    }

    private static void ApplyFirstPersonOff(string path, bool backup)
    {
        if (!File.Exists(path)) return;
        var ini = IniFile.Load(path);
        var current = ini.Get("picture", "first_person")?.Trim();
        if (string.Equals(current, "off", StringComparison.OrdinalIgnoreCase)) return;

        if (backup) SettingsService.Backup(path);
        ini.Set("picture", "first_person", "off");
        ini.Save();
        UpdateService.Log($"tweaks: {Path.GetFileName(Path.GetDirectoryName(path))}\\settings.ini first_person=off (override de 1ª pessoa do runtime desligado; quem controla é o Kerosene {KeroseneFirstPersonKey}).");
    }

    private static void ApplyKeroseneSettings(LauncherConfig cfg)
    {
        if (string.IsNullOrWhiteSpace(cfg.RuntimeRoot)) return;
        var path = Path.Combine(cfg.RuntimeRoot, "mods", "Kerosene", "settings.ini");
        if (!File.Exists(path)) return;

        string[] lines;
        try { lines = File.ReadAllLines(path); } catch { return; }

        var map = ReadFlat(lines);
        var needsChange = KeroseneWanted.Any(w =>
            !map.TryGetValue(w.Key, out var cur) || !string.Equals(cur, w.Value, StringComparison.OrdinalIgnoreCase));
        if (!needsChange) return;

        try
        {
            Directory.CreateDirectory(AppPaths.BackupsDir);
            var backup = Path.Combine(AppPaths.BackupsDir, $"Kerosene-settings_{DateTime.Now:yyyyMMdd-HHmmss_fff}.ini");
            File.Copy(path, backup, overwrite: true);
        }
        catch { /* sem backup ainda assim aplica */ }

        // Reescreve só as linhas dessas chaves, mantendo comentários, ordem e o formato key=value do Kerosene.
        var output = new List<string>(lines.Length + 3);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length > 0 && line[0] != '#' && line[0] != ';' && line[0] != '[')
            {
                var eq = line.IndexOf('=');
                if (eq > 0)
                {
                    var key = line[..eq].Trim();
                    var wanted = KeroseneWanted.FirstOrDefault(w => w.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
                    if (wanted.Key != null)
                    {
                        output.Add($"{wanted.Key}={wanted.Value}");
                        seen.Add(wanted.Key);
                        continue;
                    }
                }
            }
            output.Add(raw);
        }
        foreach (var (key, value) in KeroseneWanted)
            if (!seen.Contains(key)) output.Add($"{key}={value}");

        File.WriteAllLines(path, output, new UTF8Encoding(false));
        UpdateService.Log($"tweaks: Kerosene settings.ini menu_key={KeroseneMenuKey}, first_person_key={KeroseneFirstPersonKey}, first_person_vehicles=1.");
    }

    private static bool IsF9Value(string? value)
    {
        var v = value?.Trim();
        return !string.IsNullOrEmpty(v) && (
            v.Equals("F9", StringComparison.OrdinalIgnoreCase) ||
            v.Equals("VK_F9", StringComparison.OrdinalIgnoreCase) ||
            v == "120" || v == "0x78" || v == "0X78");
    }

    /// <summary>Desliga o F9 do Menyoo (Free Cam/Object Spooner) para F9 ficar só com a overlay.</summary>
    private static void ApplyMenyooSettings(LauncherConfig cfg)
    {
        if (string.IsNullOrWhiteSpace(cfg.RuntimeRoot)) return;
        foreach (var path in EnumerateMenyooConfigs(cfg.RuntimeRoot))
        {
            try
            {
                var text = File.ReadAllText(path);
                var changed = false;
                var updated = MenyooDetachedCamLine.Replace(text, m =>
                {
                    if (!IsF9Value(m.Groups[2].Value)) return m.Value;
                    changed = true;
                    return m.Groups[1].Value + MenyooDetachedCamDisabled + m.Groups[3].Value;
                });
                if (!changed || updated == text) continue;

                BackupMenyooConfig(path);
                File.WriteAllText(path, updated, new UTF8Encoding(false));
                var rel = Path.GetRelativePath(cfg.RuntimeRoot, path);
                UpdateService.Log($"tweaks: Menyoo {rel} detached_cam_hotkey=F9 -> {MenyooDetachedCamDisabled} (F9 exclusivo da overlay).");
            }
            catch (Exception ex)
            {
                UpdateService.Log($"tweaks Menyoo {Path.GetFileName(path)}: {ex.Message}");
            }
        }
    }

    private static IEnumerable<string> EnumerateMenyooConfigs(string runtimeRoot)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rootConfig = Path.Combine(runtimeRoot, "menyooStuff", "menyooConfig.ini");
        if (File.Exists(rootConfig) && seen.Add(rootConfig))
            yield return rootConfig;

        var mods = Path.Combine(runtimeRoot, "mods");
        if (!Directory.Exists(mods)) yield break;

        string[] found;
        try { found = Directory.GetFiles(mods, "menyooConfig.ini", SearchOption.AllDirectories); }
        catch { found = Array.Empty<string>(); }
        foreach (var path in found)
            if (seen.Add(path)) yield return path;
    }

    private static void BackupMenyooConfig(string path)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.BackupsDir);
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss_fff");
            var backup = Path.Combine(AppPaths.BackupsDir, $"Menyoo-menyooConfig_{stamp}.ini");
            for (int n = 2; File.Exists(backup); n++)
                backup = Path.Combine(AppPaths.BackupsDir, $"Menyoo-menyooConfig_{stamp}_{n}.ini");
            File.Copy(path, backup);
        }
        catch { /* sem backup ainda assim aplica */ }
    }

    private static Dictionary<string, string> ReadFlat(IEnumerable<string> lines)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#' || line[0] == ';' || line[0] == '[') continue;
            var eq = line.IndexOf('=');
            if (eq <= 0) continue;
            map[line[..eq].Trim()] = line[(eq + 1)..].Trim();
        }
        return map;
    }

    /// <summary>Verifica (sem alterar nada) se os ajustes estão aplicados no disco — usado pelo --selftest.</summary>
    public static (bool Ok, string Detail) SelfTest(LauncherConfig cfg)
    {
        var issues = new List<string>();

        var path = SettingsService.FindSettingsPath(cfg.DataDir);
        if (!File.Exists(path)) issues.Add("settings.ini do jogo ausente");
        else
        {
            var fp = IniFile.Load(path).Get("picture", "first_person")?.Trim();
            if (!string.Equals(fp, "off", StringComparison.OrdinalIgnoreCase))
                issues.Add($"settings.ini first_person={fp ?? "?"} (esperado off)");
        }

        var kpath = string.IsNullOrWhiteSpace(cfg.RuntimeRoot) ? null : Path.Combine(cfg.RuntimeRoot, "mods", "Kerosene", "settings.ini");
        if (kpath == null || !File.Exists(kpath)) issues.Add("Kerosene settings.ini ausente");
        else
        {
            var map = ReadFlat(File.ReadAllLines(kpath));
            foreach (var (key, value) in KeroseneWanted)
                if (!map.TryGetValue(key, out var cur) || !string.Equals(cur, value, StringComparison.OrdinalIgnoreCase))
                    issues.Add($"Kerosene {key}={cur ?? "?"} (esperado {value})");
        }

        var menyooRoot = string.IsNullOrWhiteSpace(cfg.RuntimeRoot) ? null : Path.Combine(cfg.RuntimeRoot, "menyooStuff", "menyooConfig.ini");
        if (menyooRoot == null || !File.Exists(menyooRoot)) issues.Add("Menyoo menyooConfig.ini ausente");
        else
        {
            foreach (var mpath in EnumerateMenyooConfigs(cfg.RuntimeRoot))
            {
                var mmap = ReadFlat(File.ReadAllLines(mpath));
                if (mmap.TryGetValue("detached_cam_hotkey", out var hotkey) && IsF9Value(hotkey))
                    issues.Add($"Menyoo {Path.GetRelativePath(cfg.RuntimeRoot, mpath)} detached_cam_hotkey={hotkey} (esperado {MenyooDetachedCamDisabled}; F9 é da overlay)");
            }
        }

        if (issues.Count > 0) return (false, string.Join("; ", issues));
        var reshadeFiles = EnumerateReshadeInis(cfg).ToList();
        var reshadeChecked = 0;
        foreach (var rpath in reshadeFiles)
        {
            var key = IniFile.Load(rpath).Get("INPUT", "KeyOverlay")?.Trim();
            reshadeChecked++;
            if (!string.Equals(key, ReshadeHomeKey, StringComparison.OrdinalIgnoreCase))
                issues.Add($"ReShade {Path.GetFileName(Path.GetDirectoryName(rpath))}\\ReShade.ini KeyOverlay={key ?? "?"} (esperado {ReshadeHomeKey} = HOME)");
        }
        if (issues.Count > 0) return (false, string.Join("; ", issues));
        var reshadeDetail = reshadeChecked > 0
            ? $" · ReShade [INPUT] KeyOverlay={ReshadeHomeKey} (HOME) em {reshadeChecked} arquivo(s)"
            : " · ReShade.ini não encontrado (nada a ajustar)";
        return (true, $"runtime first_person=off + LARP_FIRST_PERSON=off · Kerosene menu_key={KeroseneMenuKey}, first_person_key={KeroseneFirstPersonKey}, first_person_vehicles=1 · Menyoo detached_cam_hotkey={MenyooDetachedCamDisabled} (F9 exclusivo da overlay){reshadeDetail}");
    }
}
