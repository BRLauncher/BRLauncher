using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Gta6Launcher.Models;

namespace Gta6Launcher.Services;

/// <summary>Nova versão do BRLauncher encontrada no feed de atualização (GitHub ou manifesto).</summary>
public sealed record LauncherUpdateInfo(
    string CurrentVersion, string Version, string DownloadUrl, string Sha256, long Size, string Notes, string Source,
    bool IsZip = true);

/// <summary>Nova versão do runtime do BRLauncher (release do upstream) disponível.</summary>
public sealed record RuntimeUpdateInfo(
    string CurrentVersion, string Version, string DownloadUrl, string? SumsUrl, string? AssetSha256,
    long Size, string Notes, string ReleaseUrl, string Source);

/// <summary>Resultado da verificação do runtime: atualização aplicável, erro real ou apenas um aviso informativo (ex.: overlay próprio).</summary>
public sealed record RuntimeCheckResult(RuntimeUpdateInfo? Info, string? Error, string? InfoNote);

/// <summary>Andamento de download/instalação de atualização (já formatado para a UI).</summary>
public sealed record UpdateProgress(string Stage, int Percent, string Message);

/// <summary>
/// Atualizações automáticas do BRLauncher e do runtime/jogo.
///
/// BRLauncher: por padrão consulta a última release do repositório oficial
/// https://github.com/BRLauncher/BRLauncher pela API do GitHub
/// (https://api.github.com/repos/BRLauncher/BRLauncher/releases/latest). Aceita o asset
/// BRLauncher.exe avulso (como nas releases publicadas) ou um pacote BRLauncher*.zip com
/// BRLauncher.exe na raiz; o SHA-256 vem do campo "digest" do asset ou de um asset
/// SHA256SUMS.txt / *.sha256 da mesma release. Também aceita, como alternativa explícita,
/// o manifesto JSON local em Atualizacoes\manifest.json (ou URL/caminho configurado em
/// BRLAUNCHER_UPDATE_FEED / Configurações → Atualizações):
///   { "version": "1.2.1", "url": "BRLauncher-1.2.1-win-x64.zip", "sha256": "…", "size": 123, "notes": "…" }
/// O download é conferido por SHA-256, extraído com proteção contra caminhos maliciosos
/// (quando zip) e aplicado por um script que espera o launcher fechar, faz backup do exe
/// atual em Backups\Atualizacao-…, troca (nunca tocando em Dados\, Perfis\, Backups\,
/// Runtime\, Atualizacoes\, Volante\) e reabre o BRLauncher.
///
/// Runtime do BRLauncher: consulta a última release do upstream (GPL-3.0-or-later; créditos no
/// README.md), baixa o pacote win64 + SHA256SUMS.txt, confere o SHA-256, extrai e aplica só o
/// núcleo do runtime sobre Runtime\BRLauncher com backup em Backups\Runtime-…, preservando mods
/// (WheelBridge, ViceHook, Menyoo…), DLLs e configurações. No pacote do upstream o executável
/// vem com o nome antigo; o BRLauncher aplica como BRLauncherGame.exe e descarta o launcher e
/// a documentação antigos, então nenhum arquivo do runtime fica com o nome "vodka".
/// </summary>
public static class UpdateService
{
    public const string GitHubRepo = "skuza-oss/vodka";
    /// <summary>Repositório oficial do próprio BRLauncher (fonte padrão das atualizações do launcher).</summary>
    public const string LauncherRepo = "BRLauncher/BRLauncher";
    public const string LauncherRepoUrl = "https://github.com/" + LauncherRepo;
    public const string LauncherApiLatest = "https://api.github.com/repos/" + LauncherRepo + "/releases/latest";
    private const string GitHubApi = "https://api.github.com/repos/skuza-oss/vodka/releases/latest";
    private const string PrimaryApi = "https://git.vodka.build/api/v1/repos/skuza/vodka/releases/latest";
    private const string MirrorApi = "https://git.gtahub.st/api/v1/repos/skuza/vodka/releases/latest";
    private const string GitHubReleasePage = "https://git.vodka.build/skuza/vodka/releases/latest";

    /// <summary>
    /// Fontes das releases do runtime, na ordem de preferência: espelho oficial git.vodka.build,
    /// reserva git.gtahub.st e, por último, o GitHub (que passou a responder 451).
    /// </summary>
    private static readonly (string Api, string Source)[] RuntimeFeeds =
    {
        (PrimaryApi, "git.vodka.build"),
        (MirrorApi, "espelho gtahub"),
        (GitHubApi, "GitHub")
    };

    private const long MaxLauncherZipBytes = 300L * 1024 * 1024;
    private const long MaxLauncherUnpackedBytes = 512L * 1024 * 1024;
    private const long MaxRuntimeZipBytes = 400L * 1024 * 1024;
    private const long MaxRuntimeUnpackedBytes = 700L * 1024 * 1024;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private static readonly HttpClient Http = CreateHttp();

    private static HttpClient CreateHttp()
    {
        var c = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("BRLauncher/" + AppVersion);
        c.DefaultRequestHeaders.Accept.ParseAdd("application/json, text/plain, */*");
        return c;
    }

    // ------------------------------------------------------------------
    //  Versão e caminhos
    // ------------------------------------------------------------------

