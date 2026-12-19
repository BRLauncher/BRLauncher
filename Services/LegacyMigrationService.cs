using System.IO;
using System.Security.Cryptography;

namespace Gta6Launcher.Services;

/// <summary>
/// Migra a instalação antiga para o layout próprio do BRLauncher, sem intervenção do usuário:
///   Runtime\VODKA\vodka.exe            -> Runtime\BRLauncher\BRLauncherGame.exe
///   Runtime\VODKA\vodka-launcher.exe   -> removido (o BRLauncher é o launcher)
///   %APPDATA%\app.skuza.vodka          -> %APPDATA%\BRLauncher
///   Dados\VODKA-LICENSE.txt            -> Dados\Runtime-LICENSE.txt
///   RTXMFG-vodka-*.log                 -> RTXMFG-runtime-*.log
///
/// Tudo é idempotente e silencioso: se algo não puder ser movido (arquivo em uso, permissão),
/// o BRLauncher continua funcionando pelos caminhos antigos. Nada é apagado sem substituto:
/// o executável antigo só é removido quando o BRLauncherGame.exe é idêntico (mesmo SHA-256).
/// </summary>
public static class LegacyMigrationService
{
    public const string LegacyRuntimeDirName = "VODKA";
    public const string LegacyExeName = "vodka.exe";
    public const string LegacyLauncherExeName = "vodka-launcher.exe";
    public const string LegacyLicenseName = "VODKA-LICENSE.txt";
    public const string LegacyAppDataName = "app.skuza.vodka";
    public const string LegacyLogPrefix = "RTXMFG-vodka-";
    public const string ArchivedLogPrefix = "RTXMFG-runtime-";
    /// <summary>Novo nome da instalação local antiga (%LOCALAPPDATA%\BRLauncherRuntime).</summary>
    public const string LocalRuntimeDirName = "BRLauncherRuntime";

