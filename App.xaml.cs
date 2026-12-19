using System.IO;
using System.Windows;
using Gta6Launcher.Models;
using Gta6Launcher.Services;
namespace Gta6Launcher;
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        var args = e.Args;

        // BRLauncher.exe --profile "PC Fraco"  -> aplica o perfil no settings.ini do runtime do BRLauncher e sai
        var i = Array.IndexOf(args, "--profile");
        if (i >= 0 && i + 1 < args.Length)
        {
            var tag = args[i + 1];
            try
            {
                var cfg = LauncherConfig.Load();
                var path = SettingsService.FindSettingsPath(cfg.DataDir);
                var backup = SettingsService.ApplyProfile(path, tag);
                Directory.CreateDirectory(AppPaths.DataDir);
                File.WriteAllText(Path.Combine(AppPaths.DataDir, "profile.log"), $"Perfil '{tag}' aplicado em {path}\nBackup: {backup ?? "(settings.ini não existia)"}");
            }
            catch (Exception ex) { File.WriteAllText(Path.Combine(AppPaths.DataDir, "profile.log"), "Erro: " + ex); }
            Shutdown();
            return;
        }

        // BRLauncher.exe --launch
        // Junta a build com a pasta do executável (early_xmas) e inicia o jogo com a config atual,
        // sem abrir a janela do launcher. Usado para diagnosticar/automatizar o início do jogo.
        if (args.Contains("--launch"))
        {
            var text = "";
            var code = 0;
            try
            {
                var cfg = LauncherConfig.Load();
                var assembly = GameAssemblyService.EnsureReady(cfg);
                Directory.CreateDirectory(AppPaths.DataDir);
                if (!assembly.Ok)
                {
                    text = "FALHA na junção/build: " + assembly.Message;
                    code = 2;
                }
                else
                {
                    cfg.Save();
                    var (ok, error) = GameRunner.Start(cfg);
                    text = ok
                        ? $"OK: jogo iniciado pelo BRLauncherGame.exe.\n{assembly.Message}\nGameDir={cfg.GameDir}\nExecPackDir={cfg.ExecPackDir}"
                        : "FALHA ao iniciar o jogo: " + error;
                    code = ok ? 0 : 3;
                }
                File.WriteAllText(Path.Combine(AppPaths.DataDir, "launch.log"), text + Environment.NewLine);
            }
            catch (Exception ex)
            {
                code = 4;
                try
                {
                    Directory.CreateDirectory(AppPaths.DataDir);
                    File.WriteAllText(Path.Combine(AppPaths.DataDir, "launch.log"), "ERRO: " + ex + Environment.NewLine);
                }
                catch { }
            }
            Shutdown(code);
            return;
        }

        // BRLauncher.exe --assemble "<pasta da build>" "<pasta do executável>"
        // Só junta as duas pastas (copia o que falta/difere, com backup e SHA-256) e sai.
        var ai = Array.IndexOf(args, "--assemble");
        if (ai >= 0 && ai + 2 < args.Length)
        {
            var res = GameAssemblyService.Assemble(args[ai + 1], args[ai + 2]);
            try
            {
                Directory.CreateDirectory(AppPaths.DataDir);
                var lines = new List<string>
                {
                    $"resultado: {(res.Ok ? "OK" : "FALHA")}",
                    res.Message,
                    "build: " + res.BuildDir,
                    "executável: " + res.PackDir,
                    "backup: " + (res.BackupDir ?? "(nenhum arquivo substituído)"),
                    "copiados: " + (res.Copied.Count == 0 ? "(nenhum)" : string.Join(", ", res.Copied)),
                    "idênticos: " + (res.Identical.Count == 0 ? "(nenhum)" : string.Join(", ", res.Identical))
                };
                File.WriteAllText(Path.Combine(AppPaths.DataDir, "juncao-cli.log"), string.Join(Environment.NewLine, lines) + Environment.NewLine);
            }
            catch { }
            Shutdown(res.Ok ? 0 : 4);
            return;
        }

        // BRLauncher.exe --compilemods
        // Cria/atualiza a biblioteca Mods\ (importa fontes e prontos do runtime, compila quem tem
        // build.bat e gera os .zip em Pacotes\) sem abrir a janela; log em Dados\mods-library.log.
        if (args.Contains("--compilemods"))
        {
            var code = 0;
            try
            {
                var cfg = LauncherConfig.Load();
                var res = ModsLibraryService.BuildAll(cfg);
                code = res.Ok ? 0 : 4;
            }
            catch (Exception ex)
            {
                code = 4;
                try
                {
                    Directory.CreateDirectory(AppPaths.DataDir);
                    File.AppendAllText(Path.Combine(AppPaths.DataDir, "mods-library.log"),
                        Environment.NewLine + "ERRO: " + ex + Environment.NewLine);
                }
                catch { }
            }
            Shutdown(code);
            return;
        }

        base.OnStartup(e);
    }
}