    /// <summary>Versão do BRLauncher (definida em Gta6Launcher.csproj: &lt;Version&gt;).</summary>
    public static string AppVersion =>
        typeof(UpdateService).Assembly.GetName().Version is { } v
            ? $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}"
            : "1.0.0";

    public static string InstallDir => AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    /// <summary>Pasta de trabalho das atualizações dentro de Dados\ (nunca é sobrescrita por pacotes).</summary>
    public static string UpdatesDir => Path.Combine(AppPaths.DataDir, "Updates");

    public static string LogPath => Path.Combine(UpdatesDir, "update.log");

    /// <summary>Manifesto local opcional (usado como alternativa quando o GitHub não responde).</summary>
    public static string LocalLauncherManifest => Path.Combine(InstallDir, "Atualizacoes", "manifest.json");

    /// <summary>Feed padrão do BRLauncher: última release do repositório oficial no GitHub.</summary>
    public static string DefaultLauncherFeed => LauncherApiLatest;

    /// <summary>URL/caminho do manifesto: variável BRLAUNCHER_UPDATE_FEED &gt; config &gt; release do GitHub (BRLauncher/BRLauncher).</summary>
    public static string ResolveLauncherFeed(LauncherConfig cfg)
    {
        var env = Environment.GetEnvironmentVariable("BRLAUNCHER_UPDATE_FEED");
        if (!string.IsNullOrWhiteSpace(env)) return ResolveFeedValue(env);
        if (!string.IsNullOrWhiteSpace(cfg.UpdateFeed)) return ResolveFeedValue(cfg.UpdateFeed);
        return DefaultLauncherFeed;
    }

    private static string ResolveFeedValue(string raw)
    {
        var text = raw.Trim().Trim('"');
        var looksLikeGitHub = text.StartsWith("github.com/", StringComparison.OrdinalIgnoreCase) ||
                              text.StartsWith("www.github.com/", StringComparison.OrdinalIgnoreCase);
        if (IsHttp(text) || looksLikeGitHub) return NormalizeGitHubRepoFeed(text);
        return NormalizeGitHubRepoFeed(AppPaths.ExpandPortableLocation(text));
    }

    /// <summary>
    /// Aceita o endereço do repositório no GitHub (https://github.com/DONO/REPO, com ou sem
    /// /releases, /releases/latest ou /releases/tag/vX.Y.Z) e devolve a API da release
    /// correspondente; mantém API, URLs de asset e caminhos locais.
    /// </summary>
    public static string NormalizeGitHubRepoFeed(string location)
    {
        var text = (location ?? "").Trim();
        if (text.Length == 0) return text;
        var candidate = text.Contains("://", StringComparison.Ordinal) ? text : "https://" + text;
        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri)) return text;
        if (!uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) &&
            !uri.Host.Equals("www.github.com", StringComparison.OrdinalIgnoreCase)) return text;
        var segs = uri.AbsolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segs.Length < 2) return text;
        var repo = segs[1].TrimEnd('.');
        if (repo.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) repo = repo[..^4];
        if (repo.Length == 0) return text;
        var isRepoRoot = segs.Length == 2;
        var isReleases = segs.Length == 3 && segs[2].Equals("releases", StringComparison.OrdinalIgnoreCase);
        var isLatest = segs.Length == 4 && segs[2].Equals("releases", StringComparison.OrdinalIgnoreCase) &&
                       segs[3].Equals("latest", StringComparison.OrdinalIgnoreCase);
        var isTag = segs.Length == 5 && segs[2].Equals("releases", StringComparison.OrdinalIgnoreCase) &&
                    segs[3].Equals("tag", StringComparison.OrdinalIgnoreCase) && segs[4].Length > 0;
        if (isRepoRoot || isReleases || isLatest)
            return $"https://api.github.com/repos/{segs[0]}/{repo}/releases/latest";
        if (isTag)
            return $"https://api.github.com/repos/{segs[0]}/{repo}/releases/tags/{Uri.UnescapeDataString(segs[4])}";
        return text;
    }

    public static void Log(string message)
    {
        try
        {
            Directory.CreateDirectory(UpdatesDir);
            File.AppendAllText(LogPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}", new UTF8Encoding(false));
        }
        catch { /* log é opcional */ }
    }

    // ------------------------------------------------------------------
    //  Manifesto do BRLauncher
    // ------------------------------------------------------------------

    private sealed class LauncherManifest
    {
        [JsonPropertyName("version")] public string? Version { get; set; }
        [JsonPropertyName("url")] public string? Url { get; set; }
        [JsonPropertyName("sha256")] public string? Sha256 { get; set; }
        [JsonPropertyName("size")] public long Size { get; set; }
        [JsonPropertyName("notes")] public string? Notes { get; set; }
        [JsonPropertyName("published")] public string? Published { get; set; }
    }

    private sealed record ReleaseAsset(string Name, string Url, string? Digest, long Size);

    private sealed record LauncherReleaseChoice(
        string Version, string AssetName, string DownloadUrl, string? ShaText, long Size, string Notes, bool IsZip,
        string? SumsUrl, string? SumsName);

    /// <summary>
    /// Lê uma resposta da API de releases (GitHub/Gitea): usa tag_name como versão, body como notas
    /// e escolhe o asset BRLauncher*.zip (preferido) ou BRLauncher*.exe (ex.: BRLauncher.exe avulso).
    /// </summary>
    private static LauncherReleaseChoice? ReadLauncherRelease(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) return null;
        if (!root.TryGetProperty("tag_name", out var tagEl) || tagEl.ValueKind != JsonValueKind.String) return null;
        if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;

        var version = tagEl.GetString() ?? "";
        var notes = root.TryGetProperty("body", out var body) && body.ValueKind == JsonValueKind.String
            ? body.GetString() ?? ""
            : "";
        ReleaseAsset? zip = null, exe = null, exeExact = null;
        string? sumsUrl = null, sumsName = null;

        foreach (var a in assets.EnumerateArray())
        {
            if (a.ValueKind != JsonValueKind.Object) continue;
            var name = a.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() ?? "" : "";
            var dl = a.TryGetProperty("browser_download_url", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null;
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(dl)) continue;
            long size = 0;
            if (a.TryGetProperty("size", out var s) && s.TryGetInt64(out var sz)) size = sz;
            var digest = a.TryGetProperty("digest", out var dg) && dg.ValueKind == JsonValueKind.String ? dg.GetString() : null;

            if (name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase) ||
                name.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase) ||
                name.EndsWith(".sha256.txt", StringComparison.OrdinalIgnoreCase))
            {
                sumsUrl ??= dl;
                sumsName ??= name;
            }
            else if (zip == null && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                     name.Contains("BRLauncher", StringComparison.OrdinalIgnoreCase) &&
                     !name.Contains("source", StringComparison.OrdinalIgnoreCase))
            {
                zip = new ReleaseAsset(name, dl, digest, Math.Max(0, size));
            }
            else if (name.Equals("BRLauncher.exe", StringComparison.OrdinalIgnoreCase))
            {
                exeExact ??= new ReleaseAsset(name, dl, digest, Math.Max(0, size));
            }
            else if (exe == null && name.StartsWith("BRLauncher", StringComparison.OrdinalIgnoreCase) &&
                     name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                exe = new ReleaseAsset(name, dl, digest, Math.Max(0, size));
            }
        }

        var chosen = zip ?? exeExact ?? exe;
        if (chosen == null) return null;
        return new LauncherReleaseChoice(
            version, chosen.Name, chosen.Url, chosen.Digest, chosen.Size, notes,
            chosen.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase), sumsUrl, sumsName);
    }

    public static async Task<(LauncherUpdateInfo? Info, string? Error, bool NotConfigured)> CheckLauncherAsync(LauncherConfig cfg, CancellationToken ct = default)
    {
        try
        {
            var feed = ResolveLauncherFeed(cfg);
            if (!IsHttp(feed) && !File.Exists(LocalPath(feed)))
                return (null, "manifesto de atualização não encontrado: " + feed, false);

            string json;
            try
            {
                json = await FetchTextAsync(feed, ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException &&
                                       feed.Equals(DefaultLauncherFeed, StringComparison.OrdinalIgnoreCase) &&
                                       File.Exists(LocalLauncherManifest))
            {
                // GitHub indisponível (offline/limite de taxa): usa o manifesto local como reserva.
                Log($"GitHub indisponível ({ex.Message}); usando manifesto local {LocalLauncherManifest}.");
                feed = LocalLauncherManifest;
                json = await FetchTextAsync(feed, ct).ConfigureAwait(false);
            }

            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return (null, "manifesto inválido.", false);

            string? versionText, url = null, shaText = null, notes;
            long size = 0;
            var isZip = true;

            if (root.TryGetProperty("tag_name", out _) && root.TryGetProperty("assets", out _))
            {
                // formato de release do GitHub/Gitea (api .../releases/latest): asset BRLauncher*.zip ou BRLauncher.exe
                var rel = ReadLauncherRelease(root);
                if (rel == null) return (null, "a release do GitHub não tem os assets BRLauncher.exe nem BRLauncher*.zip.", false);
                versionText = rel.Version;
                url = rel.DownloadUrl;
                shaText = rel.ShaText;
                size = rel.Size;
                notes = rel.Notes;
                isZip = rel.IsZip;
                if (NormalizeSha(shaText) == null && !string.IsNullOrWhiteSpace(rel.SumsUrl))
                {
                    var sums = await FetchTextAsync(rel.SumsUrl, ct).ConfigureAwait(false);
                    var assetName = Path.GetFileName(Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.LocalPath : url);
                    var sumsIsRaw = rel.SumsName!.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase) ||
                                    rel.SumsName.EndsWith(".sha256.txt", StringComparison.OrdinalIgnoreCase);
                    shaText = sumsIsRaw ? ParseFirstSha(sums) : ParseSums(sums, assetName);
                }
            }
            else
            {
                var m = JsonSerializer.Deserialize<LauncherManifest>(json, JsonOpts);
                if (m == null || string.IsNullOrWhiteSpace(m.Version) || string.IsNullOrWhiteSpace(m.Url) || string.IsNullOrWhiteSpace(m.Sha256))
                    return (null, "manifesto inválido (precisa de version, url e sha256).", false);
                versionText = m.Version;
                url = ResolveRelative(feed, m.Url.Trim());
                shaText = m.Sha256;
                size = m.Size;
                notes = m.Notes ?? "";
                isZip = !url.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
            }

            var sha = NormalizeSha(shaText);
            if (sha == null) return (null, "o manifesto/release não tem um SHA-256 válido para o pacote.", false);
            if (!TryParseVersion(versionText, out var latest)) return (null, "versão do manifesto/release inválida.", false);
            if (!TryParseVersion(AppVersion, out var current) || latest <= current) return (null, null, false);
            if (string.IsNullOrWhiteSpace(url)) return (null, "o manifesto/release não informou a URL do pacote.", false);
            if (!url.Contains("://", StringComparison.Ordinal)) url = ResolveRelative(feed, url);
            if (!IsHttp(url) && !File.Exists(LocalPath(url))) return (null, "pacote de atualização não encontrado: " + url, false);
            if (notes.Length > 1500) notes = notes[..1500] + "…";
            return (new LauncherUpdateInfo(AppVersion, versionText!.Trim().TrimStart('v', 'V'), url, sha, Math.Max(0, size), notes, feed, isZip), null, false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return (null, "não foi possível verificar (" + ex.Message + ").", false);
        }
    }

    /// <summary>
    /// Baixa, confere o SHA-256 e prepara o BRLauncher novo na pasta de trabalho. Aceita tanto o
    /// .zip (BRLauncher.exe na raiz) quanto o BRLauncher.exe avulso das releases do GitHub.
    /// Devolve a pasta de staging pronta para o aplicador.
    /// </summary>
    public static async Task<string> PrepareLauncherUpdateAsync(LauncherUpdateInfo info, IProgress<UpdateProgress>? progress = null, CancellationToken ct = default)
    {
        Directory.CreateDirectory(UpdatesDir);
        var staging = Path.Combine(UpdatesDir, $"staging-launcher-{info.Version}");
        if (info.IsZip)
        {
            var zip = Path.Combine(UpdatesDir, $"BRLauncher-{info.Version}-win-x64.zip");
            await DownloadVerifiedAsync(info.DownloadUrl, zip, info.Sha256, info.Size, MaxLauncherZipBytes, $"BRLauncher {info.Version}", progress, ct).ConfigureAwait(false);
            ExtractZipSafe(zip, staging, MaxLauncherUnpackedBytes, 500, "BRLauncher.exe");
        }
        else
        {
            var exe = Path.Combine(UpdatesDir, $"BRLauncher-{info.Version}-win-x64.exe");
            await DownloadVerifiedAsync(info.DownloadUrl, exe, info.Sha256, info.Size, MaxLauncherZipBytes, $"BRLauncher {info.Version} (executável)", progress, ct).ConfigureAwait(false);
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
            Directory.CreateDirectory(staging);
            File.Move(exe, Path.Combine(staging, "BRLauncher.exe"), overwrite: true);
        }
        progress?.Report(new UpdateProgress("ready", 100, $"BRLauncher {info.Version} baixado, conferido (SHA-256) e pronto para instalar."));
        return staging;
    }

    /// <summary>
    /// Inicia o aplicador (PowerShell oculto): espera o BRLauncher fechar, faz backup do exe atual,
    /// copia o pacote (exceto pastas de dados), reinicia o BRLauncher e registra tudo em Dados\Updates\update.log.
    /// Quem chama este método deve encerrar o BRLauncher em seguida.
    /// </summary>
    public static Process StartLauncherUpdate(string stagingDir, string newVersion)
    {
        Directory.CreateDirectory(UpdatesDir);
        var backupDir = Path.Combine(AppPaths.BackupsDir, $"Atualizacao-{AppVersion}-para-{newVersion}-{DateTime.Now:yyyyMMdd-HHmmss}");
        var script = Path.Combine(UpdatesDir, "apply-launcher-update.ps1");
        File.WriteAllText(script, ApplyScript, new UTF8Encoding(false));
        var log = LogPath;
        var psi = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = InstallDir
        };
        foreach (var a in new[]
                 {
                     "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script,
                     "-WaitPid", Environment.ProcessId.ToString(),
                     "-InstallDir", InstallDir,
                     "-StagingDir", Path.GetFullPath(stagingDir),
                     "-BackupDir", Path.GetFullPath(backupDir),
                     "-ExeName", "BRLauncher.exe",
                     "-LogFile", log
                 })
            psi.ArgumentList.Add(a);
        Log($"aplicador iniciado para BRLauncher {newVersion} (backup em {backupDir})");
        return Process.Start(psi) ?? throw new InvalidOperationException("Não foi possível iniciar o aplicador da atualização.");
    }

    // ------------------------------------------------------------------
    //  Runtime do BRLauncher (release do upstream, GPL-3.0-or-later)
    // ------------------------------------------------------------------

    public static async Task<RuntimeCheckResult> CheckRuntimeAsync(LauncherConfig cfg, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(cfg.RuntimeRoot) || GameRunner.LaunchExe(cfg) is not { } runtimeExe || !File.Exists(runtimeExe))
            return new RuntimeCheckResult(null, "runtime do BRLauncher não encontrado.", null);
        if (GameRunner.HasCustomOverlay(cfg.RuntimeRoot))
            return await CheckCustomRuntimeAsync(cfg, ct).ConfigureAwait(false);
        var currentText = SystemInfo.RuntimeVersion(cfg.RuntimeRoot);
        if (!TryParseVersion(currentText, out var current))
        {
            // instalações antigas não têm CHANGELOG.md nem versão no exe: trata como desconhecida e aplica a release oficial
            current = new Version(0, 0, 0, 0);
            currentText = null;
        }

        string? lastErr = null;
        foreach (var (api, source) in RuntimeFeeds)
        {
            try
            {
                var json = await FetchTextAsync(api, ct).ConfigureAwait(false);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                var tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() : null;
                if (!TryParseVersion(tag, out var latest)) { lastErr = "tag da release inválida"; continue; }
                if (latest <= current) return new RuntimeCheckResult(null, null, null);

                string? zipUrl = null, sumsUrl = null, digest = null, releaseUrl = null;
                long zipSize = 0;
                var notes = root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
                if (root.TryGetProperty("html_url", out var h)) releaseUrl = h.GetString();
                if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
                {
                    foreach (var a in assets.EnumerateArray())
                    {
                        var name = a.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                        var dl = a.TryGetProperty("browser_download_url", out var d) ? d.GetString() : null;
                        if (name.Equals("vodka-win64.zip", StringComparison.OrdinalIgnoreCase))
                        {
                            zipUrl = dl;
                            if (a.TryGetProperty("size", out var s) && s.TryGetInt64(out var size)) zipSize = size;
                            if (a.TryGetProperty("digest", out var dg)) digest = dg.GetString();
                        }
                        else if (name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
                        {
                            sumsUrl = dl;
                        }
                    }
                }
                if (string.IsNullOrWhiteSpace(zipUrl)) { lastErr = "a release não tem o pacote win64"; continue; }
                if (string.IsNullOrWhiteSpace(notes)) notes = "Sem notas de versão.";
                if (notes.Length > 1500) notes = notes[..1500] + "…";
                return new RuntimeCheckResult(new RuntimeUpdateInfo(
                    currentText ?? "desconhecida",
                    tag!.Trim().TrimStart('v', 'V'),
                    zipUrl,
                    sumsUrl,
                    NormalizeSha(digest),
                    Math.Max(0, zipSize),
                    notes,
                    releaseUrl ?? GitHubReleasePage,
                    source), null, null);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                lastErr = ex.Message;
            }
        }
        return new RuntimeCheckResult(null, "não foi possível consultar as releases do runtime (" + (lastErr ?? "erro desconhecido") + ").", null);
    }

    /// <summary>
    /// Runtime com overlay/marca próprios do BRLauncher não é substituído pelo pacote do upstream
    /// (isso apagaria o logotipo e as cores do BRLauncher no F9/F10). Mesmo assim consulta a
    /// release mais recente só para informar o usuário; nunca baixa nem instala nada.
    /// </summary>
    private static async Task<RuntimeCheckResult> CheckCustomRuntimeAsync(LauncherConfig cfg, CancellationToken ct)
    {
        var installed = SystemInfo.RuntimeVersion(cfg.RuntimeRoot) ?? "?";
        var (latest, releaseUrl, err) = await FetchLatestRuntimeTagAsync(ct).ConfigureAwait(false);
        if (latest == null)
            return new RuntimeCheckResult(null, null,
                $"runtime BRLauncher {installed} com overlay próprio (substituição automática desativada para preservar a marca). Não foi possível consultar o upstream ({err}).");
        var newer = TryParseVersion(installed, out var cur) && TryParseVersion(latest, out var up) && up > cur;
        var link = string.IsNullOrWhiteSpace(releaseUrl) ? "" : $" — {releaseUrl}";
        return new RuntimeCheckResult(null, null, newer
            ? $"runtime BRLauncher {installed} com overlay próprio (não é substituído pelo upstream para preservar a marca/overlay). Upstream v{latest} disponível{link}."
            : $"runtime BRLauncher {installed} com overlay próprio; upstream v{latest} em dia (substituição automática desativada para preservar a marca/overlay).");
    }

    private static async Task<(string? Version, string? ReleaseUrl, string? Error)> FetchLatestRuntimeTagAsync(CancellationToken ct)
    {
        string? lastErr = null;
        foreach (var (api, _) in RuntimeFeeds)
        {
            try
            {
                var json = await FetchTextAsync(api, ct).ConfigureAwait(false);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                var tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() : null;
                if (!TryParseVersion(tag, out _)) { lastErr = "tag da release inválida"; continue; }
                var url = root.TryGetProperty("html_url", out var h) ? h.GetString() : null;
                return (tag!.Trim().TrimStart('v', 'V'), url ?? "", null);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                lastErr = ex.Message;
            }
        }
        return (null, null, lastErr ?? "erro desconhecido");
    }

    /// <summary>
    /// Baixa o pacote win64 do upstream, confere o SHA-256 (SHA256SUMS.txt da release; digest da API
    /// como conferência cruzada/alternativa), extrai com segurança, aplica na pasta Runtime\BRLauncher
    /// com backup do que for sobrescrito. Só roda com o jogo fechado; preserva mods, DLLs e configs.
    /// </summary>
    public static async Task<string> UpdateRuntimeAsync(LauncherConfig cfg, RuntimeUpdateInfo info, IProgress<UpdateProgress>? progress = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(cfg.RuntimeRoot) || !Directory.Exists(cfg.RuntimeRoot))
            throw new InvalidOperationException("Pasta do runtime não configurada.");
        if (GameRunner.LaunchExe(cfg) is not { } runtimeExe || !File.Exists(runtimeExe))
            throw new InvalidOperationException($"{GameRunner.RuntimeExeName} não encontrado na pasta do runtime.");
        if (GameRunner.HasCustomOverlay(cfg.RuntimeRoot))
            throw new InvalidOperationException("O runtime do BRLauncher tem overlay e identidade próprios e não é substituído pela release do upstream.");
        if (GameRunner.IsRunning)
            throw new InvalidOperationException("Feche o jogo antes de atualizar o runtime.");

        // 1) Hash do pacote oficial: SHA256SUMS.txt da mesma release; digest da API confere em cruz.
        string? expected = null;
        if (!string.IsNullOrWhiteSpace(info.SumsUrl))
        {
            var sums = await FetchTextAsync(info.SumsUrl, ct).ConfigureAwait(false);
            expected = ParseSums(sums, "vodka-win64.zip");
            if (expected == null) throw new InvalidOperationException("SHA256SUMS.txt da release não tem o hash do pacote win64.");
        }
        if (!string.IsNullOrWhiteSpace(info.AssetSha256))
        {
            if (expected != null && !expected.Equals(info.AssetSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("SHA256SUMS.txt e o digest da release não conferem. Atualização abortada.");
            expected ??= info.AssetSha256;
        }
        if (expected == null)
            throw new InvalidOperationException("A release não trouxe SHA-256 para conferir o pacote do runtime. Atualização abortada.");

        // 2) Download + verificação. O arquivo local tem nome neutro (o nome oficial só aparece no hash).
        var work = Path.Combine(UpdatesDir, $"runtime-{info.Version}");
        Directory.CreateDirectory(work);
        var zip = Path.Combine(work, "runtime-win64.zip");
        await DownloadVerifiedAsync(info.DownloadUrl, zip, expected, info.Size, MaxRuntimeZipBytes, $"runtime BRLauncher {info.Version}", progress, ct).ConfigureAwait(false);

        // 3) Extração segura + validação do conteúdo + adaptação para o layout do BRLauncher.
        var staging = Path.Combine(work, "staging");
        ExtractZipSafe(zip, staging, MaxRuntimeUnpackedBytes, 5000, "vodka.exe");
        PrepareRuntimeStaging(staging);

        // 4) Aplicação com backup e rollback.
        progress?.Report(new UpdateProgress("apply", 0, $"Aplicando runtime BRLauncher {info.Version}…"));
        ApplyRuntimeStaged(cfg, staging, info, progress, ct);

        // 5) Confere a versão lida do runtime (marcador BRLauncher-runtime.version / CHANGELOG).
        var now = SystemInfo.RuntimeVersion(cfg.RuntimeRoot);
        if (!TryParseVersion(now, out var nv) || nv < ParseVersionOrZero(info.Version))
            Log($"aviso: runtime aplicado mas a versão lida continua '{now ?? "?"}'.");
        else
            Log($"runtime BRLauncher atualizado: {info.Version} (lido: {now}).");
        try { Directory.Delete(staging, recursive: true); } catch { /* staging é temporário */ }
        progress?.Report(new UpdateProgress("done", 100, $"Runtime BRLauncher atualizado para {now ?? info.Version}."));
        return staging;
    }

    /// <summary>
    /// Converte o conteúdo extraído do pacote oficial para o layout do BRLauncher: o executável
    /// vira BRLauncherGame.exe (único exe do runtime) e launcher/documentação antigos não seguem
    /// para a pasta publicada. O pacote oficial continua sendo conferido pelo SHA-256 original.
    /// </summary>
    private static void PrepareRuntimeStaging(string staging)
    {
        var legacyExe = Path.Combine(staging, "vodka.exe");
        if (!File.Exists(legacyExe))
            throw new InvalidOperationException("Pacote inválido: executável do runtime não encontrado na raiz.");

        var targetExe = Path.Combine(staging, GameRunner.RuntimeExeName);
        if (File.Exists(targetExe)) File.Delete(targetExe);
        File.Move(legacyExe, targetExe);

        foreach (var rel in new[] { "vodka-launcher.exe", "README.md", "CHANGELOG.md" })
        {
            var path = Path.Combine(staging, rel);
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }
        foreach (var rel in new[] { "linux", "scripts" })
        {
            var path = Path.Combine(staging, rel);
            try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); } catch { }
        }
    }

    private static void ApplyRuntimeStaged(LauncherConfig cfg, string staging, RuntimeUpdateInfo info, IProgress<UpdateProgress>? progress, CancellationToken ct)
    {
        var root = cfg.RuntimeRoot;
        var rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var stageFull = Path.GetFullPath(staging).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var current = SystemInfo.RuntimeVersion(root) ?? "0";
        var backupDir = Path.Combine(AppPaths.BackupsDir, $"Runtime-{current}-para-{info.Version}-{DateTime.Now:yyyyMMdd-HHmmss}");
        // arquivos que o BRLauncher nunca sobrescreve no runtime (mod de volante oficial)
        var protectedRel = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            @"mods\WheelBridge.asi",
            @"mods\WheelBridge.ini",
            "WheelBridge.ini",
            "WheelBridge.asi"
        };
        var files = Directory.GetFiles(stageFull, "*", SearchOption.AllDirectories);
        var done = new List<(string Dst, string? Bk)>();
        var copied = 0;
        try
        {
            Directory.CreateDirectory(backupDir);
            foreach (var src in files)
            {
                ct.ThrowIfCancellationRequested();
                var rel = Path.GetRelativePath(stageFull, src);
                if (protectedRel.Contains(rel)) { Log("runtime: protegido, ignorado: " + rel); continue; }
                if (rel.StartsWith("..", StringComparison.Ordinal) || rel.Contains(':')) continue;
                var dst = Path.GetFullPath(Path.Combine(root, rel));
                if (!dst.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)) continue;
                string? bk = null;
                if (File.Exists(dst))
                {
                    bk = Path.Combine(backupDir, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(bk)!);
                    File.Copy(dst, bk, overwrite: true);
                }
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                }
                File.Copy(src, dst, overwrite: true);
                done.Add((dst, bk));
                copied++;
                if (copied % 8 == 0 || copied == files.Length)
                    progress?.Report(new UpdateProgress("apply", (int)(copied * 100.0 / Math.Max(1, files.Length)), $"Aplicando runtime BRLauncher {info.Version}: {copied}/{files.Length} arquivos…"));
            }
        }
        catch
        {
            // desfaz o que já foi copiado
            foreach (var (dst, bk) in done)
            {
                try
                {
                    if (bk != null) File.Copy(bk, dst, overwrite: true);
                    else if (File.Exists(dst)) File.Delete(dst);
                }
                catch { }
            }
            throw;
        }
        try
        {
            File.WriteAllText(Path.Combine(root, "BRLauncher-runtime.version"), info.Version, new UTF8Encoding(false));
        }
        catch { /* marcador é opcional */ }
        Log($"runtime BRLauncher {current} -> {info.Version}: {copied} arquivos aplicados; backup em {backupDir}");
        progress?.Report(new UpdateProgress("apply", 100, $"Runtime BRLauncher {info.Version} aplicado."));
    }

    // ------------------------------------------------------------------
    //  Download / hash / extração segura
    // ------------------------------------------------------------------

    private static async Task DownloadVerifiedAsync(string url, string destPath, string expectedSha, long expectedSize, long maxBytes, string label, IProgress<UpdateProgress>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
        if (File.Exists(destPath))
        {
            var existing = await ComputeSha256Async(destPath, ct).ConfigureAwait(false);
            if (existing.Equals(expectedSha, StringComparison.OrdinalIgnoreCase) && (expectedSize <= 0 || new FileInfo(destPath).Length == expectedSize))
            {
                progress?.Report(new UpdateProgress("verify", 100, $"{label}: pacote já baixado e conferido (SHA-256 OK)."));
                return;
            }
            try { File.Delete(destPath); } catch { }
        }

        var part = destPath + ".part";
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromMinutes(20));
            var tct = timeout.Token;

            HttpResponseMessage? resp = null;
            Stream input;
            long reported;
            if (IsHttp(url))
            {
                resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, tct).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode)
                    throw new HttpRequestException($"HTTP {(int)resp.StatusCode} ao baixar {url}");
                reported = resp.Content.Headers.ContentLength ?? 0;
                input = await resp.Content.ReadAsStreamAsync(tct).ConfigureAwait(false);
            }
            else
            {
                var path = LocalPath(url);
                if (!File.Exists(path)) throw new FileNotFoundException("Pacote de atualização não encontrado: " + path, path);
                reported = new FileInfo(path).Length;
                input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true);
            }

            long total = 0;
            try
            {
                using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                await using (input.ConfigureAwait(false))
                await using (var output = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true))
                {
                    var buffer = new byte[1 << 16];
                    int read;
                    while ((read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), tct).ConfigureAwait(false)) > 0)
                    {
                        total += read;
                        if (total > maxBytes) throw new InvalidOperationException($"{label}: pacote maior que o limite permitido ({maxBytes / 1048576} MB).");
                        sha.AppendData(buffer, 0, read);
                        await output.WriteAsync(buffer.AsMemory(0, read), tct).ConfigureAwait(false);
                        if (reported > 0)
                        {
                            var pct = (int)Math.Min(100, total * 100 / reported);
                            progress?.Report(new UpdateProgress("download", pct, $"{label}: {total / 1048576.0:0.0} MB de {reported / 1048576.0:0.0} MB ({pct}%)"));
                        }
                    }
                }
                var hash = Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
                if (!hash.Equals(expectedSha, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"{label}: SHA-256 do download não confere (obtido {hash[..12]}…, esperado {expectedSha[..12]}…). O arquivo foi descartado.");
                if (expectedSize > 0 && total != expectedSize)
                    throw new InvalidOperationException($"{label}: tamanho do download diferente do informado ({total} ≠ {expectedSize} bytes).");
            }
            finally
            {
                resp?.Dispose();
            }
            File.Move(part, destPath, overwrite: true);
            progress?.Report(new UpdateProgress("verify", 100, $"{label}: download concluído e conferido (SHA-256 OK)."));
        }
        catch
        {
            try { if (File.Exists(part)) File.Delete(part); } catch { }
            throw;
        }
    }

    private static async Task<string> ComputeSha256Async(string path, CancellationToken ct)
    {
        await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true);
        var hash = await SHA256.HashDataAsync(fs, ct).ConfigureAwait(false);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    /// <summary>Extrai um zip para uma pasta nova rejeitando caminhos absolutos, com "..", unidades ou fora do destino.</summary>
    private static string ExtractZipSafe(string zipPath, string destDir, long maxUnpackedBytes, int maxEntries, string requiredRootFile)
    {
        var destFull = Path.GetFullPath(destDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (Directory.Exists(destDir)) Directory.Delete(destDir, recursive: true);
        Directory.CreateDirectory(destDir);
        int entries = 0;
        long total = 0;
        using (var zip = ZipFile.OpenRead(zipPath))
        {
            foreach (var entry in zip.Entries)
            {
                if (string.IsNullOrEmpty(entry.Name)) continue; // pasta
                if (++entries > maxEntries) throw new InvalidOperationException("Pacote com arquivos demais.");
                var rel = entry.FullName.Replace('\\', '/');
                if (!IsSafeZipEntryName(rel))
                    throw new InvalidOperationException("Pacote com caminho inválido: " + entry.FullName);
                var full = Path.GetFullPath(Path.Combine(destDir, rel.Replace('/', Path.DirectorySeparatorChar)));
                if (!full.StartsWith(destFull, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Pacote com arquivo fora da pasta de destino: " + entry.FullName);
                total += entry.Length;
                if (total > maxUnpackedBytes) throw new InvalidOperationException("Pacote grande demais depois de descompactado.");
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                entry.ExtractToFile(full, overwrite: true);
            }
        }
        if (!File.Exists(Path.Combine(destDir, requiredRootFile)))
            throw new InvalidOperationException($"Pacote inválido: {requiredRootFile} não encontrado na raiz.");
        return destDir;
    }

    // ------------------------------------------------------------------
    //  Utilidades (manifesto, releases, versões)
    // ------------------------------------------------------------------

    private static bool IsHttp(string location) =>
        Uri.TryCreate(location, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps);

    private static string LocalPath(string location)
    {
        if (location.StartsWith("file://", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(location, UriKind.Absolute, out var u))
            return u.LocalPath;
        return location;
    }

    private static async Task<string> FetchTextAsync(string location, CancellationToken ct)
    {
        if (IsHttp(location))
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(30));
            using var req = new HttpRequestMessage(HttpMethod.Get, location);
            if (location.Contains("api.github.com", StringComparison.OrdinalIgnoreCase))
                req.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var resp = await Http.SendAsync(req, cts.Token).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();
            return await resp.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
        }
        var path = LocalPath(location);
        if (!File.Exists(path)) throw new FileNotFoundException("Arquivo não encontrado: " + path, path);
        return await File.ReadAllTextAsync(path, Encoding.UTF8, ct).ConfigureAwait(false);
    }

    private static string ResolveRelative(string baseLocation, string relative)
    {
        if (IsHttp(relative) || Path.IsPathRooted(relative)) return relative;
        if (IsHttp(baseLocation))
            return new Uri(new Uri(baseLocation), relative).ToString();
        var basePath = LocalPath(baseLocation);
        var dir = Path.GetDirectoryName(basePath) ?? InstallDir;
        return Path.GetFullPath(Path.Combine(dir, relative.Replace('/', Path.DirectorySeparatorChar)));
    }

    private static string? NormalizeSha(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var t = s.Trim();
        if (t.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) t = t[7..];
        if (t.Length != 64 || !t.All(Uri.IsHexDigit)) return null;
        return t.ToLowerInvariant();
    }

    /// <summary>Lê linhas "&lt;sha256&gt;  &lt;arquivo&gt;" (ou "&lt;sha256&gt; *&lt;arquivo&gt;") e devolve o hash do arquivo pedido.</summary>
    private static string? ParseSums(string text, string fileName)
    {
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            var parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) continue;
            var hash = parts[0].Trim();
            var name = parts[^1].TrimStart('*');
            if (hash.Length == 64 && hash.All(Uri.IsHexDigit) && name.Equals(fileName, StringComparison.OrdinalIgnoreCase))
                return hash.ToLowerInvariant();
        }
        return null;
    }

    /// <summary>Lê um arquivo .sha256 (um ou mais hashes no início das linhas) e devolve o primeiro hash válido.</summary>
    private static string? ParseFirstSha(string text)
    {
        foreach (var raw in text.Split('\n'))
        {
            var first = raw.Trim().Split(new[] { ' ', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            var hash = NormalizeSha(first);
            if (hash != null) return hash;
        }
        return null;
    }

    public static bool TryParseVersion(string? text, out Version version)
    {
        version = new Version(0, 0, 0, 0);
        if (string.IsNullOrWhiteSpace(text)) return false;
        var t = text.Trim().TrimStart('v', 'V');
        var cut = t.IndexOfAny(new[] { '-', '+', ' ' });
        if (cut > 0) t = t[..cut];
        if (!Version.TryParse(t, out var v)) return false;
        version = new Version(Math.Max(0, v.Major), Math.Max(0, v.Minor), Math.Max(0, v.Build), Math.Max(0, v.Revision));
        return true;
    }

    private static Version ParseVersionOrZero(string? text) => TryParseVersion(text, out var v) ? v : new Version(0, 0, 0, 0);

    private static bool IsSafeZipEntryName(string rel)
    {
        if (string.IsNullOrWhiteSpace(rel)) return false;
        var norm = rel.Replace('\\', '/');
        if (norm.StartsWith('/') || norm.Contains(':') || norm.Contains('\0')) return false;
        return !norm.Split('/').Any(seg => seg == "..");
    }

    /// <summary>Conferências offline da lógica de atualização (usadas pelo --selftest).</summary>
    public static (bool Ok, string Detail) SelfTest()
    {
        var problems = new List<string>();
        var h = new string('a', 64);
        if (!TryParseVersion("v0.7.7", out var v1) || v1 != new Version(0, 7, 7, 0)) problems.Add("versão v0.7.7");
        if (!TryParseVersion(AppVersion, out _)) problems.Add("AppVersion");
        if (!TryParseVersion("1.2.0", out var a) || !TryParseVersion("v1.2.1", out var b) || b <= a) problems.Add("comparação de versões");
        if (ParseSums("zzz  outro.zip\n" + h + "  runtime-win64.zip\n", "runtime-win64.zip") != h) problems.Add("SHA256SUMS");
        if (NormalizeSha("sha256:" + h) != h || NormalizeSha("abc") != null) problems.Add("normalizar sha256");
        if (!RuntimeFeeds.Any(f => f.Api.Contains("git.vodka.build", StringComparison.Ordinal)) ||
            !RuntimeFeeds.Any(f => f.Api.Contains("git.gtahub.st", StringComparison.Ordinal)))
            problems.Add("fontes de release do runtime");
        if (!IsSafeZipEntryName("BRLauncher.exe") || !IsSafeZipEntryName("pasta/arquivo.txt")) problems.Add("zip válido");
        if (IsSafeZipEntryName("../fora.exe") || IsSafeZipEntryName("/abs.exe") || IsSafeZipEntryName("C:/x.exe") || IsSafeZipEntryName("a/../../b")) problems.Add("zip inválido aceito");

        // Feed padrão do BRLauncher: repositório oficial no GitHub → API de releases/latest
        if (DefaultLauncherFeed != LauncherApiLatest || LauncherRepo != "BRLauncher/BRLauncher" ||
            NormalizeGitHubRepoFeed(LauncherRepoUrl) != LauncherApiLatest ||
            NormalizeGitHubRepoFeed(LauncherRepoUrl + "/releases") != LauncherApiLatest ||
            NormalizeGitHubRepoFeed(LauncherRepoUrl + "/releases/latest") != LauncherApiLatest ||
            NormalizeGitHubRepoFeed(LauncherApiLatest) != LauncherApiLatest)
            problems.Add("feed padrão do GitHub");

        // Release com BRLauncher.exe avulso (formato publicado no GitHub) ou BRLauncher*.zip
        const string exeRelease = """
            {"tag_name":"v9.9.9","body":"notas","assets":[
              {"name":"BRLauncher.exe","size":123,"digest":"sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","browser_download_url":"https://github.com/BRLauncher/BRLauncher/releases/download/v9.9.9/BRLauncher.exe"}
            ]}
            """;
        using (var doc = JsonDocument.Parse(exeRelease))
        {
            var rel = ReadLauncherRelease(doc.RootElement);
            if (rel == null || rel.IsZip || rel.Version != "v9.9.9" || rel.AssetName != "BRLauncher.exe" ||
                NormalizeSha(rel.ShaText) != h || rel.Size != 123)
                problems.Add("release com BRLauncher.exe avulso");
        }
        const string zipRelease = """
            {"tag_name":"v9.9.9","assets":[
              {"name":"BRLauncher-9.9.9-win-x64.zip","size":456,"browser_download_url":"https://example.invalid/BRLauncher-9.9.9-win-x64.zip"},
              {"name":"SHA256SUMS.txt","size":64,"browser_download_url":"https://example.invalid/SHA256SUMS.txt"}
            ]}
            """;
        using (var doc = JsonDocument.Parse(zipRelease))
        {
            var rel = ReadLauncherRelease(doc.RootElement);
            if (rel == null || !rel.IsZip || rel.SumsName != "SHA256SUMS.txt" || rel.Size != 456)
                problems.Add("release com pacote zip");
        }
        if (ParseFirstSha("\n" + h + "  BRLauncher.exe\n") != h || ParseFirstSha("nada") != null)
            problems.Add("arquivo .sha256");

        return problems.Count == 0
            ? (true, $"BRLauncher {AppVersion}; GitHub {LauncherRepo} (release com BRLauncher.exe ou .zip), manifesto, SHA-256 e zip validados offline")
            : (false, "falhou: " + string.Join(", ", problems));
    }

    // ------------------------------------------------------------------
    //  Script aplicador do BRLauncher (roda oculto depois que o launcher fecha)
    // ------------------------------------------------------------------

    private const string ApplyScript = """
        param(
          [Parameter(Mandatory=$true)][int]$WaitPid,
          [Parameter(Mandatory=$true)][string]$InstallDir,
          [Parameter(Mandatory=$true)][string]$StagingDir,
          [Parameter(Mandatory=$true)][string]$BackupDir,
          [string]$ExeName = 'BRLauncher.exe',
          [string]$LogFile,
          [string]$Protected = 'Dados,Perfis,Backups,Runtime,Atualizacoes,Volante'
        )
        $ErrorActionPreference = 'Stop'
        function Write-Log([string]$m) {
          if (-not $LogFile) { return }
          try { Add-Content -LiteralPath $LogFile -Value ((Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + ' [apply] ' + $m) -Encoding UTF8 } catch { }
        }
        Write-Log "inicio: pid=$WaitPid install=$InstallDir staging=$StagingDir"
        try {
          $p = Get-Process -Id $WaitPid -ErrorAction SilentlyContinue
          if ($p) { if (-not $p.WaitForExit(60000)) { Write-Log 'timeout esperando o BRLauncher fechar'; exit 2 } }
        } catch { }
        Start-Sleep -Milliseconds 500
        $protectedNames = @($Protected.Split(',') | ForEach-Object { $_.Trim().ToLowerInvariant() } | Where-Object { $_ })
        $installFull = [IO.Path]::GetFullPath($InstallDir)
        $installPrefix = $installFull.TrimEnd([char]'\') + '\'
        $stageFull = [IO.Path]::GetFullPath($StagingDir)
        $backupFull = [IO.Path]::GetFullPath($BackupDir)
        $stagePrefix = $stageFull.TrimEnd([char]'\') + '\'
        $backedUp = New-Object System.Collections.Generic.List[string]
        $installed = New-Object System.Collections.Generic.List[string]
        try {
          New-Item -ItemType Directory -Force -Path $backupFull | Out-Null
          foreach ($f in (Get-ChildItem -LiteralPath $stageFull -Recurse -File)) {
            if (-not $f.FullName.StartsWith($stagePrefix, [StringComparison]::OrdinalIgnoreCase)) { continue }
            $rel = $f.FullName.Substring($stagePrefix.Length)
            $top = ($rel -split '[\\/]')[0].ToLowerInvariant()
            if ($protectedNames -contains $top) { Write-Log "protegido, ignorado: $rel"; continue }
            $dst = [IO.Path]::GetFullPath((Join-Path $installFull $rel))
            if (-not $dst.StartsWith($installPrefix, [StringComparison]::OrdinalIgnoreCase)) { throw "caminho fora da pasta: $rel" }
            $parent = Split-Path -Parent $dst
            if ($parent -and -not (Test-Path -LiteralPath $parent)) { New-Item -ItemType Directory -Force -Path $parent | Out-Null }
            if (Test-Path -LiteralPath $dst) {
              $bk = [IO.Path]::GetFullPath((Join-Path $backupFull $rel))
              $bkParent = Split-Path -Parent $bk
              if ($bkParent -and -not (Test-Path -LiteralPath $bkParent)) { New-Item -ItemType Directory -Force -Path $bkParent | Out-Null }
              Copy-Item -LiteralPath $dst -Destination $bk -Force
              $backedUp.Add($rel)
            }
            $copied = $false
            for ($try = 0; $try -lt 20 -and -not $copied; $try++) {
              try { Copy-Item -LiteralPath $f.FullName -Destination $dst -Force -ErrorAction Stop; $copied = $true }
              catch { Start-Sleep -Milliseconds 300 }
            }
            if (-not $copied) { throw "nao consegui gravar $rel" }
            $installed.Add($rel)
          }
          Write-Log ("instalados: " + ($installed -join ', '))
          Write-Log 'concluido com sucesso'
          try { Remove-Item -LiteralPath $stageFull -Recurse -Force -ErrorAction SilentlyContinue } catch { }
        } catch {
          Write-Log ("ERRO: " + $_.Exception.Message + " - restaurando backup")
          foreach ($rel in $backedUp) {
            try { Copy-Item -LiteralPath (Join-Path $backupFull $rel) -Destination (Join-Path $installFull $rel) -Force } catch { Write-Log ("falha ao restaurar " + $rel) }
          }
          exit 1
        }
        Start-Sleep -Milliseconds 400
        try {
          Start-Process -FilePath (Join-Path $installFull $ExeName) -WorkingDirectory $installFull | Out-Null
          Write-Log 'BRLauncher reaberto'
        } catch { Write-Log ('falha ao reabrir: ' + $_.Exception.Message) }
        exit 0
        """;
}
