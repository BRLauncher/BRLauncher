using System.IO;
using System.Text;
using System.Text.Json;
using Gta6Launcher.Models;

namespace Gta6Launcher.Services;

public static partial class GitHubModInstallService
{
    /// <summary>
    /// Instala um mod a partir de um arquivo local escolhido pelo usuário (.zip, .asi ou .dll).
    /// Usa o mesmo validador/plano do instalador do GitHub: extrai em pasta temporária,
    /// bloqueia extensões perigosas e caminhos fora da pasta mods, faz backup dos arquivos
    /// substituídos e grava manifesto/log em Dados\.
    /// </summary>
    public static Task<GitHubModInstallResult> InstallLocalFileAsync(
        LauncherConfig cfg, string sourcePath, IProgress<UpdateProgress>? progress = null, CancellationToken ct = default)
        => Task.Run(() => InstallLocalFileCore(cfg, sourcePath, progress, ct), ct);

    private static GitHubModInstallResult InstallLocalFileCore(
        LauncherConfig cfg, string sourcePath, IProgress<UpdateProgress>? progress, CancellationToken ct)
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

            if (string.IsNullOrWhiteSpace(sourcePath))
                return new GitHubModInstallResult(false, "Escolha um arquivo .zip, .asi ou .dll.");

            string file;
            try { file = Path.GetFullPath(sourcePath.Trim().Trim('"')); }
            catch { return new GitHubModInstallResult(false, "Caminho de arquivo inválido."); }
            if (!File.Exists(file))
                return new GitHubModInstallResult(false, "Arquivo não encontrado: " + file);

            var ext = Path.GetExtension(file);
            if (!ext.Equals(".zip", StringComparison.OrdinalIgnoreCase)
                && !ext.Equals(".asi", StringComparison.OrdinalIgnoreCase)
                && !ext.Equals(".dll", StringComparison.OrdinalIgnoreCase))
                return new GitHubModInstallResult(false, $"Tipo de arquivo não suportado: {ext}. Use .zip, .asi ou .dll.");

            var info = new FileInfo(file);
            if (info.Length > MaxDownloadBytes)
                return new GitHubModInstallResult(false, $"Arquivo grande demais ({info.Length / 1024 / 1024} MB). Limite: {MaxDownloadBytes / 1024 / 1024} MB.");

            Directory.CreateDirectory(modsDir);
            progress?.Report(new UpdateProgress("verify", 15, $"Verificando {info.Name} ({info.Length / 1024.0:0} KB)..."));
            ct.ThrowIfCancellationRequested();

            var actualSha = Sha256File(file);
            var plan = BuildInstallPlan(file, info.Name, modsDir);
            if (!plan.Ok)
                return new GitHubModInstallResult(false, plan.Error);
            if (plan.Files.Count == 0)
                return new GitHubModInstallResult(false, "Nenhum arquivo de mod instalável (.asi/.dll) encontrado no pacote.");

            progress?.Report(new UpdateProgress("install", 70, "Instalando arquivos na pasta mods (com backup)..."));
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
                source = "arquivo local",
                file = info.Name,
                size = info.Length,
                sha256 = actualSha,
                files = installed.Select(f => new
                {
                    name = Path.GetFileName(f),
                    path = AppPaths.ToPortablePath(f),
                    sha256 = Sha256File(f),
                    size = new FileInfo(f).Length
                }).ToList()
            };
            Directory.CreateDirectory(AppPaths.DataDir);
            var logPath = Path.Combine(AppPaths.DataDir, "mods-install.log");
            var manifestPath = Path.Combine(AppPaths.DataDir, "mods-install-manifest.json");
            File.WriteAllText(manifestPath, JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
            File.AppendAllText(logPath,
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] OK arquivo local {info.Name} sha256={actualSha} files={installed.Count}{Environment.NewLine}",
                new UTF8Encoding(false));

            try { if (Directory.Exists(plan.TempDir)) Directory.Delete(plan.TempDir, true); } catch { }
            progress?.Report(new UpdateProgress("done", 100, $"Mod instalado: {info.Name} ({installed.Count} arquivo(s))."));
            return new GitHubModInstallResult(true, $"Mod instalado de {info.Name}: {installed.Count} arquivo(s).")
            {
                Detail = string.Join(Environment.NewLine, installed.Select(Path.GetFileName)),
                InstalledPath = modsDir,
                Sha256 = actualSha,
                InstalledFiles = installed,
                Warnings = warnings
            };
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            return new GitHubModInstallResult(false, "Falha ao instalar mod do arquivo: " + ex.Message) { Warnings = warnings };
        }
    }
}
