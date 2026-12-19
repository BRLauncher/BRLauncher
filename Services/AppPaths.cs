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
}
