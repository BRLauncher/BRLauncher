using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Gta6Launcher.Services;

/// <summary>Retrato do hardware do PC usado pelo assistente de configuração automática.</summary>
public sealed class HardwareProfile
{
    public string GpuName { get; set; } = "GPU desconhecida";
    public string GpuVendor { get; set; } = "Outro"; // NVIDIA · AMD · Intel · Outro
    public double VramGb { get; set; }
    public string Driver { get; set; } = "";
    public bool HasRt { get; set; }
    public string CpuName { get; set; } = "CPU desconhecida";
    public int Threads { get; set; }
    public double RamGb { get; set; }
    public string ScreenRes { get; set; } = "";
    public int RefreshHz { get; set; }
    public bool IsUltrawide { get; set; }
    public int PagefileInitialMb { get; set; }
    public int PagefileMaxMb { get; set; }
    public bool? Hags { get; set; }
    public bool NrModelInstalled { get; set; }

    /// <summary>Nome curto da GPU, ex.: "RTX 5080 16 GB".</summary>
    public string GpuShort
    {
        get
        {
            var name = GpuName;
            foreach (var prefix in new[] { "NVIDIA GeForce ", "NVIDIA ", "AMD ", "Intel(R) ", "Intel " })
                if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) name = name[prefix.Length..];
            name = name.Replace("(R)", "").Replace("(TM)", "").Replace("  ", " ").Trim();
            return VramGb > 0 ? $"{name} {Gb(VramGb)} GB" : name;
        }
    }

    /// <summary>VRAM/RAM em GB arredondados (15,9 → 16; 31,8 → 32; 0,5 → 0,5).</summary>
    public static string Gb(double value) =>
        (value >= 4 ? Math.Round(value) : Math.Round(value, 1)).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);

    public string ScreenLabel => string.IsNullOrWhiteSpace(ScreenRes) ? "?" : ScreenRes.Replace('x', '×');

    public string CpuShort
    {
        get
        {
            var n = CpuName
                .Replace("(R)", "").Replace("(TM)", "").Replace("(tm)", "")
                .Replace("CPU", "").Replace("Processor", "").Trim();
            return Regex.Replace(n, @"\s+", " ");
        }
    }
}

/// <summary>Resultado do escaneamento: perfil e ajustes de lançamento recomendados.</summary>
public sealed record TuneRecommendation(
    string Profile,
    string? OverrideUpscaler,
    bool DisableNeural,
    string Rt,
    string Console,
    string Resolution,
    bool Ultrawide,
    string QualityLine,
    string HardwareLine,
    string AppliedLine,
    string Details,
    IReadOnlyList<string> Notes);

/// <summary>Lê o hardware real do PC (GPU, VRAM, RAM, CPU, tela, pagefile, HAGS).</summary>
public static class HardwareScanner
{
    public static HardwareProfile Scan(string runtimeRoot, IProgress<string>? progress = null)
    {
        var h = new HardwareProfile();

        progress?.Report("Lendo GPU, VRAM e driver...");
        Thread.Sleep(200);
        ScanGpu(h);

        progress?.Report($"GPU: {h.GpuShort} · lendo memória, pagefile e HAGS...");
        Thread.Sleep(260);
        var mem = SystemInfo.GetMemory();
        h.RamGb = mem.PhysTotalGb;
        var pf = SystemInfo.GetPagefile();
        h.PagefileInitialMb = pf.InitialMb;
        h.PagefileMaxMb = pf.MaxMb;
        h.Hags = SystemInfo.HagsEnabled();

        progress?.Report($"RAM {HardwareProfile.Gb(h.RamGb)} GB · lendo processador e tela...");
        Thread.Sleep(240);
        h.CpuName = ReadCpuName();
        h.Threads = Environment.ProcessorCount;

        var (sw, sh, hz) = SystemInfo.PrimaryDisplay();
        if (sw > 0 && sh > 0)
        {
            h.ScreenRes = $"{sw}x{sh}";
            h.IsUltrawide = (double)sw / sh >= 2.0;
        }
        h.RefreshHz = hz;

        h.NrModelInstalled = SystemInfo.NeuralModelInstalled(runtimeRoot);

        progress?.Report("Calculando o melhor perfil...");
        Thread.Sleep(240);
        return h;
    }

    // ---------- GPU ----------
    private sealed record RegGpu(string Name, string Provider, double VramGb);