    public static string NewAppDataDir => AppPaths.RoamingDir;
    public static string LegacyAppDataDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), LegacyAppDataName);

    /// <summary>Move %APPDATA%\app.skuza.vodka para %APPDATA%\BRLauncher (rename no mesmo volume: instantâneo).</summary>
    public static void EnsureAppData()
    {
        try
        {
            var old = LegacyAppDataDir;
            var neu = NewAppDataDir;
            if (!Directory.Exists(old)) return;

            if (!Directory.Exists(neu))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(neu)!);
                Directory.Move(old, neu);
                return;
            }

            // destino já existe: move apenas data/cache que ainda estejam no antigo
            foreach (var sub in new[] { "data", "cache" })
            {
                var o = Path.Combine(old, sub);
                var n = Path.Combine(neu, sub);
                if (Directory.Exists(o) && !Directory.Exists(n)) Directory.Move(o, n);
            }
        }
        catch { /* mantém os caminhos antigos */ }
    }

    /// <summary>Renomeia a pasta ao lado do exe: Runtime\VODKA -> Runtime\BRLauncher.</summary>
    public static void EnsureBundledRuntime()
    {
        var old = Path.Combine(AppContext.BaseDirectory, "Runtime", LegacyRuntimeDirName);
        var neu = AppPaths.RuntimeDir;
        if (!Directory.Exists(old) || Directory.Exists(neu)) return;
        try
        {
            Directory.Move(old, neu);
            CleanRuntimeFolder(neu);
        }
        catch { /* segue com detecção normal */ }
    }

    /// <summary>
    /// Renomeia a instalação local antiga (%LOCALAPPDATA%\VODKA) para %LOCALAPPDATA%\BRLauncherRuntime
    /// e neutraliza os nomes de arquivo antigos, sem apagar dados de usuário.
    /// </summary>
    public static void EnsureLocalRuntime()
    {
        try
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var old = Path.Combine(local, LegacyRuntimeDirName);
            var neu = Path.Combine(local, LocalRuntimeDirName);
            if (!Directory.Exists(old) || Directory.Exists(neu)) return;
            Directory.Move(old, neu);
            NeutralizeNames(neu);
        }
        catch { /* mantém a pasta antiga se não for possível renomear */ }
    }

    /// <summary>
    /// Devolve a pasta do runtime já no layout novo: se a pasta configurada for ...\Runtime\VODKA,
    /// renomeia para ...\Runtime\BRLauncher e limpa os arquivos antigos. Pasta inexistente continua
    /// como estava (o chamador decide se detecta sozinho).
    /// </summary>
    public static string? TryMigrateRuntime(string? configuredRoot)
    {
        var root = (configuredRoot ?? "").Trim();
        if (root.Length == 0) return configuredRoot;

        var trimmed = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var localOld = Path.Combine(local, LegacyRuntimeDirName);
        var localNew = Path.Combine(local, LocalRuntimeDirName);
        if (trimmed.Equals(localOld, StringComparison.OrdinalIgnoreCase) && Directory.Exists(localNew))
            return localNew;

        if (Directory.Exists(trimmed))
        {
            var name = Path.GetFileName(trimmed);
            var parent = Path.GetDirectoryName(trimmed);
            if (name.Equals(LegacyRuntimeDirName, StringComparison.OrdinalIgnoreCase) && parent != null &&
                Path.GetFileName(parent).Equals("Runtime", StringComparison.OrdinalIgnoreCase))
            {
                var target = Path.Combine(parent, "BRLauncher");
                if (!Directory.Exists(target))
                {
                    try { Directory.Move(trimmed, target); trimmed = target; } catch { }
                }
            }
            CleanRuntimeFolder(trimmed);
            return trimmed;
        }
        return root;
    }

    /// <summary>Reescreve o prefixo de um caminho dentro de %APPDATA%\app.skuza.vodka para %APPDATA%\BRLauncher.</summary>
    public static bool TryMapAppDataPath(ref string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        var oldPrefix = LegacyAppDataDir.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!value.StartsWith(oldPrefix, StringComparison.OrdinalIgnoreCase)) return false;
        if (!Directory.Exists(NewAppDataDir)) return false;

        var mapped = Path.Combine(NewAppDataDir, value[oldPrefix.Length..]);
        if (mapped.Equals(value, StringComparison.OrdinalIgnoreCase)) return false;
        value = mapped;
        return true;
    }

    /// <summary>Reescreve caminhos que apontam para ...\Runtime\VODKA\... quando o layout novo já existe.</summary>
    public static bool TryMapRuntimePath(ref string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        var oldSeg = Path.DirectorySeparatorChar + Path.Combine("Runtime", LegacyRuntimeDirName) + Path.DirectorySeparatorChar;
        var idx = value.LastIndexOf(oldSeg, StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return false;
        var newRoot = Path.Combine(value[..idx], "Runtime", "BRLauncher");
        if (!Directory.Exists(newRoot)) return false;
        value = Path.Combine(newRoot, value[(idx + oldSeg.Length)..]);
        return true;
    }

    /// <summary>
    /// Ajusta uma pasta de runtime ao layout do BRLauncher. Só age em pastas que tenham cara de
    /// runtime (LICENSE + executável): em qualquer outra pasta não mexe em nada.
    /// </summary>
    public static void CleanRuntimeFolder(string root)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return;
            var branded = Path.Combine(root, GameRunner.RuntimeExeName);
            var legacyExe = Path.Combine(root, LegacyExeName);
            if (!File.Exists(branded) && !File.Exists(legacyExe)) return;
            if (!File.Exists(Path.Combine(root, "LICENSE"))) return;

            // Guarda a versão antes de remover a documentação antiga (fallback de CHANGELOG.md).
            var version = SystemInfo.RuntimeVersion(root);

            // 1) Executável: se só existe o antigo, renomeia; se os dois existem e são idênticos, remove o antigo.
            if (!File.Exists(branded) && File.Exists(legacyExe))
            {
                try { File.Move(legacyExe, branded); } catch { }
            }
            else if (File.Exists(branded) && File.Exists(legacyExe) && SameContent(branded, legacyExe))
            {
                TryDeleteFile(legacyExe);
            }

            if (!File.Exists(branded)) return; // não conseguiu promover o executável: não mexe no resto

            // 2) Launcher oficial e documentação do upstream não fazem parte do runtime do BRLauncher.
            TryDeleteFile(Path.Combine(root, LegacyLauncherExeName));
            TryDeleteFile(Path.Combine(root, "README.md"));
            TryDeleteFile(Path.Combine(root, "CHANGELOG.md"));
            TryDeleteDir(Path.Combine(root, "linux"));
            TryDeleteDir(Path.Combine(root, "scripts"));

            // 3) Logs antigos do executável antigo ganham prefixo neutro.
            foreach (var log in Directory.GetFiles(root, LegacyLogPrefix + "*"))
            {
                var dst = Path.Combine(root, ArchivedLogPrefix + Path.GetFileName(log)[LegacyLogPrefix.Length..]);
                if (!File.Exists(dst))
                {
                    try { File.Move(log, dst); } catch { }
                }
                else TryDeleteFile(log);
            }

            // 4) Licença antiga em Dados\ (a nova é Dados\Runtime-LICENSE.txt, extraída pelo RuntimesService).
            var oldLicense = Path.Combine(AppPaths.DataDir, LegacyLicenseName);
            if (File.Exists(oldLicense)) TryDeleteFile(oldLicense);

            // 5) Marcador de versão do runtime (o executável não tem recurso de versão).
            var marker = Path.Combine(root, "BRLauncher-runtime.version");
            if (!File.Exists(marker) && !string.IsNullOrWhiteSpace(version) && version.Length <= 24)
            {
                try { File.WriteAllText(marker, version.Trim(), new System.Text.UTF8Encoding(false)); } catch { }
            }

            // 6) Qualquer outro arquivo/pasta com o nome antigo dentro do runtime (ex.: mods\Kerosene\...patch).
            NeutralizeNames(root);
        }
        catch { /* migração é opcional: nunca impede o launcher de abrir */ }
    }

    /// <summary>
    /// Neutraliza nomes antigos em pastas de dados do BRLauncher (Backups\, Mods\ e
    /// Dados\Updates\): ex.: Backups\VODKA-… -> Backups\Runtime-…, arquivos de backup
    /// com o nome antigo e o zip em cache do runtime. Idempotente e sem apagar dados.
    /// </summary>
    public static void EnsureNeutralDataNames()
    {
        foreach (var dir in new[]
                 {
                     AppPaths.BackupsDir,
                     AppPaths.ModsLibraryDir,
                     Path.Combine(AppPaths.DataDir, "Updates")
                 })
        {
            try { if (Directory.Exists(dir)) NeutralizeNames(dir); } catch { }
        }
    }

    /// <summary>
    /// Renomeia arquivos/pastas que ainda tenham o nome antigo dentro de uma pasta,
    /// sem apagar nada (se o destino já existir, mantém como está).
    /// </summary>
    private static void NeutralizeNames(string root)
    {
        try
        {
            var entries = Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories).ToList();
            entries.Sort((a, b) => b.Length.CompareTo(a.Length)); // filhos antes dos pais
            foreach (var entry in entries)
            {
                var name = Path.GetFileName(entry);
                if (name.IndexOf("vodka", StringComparison.OrdinalIgnoreCase) < 0) continue;
                var targetName = NeutralName(name);
                if (targetName.Equals(name, StringComparison.Ordinal)) continue;
                var target = Path.Combine(Path.GetDirectoryName(entry)!, targetName);
                if (File.Exists(target) || Directory.Exists(target)) continue;
                try
                {
                    if (Directory.Exists(entry)) Directory.Move(entry, target);
                    else File.Move(entry, target);
                }
                catch { /* arquivo em uso: tenta na próxima abertura */ }
            }
        }
        catch { }
    }

    private static string NeutralName(string name)
    {
        if (name.Equals("vodka.exe", StringComparison.OrdinalIgnoreCase)) return "BRLauncherGame.exe";
        if (name.Equals("vodka-launcher.exe", StringComparison.OrdinalIgnoreCase)) return "BRLauncher-old-launcher.exe";
        if (name.Equals(".vodka-install.lock", StringComparison.OrdinalIgnoreCase)) return ".brlauncher-install.lock";
        return System.Text.RegularExpressions.Regex.Replace(name, "vodka",
            m => char.IsUpper(m.Value[0]) ? "Runtime" : "runtime",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }

    private static bool SameContent(string a, string b)
    {
        try
        {
            var fa = new FileInfo(a);
            var fb = new FileInfo(b);
            if (fa.Length != fb.Length) return false;
            return Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(a))) ==
                   Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(b)));
        }
        catch { return false; }
    }

    private static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    private static void TryDeleteDir(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); } catch { }
    }
}
