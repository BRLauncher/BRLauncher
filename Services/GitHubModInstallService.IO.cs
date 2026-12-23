using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;

namespace Gta6Launcher.Services;

public static partial class GitHubModInstallService
{
    private static async Task<string> DownloadAsync(string url, string destPath, long expectedSize, IProgress<UpdateProgress>? progress, CancellationToken ct)
    {
        if (!IsAllowedDownloadUrl(url)) throw new InvalidOperationException("URL de download não permitida (somente GitHub).");
        if (File.Exists(destPath)) TryDelete(destPath);

        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException($"Falha no download (HTTP {(int)resp.StatusCode}).");

        var contentLen = resp.Content.Headers.ContentLength ?? expectedSize;
        if (contentLen > MaxDownloadBytes)
            throw new InvalidOperationException($"Arquivo grande demais ({contentLen / 1024 / 1024} MB). Limite: {MaxDownloadBytes / 1024 / 1024} MB.");

        Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
        var tmp = destPath + ".tmp";
        await using (var input = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
        await using (var output = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 1024 * 64, useAsync: true))
        {
            var buf = new byte[1024 * 64];
            long total = 0;
            int read;
            while ((read = await input.ReadAsync(buf.AsMemory(0, buf.Length), ct).ConfigureAwait(false)) > 0)
            {
                total += read;
                if (total > MaxDownloadBytes)
                    throw new InvalidOperationException("Download excedeu o limite de tamanho.");
                await output.WriteAsync(buf.AsMemory(0, read), ct).ConfigureAwait(false);
                if (contentLen > 0)
                {
                    var pct = 16 + (int)Math.Min(64, (total * 64.0 / contentLen));
                    progress?.Report(new UpdateProgress("download", pct, $"Baixando: {total / 1024.0 / 1024.0:0.0} / {contentLen / 1024.0 / 1024.0:0.0} MB"));
                }
            }
        }

        var sha = Sha256File(tmp);
        File.Move(tmp, destPath, overwrite: true);
        return sha;
    }

