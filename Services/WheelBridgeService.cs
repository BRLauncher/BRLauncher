using System.IO;
using System.Security.Cryptography;
using Gta6Launcher.Models;

namespace Gta6Launcher.Services;

/// <summary>Retrato do mod original Wheel Bridge na pasta de mods.</summary>
public sealed record WheelBridgeStatus(
    string ModsDir,
    bool Installed,
    bool Enabled,
    bool AsiOfficial,
    bool IniPresent,
    bool FolderOk,
    int FolderFiles);

/// <summary>
/// Wheel Bridge original (github.com/maruyamajin/wheel-bridge, GPL-3.0-or-later, v0.6.0-beta).
/// O BRLauncher só confere o pacote oficial e liga/desliga o .asi pelo mesmo esquema do runtime upstream
/// (.disabled). O WheelBridge.ini pertence ao mod: é ele quem lê e grava as opções pelo menu
/// in-game (\), então o launcher nunca reescreve esse arquivo.
/// </summary>
public static class WheelBridgeService
{
    public const string Version = "0.6.0-beta";
    public const string RepoUrl = "https://github.com/maruyamajin/wheel-bridge";
    public const string OfficialAsiSha256 = "3F32C57594FAB468C4371B919AB286551B53F45F3C56B500A31ACD25BBFE3B53";

    private const string AsiName = "WheelBridge.asi";
    private const string AsiDisabledName = "WheelBridge.asi.disabled";
    private const string AsiOffName = "WheelBridge.asi.off";
    private const string IniName = "WheelBridge.ini";
    private const string FolderName = "WheelBridge";

    public static string ModsFolder(LauncherConfig cfg) =>
        string.IsNullOrWhiteSpace(cfg.ModsDir) ? Path.Combine(cfg.RuntimeRoot, "mods") : cfg.ModsDir;

    public static WheelBridgeStatus Inspect(LauncherConfig cfg)
    {
        var mods = ModsFolder(cfg);
        var active = Path.Combine(mods, AsiName);
        var parked = FirstExisting(Path.Combine(mods, AsiDisabledName), Path.Combine(mods, AsiOffName));
        var asiPath = File.Exists(active) ? active : parked;
        var installed = asiPath != null;

        var official = false;
        if (installed)
        {
            try { official = Sha256(asiPath!).Equals(OfficialAsiSha256, StringComparison.OrdinalIgnoreCase); }
            catch { official = false; }
        }

        var folder = Path.Combine(mods, FolderName);
        var folderOk = Directory.Exists(Path.Combine(folder, "menu")) && Directory.Exists(Path.Combine(folder, "skins"));
        var folderFiles = 0;
        if (folderOk)
        {
            try { folderFiles = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Count(); }
            catch { folderOk = false; }
        }

        return new WheelBridgeStatus(
            mods,
            installed,
            installed && File.Exists(active),
            official,
            File.Exists(Path.Combine(mods, IniName)),
            folderOk,
            folderFiles);
    }

    /// <summary>Liga/desliga o .asi renomeando para .disabled (o runtime aceita .off/.disabled e ignora os dois).</summary>
    public static (bool Ok, string Error) SetEnabled(LauncherConfig cfg, bool enabled)
    {
        try
        {
            var mods = ModsFolder(cfg);
            var active = Path.Combine(mods, AsiName);
            var parked = FirstExisting(Path.Combine(mods, AsiDisabledName), Path.Combine(mods, AsiOffName));

            if (enabled)
            {
                if (File.Exists(active)) return (true, "");
                if (parked == null) return (false, "WheelBridge.asi não encontrado na pasta de mods.");
                File.Move(parked, active);
                return (true, "");
            }

            if (!File.Exists(active)) return (true, "");
            if (parked != null) return (false, $"Já existe {Path.GetFileName(parked)} em {mods}.");
            File.Move(active, Path.Combine(mods, AsiDisabledName));
            return (true, "");
        }
        catch (Exception ex) { return (false, ex.Message); }
    }

    private static string? FirstExisting(params string[] paths) => paths.FirstOrDefault(File.Exists);

    private static string Sha256(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
}
