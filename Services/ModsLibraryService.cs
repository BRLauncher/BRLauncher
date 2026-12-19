using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Gta6Launcher.Models;

namespace Gta6Launcher.Services;

/// <summary>Resultado de uma operação da biblioteca de mods (pasta Mods\).</summary>
public sealed record ModsLibraryResult(bool Ok, string Message)
{
    public string Detail { get; init; } = "";
    public string PackagePath { get; init; } = "";
    public List<string> Packages { get; init; } = new();
    public List<string> Warnings { get; init; } = new();
}

/// <summary>Resumo da biblioteca de mods exibido na página Mods.</summary>
public sealed record ModsLibrarySummary(
    bool Exists, int Sources, int Ready, int Compiled, int Packages, long TotalBytes,
    string LastBuild, string LastPackage, string Detail);

public sealed class ModsLibraryManifest
{
    public DateTime UpdatedAt { get; set; }
    public List<ModsLibraryItem> Fontes { get; set; } = new();
    public List<ModsLibraryItem> Prontos { get; set; } = new();
    public List<ModsLibraryItem> Compilados { get; set; } = new();
    public List<ModsLibraryItem> Pacotes { get; set; } = new();
}

public sealed class ModsLibraryItem
{
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "";
    public string RelativePath { get; set; } = "";
    public string Version { get; set; } = "";
    public long Bytes { get; set; }
    public int Files { get; set; }
    public string Sha256 { get; set; } = "";
    public string BuiltAt { get; set; } = "";
}

public sealed class CompiledModInfo
{
    public string Name { get; set; } = "";
    public string Version { get; set; } = "";
    public string Artifact { get; set; } = "";
    public long ArtifactBytes { get; set; }
    public string ArtifactSha256 { get; set; } = "";
    public string DataFolder { get; set; } = "";
    public string BuiltAt { get; set; } = "";
    public double DurationSeconds { get; set; }
    public string Source { get; set; } = "";
    public string BuildLogTail { get; set; } = "";
}

/// <summary>
/// Biblioteca de mods própria do BRLauncher, na pasta Mods\ ao lado do BRLauncher.exe:
///   Fontes\      código-fonte copiado do runtime (ex.: Kerosene-main)
///   Prontos\     mods prontos (.asi/.dll, pastas de dados e documentação)
///   Compilados\  resultado do build (ex.: Kerosene\Kerosene.asi + Kerosene\Kerosene\... + build-info.json)
///   Pacotes\     .zip prontos (mod compilado + mods prontos) e SHA256SUMS.txt
///
/// O runtime do BRLauncher é apenas LIDO (Runtime\BRLauncher\mods) na importação: nada é instalado,
/// movido ou sobrescrito lá. WheelBridge.ini nunca é sobrescrito na biblioteca (se já existir,
/// é preservado). Versões anteriores de arquivos substituídos vão para Backups\Mods_&lt;datahora&gt;\.
/// Mods com build.bat (ex.: Kerosene) são compilados em área temporária com MSVC/Visual Studio
/// Build Tools e o resultado é conferido por SHA-256 antes de ir para Compilados\ e Pacotes\.
/// </summary>
public static class ModsLibraryService
{
    public static string LibraryDir => AppPaths.ModsLibraryDir;
    public static string SourcesDir => Path.Combine(LibraryDir, "Fontes");
    public static string ReadyDir => Path.Combine(LibraryDir, "Prontos");
    public static string CompiledDir => Path.Combine(LibraryDir, "Compilados");
    public static string PackagesDir => Path.Combine(LibraryDir, "Pacotes");
    public const string ManifestName = "mods-library.json";
    public const string BuildInfoName = "build-info.json";
    private const string TempSuffix = ".brlauncher.tmp";
    private const string LogName = "mods-library.log";
    private const string CompiledLogSuffix = "build.log";

