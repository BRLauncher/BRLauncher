using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Gta6Launcher.Services;

public static class LogReader
{
    public static string LogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "app.skuza.vodka", "logs", "launcher.log");

    private static readonly Regex Ansi = new("\u001B\\[[0-9;]*[A-Za-z]", RegexOptions.Compiled);
    private static readonly Regex FpsRx = new(@"([0-9]+(?:\.[0-9]+)?) fps, ([0-9]+(?:\.[0-9]+)?) ms/frame", RegexOptions.Compiled);
    private static readonly Regex NrRx = new(@"neural rendering: feature made.*?model=([0-9]+x[0-9]+)", RegexOptions.Compiled);
    private static readonly Regex DlssRx = new(@"DLSS: feature made render=([0-9]+x[0-9]+) output=([0-9]+x[0-9]+)", RegexOptions.Compiled);
    private static readonly Regex AlertRx = new(@"advisor: alert shown kind=(\w+) summary=(.+)", RegexOptions.Compiled);

    public sealed record LiveInfo(double Fps, double Ms, string? NrModel, string? DlssRender, string? DlssOutput, string? Alert);

    public static string Tail(int maxLines = 400, int maxBytes = 512 * 1024)
    {
        try
        {
            if (!File.Exists(LogPath)) return "";
            using var fs = new FileStream(LogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var take = (int)Math.Min(fs.Length, maxBytes);
            fs.Seek(-take, SeekOrigin.End);
            var buf = new byte[take];
            fs.ReadExactly(buf, 0, take);
            var text = Ansi.Replace(Encoding.UTF8.GetString(buf), "");
            var lines = text.Split('\n');
            return string.Join('\n', lines.Skip(Math.Max(0, lines.Length - maxLines)));
        }
        catch { return ""; }
    }

    public static LiveInfo Parse(string text)
    {
        double fps = 0, ms = 0;
        string? nr = null, render = null, output = null, alert = null;

        foreach (var line in text.Split('\n'))
        {
            var m = FpsRx.Match(line);
            if (m.Success)
            {
                fps = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                ms = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            }

            var n = NrRx.Match(line);
            if (n.Success) nr = n.Groups[1].Value;

            var d = DlssRx.Match(line);
            if (d.Success) { render = d.Groups[1].Value; output = d.Groups[2].Value; }

            var a = AlertRx.Match(line);
            if (a.Success) alert = a.Groups[2].Value.Trim();
        }

        return new LiveInfo(fps, ms, nr, render, output, alert);
    }
}
