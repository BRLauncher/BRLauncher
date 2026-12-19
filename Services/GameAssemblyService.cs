using System.IO;
using System.Security.Cryptography;
using System.Text;
using Gta6Launcher.Models;

namespace Gta6Launcher.Services;

/// <summary>
/// Junta a build do jogo com a pasta do executável (ex.: early_xmas) antes de abrir o jogo.
///
/// O runtime do BRLauncher exige que game_scarlett_master.exe fique na MESMA pasta dos dados (.rpf) do
/// jogo (é o que o launcher oficial chama de "pasta do jogo" / GameFolder). O pacote early_xmas
/// traz o executável e os .pad; a build traz os .rpf. Esta classe:
///   1) resolve a pasta de dados dentro da build escolhida (ex.: pasta hJ0lo... -> gta vli
///      xbox\GTA6.Xbox.v1.0.2.1-CYBERLEEK);
///   2) localiza a pasta do executável (configurada em ExecPackDir ou detectada sozinha, como
///      early_xmas ao lado da build/em Downloads);
///   3) sobrepõe os arquivos dela à build: arquivos idênticos (mesmo SHA-256) não são copiados
///      nem tocados; arquivos diferentes ou ausentes são copiados depois de guardar a versão
///      antiga em Backups\Jogo_&lt;datahora&gt;\ e conferir o SHA-256 do destino.
///
/// Nada é apagado. BRLauncherGame.exe e WheelBridge.ini nunca são alterados.
/// </summary>
public static class GameAssemblyService
{
    public const string GameExeName = "game_scarlett_master.exe";
    private const string BackupPrefix = "Jogo";
    private const string LogName = "juncao.log";
    private const string TempSuffix = ".brlauncher.tmp";

    private static readonly string[] NoiseDirs =
    {
        "cache", "data", "pack", "bin", "mods", "recompdata", ".pad", ".staging", ".downloads",
        "windows", "winsxs", "system32", "node_modules", "obj"
    };

    private static readonly object CacheLock = new();
    private static readonly Dictionary<string, (long Length, DateTime MtimeUtc, string Sha256)> HashCache =
        new(StringComparer.OrdinalIgnoreCase);

    // ------------------------------------------------------------------
    //  Resolução da build e da pasta do executável
    // ------------------------------------------------------------------

    /// <summary>
    /// Acha a pasta real do jogo dentro de <paramref name="rawDir"/>: a que tem
    /// game_scarlett_master.exe e/ou os .rpf. Aceita a própria pasta da build, a pasta
    /// hJ0lo... (procura em até 3 níveis, ex.: gta vli xbox\GTA6.Xbox...-CYBERLEEK) ou a
    /// pasta gta vli xbox (onde o pacote LarpCity fica ao lado da build).
    /// </summary>
    public static string? ResolveBuildDir(string? rawDir)
    {
        if (string.IsNullOrWhiteSpace(rawDir)) return null;
        string full;
        try { full = NormalizeDir(Environment.ExpandEnvironmentVariables(rawDir.Trim().Trim('"'))); }
        catch { return null; }
        if (!Directory.Exists(full)) return null;

        if (IsCompleteGameDir(full)) return full;

        string? best = null;
        var bestScore = 0;
        var current = new List<string> { full };
        var visited = 0;
        for (var depth = 0; depth < 3 && current.Count > 0 && visited < 300; depth++)
        {
            var next = new List<string>();
            foreach (var dir in current)
            {
                visited++;
                var score = GameDirScore(dir);
                if (score > bestScore) { best = dir; bestScore = score; }
                if (score >= 80) return dir; // executável + 3 .rpf (ou appdata0.rpf): pasta completa
                if (score < 80 && depth < 2)
                {
                    try
                    {
                        foreach (var sub in Directory.EnumerateDirectories(dir))
                        {
                            var name = Path.GetFileName(sub);
                            if (NoiseDirs.Contains(name, StringComparer.OrdinalIgnoreCase)) continue;
                            next.Add(sub);
                        }
                    }
                    catch { /* sem acesso: segue */ }
                }
                if (visited >= 300) break;
            }
            current = next;
        }
        return bestScore >= 20 ? best : null;
    }

