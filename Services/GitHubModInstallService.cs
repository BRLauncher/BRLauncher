using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Gta6Launcher.Models;

namespace Gta6Launcher.Services;

public sealed record GitHubModInstallResult(bool Ok, string Message)
{
    public string Detail { get; init; } = "";
    public string InstalledPath { get; init; } = "";
    public string Version { get; init; } = "";
    public string Sha256 { get; init; } = "";
    public List<string> InstalledFiles { get; init; } = new();
    public List<string> Warnings { get; init; } = new();
}

public sealed record GitHubModInstallPreview(
    bool Ok,
    string Message,
    string Repo,
    string Tag,
    string AssetName,
    string DownloadUrl,
    long Size,
    string Sha256,
    string Sha256Source,
    string ReleaseUrl,
    List<string> FilesToInstall);

/// <summary>
/// Instala mods somente a partir de link do GitHub. Faz download HTTPS, confere SHA-256
/// (digest da release ou arquivo SHA256SUMS/.sha256 quando publicado), valida o conteúdo
/// (.asi/.dll/.zip seguro) e instala na pasta mods do runtime com backup e log.
/// </summary>
public static partial class GitHubModInstallService
{
    private static readonly HttpClient Http = CreateHttp();
    private const long MaxDownloadBytes = 250L * 1024 * 1024;
    private const long MaxUnpackedBytes = 600L * 1024 * 1024;
    private const int MaxEntries = 4000;
    private static readonly HashSet<string> AllowedRootExts = new(StringComparer.OrdinalIgnoreCase)
        { ".asi", ".dll", ".ini", ".txt", ".md", ".json", ".png", ".jpg", ".jpeg", ".webp", ".toml", ".xml", ".log" };
    private static readonly HashSet<string> BlockedExts = new(StringComparer.OrdinalIgnoreCase)
        { ".exe", ".bat", ".cmd", ".ps1", ".psm1", ".vbs", ".js", ".msi", ".scr", ".com", ".reg" };