    private static readonly string[] IgnoredFileSuffixes = { ".log", ".tmp", ".off", ".disabled", TempSuffix };
    private static readonly string[] SourceExcludedTopDirs = { "build", "dist", ".git", ".vs", "obj" };
    private static readonly string[] ReadyExcludedDirPatterns = { "*UpdateStaging_*", ".git" };
    private static readonly Regex VersionStringRx = new("[A-Z0-9_]*VERSION_STRING\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase);
    private static readonly Regex ReadmeVersionRx = new(@"^#\s+\S+\s+v?([0-9][0-9A-Za-z.\-]*)", RegexOptions.Multiline);
    private static readonly Regex DocVersionRx = new(@"^##\s+v?([0-9][0-9A-Za-z.\-]*)", RegexOptions.Multiline);
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private const string LibraryReadme = """
        BRLauncher — BIBLIOTECA DE MODS (pasta Mods\)
        ================================================

        Esta pasta é a biblioteca de mods do BRLauncher. Ela fica ao lado do
        BRLauncher.exe (dentro de ...\BRLauncher\Mods) e NÃO altera o runtime
        BRLauncher: Runtime\BRLauncher, BRLauncherGame.exe e WheelBridge.ini
        continuam exatamente como estavam.

        ESTRUTURA
          Fontes\      Código-fonte dos mods (ex.: Kerosene-main). O BRLauncher copia
                       as fontes do runtime e compila as que têm build.bat (MSVC /
                       Visual Studio Build Tools) numa área temporária.
          Prontos\     Mods prontos copiados de Runtime\BRLauncher\mods (somente leitura):
                       .asi/.dll, pastas de dados e documentação. Logs, .off/.disabled
                       e pastas de staging de update (*UpdateStaging_*) não são
                       copiados; WheelBridge.ini nunca é sobrescrito (se já existir em
                       Prontos\, é preservado).
          Compilados\  Resultado da compilação: <Mod>\<Mod>.asi, pasta de dados
                       <Mod>\<Mod>\..., build-info.json (versão, SHA-256, data, duração,
                       fonte) e build.log. Versões antigas vão para Backups\Mods_*.
          Pacotes\     Arquivos .zip prontos: o mod compilado (Kerosene-<versão>.zip,
                       com .asi + pasta de dados + LEIA.txt + licenças) e os mods
                       prontos (ex.: WheelBridge-<versão>.zip, ViceHook.zip,
                       Menyoo-*.zip). SHA256SUMS.txt lista o SHA-256 de cada .zip.
          mods-library.json  Manifesto com nome, versão, tamanho, arquivos, SHA-256
                       e data de cada item (fontes, prontos, compilados e pacotes).

        COMO USAR NO BRLAUNCHER
          Página Mods → "Compilar mods e gerar zips": importa fontes/prontos do
          runtime, compila quem tem fonte (build.bat) e gera/atualiza os pacotes.
          "Importar mods do runtime": só copia fontes/prontos para cá.
          "Abrir pasta Mods": abre esta pasta no Explorer.
          Linha de comando: BRLauncher.exe --compilemods
          (log em Dados\mods-library.log; código de saída 0 = OK).

        INSTALAR O MOD COMPILADO NO JOGO (MANUAL)
          O BRLauncher não instala nada no runtime sozinho. Para usar o Kerosene
          compilado: feche o jogo e copie Kerosene.asi e a pasta Kerosene\ de
          Pacotes\Kerosene-<versão>.zip para Runtime\BRLauncher\mods (ao lado de
          ViceHook.dll), guardando antes as versões antigas.
        """;

    // ------------------------------------------------------------------
    //  Estrutura e resumo
    // ------------------------------------------------------------------

    public static void EnsureStructure()
    {
        Directory.CreateDirectory(LibraryDir);
        Directory.CreateDirectory(SourcesDir);
        Directory.CreateDirectory(ReadyDir);
        Directory.CreateDirectory(CompiledDir);
        Directory.CreateDirectory(PackagesDir);
        var leia = Path.Combine(LibraryDir, "LEIA.txt");
        if (!File.Exists(leia)) File.WriteAllText(leia, LibraryReadme.Replace("\r\n", "\n"), new UTF8Encoding(false));
    }

    /// <summary>Resumo da biblioteca para a página Mods (não altera nada no disco).</summary>
    public static ModsLibrarySummary Snapshot()
    {
        var exists = Directory.Exists(LibraryDir);
        if (!exists)
            return new ModsLibrarySummary(false, 0, 0, 0, 0, 0, "", "",
                "Pasta Mods\\ ainda não criada. Clique em \"Compilar mods e gerar zips\" para criar a biblioteca (fontes, prontos, compilados e pacotes .zip).");
        try
        {
            var src = Directory.Exists(SourcesDir) ? Directory.GetDirectories(SourcesDir).Length : 0;
            var ready = Directory.Exists(ReadyDir) ? Directory.GetFileSystemEntries(ReadyDir).Length : 0;
            var compiled = Directory.Exists(CompiledDir) ? Directory.GetDirectories(CompiledDir).Length : 0;
            var zips = Directory.Exists(PackagesDir)
                ? Directory.GetFiles(PackagesDir, "*.zip").OrderBy(z => z, StringComparer.OrdinalIgnoreCase)
                    .Select(z => Path.GetFileName(z)).Where(n => !string.IsNullOrEmpty(n)).ToList()!
                : new List<string>();
            long bytes = 0;
            try
            {
                foreach (var f in Directory.EnumerateFiles(LibraryDir, "*", SearchOption.AllDirectories))
                {
                    try { bytes += new FileInfo(f).Length; } catch { }
                }
            }
            catch { }

            ModsLibraryManifest? manifest = null;
            var mp = Path.Combine(LibraryDir, ManifestName);
            if (File.Exists(mp))
            {
                try { manifest = JsonSerializer.Deserialize<ModsLibraryManifest>(File.ReadAllText(mp)); } catch { }
            }
            var built = manifest?.Compilados.Where(c => !string.IsNullOrWhiteSpace(c.BuiltAt))
                .OrderBy(c => c.BuiltAt, StringComparer.Ordinal).LastOrDefault()?.BuiltAt ?? "";
            var compiledText = manifest is { Compilados.Count: > 0 }
                ? string.Join(", ", manifest.Compilados.Select(c => c.Name + (string.IsNullOrWhiteSpace(c.Version) ? "" : " " + c.Version)))
                : (compiled > 0 ? compiled + " compilado(s)" : "nenhum");

            var sb = new StringBuilder();
            sb.AppendLine($"Pasta: {LibraryDir} ({FormatBytes(bytes)})");
            sb.AppendLine($"Fontes: {src} · Prontos: {ready} · Compilados: {compiled} ({compiledText}) · Pacotes: {zips.Count}" +
                          (built.Length > 0 ? $" · último build: {built}" : ""));
            if (zips.Count > 0) sb.Append("Pacotes em Pacotes\\: " + string.Join(", ", zips));
            else sb.Append("Nenhum .zip em Pacotes\\ ainda.");

            return new ModsLibrarySummary(true, src, ready, compiled, zips.Count, bytes, built, zips.FirstOrDefault() ?? "", sb.ToString());
        }
        catch (Exception ex)
        {
            return new ModsLibrarySummary(true, 0, 0, 0, 0, 0, "", "", "Pasta Mods\\ existe, mas não foi possível ler o resumo: " + ex.Message);
        }
    }

    // ------------------------------------------------------------------
    //  Importação (somente leitura do runtime do BRLauncher)
    // ------------------------------------------------------------------

    private enum CopyState { Copied, Identical, Preserved }

    private sealed class ImportStats
    {
        public int Copied, Identical, Preserved;
        public List<string> Errors { get; } = new();
        public void Count(CopyState st)
        {
            if (st == CopyState.Copied) Copied++;
            else if (st == CopyState.Identical) Identical++;
            else Preserved++;
        }
    }

    /// <summary>Copia fontes e mods prontos de Runtime\BRLauncher\mods para a biblioteca Mods\ (o runtime não é alterado).</summary>
    public static ModsLibraryResult Import(LauncherConfig cfg, Action<string, double>? report = null)
    {
        var started = DateTime.Now;
        var messages = new List<string>();
        var warnings = new List<string>();
        var problems = new List<string>();
        void Say(string m, double pct)
        {
            messages.Add($"{DateTime.Now:HH:mm:ss} {m}");
            try { report?.Invoke(m, pct); } catch { }
        }
        try
        {
            Say("Criando a estrutura da biblioteca Mods\\...", 2);
            EnsureStructure();
            var stats = new ImportStats();
            var backupRoot = Path.Combine(AppPaths.BackupsDir, $"Mods_{started:yyyyMMdd-HHmmss}");
            var runtime = ModsService.MainFolder(cfg);
            if (runtime == null || !Directory.Exists(runtime))
            {
                problems.Add("pasta de mods do runtime não encontrada (verifique a pasta do runtime em Configurações).");
                Say("Pasta de mods do runtime não encontrada.", 50);
            }
            else
            {
                Say("Importando fontes e mods prontos de " + runtime + " (somente leitura; o runtime não é alterado)...", 6);
                ImportCore(runtime, stats, backupRoot, (msg, pct) => Say(msg, 6 + pct * 0.80));
            }
            foreach (var e in stats.Errors) problems.Add(e);
            Say("Atualizando manifesto mods-library.json e Pacotes\\SHA256SUMS.txt...", 92);
            var manifest = RebuildManifest();
            WriteShaSums(manifest);
            Say($"Importação: {stats.Copied} copiado(s), {stats.Identical} idêntico(s), {stats.Preserved} preservado(s).", 98);
            var ok = problems.Count == 0;
            var result = new ModsLibraryResult(ok, ok
                    ? $"Importação concluída: {stats.Copied} arquivo(s) copiado(s), {stats.Identical} já idêntico(s)" +
                      (stats.Preserved > 0 ? $", {stats.Preserved} preservado(s) (WheelBridge.ini)" : "") +
                      $" · {manifest.Fontes.Count} fonte(s), {manifest.Prontos.Count} pronto(s), {manifest.Pacotes.Count} pacote(s)."
                    : "Importação com falha(s): " + string.Join(" | ", problems))
            {
                Packages = manifest.Pacotes.Select(p => p.RelativePath).ToList(),
                Warnings = warnings
            };
            WriteLog("Importação de mods do runtime para a biblioteca Mods\\", started, ok, messages, warnings, problems, manifest, stats);
            Say("Importação concluída.", 100);
            return result;
        }
        catch (Exception ex)
        {
            problems.Add(ex.Message);
            try { WriteLog("Importação de mods do runtime para a biblioteca Mods\\", started, false, messages, warnings, problems, null, null); } catch { }
            return new ModsLibraryResult(false, "Falha na importação: " + ex.Message) { Warnings = warnings };
        }
    }

    private static void ImportCore(string runtime, ImportStats stats, string backupRoot, Action<string, double>? progress)
    {
        var entries = Directory.GetFileSystemEntries(runtime).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
        for (int i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            var name = Path.GetFileName(entry);
            var pct = entries.Count == 0 ? 100 : 100.0 * i / entries.Count;
            try
            {
                if (Directory.Exists(entry))
                {
                    if (IsSourceTree(entry))
                    {
                        progress?.Invoke($"Copiando fontes de {name} para Fontes\\{name}...", pct);
                        CopySourceTree(entry, Path.Combine(SourcesDir, name), stats, backupRoot);
                    }
                    else
                    {
                        progress?.Invoke($"Copiando mod pronto {name} para Prontos\\{name}...", pct);
                        CopyReadyTree(entry, Path.Combine(ReadyDir, name), stats, backupRoot);
                    }
                }
                else
                {
                    if (IsIgnoredFile(name)) continue;
                    progress?.Invoke($"Copiando {name} para Prontos\\...", pct);
                    var preserve = name.Equals("WheelBridge.ini", StringComparison.OrdinalIgnoreCase);
                    stats.Count(CopyFileChecked(entry, Path.Combine(ReadyDir, name), backupRoot, preserve));
                }
            }
            catch (Exception ex)
            {
                stats.Errors.Add($"{name}: {ex.Message}");
            }
        }
        progress?.Invoke("Importação concluída.", 100);
    }

    private static bool IsSourceTree(string dir)
    {
        try
        {
            if (File.Exists(Path.Combine(dir, "build.bat")) || File.Exists(Path.Combine(dir, "Cargo.toml")) ||
                File.Exists(Path.Combine(dir, "CMakeLists.txt"))) return true;
            return Directory.EnumerateFiles(dir, "*.sln").Any() || Directory.EnumerateFiles(dir, "*.vcxproj").Any();
        }
        catch { return false; }
    }

    private static void CopySourceTree(string srcDir, string dstDir, ImportStats stats, string backupRoot)
    {
        foreach (var src in Directory.EnumerateFiles(srcDir, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(srcDir, src);
            var segs = rel.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (segs.Length > 1 && SourceExcludedTopDirs.Contains(segs[0], StringComparer.OrdinalIgnoreCase)) continue;
            if (segs.Length > 1 && segs[..^1].Any(s => s.Equals(".git", StringComparison.OrdinalIgnoreCase))) continue;
            if (IsIgnoredFile(segs[^1])) continue;
            stats.Count(CopyFileChecked(src, Path.Combine(dstDir, rel), backupRoot, false));
        }
    }

    private static void CopyReadyTree(string srcDir, string dstDir, ImportStats stats, string backupRoot)
    {
        foreach (var src in Directory.EnumerateFiles(srcDir, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(srcDir, src);
            var segs = rel.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (segs.Length > 1 && segs[..^1].Any(s => MatchesAnyPattern(s, ReadyExcludedDirPatterns))) continue;
            if (IsIgnoredFile(segs[^1])) continue;
            stats.Count(CopyFileChecked(src, Path.Combine(dstDir, rel), backupRoot, false));
        }
    }

    /// <summary>Copia src para dst (dentro da biblioteca) conferindo SHA-256; guarda a versão antiga em Backups\Mods_*.</summary>
    private static CopyState CopyFileChecked(string src, string dst, string backupRoot, bool preserveExisting)
    {
        if (File.Exists(dst))
        {
            if (SameContent(src, dst)) return CopyState.Identical;
            if (preserveExisting) return CopyState.Preserved;
            BackupExisting(dst, backupRoot);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
        var tmp = dst + TempSuffix;
        File.Copy(src, tmp, overwrite: true);
        File.Move(tmp, dst, overwrite: true);
        if (!SameContent(src, dst)) throw new IOException("SHA-256 diferente depois de copiar: " + Path.GetFileName(dst));
        return CopyState.Copied;
    }

    private static void BackupExisting(string dst, string backupRoot)
    {
        var rel = Path.GetRelativePath(LibraryDir, dst);
        var bak = Path.Combine(backupRoot, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(bak)!);
        File.Copy(dst, bak, overwrite: true);
    }

    private static bool IsIgnoredFile(string name) =>
        IgnoredFileSuffixes.Any(s => name.EndsWith(s, StringComparison.OrdinalIgnoreCase));

    private static bool MatchesAnyPattern(string name, string[] patterns)
    {
        foreach (var p in patterns)
        {
            if (p.StartsWith('*') && p.EndsWith('*'))
            {
                if (name.Contains(p.Trim('*'), StringComparison.OrdinalIgnoreCase)) return true;
            }
            else if (p.StartsWith('*'))
            {
                if (name.EndsWith(p[1..], StringComparison.OrdinalIgnoreCase)) return true;
            }
            else if (name.Equals(p, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    // ------------------------------------------------------------------
    //  Compilação + empacotamento (tudo dentro da biblioteca Mods\)
    // ------------------------------------------------------------------

    private sealed record CompileOutcome(bool Ok, string Error, string ModName = "", string Version = "",
        string ArtifactName = "", long ArtifactBytes = 0, string ArtifactSha = "", string ZipPath = "");

    /// <summary>
    /// Fluxo completo da biblioteca: importa fontes/prontos do runtime (leitura), compila cada
    /// fonte com build.bat (MSVC) em área temporária, guarda o resultado em Compilados\, gera os
    /// .zip em Pacotes\ e grava o manifesto + SHA256SUMS.txt. Não instala nada no runtime do BRLauncher.
    /// </summary>
    public static ModsLibraryResult BuildAll(LauncherConfig cfg, Action<string, double>? report = null)
    {
        var started = DateTime.Now;
        var sw = Stopwatch.StartNew();
        var messages = new List<string>();
        var warnings = new List<string>();
        var problems = new List<string>();
        var packages = new List<string>();
        void Say(string m, double pct)
        {
            messages.Add($"{DateTime.Now:HH:mm:ss} {m}");
            try { report?.Invoke(m, pct); } catch { }
        }
        try
        {
            Say("Criando a estrutura da biblioteca Mods\\ (Fontes, Prontos, Compilados, Pacotes)...", 2);
            EnsureStructure();
            var backupRoot = Path.Combine(AppPaths.BackupsDir, $"Mods_{started:yyyyMMdd-HHmmss}");

            // 1) Importa fontes + prontos (somente leitura do runtime do BRLauncher)
            var stats = new ImportStats();
            var runtime = ModsService.MainFolder(cfg);
            if (runtime == null || !Directory.Exists(runtime))
            {
                problems.Add("pasta de mods do runtime não encontrada (verifique a pasta do runtime em Configurações).");
                Say("Pasta de mods do runtime não encontrada.", 6);
            }
            else
            {
                Say("Importando fontes e mods prontos de Runtime\\BRLauncher\\mods (o runtime não é alterado)...", 6);
                ImportCore(runtime, stats, backupRoot, (msg, pct) => Say(msg, 6 + pct * 0.18));
                foreach (var e in stats.Errors) problems.Add(e);
                Say($"Importação: {stats.Copied} copiado(s), {stats.Identical} idêntico(s), {stats.Preserved} preservado(s).", 26);
            }

            // 2) Compila cada fonte com build.bat (ex.: Kerosene-main)
            var sources = Directory.Exists(SourcesDir)
                ? Directory.GetDirectories(SourcesDir).Where(IsSourceTree).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList()
                : new List<string>();
            var compiledNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var compiledZips = new List<string>();
            for (int i = 0; i < sources.Count; i++)
            {
                var src = sources[i];
                var label = Path.GetFileName(src);
                var basePct = 28 + i * (40.0 / sources.Count);
                Say($"Compilando fonte {i + 1}/{sources.Count}: {label} (build.bat / MSVC)...", basePct);
                var outcome = CompileSource(src, backupRoot, msg => Say($"{label}: {msg}", basePct + 5));
                if (!outcome.Ok)
                {
                    problems.Add($"{label}: {outcome.Error}");
                    Say($"Falha ao compilar {label}: {outcome.Error}", basePct + 6);
                    continue;
                }
                compiledNames.Add(outcome.ModName);
                if (outcome.ZipPath.Length > 0)
                {
                    packages.Add(outcome.ZipPath);
                    compiledZips.Add(outcome.ZipPath);
                    Say($"{outcome.ModName} {outcome.Version} compilado: {outcome.ArtifactName} ({outcome.ArtifactBytes:N0} bytes, SHA-256 {outcome.ArtifactSha[..16]}...) · pacote {Path.GetFileName(outcome.ZipPath)}", basePct + 8);
                }
                else
                {
                    problems.Add($"{label}: compilou, mas o pacote .zip não foi gerado.");
                }
            }
            if (sources.Count == 0) Say("Nenhuma fonte com build.bat encontrada em Fontes\\.", 28);

            // 3) Empacota os mods prontos (sem fonte ou já binários)
            Say("Gerando pacotes .zip dos mods prontos...", 74);
            PackageReadyMods(compiledNames, backupRoot, packages, warnings, (msg, pct) => Say(msg, 74 + pct * 0.14));

            // 4) Manifesto + SHA256SUMS
            Say("Gravando manifesto mods-library.json e Pacotes\\SHA256SUMS.txt...", 92);
            var manifest = RebuildManifest();
            WriteShaSums(manifest);

            var ok = problems.Count == 0;
            var summary = ok
                ? $"Biblioteca Mods\\ pronta: {manifest.Fontes.Count} fonte(s), {manifest.Prontos.Count} pronto(s), {manifest.Compilados.Count} compilado(s), {manifest.Pacotes.Count} pacote(s) em {sw.Elapsed.TotalSeconds:0.0} s."
                : $"Biblioteca Mods\\ concluída com {problems.Count} falha(s): {string.Join(" | ", problems)}";
            Say(summary, 100);
            WriteLog("Compilação e organização da biblioteca de mods", started, ok, messages, warnings, problems, manifest, stats, sw.Elapsed.TotalSeconds);
            var detail = "";
            if (manifest.Compilados.Count > 0)
                detail = string.Join(" | ", manifest.Compilados.Select(c => $"{c.Name} {c.Version}: {c.RelativePath}\\{c.Sha256[..Math.Min(16, c.Sha256.Length)]}...")) + Environment.NewLine +
                         string.Join(Environment.NewLine, manifest.Pacotes.Select(p => $"{p.RelativePath}  {p.Bytes:N0} bytes  {p.Sha256}"));
            return new ModsLibraryResult(ok, summary)
            {
                Detail = detail,
                Packages = packages.Select(Path.GetFileName).Where(n => !string.IsNullOrEmpty(n)).ToList()!,
                PackagePath = compiledZips.LastOrDefault() ?? packages.LastOrDefault() ?? "",
                Warnings = warnings
            };
        }
        catch (Exception ex)
        {
            problems.Add(ex.Message);
            try { WriteLog("Compilação e organização da biblioteca de mods", started, false, messages, warnings, problems, null, null, sw.Elapsed.TotalSeconds); } catch { }
            return new ModsLibraryResult(false, "Falha na biblioteca de mods: " + ex.Message) { Warnings = warnings };
        }
    }

    private static CompileOutcome CompileSource(string sourceDir, string backupRoot, Action<string> status)
    {
        var sourceName = Path.GetFileName(sourceDir);
        var workspace = Path.Combine(Path.GetTempPath(), "BRLauncher", "mods-build", sourceName + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
        var sw = Stopwatch.StartNew();
        try
        {
            status($"copiando {sourceName} para a área temporária de build...");
            CopyTreePlain(sourceDir, workspace);
            if (!File.Exists(Path.Combine(workspace, "build.bat")))
                return new CompileOutcome(false, "build.bat não encontrado nas fontes.");

            status("executando build.bat (MSVC / Visual Studio Build Tools; pode levar 1-2 min)...");
            var (exit, output, timedOut) = RunBuildBat(workspace, TimeSpan.FromMinutes(10));
            sw.Stop();
            var tail = TailLines(output, 12);
            if (timedOut) return new CompileOutcome(false, "tempo esgotado (10 min) no build.bat. Últimas linhas: " + tail);
            if (exit != 0) return new CompileOutcome(false, $"build.bat retornou código {exit}. Últimas linhas: {tail}");

            var buildDir = Path.Combine(workspace, "build");
            var artifacts = new List<string>();
            if (Directory.Exists(buildDir))
            {
                artifacts.AddRange(Directory.GetFiles(buildDir, "*.asi", SearchOption.TopDirectoryOnly));
                if (artifacts.Count == 0)
                    artifacts.AddRange(Directory.GetFiles(buildDir, "*.dll", SearchOption.TopDirectoryOnly)
                        .Where(f => !Path.GetFileName(f).Equals("ViceHook.dll", StringComparison.OrdinalIgnoreCase)
                                 && !Path.GetFileName(f).Equals("xinput1_4.dll", StringComparison.OrdinalIgnoreCase)));
            }
            if (artifacts.Count == 0)
                return new CompileOutcome(false, "build.bat terminou, mas não gerou .asi/.dll em build\\. Últimas linhas: " + tail);

            var artifactPath = artifacts.OrderBy(f => f, StringComparer.OrdinalIgnoreCase).First();
            var artifactName = Path.GetFileName(artifactPath);
            var modName = Path.GetFileNameWithoutExtension(artifactPath);
            var version = DetectVersion(workspace);
            var destDir = Path.Combine(CompiledDir, modName);
            Directory.CreateDirectory(destDir);

            status($"guardando {artifactName} e a pasta de dados em Compilados\\{modName}\\...");
            CopyFileChecked(artifactPath, Path.Combine(destDir, artifactName), backupRoot, false);

            var dataSrc = Path.Combine(workspace, "data");
            var dataFolder = "";
            if (Directory.Exists(dataSrc) && Directory.EnumerateFiles(dataSrc, "*", SearchOption.AllDirectories).Any())
            {
                dataFolder = modName;
                var dataDst = Path.Combine(destDir, modName);
                foreach (var f in Directory.EnumerateFiles(dataSrc, "*", SearchOption.AllDirectories))
                    CopyFileChecked(f, Path.Combine(dataDst, Path.GetRelativePath(dataSrc, f)), backupRoot, false);
            }

            var finalArtifact = Path.Combine(destDir, artifactName);
            var info = new CompiledModInfo
            {
                Name = modName,
                Version = version,
                Artifact = artifactName,
                ArtifactBytes = new FileInfo(finalArtifact).Length,
                ArtifactSha256 = HashFile(finalArtifact),
                DataFolder = dataFolder,
                BuiltAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                DurationSeconds = Math.Round(sw.Elapsed.TotalSeconds, 1),
                Source = "Fontes\\" + sourceName,
                BuildLogTail = tail
            };
            try { File.WriteAllText(Path.Combine(destDir, modName + "-" + CompiledLogSuffix), output, new UTF8Encoding(false)); } catch { }

            status($"gerando pacote {modName}{(version.Length > 0 ? "-" + version : "")}.zip...");
            var zipPath = PackageCompiled(workspace, destDir, info, sourceName, backupRoot);
            File.WriteAllText(Path.Combine(destDir, BuildInfoName), JsonSerializer.Serialize(info, JsonOpts), new UTF8Encoding(false));
            return new CompileOutcome(true, "", modName, version, artifactName, info.ArtifactBytes, info.ArtifactSha256, zipPath);
        }
        catch (Exception ex)
        {
            return new CompileOutcome(false, ex.Message);
        }
        finally
        {
            try { if (Directory.Exists(workspace)) Directory.Delete(workspace, true); } catch { }
        }
    }

    private static (int ExitCode, string Output, bool TimedOut) RunBuildBat(string workspace, TimeSpan timeout)
    {
        var psi = new ProcessStartInfo
        {
            FileName = Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe",
            Arguments = "/d /c \"build.bat < nul\"",
            WorkingDirectory = workspace,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        try { psi.Environment.Remove("CMDCMDLINE"); } catch { }
        using var p = new Process { StartInfo = psi };
        var sb = new StringBuilder();
        var gate = new object();
        void Add(string? line) { if (line == null) return; lock (gate) sb.AppendLine(line); }
        p.OutputDataReceived += (_, e) => Add(e.Data);
        p.ErrorDataReceived += (_, e) => Add(e.Data);
        p.Start();
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        if (!p.WaitForExit((int)timeout.TotalMilliseconds))
        {
            try { p.Kill(entireProcessTree: true); } catch { }
            return (-1, sb.ToString(), true);
        }
        p.WaitForExit();
        return (p.ExitCode, sb.ToString(), false);
    }

    // ------------------------------------------------------------------
    //  Pacotes .zip
    // ------------------------------------------------------------------

    private static string PackageCompiled(string workspace, string destDir, CompiledModInfo info, string sourceName, string backupRoot)
    {
        var staging = Path.Combine(Path.GetTempPath(), "BRLauncher", "mods-stage", info.Name + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
        try
        {
            Directory.CreateDirectory(staging);
            File.Copy(Path.Combine(destDir, info.Artifact), Path.Combine(staging, info.Artifact), true);
            if (!string.IsNullOrEmpty(info.DataFolder))
                CopyTreePlain(Path.Combine(destDir, info.DataFolder), Path.Combine(staging, info.DataFolder));

            var leia = new StringBuilder();
            leia.AppendLine($"{info.Name} {info.Version} — compilado pelo BRLauncher");
            leia.AppendLine($"Compilado em {info.BuiltAt} a partir de Fontes\\{sourceName} (build.bat / MSVC, {info.DurationSeconds:0.0} s).");
            leia.AppendLine($"SHA-256 de {info.Artifact}: {info.ArtifactSha256}");
            leia.AppendLine();
            leia.AppendLine("CONTEÚDO DESTE ZIP");
            leia.AppendLine($"  {info.Artifact}    mod compilado (x64)");
            if (!string.IsNullOrEmpty(info.DataFolder))
                leia.AppendLine($"  {info.DataFolder}\\    dados/configurações do mod (copiar a pasta inteira)");
            if (!string.IsNullOrEmpty(info.DataFolder))
                leia.AppendLine();
            leia.AppendLine("COMO INSTALAR (MANUAL)");
            leia.AppendLine("  1. Feche o jogo e o BRLauncher.");
            leia.AppendLine($"  2. Copie {info.Artifact}" + (!string.IsNullOrEmpty(info.DataFolder) ? $" e a pasta {info.DataFolder}\\" : "") +
                            " para a pasta mods do runtime");
            leia.AppendLine("     (ex.: ...\\Runtime\\BRLauncher\\mods, ao lado de ViceHook.dll), guardando antes as versões antigas.");
            leia.AppendLine("  3. Abra o BRLauncher e jogue normalmente.");
            leia.AppendLine();
            leia.AppendLine("O BRLauncher NÃO instala este pacote sozinho no runtime do BRLauncher.");
            File.WriteAllText(Path.Combine(staging, "LEIA.txt"), leia.ToString(), new UTF8Encoding(false));

            void AddLicense(string srcRel, string dstName)
            {
                var src = Path.Combine(workspace, srcRel);
                if (!File.Exists(src)) return;
                var licDir = Path.Combine(staging, "licenses");
                Directory.CreateDirectory(licDir);
                File.Copy(src, Path.Combine(licDir, dstName), true);
            }
            AddLicense("LICENSE", info.Name + "-LICENSE.txt");
            AddLicense(Path.Combine("sdk", "vicehook", "LICENSE"), "ViceHook-LICENSE.txt");
            AddLicense(Path.Combine("sdk", "vicehook", "NOTICE.md"), "ViceHook-NOTICE.md");
            AddLicense(Path.Combine("release", "THIRD-PARTY.txt"), "THIRD-PARTY.txt");
            var changelog = Path.Combine(workspace, "CHANGELOG.md");
            if (File.Exists(changelog)) File.Copy(changelog, Path.Combine(staging, "CHANGELOG.md"), true);

            Directory.CreateDirectory(PackagesDir);
            var zipName = info.Name + (info.Version.Length > 0 ? "-" + SafeFileName(info.Version) : "") + ".zip";
            return ZipStaging(staging, Path.Combine(PackagesDir, zipName), backupRoot);
        }
        finally
        {
            try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch { }
        }
    }

    private static string ZipStaging(string staging, string zipPath, string backupRoot)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(zipPath)!);
        if (File.Exists(zipPath)) BackupExisting(zipPath, backupRoot);
        var tmp = zipPath + TempSuffix;
        try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        ZipFile.CreateFromDirectory(staging, tmp, CompressionLevel.Optimal, includeBaseDirectory: false);
        File.Move(tmp, zipPath, overwrite: true);
        return zipPath;
    }

    private static void PackageReadyMods(HashSet<string> compiledNames, string backupRoot, List<string> packages,
        List<string> warnings, Action<string, double> progress)
    {
        if (!Directory.Exists(ReadyDir)) return;
        var files = Directory.GetFiles(ReadyDir).Where(f => !IsIgnoredFile(Path.GetFileName(f)))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
        var dirs = Directory.GetDirectories(ReadyDir).Where(d => !MatchesAnyPattern(Path.GetFileName(d), ReadyExcludedDirPatterns))
            .OrderBy(d => d, StringComparer.OrdinalIgnoreCase).ToList();
        var modFiles = files.Where(f =>
        {
            var e = Path.GetExtension(f);
            return e.Equals(".asi", StringComparison.OrdinalIgnoreCase) || e.Equals(".dll", StringComparison.OrdinalIgnoreCase);
        }).ToList();
        var handledDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var total = Math.Max(1, modFiles.Count + dirs.Count);
        var done = 0;

        foreach (var file in modFiles)
        {
            var baseName = Path.GetFileNameWithoutExtension(file);
            var relatedFiles = new List<string> { file };
            foreach (var other in files)
            {
                if (other.Equals(file, StringComparison.OrdinalIgnoreCase)) continue;
                var n = Path.GetFileName(other);
                if (n.StartsWith(baseName + ".", StringComparison.OrdinalIgnoreCase) || n.StartsWith(baseName + "-", StringComparison.OrdinalIgnoreCase))
                    relatedFiles.Add(other);
            }
            var relatedDirs = dirs.Where(d => Path.GetFileName(d).Equals(baseName, StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (var d in relatedDirs) handledDirs.Add(Path.GetFileName(d));
            done++;
            var pct = 100.0 * done / total;
            if (compiledNames.Contains(baseName))
            {
                progress($"{baseName}: pacote já gerado a partir da compilação (Prontos\\{baseName} continua na biblioteca).", pct);
                continue;
            }
            var version = DetectVersionFromDocs(ReadyDir, baseName);
            var zipName = baseName + (version.Length > 0 ? "-" + SafeFileName(version) : "");
            progress($"gerando pacote {zipName}.zip (mod pronto {baseName})...", pct);
            try
            {
                var zip = PackageReadyItem(baseName, version, relatedFiles, relatedDirs, backupRoot);
                packages.Add(zip);
            }
            catch (Exception ex)
            {
                warnings.Add($"{baseName}: falha ao empacotar ({ex.Message})");
            }
        }

        foreach (var dir in dirs)
        {
            var name = Path.GetFileName(dir);
            if (handledDirs.Contains(name)) continue;
            done++;
            var pct = 100.0 * done / total;
            progress($"gerando pacote {name}.zip (pasta pronta)...", pct);
            try
            {
                var zip = PackageReadyItem(name, "", Array.Empty<string>(), new[] { dir }, backupRoot);
                packages.Add(zip);
            }
            catch (Exception ex)
            {
                warnings.Add($"{name}: falha ao empacotar ({ex.Message})");
            }
        }
    }

    private static string PackageReadyItem(string baseName, string version, IReadOnlyList<string> files,
        IReadOnlyList<string> dirs, string backupRoot)
    {
        var staging = Path.Combine(Path.GetTempPath(), "BRLauncher", "mods-stage", "ready-" + SafeFileName(baseName) + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
        try
        {
            Directory.CreateDirectory(staging);
            foreach (var f in files) File.Copy(f, Path.Combine(staging, Path.GetFileName(f)), true);
            foreach (var d in dirs) CopyTreePlain(d, Path.Combine(staging, Path.GetFileName(d)));
            var zipName = baseName + (version.Length > 0 ? "-" + SafeFileName(version) : "") + ".zip";
            return ZipStaging(staging, Path.Combine(PackagesDir, zipName), backupRoot);
        }
        finally
        {
            try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch { }
        }
    }

    private static void CopyTreePlain(string srcDir, string dstDir)
    {
        Directory.CreateDirectory(dstDir);
        foreach (var f in Directory.EnumerateFiles(srcDir, "*", SearchOption.AllDirectories))
        {
            var dst = Path.Combine(dstDir, Path.GetRelativePath(srcDir, f));
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            File.Copy(f, dst, overwrite: true);
        }
    }

    // ------------------------------------------------------------------
    //  Versões
    // ------------------------------------------------------------------

    private static string DetectVersion(string sourceRoot)
    {
        foreach (var rel in new[] { Path.Combine("src", "version.h"), Path.Combine("include", "version.h"), "version.h" })
        {
            var p = Path.Combine(sourceRoot, rel);
            if (!File.Exists(p)) continue;
            try
            {
                var m = VersionStringRx.Match(File.ReadAllText(p));
                if (m.Success) return m.Groups[1].Value.Trim();
            }
            catch { }
        }
        var readme = Path.Combine(sourceRoot, "README.md");
        if (File.Exists(readme))
        {
            try
            {
                var m = ReadmeVersionRx.Match(ReadHead(readme, 4096));
                if (m.Success) return m.Groups[1].Value.Trim().TrimEnd('.');
            }
            catch { }
        }
        return "";
    }

    private static string DetectVersionFromDocs(string dir, string baseName)
    {
        try
        {
            var candidates = Directory.GetFiles(dir).Where(f =>
            {
                var n = Path.GetFileName(f);
                return n.Contains(baseName, StringComparison.OrdinalIgnoreCase) &&
                       (n.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".txt", StringComparison.OrdinalIgnoreCase));
            }).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
            foreach (var f in candidates)
            {
                var m = DocVersionRx.Match(ReadHead(f, 3000));
                if (m.Success) return m.Groups[1].Value.Trim();
            }
        }
        catch { }
        return "";
    }

    private static string ReadHead(string path, int maxChars)
    {
        using var reader = new StreamReader(path, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var buf = new char[maxChars];
        var n = reader.ReadBlock(buf, 0, buf.Length);
        return new string(buf, 0, n);
    }

    // ------------------------------------------------------------------
    //  Manifesto, log e selftest
    // ------------------------------------------------------------------

    public static ModsLibraryManifest RebuildManifest()
    {
        var m = new ModsLibraryManifest { UpdatedAt = DateTime.Now };
        if (Directory.Exists(SourcesDir))
            foreach (var d in Directory.GetDirectories(SourcesDir).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                var item = DirItem(d, "Fonte", Path.GetRelativePath(LibraryDir, d), DetectVersion(d));
                if (item != null) m.Fontes.Add(item);
            }
        if (Directory.Exists(ReadyDir))
            foreach (var e in Directory.GetFileSystemEntries(ReadyDir).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                var name = Path.GetFileName(e);
                if (Directory.Exists(e))
                {
                    var item = DirItem(e, "Pronto", Path.GetRelativePath(LibraryDir, e), DetectVersionFromDocs(ReadyDir, name));
                    if (item != null) m.Prontos.Add(item);
                }
                else
                {
                    m.Prontos.Add(FileItem(e, "Pronto", Path.GetRelativePath(LibraryDir, e), ""));
                }
            }
        if (Directory.Exists(CompiledDir))
            foreach (var d in Directory.GetDirectories(CompiledDir).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                var rel = Path.GetRelativePath(LibraryDir, d);
                var info = ReadBuildInfo(d);
                var item = DirItem(d, "Compilado", rel, info?.Version ?? "");
                if (item == null) continue;
                if (info != null)
                {
                    item.Name = info.Name;
                    item.Sha256 = info.ArtifactSha256;
                    item.BuiltAt = info.BuiltAt;
                }
                m.Compilados.Add(item);
            }
        if (Directory.Exists(PackagesDir))
            foreach (var f in Directory.GetFiles(PackagesDir, "*.zip").OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                m.Pacotes.Add(FileItem(f, "Pacote", Path.GetRelativePath(LibraryDir, f), PackageVersion(Path.GetFileName(f))));

        Directory.CreateDirectory(LibraryDir);
        File.WriteAllText(Path.Combine(LibraryDir, ManifestName), JsonSerializer.Serialize(m, JsonOpts), new UTF8Encoding(false));
        return m;
    }

    private static CompiledModInfo? ReadBuildInfo(string compiledModDir)
    {
        var p = Path.Combine(compiledModDir, BuildInfoName);
        if (!File.Exists(p)) return null;
        try { return JsonSerializer.Deserialize<CompiledModInfo>(File.ReadAllText(p)); } catch { return null; }
    }

    private static string PackageVersion(string zipFileName)
    {
        var n = Path.GetFileNameWithoutExtension(zipFileName);
        var i = n.IndexOf('-');
        return i > 0 && i < n.Length - 1 ? n[(i + 1)..] : "";
    }

    private static ModsLibraryItem? DirItem(string dir, string kind, string rel, string version)
    {
        try
        {
            long bytes = 0;
            var files = 0;
            var sb = new StringBuilder();
            foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                var fi = new FileInfo(f);
                bytes += fi.Length;
                files++;
                sb.Append(Path.GetRelativePath(dir, f).Replace('\\', '/')).Append('|').Append(HashFile(f)).Append('\n');
            }
            return new ModsLibraryItem
            {
                Name = Path.GetFileName(dir),
                Kind = kind,
                RelativePath = rel,
                Version = version,
                Bytes = bytes,
                Files = files,
                Sha256 = Sha256Text(sb.ToString())
            };
        }
        catch { return null; }
    }

    private static ModsLibraryItem FileItem(string file, string kind, string rel, string version)
    {
        var fi = new FileInfo(file);
        return new ModsLibraryItem
        {
            Name = fi.Name,
            Kind = kind,
            RelativePath = rel,
            Version = version,
            Bytes = fi.Exists ? fi.Length : 0,
            Files = 1,
            Sha256 = HashFile(file)
        };
    }

    private static void WriteShaSums(ModsLibraryManifest manifest)
    {
        try
        {
            Directory.CreateDirectory(PackagesDir);
            var sb = new StringBuilder();
            foreach (var p in manifest.Pacotes)
                sb.Append(p.Sha256.ToLowerInvariant()).Append("  ").Append(Path.GetFileName(p.RelativePath)).Append('\n');
            File.WriteAllText(Path.Combine(PackagesDir, "SHA256SUMS.txt"), sb.ToString(), new UTF8Encoding(false));
        }
        catch { }
    }

    private static void WriteLog(string title, DateTime started, bool ok, List<string> messages, List<string> warnings,
        List<string> problems, ModsLibraryManifest? manifest, ImportStats? stats = null, double elapsedSeconds = -1)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDir);
            var sb = new StringBuilder();
            sb.AppendLine($"BRLauncher biblioteca de mods · {title} · {started:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"resultado : {(ok ? "OK" : "COM FALHAS")}");
            sb.AppendLine($"pasta     : {LibraryDir}");
            if (elapsedSeconds >= 0) sb.AppendLine($"duração   : {elapsedSeconds:0.0} s");
            if (stats != null)
                sb.AppendLine($"importação: {stats.Copied} copiado(s), {stats.Identical} idêntico(s), {stats.Preserved} preservado(s), {stats.Errors.Count} erro(s)");
            if (manifest != null)
            {
                sb.AppendLine($"manifesto : {manifest.Fontes.Count} fonte(s), {manifest.Prontos.Count} pronto(s), {manifest.Compilados.Count} compilado(s), {manifest.Pacotes.Count} pacote(s)");
                foreach (var c in manifest.Compilados)
                    sb.AppendLine($"compilado : {c.Name} {c.Version} · {c.RelativePath} · {c.Bytes} bytes · {c.Files} arqs · SHA-256 {c.Sha256} · build {c.BuiltAt}");
                foreach (var p in manifest.Pacotes)
                    sb.AppendLine($"pacote    : {p.RelativePath} · {p.Bytes} bytes · SHA-256 {p.Sha256}");
            }
            foreach (var w in warnings) sb.AppendLine($"aviso     : {w}");
            foreach (var p in problems) sb.AppendLine($"problema  : {p}");
            sb.AppendLine("--- etapas ---");
            foreach (var m in messages) sb.AppendLine(m);
            File.WriteAllText(Path.Combine(AppPaths.DataDir, LogName), sb.ToString(), new UTF8Encoding(false));
        }
        catch { /* log é opcional */ }
    }

    /// <summary>--selftest: confere a pasta Mods\ e os pacotes sem alterar nada.</summary>
    public static (bool Ok, string Detail) SelfTest()
    {
        if (!Directory.Exists(LibraryDir)) return (false, "pasta Mods\\ não existe");
        var problems = new List<string>();
        if (!File.Exists(Path.Combine(LibraryDir, "LEIA.txt"))) problems.Add("LEIA.txt ausente");

        ModsLibraryManifest? manifest = null;
        var mp = Path.Combine(LibraryDir, ManifestName);
        if (!File.Exists(mp)) problems.Add("mods-library.json ausente");
        else
        {
            try { manifest = JsonSerializer.Deserialize<ModsLibraryManifest>(File.ReadAllText(mp)); }
            catch { problems.Add("mods-library.json inválido"); }
        }

        var sourceDirs = Directory.Exists(SourcesDir) ? Directory.GetDirectories(SourcesDir).ToList() : new List<string>();
        var readyCount = Directory.Exists(ReadyDir) ? Directory.GetFileSystemEntries(ReadyDir).Length : 0;
        if (sourceDirs.Count == 0) problems.Add("nenhuma fonte em Fontes\\");
        if (!sourceDirs.Any(d => File.Exists(Path.Combine(d, "build.bat")))) problems.Add("nenhuma fonte compilável (build.bat) em Fontes\\");
        if (readyCount == 0) problems.Add("nenhum mod pronto em Prontos\\");

        var compiledDirs = Directory.Exists(CompiledDir) ? Directory.GetDirectories(CompiledDir).OrderBy(d => d, StringComparer.OrdinalIgnoreCase).ToList() : new List<string>();
        if (compiledDirs.Count == 0) problems.Add("nenhum compilado em Compilados\\");
        var compiledDetails = new List<string>();
        var expectedZips = new List<string>();
        foreach (var d in compiledDirs)
        {
            var info = ReadBuildInfo(d);
            if (info == null) { problems.Add($"{Path.GetFileName(d)}: build-info.json ausente ou inválido"); continue; }
            var art = Path.Combine(d, info.Artifact);
            if (!File.Exists(art)) { problems.Add($"{info.Name}: {info.Artifact} ausente"); continue; }
            var sha = HashFile(art);
            if (!sha.Equals(info.ArtifactSha256, StringComparison.OrdinalIgnoreCase)) problems.Add($"{info.Name}: SHA-256 do .asi não confere");
            if (!string.IsNullOrEmpty(info.DataFolder) && !Directory.Exists(Path.Combine(d, info.DataFolder)))
                problems.Add($"{info.Name}: pasta de dados {info.DataFolder}\\ ausente");
            var zn = info.Name + (info.Version.Length > 0 ? "-" + SafeFileName(info.Version) : "") + ".zip";
            expectedZips.Add(zn);
            if (!File.Exists(Path.Combine(PackagesDir, zn))) problems.Add($"{info.Name}: pacote {zn} ausente em Pacotes\\");
            compiledDetails.Add($"{info.Name} {info.Version} ({sha[..12]}…)");
        }

        var zips = Directory.Exists(PackagesDir) ? Directory.GetFiles(PackagesDir, "*.zip").OrderBy(z => z, StringComparer.OrdinalIgnoreCase).ToList() : new List<string>();
        if (zips.Count == 0) problems.Add("nenhum .zip em Pacotes\\");
        foreach (var z in zips)
        {
            try
            {
                using var za = ZipFile.OpenRead(z);
                if (za.Entries.Count == 0) problems.Add(Path.GetFileName(z) + ": zip vazio");
            }
            catch (Exception ex) { problems.Add(Path.GetFileName(z) + ": zip inválido (" + ex.Message + ")"); }
        }
        if (manifest != null)
        {
            if (manifest.Pacotes.Count != zips.Count) problems.Add($"manifesto lista {manifest.Pacotes.Count} pacote(s), mas há {zips.Count} .zip em Pacotes\\");
            if (manifest.Compilados.Count != compiledDirs.Count) problems.Add("manifesto não bate com Compilados\\");
            foreach (var zn in expectedZips)
                if (!manifest.Pacotes.Any(p => Path.GetFileName(p.RelativePath).Equals(zn, StringComparison.OrdinalIgnoreCase)))
                    problems.Add($"manifesto sem o pacote {zn}");
        }

        var ok = problems.Count == 0;
        var detail = $"pasta Mods\\ · {sourceDirs.Count} fonte(s) · {readyCount} pronto(s) · {compiledDirs.Count} compilado(s) ({string.Join(", ", compiledDetails)}) · {zips.Count} pacote(s) · SHA-256/zip/manifesto={(ok ? "ok" : "falha")}";
        if (!ok) detail += " · " + string.Join(" | ", problems);
        return (ok, detail);
    }

    // ------------------------------------------------------------------
    //  Utilidades
    // ------------------------------------------------------------------

    private static bool SameContent(string a, string b)
    {
        try
        {
            var fa = new FileInfo(a);
            var fb = new FileInfo(b);
            if (!fa.Exists || !fb.Exists || fa.Length != fb.Length) return false;
            return HashFile(a).Equals(HashFile(b), StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    private static string HashFile(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20, FileOptions.SequentialScan);
        return Convert.ToHexString(SHA256.HashData(fs));
    }

    private static string Sha256Text(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static string SafeFileName(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name.Trim();
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes >= 1L << 30) return $"{bytes / (double)(1L << 30):0.00} GB";
        if (bytes >= 1L << 20) return $"{bytes / (double)(1L << 20):0.0} MB";
        if (bytes >= 1L << 10) return $"{bytes / 1024.0:0} KB";
        return bytes + " B";
    }

    private static string TailLines(string text, int count)
    {
        var lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        if (lines.Count == 0) return "(sem saída)";
        return string.Join(" / ", lines.Skip(Math.Max(0, lines.Count - count)));
    }
}
