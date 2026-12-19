using System.IO;
using System.Text;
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
/// Nunca toca em WheelBridge.ini nem em BRLauncherGame.exe. Antes de mudar qualquer arquivo, guarda uma
/// cópia em Backups\. Arquivos ausentes (mod não instalado) são ignorados.
/// </summary>
public static class RuntimeTweaksService
{
    public const string KeroseneMenuKey = "F4";
    public const string KeroseneFirstPersonKey = "F12";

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

        if (issues.Count > 0) return (false, string.Join("; ", issues));
        return (true, $"runtime first_person=off + LARP_FIRST_PERSON=off · Kerosene menu_key={KeroseneMenuKey}, first_person_key={KeroseneFirstPersonKey}, first_person_vehicles=1");
    }
}