    private static HttpClient CreateHttp()
    {
        var c = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("BRLauncher/" + UpdateService.AppVersion);
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json, application/json, */*");
        return c;
    }

    public static async Task<GitHubModInstallResult> InstallAsync(LauncherConfig cfg, string link, IProgress<UpdateProgress>? progress = null, CancellationToken ct = default)
    {
        var started = DateTime.Now;
        var warnings = new List<string>();
        try
        {
            if (GameRunner.IsRunning)
                return new GitHubModInstallResult(false, "Feche o jogo antes de instalar mods.");

            var modsDir = ModsService.MainFolder(cfg);
            if (string.IsNullOrWhiteSpace(modsDir))
                return new GitHubModInstallResult(false, "Pasta de mods do runtime não encontrada. Configure o runtime em Configurações.");
            Directory.CreateDirectory(modsDir);

            progress?.Report(new UpdateProgress("resolve", 2, "Validando link do GitHub..."));
            var parsed = ParseGitHubLink(link);
            if (!parsed.Ok) return new GitHubModInstallResult(false, parsed.Error);

            progress?.Report(new UpdateProgress("resolve", 8, $"Consultando release no GitHub: {parsed.Owner}/{parsed.Repo}..."));
            var release = await ResolveReleaseAsync(parsed, ct).ConfigureAwait(false);
            if (!release.Ok) return new GitHubModInstallResult(false, release.Error);

            var asset = PickAsset(release.Assets);
            if (asset == null)
                return new GitHubModInstallResult(false, "A release não tem um arquivo instalável de mod (.zip, .asi ou .dll). Publique/aponte uma release com o pacote do mod.");

            var expectedSha = await ResolveExpectedShaAsync(asset, release.Assets, ct).ConfigureAwait(false);
            progress?.Report(new UpdateProgress("resolve", 15, $"Pacote: {asset.Name} ({asset.Size / 1024.0:0} KB) · tag {release.Tag}" + (expectedSha.sha != null ? " · SHA-256 oficial encontrado" : " · sem SHA-256 oficial publicado")));

            var stagingRoot = Path.Combine(AppPaths.DataDir, "Updates", "mods-staging");
            Directory.CreateDirectory(stagingRoot);
            var downloadPath = Path.Combine(stagingRoot, SafeName(asset.Name));
            progress?.Report(new UpdateProgress("download", 16, $"Baixando {asset.Name} do GitHub..."));
            var actualSha = await DownloadAsync(asset.DownloadUrl, downloadPath, asset.Size, progress, ct).ConfigureAwait(false);

            if (expectedSha.sha != null && !actualSha.Equals(expectedSha.sha, StringComparison.OrdinalIgnoreCase))
            {
                TryDelete(downloadPath);
                return new GitHubModInstallResult(false, $"SHA-256 não confere ({actualSha[..12]}… != {expectedSha.sha[..12]}…). Arquivo descartado.");
            }
            if (expectedSha.sha == null)
                warnings.Add("A release não publicou SHA-256/SHA256SUMS; o hash foi calculado e registrado no log para conferência.");

            progress?.Report(new UpdateProgress("verify", 82, "Verificando conteúdo do pacote..."));
            var plan = BuildInstallPlan(downloadPath, asset.Name, modsDir);
            if (!plan.Ok)
            {
                TryDelete(downloadPath);
                return new GitHubModInstallResult(false, plan.Error);
            }
            if (plan.Files.Count == 0)
            {
                TryDelete(downloadPath);
                return new GitHubModInstallResult(false, "Nenhum arquivo de mod instalável (.asi/.dll) encontrado no pacote.");
            }

            progress?.Report(new UpdateProgress("install", 90, "Instalando arquivos na pasta mods (com backup)..."));
            var backupRoot = Path.Combine(AppPaths.BackupsDir, $"ModsInstall_{started:yyyyMMdd-HHmmss}");
            var installed = new List<string>();
            foreach (var item in plan.Files)
            {
                ct.ThrowIfCancellationRequested();
                var dest = item.Destination;
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                if (File.Exists(dest))
                {
                    var backup = Path.Combine(backupRoot, Path.GetRelativePath(modsDir, dest));
                    Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
                    File.Copy(dest, backup, overwrite: true);
                }
                File.Copy(item.Source, dest, overwrite: true);
                installed.Add(dest);
            }

            var manifest = new
            {
                installedAt = started,
                repo = $"{parsed.Owner}/{parsed.Repo}",
                release = release.Tag,
                releaseUrl = release.HtmlUrl,
                asset = asset.Name,
                downloadUrl = asset.DownloadUrl,
                size = asset.Size,
                sha256 = actualSha,
                sha256Source = expectedSha.sha != null ? expectedSha.source : "calculado (release sem checksum publicado)",
                files = installed.Select(f => new { name = Path.GetFileName(f), path = AppPaths.ToPortablePath(f), sha256 = Sha256File(f), size = new FileInfo(f).Length }).ToList()
            };
            Directory.CreateDirectory(AppPaths.DataDir);
            var logPath = Path.Combine(AppPaths.DataDir, "mods-install.log");
            var manifestPath = Path.Combine(AppPaths.DataDir, "mods-install-manifest.json");
            File.WriteAllText(manifestPath, JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
            File.AppendAllText(logPath,
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] OK {parsed.Owner}/{parsed.Repo} {release.Tag} {asset.Name} sha256={actualSha} source={(expectedSha.sha != null ? expectedSha.source : "calculado")} files={installed.Count}{Environment.NewLine}",
                new UTF8Encoding(false));

            try { if (Directory.Exists(plan.TempDir)) Directory.Delete(plan.TempDir, true); } catch { }
            progress?.Report(new UpdateProgress("done", 100, $"Mod instalado: {asset.Name} ({installed.Count} arquivo(s))."));
            return new GitHubModInstallResult(true, $"Mod instalado de {parsed.Owner}/{parsed.Repo} ({release.Tag}): {installed.Count} arquivo(s).")
            {
                Detail = string.Join(Environment.NewLine, installed.Select(Path.GetFileName)),
                InstalledPath = modsDir,
                Version = release.Tag,
                Sha256 = actualSha,
                InstalledFiles = installed,
                Warnings = warnings
            };
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            return new GitHubModInstallResult(false, "Falha ao instalar mod pelo GitHub: " + ex.Message) { Warnings = warnings };
        }
    }
}

