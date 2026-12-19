using System.IO;

namespace Gta6Launcher.Services;

/// <summary>Lê e escreve o settings.ini do runtime do BRLauncher preservando linhas desconhecidas.</summary>
public sealed class IniFile
{
    public string Path { get; }
    private readonly List<string> _lines;

    private IniFile(string path, List<string> lines)
    {
        Path = path;
        _lines = lines;
    }

    public static IniFile Load(string path)
    {
        var lines = new List<string>();
        if (File.Exists(path))
        {
            try { lines.AddRange(File.ReadAllLines(path)); } catch { /* arquivo em uso: segue vazio */ }
        }
        return new IniFile(path, lines);
    }

    /// <summary>Cria um INI em memória (usado para gerar os arquivos da pasta Perfis).</summary>
    public static IniFile Empty(string path) => new(path, new List<string>());

    public string ToText() => string.Join(Environment.NewLine, _lines);

    private (int start, int end) Range(string section)
    {
        int start = -1;
        for (int i = 0; i < _lines.Count; i++)
        {
            var t = _lines[i].Trim();
            if (t.Length >= 2 && t[0] == '[' && t[^1] == ']')
            {
                if (start >= 0) return (start, i);
                if (t.Equals($"[{section}]", StringComparison.OrdinalIgnoreCase)) start = i + 1;
            }
        }
        return start >= 0 ? (start, _lines.Count) : (-1, -1);
    }

    public string? Get(string section, string key)
    {
        var (s, e) = Range(section);
        if (s < 0) return null;
        for (int i = s; i < e; i++)
        {
            var line = _lines[i];
            var eq = line.IndexOf('=');
            if (eq <= 0) continue;
            if (line[..eq].Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
                return line[(eq + 1)..].Trim();
        }
        return null;
    }

    public void Set(string section, string key, string? value)
    {
        var (s, e) = Range(section);
        if (s < 0)
        {
            if (value == null) return;
            if (_lines.Count > 0 && _lines[^1].Trim().Length > 0) _lines.Add("");
            _lines.Add($"[{section}]");
            _lines.Add($"{key} = {value}");
            return;
        }

        for (int i = s; i < e; i++)
        {
            var line = _lines[i];
            var eq = line.IndexOf('=');
            if (eq <= 0) continue;
            if (line[..eq].Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                if (value == null) _lines.RemoveAt(i);
                else _lines[i] = $"{key} = {value}";
                return;
            }
        }

        if (value != null)
        {
            // recua sobre linhas em branco no fim da seção para a chave não ficar depois delas
            var insertAt = e;
            while (insertAt > s && _lines[insertAt - 1].Trim().Length == 0) insertAt--;
            _lines.Insert(insertAt, $"{key} = {value}");
        }
    }

    public void Save()
    {
        try
        {
            var dir = System.IO.Path.GetDirectoryName(Path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllLines(Path, _lines);
        }
        catch { /* não derruba o launcher */ }
    }
}
