using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Gta6Launcher.Services;

public static partial class GitHubModInstallService
{
    private static async Task<ReleaseInfo> ResolveReleaseAsync(ParsedLink link, CancellationToken ct)
    {
        try
        {
            string api;
            if (string.IsNullOrWhiteSpace(link.Tag) || link.Tag.Equals("latest", StringComparison.OrdinalIgnoreCase))
                api = $"https://api.github.com/repos/{link.Owner}/{link.Repo}/releases/latest";
            else
                api = $"https://api.github.com/repos/{link.Owner}/{link.Repo}/releases/tags/{Uri.EscapeDataString(link.Tag)}";

            using var req = new HttpRequestMessage(HttpMethod.Get, api);
            using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                if ((int)resp.StatusCode == 404)
                    return new ReleaseInfo(false, "", "", new(), "Release não encontrada no GitHub. Verifique o link/repositório.");
                return new ReleaseInfo(false, "", "", new(), $"GitHub retornou HTTP {(int)resp.StatusCode} ao consultar a release.");
            }
            await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
            var root = doc.RootElement;
            var tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
            var html = root.TryGetProperty("html_url", out var h) ? h.GetString() ?? "" : "";
            var assets = new List<ReleaseAsset>();
            if (root.TryGetProperty("assets", out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                foreach (var a in arr.EnumerateArray())
                {
                    var name = a.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                    var dl = a.TryGetProperty("browser_download_url", out var d) ? d.GetString() ?? "" : "";
                    var size = a.TryGetProperty("size", out var s) && s.TryGetInt64(out var sv) ? sv : 0;
                    var browser = a.TryGetProperty("html_url", out var bu) ? bu.GetString() ?? "" : "";
                    string? digestSha = null;
                    if (a.TryGetProperty("digest", out var dg) && dg.ValueKind == JsonValueKind.String)
                        digestSha = NormalizeSha(dg.GetString());
                    if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(dl))
                        assets.Add(new ReleaseAsset(name, dl, size, digestSha, browser));
                }
            }
            if (assets.Count == 0)
                return new ReleaseInfo(false, tag, html, assets, "A release existe, mas não tem assets para download.");
            return new ReleaseInfo(true, tag, html, assets, "");
        }
        catch (TaskCanceledException) { throw; }
        catch (Exception ex)
        {
            return new ReleaseInfo(false, "", "", new(), "Falha ao consultar o GitHub: " + ex.Message);
        }
    }

    private static ReleaseAsset? PickAsset(List<ReleaseAsset> assets)
    {
        // Prefer explicit .asi/.dll/.zip mod assets; avoid source code archives.
        bool IsSource(string n) => n.EndsWith("source code.zip", StringComparison.OrdinalIgnoreCase) || n.EndsWith("source code.tar.gz", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase);
        var candidates = assets.Where(a => !IsSource(a.Name)).ToList();
        string[] preferredExts = [".zip", ".asi", ".dll"];
        foreach (var ext in preferredExts)
        {
            var match = candidates.Where(a => a.Name.EndsWith(ext, StringComparison.OrdinalIgnoreCase)).ToList();
            if (match.Count == 1) return match[0];
            if (match.Count > 1)
            {
                // prefer one that looks like a mod/package (not symbols/debug/src)
                var best = match.FirstOrDefault(a => !ContainsAny(a.Name, "symbol", "debug", "pdb", "src", "source"));
                return best ?? match[0];
            }
        }
        return candidates.FirstOrDefault(a => AllowedRootExts.Contains(Path.GetExtension(a.Name)) || a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));
    }

    private static bool ContainsAny(string text, params string[] parts)
    {
        foreach (var p in parts) if (text.Contains(p, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static async Task<(string? sha, string source)> ResolveExpectedShaAsync(ReleaseAsset asset, List<ReleaseAsset> assets, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(asset.DigestSha256))
            return (asset.DigestSha256, "digest da release GitHub");

        // Look for sidecar checksum files.
        var checksumAssets = assets.Where(a =>
            a.Name.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase) ||
            a.Name.EndsWith(".sha256.txt", StringComparison.OrdinalIgnoreCase) ||
            a.Name.Equals("SHA256SUMS", StringComparison.OrdinalIgnoreCase) ||
            a.Name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase) ||
            a.Name.Equals("checksums.txt", StringComparison.OrdinalIgnoreCase) ||
            a.Name.Contains("sha256", StringComparison.OrdinalIgnoreCase)).ToList();

        // Prefer exact sidecar first.
        var ordered = checksumAssets.OrderByDescending(a => a.Name.Equals(asset.Name + ".sha256", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(a => a.Name.StartsWith(asset.Name, StringComparison.OrdinalIgnoreCase));

        foreach (var c in ordered)
        {
            try
            {
                if (c.Size > 256 * 1024) continue;
                using var req = new HttpRequestMessage(HttpMethod.Get, c.DownloadUrl);
                using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode) continue;
                var text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                var sha = ParseChecksumFile(text, asset.Name);
                if (sha != null) return (sha, c.Name);
            }
            catch { }
        }
        return (null, "");
    }

    private static string? ParseChecksumFile(string text, string assetName)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var lines = text.Replace("\r\n", "\n").Split('\n');
        // Formats: "<sha>  filename" or "<sha> *filename" or just "<sha>"
        string? lone = null;
        int loneCount = 0;
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            // remove common prefixes
            if (line.StartsWith("SHA256", StringComparison.OrdinalIgnoreCase))
            {
                var idx = line.IndexOf('=');
                if (idx >= 0) line = line[(idx + 1)..].Trim();
            }
            var parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) continue;
            var sha = NormalizeSha(parts[0]);
            if (sha == null) continue;
            if (parts.Length == 1)
            {
                lone = sha; loneCount++; continue;
            }
            var name = parts[^1].Trim().TrimStart('*');
            name = Path.GetFileName(name.Replace('\\', '/'));
            if (name.Equals(assetName, StringComparison.OrdinalIgnoreCase)) return sha;
        }
        return loneCount == 1 ? lone : null;
    }

    private static string? NormalizeSha(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var v = s.Trim();
        if (v.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) v = v[7..].Trim();
        if (v.Length != 64) return null;
        for (int i = 0; i < v.Length; i++) if (!Uri.IsHexDigit(v[i])) return null;
        return v.ToLowerInvariant();
    }
}