    /// <summary>
    /// Localiza a pasta do executável: usa <paramref name="configuredPackDir"/> se servir; senão
    /// procura early_xmas nas pastas acima da build (ex.: Downloads\early_xmas), em pastas
    /// vizinhas com game_scarlett_master.exe e ao lado do launcher.
    /// </summary>
    public static string? FindExecPack(string? buildDir, string? configuredPackDir, out string? rejectedNote)
    {
        var (hit, note) = FindExecPackCore(buildDir, configuredPackDir);
        rejectedNote = note;
        return hit;
    }

    private static (string? Pack, string? Note) FindExecPackCore(string? buildDir, string? configuredPackDir)
    {
        string? rejectedNote = null;
        if (string.IsNullOrWhiteSpace(buildDir) || !Directory.Exists(buildDir)) return (null, null);
        var build = NormalizeDir(buildDir);

        string? Check(string? candidate)
        {
            if (string.IsNullOrWhiteSpace(candidate)) return null;
            string full;
            try { full = NormalizeDir(Environment.ExpandEnvironmentVariables(candidate.Trim().Trim('"'))); }
            catch { return null; }
            if (!Directory.Exists(full)) { rejectedNote ??= "pasta não existe"; return null; }
            if (IsUsableExecPack(full, build, out var why)) return full;
            rejectedNote ??= why;
            return null;
        }

        // 1) pasta configurada
        if (!string.IsNullOrWhiteSpace(configuredPackDir))
        {
            var hit = Check(configuredPackDir);
            if (hit != null) return (hit, rejectedNote);
        }

        // 2) early_xmas ao lado da build ou de qualquer pasta acima dela
        for (var dir = new DirectoryInfo(build); dir != null; dir = dir.Parent)
        {
            var hit = Check(Path.Combine(dir.FullName, "early_xmas"));
            if (hit != null) return (hit, rejectedNote);
        }

        // 3) pasta vizinha (até 2 níveis acima da build) que seja um pacote de executável
        var levels = 0;
        for (var dir = new DirectoryInfo(build); dir != null && levels < 3; dir = dir.Parent, levels++)
        {
            try
            {
                var scanned = 0;
                foreach (var sub in Directory.EnumerateDirectories(dir.FullName))
                {
                    if (++scanned > 400) break;
                    var hit = Check(sub);
                    if (hit != null) return (hit, rejectedNote);
                }
            }
            catch { /* sem acesso: segue */ }
        }

        // 4) Downloads do usuário e ao lado do launcher
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(profile))
        {
            var hit = Check(Path.Combine(profile, "Downloads", "early_xmas"));
            if (hit != null) return (hit, rejectedNote);
        }
        return (Check(Path.Combine(AppContext.BaseDirectory, "early_xmas")), rejectedNote);
    }

    // ------------------------------------------------------------------
    //  Junção (usada ao jogar, ao preparar shaders e no botão das Configurações)
    // ------------------------------------------------------------------

    /// <summary>
    /// Garante que a pasta do jogo pode ser executada pelo runtime do BRLauncher: resolve a build,
    /// junta a pasta do executável (se houver uma configurada/detectada) e atualiza cfg.GameDir
    /// (pasta efetiva do jogo) e cfg.ExecPackDir (pasta do executável usada). Não salva o config.
    /// </summary>
    public static GameAssemblyResult EnsureReady(LauncherConfig cfg)
    {
        var rawGame = cfg.GameDir;
        var build = ResolveBuildDir(rawGame);
        if (build == null)
        {
            var miss = new GameAssemblyResult
            {
                Ok = false,
                BuildDir = rawGame ?? "",
                Message = $"Pasta do jogo (build) não encontrada: \"{rawGame}\". Em Configurações, escolha a pasta baixada do jogo (ex.: ...\\Downloads\\hJ0loApXBB5IUcZWBQhK ou a pasta que tem game_scarlett_master.exe e os .rpf)."
            };
            WriteLog(miss);
            return miss;
        }

        var pack = FindExecPack(build, cfg.ExecPackDir, out var rejectedNote);
        GameAssemblyResult result;
        if (pack == null)
        {
            if (!File.Exists(Path.Combine(build, GameExeName)))
            {
                var why = string.IsNullOrWhiteSpace(cfg.ExecPackDir)
                    ? "e nenhuma pasta early_xmas foi localizada perto dela (ex.: Downloads\\early_xmas)."
                    : $": \"{cfg.ExecPackDir}\" não serve ({rejectedNote ?? "não contém game_scarlett_master.exe"}).";
                result = new GameAssemblyResult
                {
                    Ok = false,
                    BuildDir = build,
                    Message = $"A build \"{SafeName(build)}\" não tem {GameExeName} {why} Escolha a pasta do executável em Configurações → Caminhos."
                };
                WriteLog(result);
                return result;
            }

            var hasData = HasRpf(build);
            result = new GameAssemblyResult
            {
                Ok = hasData,
                BuildDir = build,
                Message = hasData
                    ? $"Build \"{SafeName(build)}\" já contém o executável e os dados (nenhuma pasta de executável separada usada)."
                    : $"A build \"{SafeName(build)}\" não tem arquivos .rpf na raiz — escolha a pasta que contém os dados do jogo."
            };
            if (!result.Ok) WriteLog(result);
        }
        else
        {
            result = Assemble(build, pack);
        }

        if (result.Ok)
        {
            cfg.GameDir = build;
            if (!string.IsNullOrEmpty(result.PackDir)) cfg.ExecPackDir = result.PackDir;
        }
        return result;
    }

    /// <summary>
    /// Sobrepõe a pasta do executável (ex.: early_xmas) à build: copia só o que falta ou difere,
    /// guardando a versão antiga em Backups\Jogo_&lt;datahora&gt;\ e conferindo SHA-256.
    /// </summary>
    public static GameAssemblyResult Assemble(string buildDir, string packDir)
    {
        var problems = new List<string>();
        var copied = new List<string>();
        var identical = new List<string>();
        string build;
        string pack;
        try
        {
            build = NormalizeDir(buildDir);
            pack = NormalizeDir(packDir);
        }
        catch (Exception ex)
        {
            return Fail("Caminho inválido: " + ex.Message);
        }

        if (!Directory.Exists(build)) return Fail($"Pasta da build não encontrada: {build}", build, pack);
        if (!Directory.Exists(pack)) return Fail($"Pasta do executável não encontrada: {pack}", build, pack);
        if (!IsUsableExecPack(pack, build, out var why))
            return Fail($"Pasta do executável inválida (\"{SafeName(pack)}\"): {why}.", build, pack);
        if (!HasRpf(build))
            problems.Add($"A build \"{SafeName(build)}\" não tem arquivos .rpf na raiz.");

        var backupRoot = Path.Combine(AppPaths.BackupsDir, $"{BackupPrefix}_{DateTime.Now:yyyyMMdd-HHmmss}");
        string? backupDir = null;

        List<string> files;
        try { files = Directory.EnumerateFiles(pack, "*", SearchOption.AllDirectories).ToList(); }
        catch (Exception ex) { return Fail("Não foi possível listar a pasta do executável: " + ex.Message, build, pack); }

        files.Sort(StringComparer.OrdinalIgnoreCase);
        foreach (var src in files)
        {
            if (src.EndsWith(TempSuffix, StringComparison.OrdinalIgnoreCase)) continue;
            var rel = Path.GetRelativePath(pack, src);
            string dst;
            try { dst = Path.GetFullPath(Path.Combine(build, rel)); }
            catch (Exception ex) { problems.Add($"{rel}: {ex.Message}"); continue; }
            if (!IsInside(dst, build)) { problems.Add($"Caminho fora da build ignorado: {rel}"); continue; }

            try
            {
                if (File.Exists(dst) && SameContent(src, dst))
                {
                    identical.Add(rel);
                    continue;
                }

                if (File.Exists(dst))
                {
                    backupDir ??= backupRoot;
                    var bak = Path.Combine(backupDir, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(bak)!);
                    File.Copy(dst, bak, overwrite: true);
                }

                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                var tmp = dst + TempSuffix;
                File.Copy(src, tmp, overwrite: true);
                File.Move(tmp, dst, overwrite: true);

                var srcHash = HashFile(src);
                var dstHash = HashFile(dst, force: true);
                if (!srcHash.Equals(dstHash, StringComparison.OrdinalIgnoreCase))
                {
                    problems.Add($"SHA-256 diferente depois de copiar: {rel}");
                    continue;
                }
                copied.Add(rel);
            }
            catch (Exception ex)
            {
                try { File.Delete(dst + TempSuffix); } catch { }
                problems.Add($"{rel}: {ex.Message}");
            }
        }

        // Conferência final: executável do pacote presente e idêntico na build.
        var exeTarget = Path.Combine(build, GameExeName);
        var exePack = Path.Combine(pack, GameExeName);
        if (File.Exists(exePack))
        {
            if (!File.Exists(exeTarget) || !SameContent(exeTarget, exePack))
                problems.Add($"{GameExeName} ausente ou diferente na build depois da junção.");
        }

        var ok = problems.Count == 0;
        var packName = SafeName(pack);
        var buildName = SafeName(build);
        var message = !ok
            ? string.Join(" | ", problems)
            : copied.Count == 0
                ? $"Pacote {packName} conferido: {identical.Count} arquivo(s) já idêntico(s) na build {buildName} (nada copiado)."
                : $"Junção concluída: {copied.Count} arquivo(s) copiado(s) de {packName} para {buildName}, {identical.Count} já idêntico(s)" +
                  (backupDir != null ? $"; versões anteriores em {backupDir}." : ".");

        var result = new GameAssemblyResult
        {
            Ok = ok,
            Message = message,
            BuildDir = build,
            PackDir = pack,
            BackupDir = backupDir,
            Copied = copied,
            Identical = identical,
            Problems = problems
        };
        WriteLog(result);
        return result;
    }

    // ------------------------------------------------------------------
    //  --selftest: confere o estado real no disco (sem alterar nada quando já está tudo certo)
    // ------------------------------------------------------------------
    public static (bool Ok, string Detail) SelfTest(LauncherConfig cfg)
    {
        var build = ResolveBuildDir(cfg.GameDir);
        if (build == null) return (false, $"build não encontrada em \"{cfg.GameDir}\"");

        var pack = FindExecPack(build, cfg.ExecPackDir, out var rejected);
        var exeTarget = Path.Combine(build, GameExeName);
        var exeOk = File.Exists(exeTarget);
        var rpfOk = HasRpf(build);

        if (pack == null)
        {
            var ok = exeOk && rpfOk;
            var detail = $"build={SafeName(build)} · sem pacote separado · exe={(exeOk ? "ok" : "ausente")}, .rpf={(rpfOk ? "ok" : "ausente")}";
            if (!ok && !string.IsNullOrWhiteSpace(cfg.ExecPackDir))
                detail += $" · pasta do executável inválida ({rejected ?? "sem game_scarlett_master.exe"})";
            return (ok, detail);
        }

        // Estado esperado: o executável e os .pad do pacote já estão idênticos na build.
        var identical = new List<string>();
        var missing = new List<string>();
        try
        {
            foreach (var src in Directory.EnumerateFiles(pack, "*", SearchOption.AllDirectories))
            {
                if (src.EndsWith(TempSuffix, StringComparison.OrdinalIgnoreCase)) continue;
                var rel = Path.GetRelativePath(pack, src);
                var dst = Path.Combine(build, rel);
                if (File.Exists(dst) && SameContent(src, dst)) identical.Add(rel);
                else missing.Add(rel);
            }
        }
        catch (Exception ex)
        {
            return (false, "falha ao conferir arquivos: " + ex.Message);
        }

        // .pad do pacote (quando existe) precisa estar presente e idêntico na build.
        var padDir = Path.Combine(pack, ".pad");
        var padFiles = new List<string>();
        if (Directory.Exists(padDir))
        {
            foreach (var f in Directory.EnumerateFiles(padDir, "*", SearchOption.AllDirectories))
                padFiles.Add(Path.GetRelativePath(pack, f));
        }
        var padOk = padFiles.All(rel => SameContent(Path.Combine(pack, rel), Path.Combine(build, rel)));

        var resultOk = missing.Count == 0 && exeOk && padOk && rpfOk;
        var detail2 = $"build={SafeName(build)} · executável={SafeName(pack)} · {identical.Count} idêntico(s), {missing.Count} pendente(s) · exe={(exeOk ? "ok" : "ausente")}, .pad={(padOk ? "confere" : "diferente")}, .rpf={(rpfOk ? "ok" : "ausente")}";
        if (missing.Count > 0) detail2 += " · " + string.Join(", ", missing);
        return (resultOk, detail2);
    }

    // ------------------------------------------------------------------
    //  Utilidades
    // ------------------------------------------------------------------

    private static bool IsCompleteGameDir(string dir) => GameDirScore(dir) >= 80;

    private static int GameDirScore(string dir)
    {
        var score = 0;
        try
        {
            if (File.Exists(Path.Combine(dir, GameExeName))) score += 20;
            var rpfs = 0;
            foreach (var _ in Directory.EnumerateFiles(dir, "*.rpf")) { if (++rpfs >= 3) break; }
            score += Math.Min(rpfs, 3) * 20;
            if (File.Exists(Path.Combine(dir, "appdata0.rpf"))) score += 10;
        }
        catch { /* pasta sem acesso: pontua 0 */ }
        return score;
    }

    private static bool HasRpf(string dir)
    {
        try { return Directory.EnumerateFiles(dir, "*.rpf").Any(); }
        catch { return false; }
    }

    private static bool IsUsableExecPack(string pack, string buildDir, out string reason)
    {
        reason = "";
        if (PathEquals(pack, buildDir)) { reason = "é a própria pasta do jogo"; return false; }
        if (IsInside(buildDir, pack)) { reason = "contém a pasta do jogo (não é um pacote de executável)"; return false; }
        if (HasRpf(pack)) { reason = "contém arquivos .rpf (é outra build, não um pacote de executável)"; return false; }
        if (!File.Exists(Path.Combine(pack, GameExeName))) { reason = $"não contém {GameExeName}"; return false; }
        return true;
    }

    private static bool SameContent(string a, string b)
    {
        try
        {
            var fa = new FileInfo(a);
            var fb = new FileInfo(b);
            if (!fa.Exists || !fb.Exists || fa.Length != fb.Length) return false;
            return string.Equals(HashFile(a), HashFile(b), StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    private static string HashFile(string path, bool force = false)
    {
        var fi = new FileInfo(path);
        var key = fi.FullName;
        var len = fi.Length;
        var mtime = fi.LastWriteTimeUtc;
        lock (CacheLock)
        {
            if (!force && HashCache.TryGetValue(key, out var e) && e.Length == len && e.MtimeUtc == mtime)
                return e.Sha256;
        }

        string hash;
        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20, FileOptions.SequentialScan))
            hash = Convert.ToHexString(SHA256.HashData(fs));
        lock (CacheLock) { HashCache[key] = (len, mtime, hash); }
        return hash;
    }

    private static string NormalizeDir(string path)
    {
        var full = Path.GetFullPath(path.Trim().Trim('"'));
        var root = Path.GetPathRoot(full) ?? "";
        return full.Length > root.Length ? full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) : full;
    }

    private static bool PathEquals(string a, string b) =>
        NormalizeDir(a).Equals(NormalizeDir(b), StringComparison.OrdinalIgnoreCase);

    private static bool IsInside(string fullPath, string rootDir)
    {
        var root = NormalizeDir(rootDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return fullPath.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static string SafeName(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "";
        var trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var name = Path.GetFileName(trimmed);
        return string.IsNullOrEmpty(name) ? trimmed : name;
    }

    private static GameAssemblyResult Fail(string message, string build = "", string pack = "")
    {
        var result = new GameAssemblyResult { Ok = false, Message = message, BuildDir = build, PackDir = pack };
        WriteLog(result);
        return result;
    }

    private static void WriteLog(GameAssemblyResult r)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDir);
            var sb = new StringBuilder();
            sb.AppendLine($"BRLauncher junção build + executável · {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"resultado : {(r.Ok ? "OK" : "FALHA")} — {r.Message}");
            sb.AppendLine($"build     : {r.BuildDir}");
            sb.AppendLine($"executável: {(string.IsNullOrEmpty(r.PackDir) ? "(nenhum pacote separado)" : r.PackDir)}");
            if (r.BackupDir != null) sb.AppendLine($"backup    : {r.BackupDir}");
            sb.AppendLine($"copiados  : {r.Copied.Count}" + (r.Copied.Count > 0 ? " (" + string.Join(", ", r.Copied) + ")" : ""));
            sb.AppendLine($"idênticos : {r.Identical.Count}" + (r.Identical.Count > 0 ? " (" + string.Join(", ", r.Identical) + ")" : ""));
            foreach (var p in r.Problems) sb.AppendLine($"problema  : {p}");
            File.WriteAllText(Path.Combine(AppPaths.DataDir, LogName), sb.ToString(), new UTF8Encoding(false));
        }
        catch { /* log é opcional */ }
    }
}

/// <summary>Resultado da junção da build com a pasta do executável.</summary>
public sealed class GameAssemblyResult
{
    public bool Ok { get; init; }
    public string Message { get; init; } = "";
    public string BuildDir { get; init; } = "";
    public string PackDir { get; init; } = "";
    public string? BackupDir { get; init; }
    public List<string> Copied { get; init; } = new();
    public List<string> Identical { get; init; } = new();
    public List<string> Problems { get; init; } = new();
}
