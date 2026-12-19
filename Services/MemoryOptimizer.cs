using System.Diagnostics;
using System.Runtime.InteropServices;
namespace Gta6Launcher.Services;
/// <summary>Libera apenas memória ociosa do próprio launcher; nunca força o jogo a paginar.</summary>
public static class MemoryOptimizer
{
    [DllImport("psapi.dll", SetLastError = true)]
    private static extern bool EmptyWorkingSet(IntPtr hProcess);
    public sealed record Result(long BeforeBytes, long AfterBytes, bool Trimmed);
    public static Result OptimizeLauncher()
    {
        using var process = Process.GetCurrentProcess();
        process.Refresh();
        var before = process.WorkingSet64;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
        var trimmed = EmptyWorkingSet(process.Handle);
        process.Refresh();
        return new Result(before, process.WorkingSet64, trimmed);
    }
    public static string Format(Result r)
    {
        var delta = Math.Max(0, r.BeforeBytes - r.AfterBytes) / 1024d / 1024d;
        return delta >= 1 ? $"{delta:0} MB liberados do launcher" : "launcher já estava otimizado";
    }
}
