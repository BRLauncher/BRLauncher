using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Gta6Launcher.Services;

public sealed class GpuInfo
{
    public string Name { get; set; } = "";
    public string Driver { get; set; } = "";
    public double UsedMb { get; set; }
    public double TotalMb { get; set; }
    public double Util { get; set; }
    public double Temp { get; set; }
    public double Power { get; set; }

    public double UsedGb => UsedMb / 1024.0;
    public double TotalGb => TotalMb / 1024.0;
    public double FreeGb => Math.Max(0, (TotalMb - UsedMb) / 1024.0);
    public double UsedPercent => TotalMb <= 0 ? 0 : UsedMb / TotalMb * 100.0;
}

public sealed record MemoryInfo(
    double CommitUsedGb, double CommitLimitGb, double CommitFreeGb,
    double PhysUsedGb, double PhysTotalGb, double PhysFreeGb);

public sealed record PagefileInfo(string Name, int InitialMb, int MaxMb);

public static class SystemInfo
{
    // ---------- Win32 ----------
    [StructLayout(LayoutKind.Sequential)]
    private sealed class MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;

        public MEMORYSTATUSEX() => dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PERFORMANCE_INFORMATION
    {
        public uint cb;
        public UIntPtr CommitTotal;
        public UIntPtr CommitLimit;
        public UIntPtr CommitPeak;
        public UIntPtr PhysicalTotal;
        public UIntPtr PhysicalAvailable;
        public UIntPtr SystemCache;
        public UIntPtr KernelTotal;
        public UIntPtr KernelPaged;
        public UIntPtr KernelNonpaged;
        public UIntPtr PageSize;
        public uint HandleCount;
        public uint ProcessCount;
        public uint ThreadCount;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);