    private static bool IsAllowedDownloadUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (!uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase)) return false;
        var host = uri.Host.ToLowerInvariant();
        return host == "github.com" || host == "objects.githubusercontent.com"
            || host == "github-releases.githubusercontent.com"
            || host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase)
            || host == "raw.githubusercontent.com";
    }

    private static InstallPlan BuildInstallPlan(string downloadPath, string assetName, string modsDir)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "BRLauncher", "mod-install-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        var files = new List<PlannedFile>();

        var ext = Path.GetExtension(assetName);
        if (ext.Equals(".zip", StringComparison.OrdinalIgnoreCase))
        {
            var extractDir = Path.Combine(tempDir, "extract");
            var err = ExtractZipSafe(downloadPath, extractDir);
            if (err != null) return new InstallPlan(false, err, files, tempDir);
            CollectInstallFiles(extractDir, modsDir, files);
        }
        else if (ext.Equals(".asi", StringComparison.OrdinalIgnoreCase) || ext.Equals(".dll", StringComparison.OrdinalIgnoreCase))
        {
            var name = SafeName(Path.GetFileName(assetName));
            var src = Path.Combine(tempDir, name);
            File.Copy(downloadPath, src, overwrite: true);
            files.Add(new PlannedFile(src, Path.Combine(modsDir, name)));
        }
        else
        {
            return new InstallPlan(false, $"Tipo de arquivo não suportado: {ext}. Use release com .zip, .asi ou .dll.", files, tempDir);
        }

        // validate
        foreach (var f in files)
        {
            var name = Path.GetFileName(f.Source);
            var e = Path.GetExtension(name);
            if (BlockedExts.Contains(e))
                return new InstallPlan(false, $"Pacote contém arquivo bloqueado por segurança: {name}", files, tempDir);
            if (!IsPathInside(modsDir, f.Destination))
                return new InstallPlan(false, "Destino inválido fora da pasta mods.", files, tempDir);
        }

        var hasModBinary = files.Any(f => { var e = Path.GetExtension(f.Destination); return e.Equals(".asi", StringComparison.OrdinalIgnoreCase) || e.Equals(".dll", StringComparison.OrdinalIgnoreCase); });
        if (!hasModBinary)
            return new InstallPlan(false, "O pacote não contém nenhum mod instalável (.asi/.dll).", files, tempDir);

        return new InstallPlan(true, "", files, tempDir);
    }

    private static void CollectInstallFiles(string extractDir, string modsDir, List<PlannedFile> files)
    {
        // Heuristic: if zip has a single top-level folder, look inside it.
        var root = extractDir;
        var topDirs = Directory.GetDirectories(extractDir);
        var topFiles = Directory.GetFiles(extractDir);
        if (topFiles.Length == 0 && topDirs.Length == 1)
        {
            // but keep folder name if it looks like a mod data folder (e.g. WheelBridge/)
            // If inside contains asi/dll at root, unwrap.
            var innerFiles = Directory.GetFiles(topDirs[0]);
            var innerDirs = Directory.GetDirectories(topDirs[0]);
            var hasBinaryAtRoot = innerFiles.Any(f => HasModExt(f));
            if (hasBinaryAtRoot || innerFiles.Length > 0)
                root = topDirs[0];
        }

        foreach (var src in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(root, src);
            if (string.IsNullOrWhiteSpace(rel) || rel.StartsWith("..", StringComparison.Ordinal)) continue;
            var name = Path.GetFileName(src);
            var e = Path.GetExtension(name);
            if (BlockedExts.Contains(e)) continue;
            // skip hidden junk
            if (name.StartsWith('.') ) continue;
            // install .asi/.dll and their companion files/folders (ini, txt, md, png, fonts etc.)
            // We include all allowed files, and also allow any file inside a subfolder (mod data folders).
            var inSubdir = Path.GetDirectoryName(rel)?.Length > 0;
            var allowed = HasModExt(src) || AllowedRootExts.Contains(e) || inSubdir;
            if (!allowed) continue;
            // Avoid installing source/build files from source zips
            if (IsSourceJunk(rel)) continue;
            var dest = Path.Combine(modsDir, rel);
            files.Add(new PlannedFile(src, dest));
        }

        // If we got no mod binaries but there are binaries deeper, try broader search from extract root.
        if (!files.Any(f => HasModExt(f.Destination)))
        {
            files.Clear();
            foreach (var src in Directory.EnumerateFiles(extractDir, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(extractDir, src);
                var name = Path.GetFileName(src);
                var e = Path.GetExtension(name);
                if (BlockedExts.Contains(e) || IsSourceJunk(rel)) continue;
                if (HasModExt(src) || AllowedRootExts.Contains(e) || Path.GetDirectoryName(rel)?.Length > 0)
                    files.Add(new PlannedFile(src, Path.Combine(modsDir, rel)));
            }
        }
    }

    private static bool HasModExt(string path)
    {
        var e = Path.GetExtension(path);
        return e.Equals(".asi", StringComparison.OrdinalIgnoreCase) || e.Equals(".dll", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsSourceJunk(string rel)
    {
        var norm = rel.Replace('\\', '/').ToLowerInvariant();
        string[] bad = ["/.git/", "/.vs/", "/build/", "/obj/", "/bin/", "/src/", "/.github/"];
        foreach (var b in bad) if (norm.Contains(b)) return true;
        string[] badExt = [".sln", ".vcxproj", ".vcxproj.filters", ".vcxproj.user", ".c", ".cc", ".cpp", ".h", ".hpp", ".rc", ".def", ".pdb", ".exp", ".lib", ".obj"];
        var ext = Path.GetExtension(norm);
        foreach (var b in badExt) if (ext == b) return true;
        return false;
    }

    private static string? ExtractZipSafe(string zipPath, string destDir)
    {
        try
        {
            Directory.CreateDirectory(destDir);
            using var zip = ZipFile.OpenRead(zipPath);
            if (zip.Entries.Count > MaxEntries) return "Pacote zip tem arquivos demais.";
            long total = 0;
            foreach (var entry in zip.Entries)
            {
                if (string.IsNullOrEmpty(entry.Name))
                {
                    // directory entry
                    var dirRel = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
                    var dirFull = Path.GetFullPath(Path.Combine(destDir, dirRel));
                    if (!IsPathInside(destDir, dirFull)) return "Pacote zip contém caminho inválido.";
                    Directory.CreateDirectory(dirFull);
                    continue;
                }
                var rel = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
                if (rel.Contains("..", StringComparison.Ordinal) || Path.IsPathRooted(rel))
                    return "Pacote zip contém caminho inseguro.";
                var full = Path.GetFullPath(Path.Combine(destDir, rel));
                if (!IsPathInside(destDir, full)) return "Pacote zip contém caminho fora do destino.";
                total += entry.Length;
                if (total > MaxUnpackedBytes) return "Pacote zip é grande demais ao extrair.";
                var ext = Path.GetExtension(full);
                if (BlockedExts.Contains(ext)) return $"Pacote contém arquivo bloqueado por segurança: {Path.GetFileName(full)}";
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                entry.ExtractToFile(full, overwrite: true);
            }
            return null;
        }
        catch (InvalidDataException) { return "Arquivo zip inválido/corrompido."; }
        catch (Exception ex) { return "Falha ao extrair zip: " + ex.Message; }
    }

    private static bool IsPathInside(string root, string path)
    {
        var fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var fullPath = Path.GetFullPath(path);
        return fullPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase) || fullPath.Equals(fullRoot.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
    }

    private static string Sha256File(string path)
    {
        using var fs = File.OpenRead(path);
        using var sha = SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(fs)).ToLowerInvariant();
    }

    private static string SafeName(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        name = name.Trim();
        return string.IsNullOrWhiteSpace(name) ? "mod.bin" : name;
    }

    private static void TryDelete(string path) { try { if (File.Exists(path)) File.Delete(path); } catch { } }
}