    private static void ScanGpu(HardwareProfile h)
    {
        // 1) nvidia-smi: nome, driver e VRAM total exata nas placas NVIDIA
        try
        {
            var smi = SystemInfo.QueryGpu();
            if (smi != null && smi.TotalMb > 0)
            {
                h.GpuName = smi.Name;
                h.Driver = smi.Driver;
                h.VramGb = smi.TotalMb / 1024.0;
                h.GpuVendor = VendorOf(smi.Name, "");
                h.HasRt = SupportsRt(h.GpuName, h.GpuVendor);
                return;
            }
        }
        catch { }

        // 2) Registro do Windows: funciona para AMD, Intel e NVIDIA sem o driver utilitário
        var reg = ScanRegistryGpu();
        if (reg != null)
        {
            h.GpuName = reg.Name;
            h.VramGb = reg.VramGb;
            h.GpuVendor = VendorOf(reg.Name, reg.Provider);
            h.HasRt = SupportsRt(h.GpuName, h.GpuVendor);
        }
    }

    private static RegGpu? ScanRegistryGpu()
    {
        try
        {
            using var cls = Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (cls == null) return null;

            RegGpu? best = null;
            foreach (var sub in cls.GetSubKeyNames())
            {
                if (sub.Length != 4 || !sub.All(char.IsDigit)) continue;

                using var k = cls.OpenSubKey(sub);
                if (k == null) continue;

                var name = (k.GetValue("DriverDesc") as string ?? "").Trim();
                var provider = (k.GetValue("ProviderName") as string ?? "").Trim();
                if (string.IsNullOrWhiteSpace(name) ||
                    name.Contains("Basic Display", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("Remote Display", StringComparison.OrdinalIgnoreCase)) continue;

                var bytes = ReadUlong(k.GetValue("HardwareInformation.qwMemorySize"));
                if (bytes == 0) bytes = ReadUlong(k.GetValue("HardwareInformation.MemorySize"));
                var gb = bytes / 1024.0 / 1024.0 / 1024.0;

                var candidate = new RegGpu(name, provider, gb);
                if (best == null || candidate.VramGb > best.VramGb) best = candidate;
            }
            return best;
        }
        catch { return null; }
    }

    private static ulong ReadUlong(object? value) => value switch
    {
        byte[] b when b.Length >= 8 => BitConverter.ToUInt64(b, 0),
        byte[] b when b.Length >= 4 => BitConverter.ToUInt32(b, 0),
        long l when l > 0 => (ulong)l,
        int i when i > 0 => (uint)i,
        _ => 0
    };

    private static string VendorOf(string name, string provider)
    {
        var s = (name + " " + provider).ToUpperInvariant();
        if (s.Contains("NVIDIA") || s.Contains("GEFORCE") || s.Contains("RTX") || s.Contains("QUADRO")) return "NVIDIA";
        if (s.Contains("AMD") || s.Contains("RADEON") || s.Contains("ADVANCED MICRO")) return "AMD";
        if (s.Contains("INTEL") || s.Contains("ARC")) return "Intel";
        return "Outro";
    }

    private static bool SupportsRt(string name, string vendor)
    {
        var u = name.ToUpperInvariant();
        if (vendor == "NVIDIA") return u.Contains("RTX");
        if (vendor == "AMD")
            return Regex.IsMatch(u, @"\bRX\s*(6|7|8|9)\d{3}\b") || u.Contains("PRO W7") || u.Contains("PRO W6");
        if (vendor == "Intel") return u.Contains("ARC");
        return false;
    }

    private static string ReadCpuName()
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            var name = k?.GetValue("ProcessorNameString") as string;
            if (!string.IsNullOrWhiteSpace(name)) return Regex.Replace(name.Trim(), @"\s+", " ");
        }
        catch { }
        return $"CPU ({Environment.ProcessorCount} threads)";
    }
}

/// <summary>Transforma o hardware detectado no melhor perfil + ajustes de lançamento.</summary>
public static class HardwareAdvisor
{
    public const string Maximo = "Máximo (DLSS 5)";
    public const string Qualidade = "Qualidade (DLSS 5)";
    public const string Equilibrado = "Equilibrado";
    public const string Desempenho = "Desempenho";
    public const string PcFraco = SettingsService.WeakProfile;

