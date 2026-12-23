namespace Gta6Launcher.Services;

public static partial class GitHubModInstallService
{
    private sealed record ParsedLink(bool Ok, string Owner, string Repo, string Tag, string AssetName, string Error);
    private sealed record ReleaseAsset(string Name, string DownloadUrl, long Size, string? DigestSha256, string BrowserUrl);
    private sealed record ReleaseInfo(bool Ok, string Tag, string HtmlUrl, List<ReleaseAsset> Assets, string Error);
    private sealed record PlannedFile(string Source, string Destination);
    private sealed record InstallPlan(bool Ok, string Error, List<PlannedFile> Files, string TempDir);

    private static ParsedLink ParseGitHubLink(string? link)
    {
        if (string.IsNullOrWhiteSpace(link))
            return new ParsedLink(false, "", "", "", "", "Informe o link do GitHub do mod.");
        if (!Uri.TryCreate(link.Trim(), UriKind.Absolute, out var uri))
            return new ParsedLink(false, "", "", "", "", "Link inválido.");
        if (!uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) || !uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase))
            return new ParsedLink(false, "", "", "", "", "Só links do GitHub (https://github.com/...) são aceitos.");

        var seg = uri.AbsolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (seg.Length < 2)
            return new ParsedLink(false, "", "", "", "", "Link do GitHub incompleto. Use https://github.com/DONO/REPO ou o link de uma release.");

        var owner = seg[0];
        var repo = seg[1].EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? seg[1][..^4] : seg[1];
        if (!IsSafeNamePart(owner) || !IsSafeNamePart(repo))
            return new ParsedLink(false, "", "", "", "", "Link do GitHub inválido.");

        string tag = "", asset = "";
        if (seg.Length >= 5 && seg[2].Equals("releases", StringComparison.OrdinalIgnoreCase) && seg[3].Equals("tag", StringComparison.OrdinalIgnoreCase))
            tag = Uri.UnescapeDataString(seg[4]);
        else if (seg.Length >= 6 && seg[2].Equals("releases", StringComparison.OrdinalIgnoreCase) && seg[3].Equals("download", StringComparison.OrdinalIgnoreCase))
        {
            tag = Uri.UnescapeDataString(seg[4]);
            asset = Uri.UnescapeDataString(seg[5]);
        }
        else if (seg.Length >= 4 && seg[2].Equals("releases", StringComparison.OrdinalIgnoreCase) && seg[3].Equals("latest", StringComparison.OrdinalIgnoreCase))
            tag = "latest";
        return new ParsedLink(true, owner, repo, tag, asset, "");
    }

    private static bool IsSafeNamePart(string s)
    {
        if (string.IsNullOrWhiteSpace(s) || s.Length > 100) return false;
        foreach (var c in s)
            if (!(char.IsLetterOrDigit(c) || c is '-' or '_' or '.')) return false;
        return s != "." && s != "..";
    }
}