    [DllImport("psapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetPerformanceInfo(out PERFORMANCE_INFORMATION pPerformanceInformation, uint cb);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DEVMODEW
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion;
        public short dmDriverVersion;
        public short dmSize;
        public short dmDriverExtra;
        public int dmFields;
        public int dmPositionX;
        public int dmPositionY;
        public int dmDisplayOrientation;
        public int dmDisplayFixedOutput;
        public short dmColor;
        public short dmDuplex;
        public short dmYResolution;
        public short dmTTOption;
        public short dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel;
        public int dmPelsWidth;
        public int dmPelsHeight;
        public int dmDisplayFlags;
        public int dmDisplayFrequency;
        public int dmICMMethod;
        public int dmICMIntent;
        public int dmMediaType;
        public int dmDitherType;
        public int dmReserved1;
        public int dmReserved2;
        public int dmPanningWidth;
        public int dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettingsW(string? deviceName, int modeNum, ref DEVMODEW devMode);

    // ---------- Consultas ----------
    public static string PrimaryScreenSize() => $"{GetSystemMetrics(0)}x{GetSystemMetrics(1)}";

    /// <summary>Resolução nativa e taxa de atualização do monitor principal (pixels reais).</summary>
    public static (int Width, int Height, int Hz) PrimaryDisplay()
    {
        try
        {
            var dm = new DEVMODEW { dmSize = (short)Marshal.SizeOf<DEVMODEW>() };
            if (EnumDisplaySettingsW(null, -1, ref dm) && dm.dmPelsWidth > 0 && dm.dmPelsHeight > 0)
                return (dm.dmPelsWidth, dm.dmPelsHeight, dm.dmDisplayFrequency);
        }
        catch { }

        return (GetSystemMetrics(0), GetSystemMetrics(1), 0);
    }

    public static MemoryInfo GetMemory()
    {
        ulong totalPhys = 0, availPhys = 0;
        try
        {
            var ms = new MEMORYSTATUSEX();
            if (GlobalMemoryStatusEx(ms))
            {
                totalPhys = ms.ullTotalPhys;
                availPhys = ms.ullAvailPhys;
            }
        }
        catch { }

        double commitLimit = 0, commitUsed = 0;
        try
        {
            if (GetPerformanceInfo(out var pi, (uint)Marshal.SizeOf<PERFORMANCE_INFORMATION>()))
            {
                ulong page = pi.PageSize.ToUInt64();
                commitLimit = pi.CommitLimit.ToUInt64() * page / 1024d / 1024d / 1024d;
                commitUsed = pi.CommitTotal.ToUInt64() * page / 1024d / 1024d / 1024d;
            }
        }
        catch { }

        const double gb = 1024d * 1024d * 1024d;
        return new MemoryInfo(
            commitUsed,
            commitLimit,
            Math.Max(0, commitLimit - commitUsed),
            (totalPhys - availPhys) / gb,
            totalPhys / gb,
            availPhys / gb);
    }

    public static PagefileInfo GetPagefile()
    {
        var name = @"C:\pagefile.sys";
        var initial = 0;
        var max = 0;

        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management");

            if (key?.GetValue("PagingFiles") is string[] entries && entries.Length > 0)
            {
                var parts = entries[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 1) name = parts[0];
                if (parts.Length >= 2 && int.TryParse(parts[1], out var i)) initial = i;
                if (parts.Length >= 3 && int.TryParse(parts[2], out var m)) max = m;
            }
        }
        catch { }

        return new PagefileInfo(name, initial, max);
    }

    public static bool? HagsEnabled()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers");
            return key?.GetValue("HwSchMode") is int mode ? mode == 2 : null;
        }
        catch { return null; }
    }

    public static GpuInfo? QueryGpu()
    {
        try
        {
            var psi = new ProcessStartInfo("nvidia-smi",
                "--query-gpu=name,driver_version,memory.used,memory.total,utilization.gpu,temperature.gpu,power.draw --format=csv,noheader,nounits")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var p = Process.Start(psi);
            if (p == null) return null;

            var output = p.StandardOutput.ReadToEnd();
            p.WaitForExit(5000);

            var line = output.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            if (string.IsNullOrWhiteSpace(line)) return null;

            var parts = line.Split(',').Select(x => x.Trim()).ToArray();
            if (parts.Length < 5) return null;

            return new GpuInfo
            {
                Name = parts[0],
                Driver = parts[1],
                UsedMb = ParseNum(parts[2]),
                TotalMb = ParseNum(parts[3]),
                Util = ParseNum(parts[4]),
                Temp = parts.Length > 5 ? ParseNum(parts[5]) : 0,
                Power = parts.Length > 6 ? ParseNum(parts[6]) : 0
            };
        }
        catch { return null; }
    }

    public static bool NeuralModelInstalled(string runtimeRoot) =>
        !string.IsNullOrWhiteSpace(runtimeRoot) &&
        File.Exists(Path.Combine(runtimeRoot, "dlss", "nvngx_dlssnr.dll"));

    /// <summary>Versão do runtime do BRLauncher: marcador BRLauncher-runtime.version, recursos do exe ou CHANGELOG (legado).</summary>
    public static string? RuntimeVersion(string runtimeRoot)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(runtimeRoot)) return null;
            var exe = Path.Combine(runtimeRoot, GameRunner.RuntimeExeName);
            if (!File.Exists(exe)) exe = Path.Combine(runtimeRoot, LegacyMigrationService.LegacyExeName);
            if (!File.Exists(exe)) return null;

            var marker = Path.Combine(runtimeRoot, "BRLauncher-runtime.version");
            if (File.Exists(marker))
            {
                var text = File.ReadAllText(marker).Trim();
                if (text.Length is > 0 and <= 24) return text;
            }

            var v = FileVersionInfo.GetVersionInfo(exe);
            if (!string.IsNullOrWhiteSpace(v.FileVersion)) return v.FileVersion;

            var changelog = Path.Combine(runtimeRoot, "CHANGELOG.md");
            if (File.Exists(changelog))
            {
                foreach (var line in File.ReadLines(changelog).Take(40))
                {
                    if (!line.StartsWith("## ")) continue;
                    var m = System.Text.RegularExpressions.Regex.Match(line, @"(\d+\.\d+\.\d+)");
                    if (m.Success) return m.Groups[1].Value;
                }
            }
            return null;
        }
        catch { return null; }
    }

    private static double ParseNum(string s) =>
        double.TryParse(s, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0;
}
