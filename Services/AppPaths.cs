using System.IO;

namespace Gta6Launcher.Services;

/// <summary>
/// Pastas do BRLauncher ao lado do executável. Mantém tudo dentro da pasta do
/// launcher (portátil): Dados\ (config), Perfis\ (.ini prontos) e Backups\ (cópias do settings.ini).
/// </summary>
public static class AppPaths
{
    public static string Root => AppContext.BaseDirectory;
    public static string DataDir => Path.Combine(Root, "Dados");
    public static string ProfilesDir => Path.Combine(Root, "Perfis");
    public static string BackupsDir => Path.Combine(Root, "Backups");
    /// <summary>Biblioteca de mods própria do BRLauncher (Fontes, Prontos, Compilados e Pacotes .zip).</summary>
    public static string ModsLibraryDir => Path.Combine(Root, "Mods");
    /// <summary>Runtime próprio do BRLauncher, ao lado do executável (Runtime\BRLauncher).</summary>
    public static string RuntimeDir => Path.Combine(Root, "Runtime", "BRLauncher");
    /// <summary>Dados de execução do runtime em %APPDATA%\BRLauncher (datas, caches e logs).</summary>
    public static string RoamingDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BRLauncher");
}