    public static TuneRecommendation Recommend(HardwareProfile h)
    {
        var nvidia = h.GpuVendor == "NVIDIA";
        var hasNr = nvidia && h.NrModelInstalled && h.VramGb >= 8.0;
        var weakHw = h.RamGb <= 12.5 || h.VramGb < 6.0 || h.Threads <= 4;

        // ---------- escolha do perfil ----------
        string profile;
        if (weakHw) profile = PcFraco;
        else if (h.VramGb >= 22 && h.RamGb >= 30 && hasNr) profile = Maximo;
        else if (h.VramGb >= 14 && h.RamGb >= 24 && hasNr) profile = Qualidade;
        else if (h.VramGb >= 9.5 && h.RamGb >= 15.5) profile = Equilibrado;
        else if (h.VramGb >= 6.5 && h.RamGb >= 15.5) profile = Desempenho;
        else profile = PcFraco;

        var weak = profile == PcFraco;
        var overrideUp = nvidia ? null : (h.GpuVendor == "Intel" && h.VramGb >= 6.0 ? "xess" : "fsr");
        var disableNr = !hasNr;

        // ---------- ajustes de lançamento ----------
        var rt = !weak && h.HasRt && h.VramGb >= 9.5 ? "hardware" : "off";
        var console = weak || h.RamGb < 15.5 ? "series-s" : "series-x";
        var res = weak
            ? "1920x1080"
            : (string.IsNullOrWhiteSpace(h.ScreenRes) ? "1920x1080" : h.ScreenRes);
        var uw = !weak && h.IsUltrawide;

        // ---------- texto do ajuste ----------
        var up = overrideUp ?? "dlss";
        var mode = weak || profile == Desempenho ? "desempenho" : "qualidade";
        var upName = up switch { "fsr" => "FSR", "xess" => "XeSS", _ => "DLSS" };
        var fgName = up switch { "fsr" => "FG FSR 2x", "xess" => "FG XeSS 2x", _ => "FG DLSS 2x" };
        var nrPart = profile switch
        {
            Maximo => hasNr ? "NR 100%" : "NR off",
            Qualidade => hasNr ? "NR 75%" : "NR off",
            Equilibrado => hasNr ? "NR 50%" : "NR off",
            _ => "NR off"
        };
        var resLabel = res.Replace('x', '×');
        var quality = $"{upName} {mode} · {nrPart} · {fgName}";
        var ramLabel = HardwareProfile.Gb(h.RamGb);
        var hardwareLine = $"{h.GpuShort} · {ramLabel} GB RAM";
        // só repete a resolução quando ela é diferente da tela (ex.: PC Fraco em 1920×1080)
        var resNote = res == h.ScreenRes ? "" : $" · {resLabel}";
        var appliedLine = overrideUp == null
            ? $"{profile} · {nrPart} · RT {rt}{resNote}"
            : $"{profile} · {upName} {mode} · RT {rt}{resNote}";

        // ---------- observações ----------
        var notes = new List<string>();
        if (h.PagefileMaxMb > 0 && h.PagefileMaxMb < 16384)
            notes.Add($"pagefile baixo ({h.PagefileMaxMb} MB): aumente na aba Desempenho");
        if (h.Hags == false)
            notes.Add("HAGS desativado: ative em Configurações do Windows > Gráficos");
        if (nvidia && !h.NrModelInstalled)
            notes.Add("modelo DLSS 5 (NR) ausente na pasta do runtime do BRLauncher");
        if (h.RamGb < 15.5)
            notes.Add("RAM abaixo de 16 GB: feche programas em segundo plano");
        if (h.VramGb < 8.0)
            notes.Add("VRAM abaixo de 8 GB: mantenha texturas e resolução baixas");

        var details = new List<string>
        {
            $"GPU: {h.GpuName} · {HardwareProfile.Gb(h.VramGb)} GB VRAM{(h.Driver.Length > 0 ? $" · driver {h.Driver}" : "")}",
            $"CPU: {h.CpuShort} · {h.Threads} threads",
            $"RAM: {ramLabel} GB · Pagefile {h.PagefileInitialMb}/{h.PagefileMaxMb} MB · HAGS {(h.Hags == true ? "ativo" : h.Hags == false ? "desativado" : "?")}",
            $"Tela: {(string.IsNullOrWhiteSpace(h.ScreenRes) ? "?" : h.ScreenRes.Replace('x', '×'))}{(h.RefreshHz > 0 ? $" @ {h.RefreshHz} Hz" : "")}{(h.IsUltrawide ? " (ultrawide)" : "")}",
            $"Perfil adotado: {profile}",
            $"Ajustes: {quality} · RT {rt} · {(console == "series-s" ? "Xbox Series S" : "Xbox Series X")} · {resLabel}{(uw ? " · ultrawide" : "")}"
        };
        if (notes.Count > 0)
        {
            details.Add("");
            details.AddRange(notes.Select(n => "⚠ " + n));
        }

        return new TuneRecommendation(
            profile, overrideUp, disableNr, rt, console, res, uw,
            quality, hardwareLine, appliedLine, string.Join('\n', details), notes);
    }
}
