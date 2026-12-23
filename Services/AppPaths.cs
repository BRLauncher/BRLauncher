using System;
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

    // ------------------------------------------------------------------
    //  Caminhos portáteis (config.json sem nome de usuário/máquina)
    //  - pastas dentro do BRLauncher: guardadas relativas à pasta do exe
    //  - %APPDATA%, %LOCALAPPDATA% e %USERPROFILE%: guardados com variável
    // ------------------------------------------------------------------

    /// <summary>
    /// Converte um caminho local em forma portátil para gravar em Dados\config.json.
    /// Pastas dentro do BRLauncher ficam relativas; pastas do usuário usam %APPDATA%,
    /// %LOCALAPPDATA% ou %USERPROFILE%. URLs e caminhos externos ficam como estão.
    /// </summary>
    public static string ToPortablePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "";
        var text = path.Trim().Trim('"');
        if (IsUrl(text)) return text;

        string full;
        try { full = Path.GetFullPath(ExpandPortablePath(text)); }
        catch { return text; }

        var root = TrimDir(Path.GetFullPath(Root));
        if (IsInside(full, root)) return Path.GetRelativePath(root, full);

        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(local) && IsInside(full, TrimDir(Path.GetFullPath(local))))
            return "%LOCALAPPDATA%\\" + Path.GetRelativePath(local, full);

        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (!string.IsNullOrWhiteSpace(roaming) && IsInside(full, TrimDir(Path.GetFullPath(roaming))))
            return "%APPDATA%\\" + Path.GetRelativePath(roaming, full);

        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(profile) && IsInside(full, TrimDir(Path.GetFullPath(profile))))
            return "%USERPROFILE%\\" + Path.GetRelativePath(profile, full);

        return full;
    }

    /// <summary>
    /// Expande um caminho portátil de volta para um caminho absoluto utilizável.
    /// Caminhos relativos são resolvidos a partir da pasta do executável.
    /// </summary>
    public static string ExpandPortablePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "";
        var text = path.Trim().Trim('"');
        if (IsUrl(text)) return text;

        var root = TrimDir(Path.GetFullPath(Root));
        if (text.StartsWith("%BRLAUNCHER_ROOT%", StringComparison.OrdinalIgnoreCase))
            text = text["%BRLAUNCHER_ROOT%".Length..].TrimStart('\\', '/');

        try { text = Environment.ExpandEnvironmentVariables(text); }
        catch { /* mantém o texto */ }

        if (!IsUrl(text) && !Path.IsPathRooted(text))
            text = Path.Combine(root, text);

        try { return Path.GetFullPath(text); }
        catch { return text; }
    }

    /// <summary>
    /// Igual ao ExpandPortablePath, mas preserva URLs e valores que não parecem caminhos
    /// (útil para o campo de manifesto de atualização, que aceita URL ou arquivo).
    /// </summary>
    public static string ExpandPortableLocation(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        var text = value.Trim().Trim('"');
        if (IsUrl(text)) return text;

        var looksLikePath = Path.IsPathRooted(text)
            || text.StartsWith("%", StringComparison.Ordinal)
            || text.StartsWith(".", StringComparison.Ordinal)
            || text.Contains('\\') || text.Contains('/')
            || SafeExists(Path.Combine(Root, text));
        return looksLikePath ? ExpandPortablePath(text) : text;
    }

    /// <summary>Forma portátil para o campo de manifesto (URL continua URL; caminho vira portátil).</summary>
    public static string ToPortableLocation(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        var text = value.Trim().Trim('"');
        if (IsUrl(text)) return text;

        var looksLikePath = Path.IsPathRooted(text)
            || text.StartsWith("%", StringComparison.Ordinal)
            || text.StartsWith(".", StringComparison.Ordinal)
            || text.Contains('\\') || text.Contains('/')
            || SafeExists(Path.Combine(Root, text));
        return looksLikePath ? ToPortablePath(text) : text;
    }

    private static bool IsUrl(string text) =>
        text.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
        || text.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    private static string TrimDir(string path) =>
        path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    private static bool IsInside(string full, string baseDir)
    {
        if (full.Equals(baseDir, StringComparison.OrdinalIgnoreCase)) return true;
        return full.StartsWith(baseDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || full.StartsWith(baseDir + Path.AltDirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static bool SafeExists(string path)
    {
        try { return File.Exists(path) || Directory.Exists(path); }
        catch { return false; }
    }
}
