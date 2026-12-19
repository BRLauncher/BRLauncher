using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace Gta6Launcher.Services;

public enum RuntimeState { Ok, Missing, Broken }

public sealed record RuntimeFile(string Name, string Sha256);

public sealed class RuntimeComponent
{
    public required string Id { get; init; }
    public required string Label { get; init; }
    public string Folder { get; init; } = "";
    public string? Signer { get; init; }
    public required RuntimeFile[] Files { get; init; }
    public bool Required { get; init; } = true;
    public string Note { get; init; } = "";
}

public sealed record RuntimeStatus(RuntimeComponent Component, RuntimeState State, int OkCount, string Detail);

/// <summary>
/// Componentes do runtime do BRLauncher (mesmo manifesto de scripts/get-runtimes.ps1 do upstream,
/// GPL-3.0-or-later; créditos no README.md). Verifica por SHA-256 e instala/repara com o script
/// embutido no BRLauncher.
/// </summary>
public static class RuntimesService
{
    public static string ScriptPath => Path.Combine(AppPaths.DataDir, "get-runtimes.ps1");
    public static string LicensePath => Path.Combine(AppPaths.DataDir, "Runtime-LICENSE.txt");

    private static RuntimeFile F(string n, string h) => new(n, h);

    public static IReadOnlyList<RuntimeComponent> Components { get; } = new List<RuntimeComponent>
    {
        new() { Id = "D3D12", Label = "Microsoft Direct3D 12 Agility SDK 1.620.2", Folder = "D3D12", Signer = "Microsoft Corporation",
            Files = new[] { F("D3D12Core.dll", "70A6D47D335B4A15180544C01A35B84474522A369DC582D85FE057313A3AEAA0"),
                            F("LICENSE.txt", "C30B054818F141F016901BBB6260069BED3BDB0EE30BBAD52F389258EC1A50AF"),
                            F("LICENSE-CODE.txt", "903DF5512F7D02609FED0C780A9B704F5A3EEB6E4D84EBE42A29845C81899A3C") } },
        new() { Id = "DLSS", Label = "NVIDIA DLSS 310.9.16", Folder = "dlss", Signer = "NVIDIA Corporation",
            Files = new[] { F("nvngx_dlss.dll", "D00B5B0AB29C3CA101B70C3A5ECB3A01B7EF33766A3383A28A18623083E6123E"),
                            F("LICENSE.txt", "D4216E39EBEF5F9B50A6712EBB37BEEB5379862A67733A9999C651F21592AAF0") } },
        new() { Id = "DLSSRR", Label = "NVIDIA DLSS Ray Reconstruction 310.9.16", Folder = "dlss", Signer = "NVIDIA Corporation", Required = false,
            Files = new[] { F("nvngx_dlssd.dll", "b49435ae346f227feafe7bbe937d88277ea0ee7323975ec06488f377fdb46cee") } },
        new() { Id = "DLSSLATEWARP", Label = "NVIDIA Reflex 2 Frame Warp 310.7", Folder = "dlss", Signer = "NVIDIA Corporation", Required = false,
            Files = new[] { F("nvngx_latewarp.dll", "4cd075c1602458f731480db39c8c84965fb15c36e77c5ecc3304a6c199a893d2") } },
        new() { Id = "DLSSINT8", Label = "DLSS INT8 Accelerator 0.4.3-bugfix2", Folder = "dlss-int8", Required = false,
            Files = new[]
            {
                F("dlssg_sm86.dll", "898190fe1521027cd6b3a2a881a2558a993be7dbf9c94ec90c6128e36f634a56"),
                F("dlssg_sm86/backend/sm86_backend.dll", "2e73ff16db16cf75bd9aecfdbe918520c112db4595572602bab0be311e472fdb"),
                F("dlssg_sm86/kernels/fg_kernels.dll", "1b98a185873edefbfac0fbc2874b1da85289b84c963d340f87c7cc5e7eaff7b3"),
                F("dlssg_sm86/runtime/nvngx_dlssg.dll", "cadee1aa6db3907babdc3285da2aebc4553d92b89c38ba3eae8abd8bba1bea72"),
                F("dlssg_sm86/sr/nvngx_dlss.dll", "858ccff96360c3098db9264cd6f13d04a027e09b6ce7ad5bbc297570e824b4f2"),
                F("dlssg_sm86/sr/sr_kernels.dll", "da77fb2ee39137145545511b68a179c85942b32615ddc615dcc4807a9c48801c"),
                F("dlssg_sm86/rr/nvngx_dlssd.dll", "8be37e0da7a04852a84e45315f7d231ca59a3c3c71f6b4ea9680e883966b3cbf"),
                F("dlssg_sm86/rr/rr_kernels.dll", "66450c1e516c8341323adb95eb4b872b8165ee6bec0edc0c7919368c94d4cc7a"),
                F("THIRD_PARTY_NOTICES.txt", "4963071aad4988b4b2323a35eb36ae0fbb23faba3d50be03cf0d85313f5206b9")
            } },
        new() { Id = "Streamline", Label = "NVIDIA Streamline 2.14.16", Folder = "streamline", Signer = "NVIDIA Corporation",
            Files = new[]
            {
                F("sl.interposer.dll", "B1D7395AEBD7B9722841D64DCF7433680020B6A8E421F851C16D5BA0C2182EDF"),
                F("sl.common.dll", "38EEA3B4209AFC455636EA372B5933D65FCC13BECEC6C84D101DCFC4D8648F75"),
                F("sl.dlss_g.dll", "3ED9538DF724993BEA8A050195A6A78B9C8C8A566D5B05ADE477AAB3C390E90F"),
                F("sl.reflex.dll", "443577E869352436FF7EC8F4D9C90418D3E95368436CE219261E0F4F07A38122"),
                F("sl.pcl.dll", "5698C38E722318681F215C9FE68E45B9BEDD51378ACC699D8EEE26E961E57770"),
                F("nvngx_dlssg.dll", "8D59D49B36410DD6B62FEF2503A5871D347415BD85D943FA0848563A95DD50C7"),
                F("license.txt", "7B6F23E7D6F3AD6292F9308D2B42CDC3D82AE4E9B2ABB55F230279D83BEDD43D"),
                F("3rd-party-licenses.md", "CB251639994465F31D2178C16ACEDF1FF4F9CEF1C370A09782ED36D4C86C1DCA"),
                F("nvngx_dlss.license.txt", "3027F23CA5A46DD9CB8183FBD522983A86F64D7DAAC5982912BF9F214671F294"),
                F("reflex.license.txt", "EBF83C07FB3B2939908C3795D887AFDE3161C89A28BA391724EFC784CE1BDABE")
            } },
        new() { Id = "MFG", Label = "Universal MFG-Unlocker 1.7.3 (dashdogy/MFG-Unlocker)", Folder = "mfg",
            Files = new[] { F("MFGUnlocker.dll", "AE31D1D40AD47C017E7A61C94B40EE828475EBC544BF4A84711C70B7FA46DB7C") } },
        new() { Id = "FSR", Label = "AMD FidelityFX SDK 2.4.0", Folder = "fsr", Signer = "Advanced Micro Devices",
            Files = new[]
            {
                F("amd_fidelityfx_loader_dx12.dll", "E2191D3C0828BE45EB8AFFD4E3EC0378F2293ADC345B772A7170EDCF3B021ECB"),
                F("amd_fidelityfx_upscaler_dx12.dll", "AAD4FCCCCB29084A655F9A4F9F613BD22C8C03FB4A0F8840148CC6543B4CCACE"),
                F("amd_fidelityfx_framegeneration_dx12.dll", "E6843252F58B0341A0D80F6A20BC0D840643EE95BC48C22CAC08745344577BB6"),
                F("LICENSE.md", "32357259B965D6A8001E9E508BA60EDA6034027C5923A7D226FFBAFF813C2BFB")
            } },
        new() { Id = "XeSS", Label = "Intel XeSS SDK 3.0.2", Folder = "xess", Signer = "Intel Corporation",
            Files = new[]
            {
                F("libxess.dll", "251659DD84A3E84DE67C886A4186E01F3ECA49B00641906FE38BB6B807E5D5B7"),
                F("libxess_fg.dll", "EC5E0C65E075570C6EDE72618BB666D0BE0C2E10B2EA9762C0FE8CB8E375AB27"),
                F("libxell.dll", "D2030DCD694FDA8F2EC7E044B13E6DB8F0B56D4BA9113A5EFAD334E3F3DED8C7"),
                F("LICENSE.txt", "784BE42C39A4A4D03CF85D88E15E59D75828FCA773CE45B8DBFFFBD7EAF208DF")
            } },
        new() { Id = "SDL3", Label = "SDL3 3.4.20", Folder = "",
            Files = new[] { F("SDL3.dll", "66844F10251CC1C10619ED5D8E4E3224F564900EE6D69BA87D63DE782ADDAE40"),
                            F("sdl3-license.txt", "1C040B8271B37E5076359F8FD54240E371114112924D2DF81EF87C7D6A1DFDFD") } }
    };

    /// <summary>Extrai o script oficial e a licença GPL para Dados\ (sempre atualiza com a versão do exe).</summary>
    public static void EnsureFiles()
    {
        Directory.CreateDirectory(AppPaths.DataDir);
        Extract("get-runtimes.ps1", ScriptPath);
        Extract("Runtime-LICENSE.txt", LicensePath);

        // remove o nome antigo da licença (Dados\VODKA-LICENSE.txt) de instalações anteriores
        try
        {
            var legacy = Path.Combine(AppPaths.DataDir, LegacyMigrationService.LegacyLicenseName);
            if (File.Exists(legacy)) File.Delete(legacy);
        }
        catch { /* se estiver em uso, fica para a próxima abertura */ }
    }

    private static void Extract(string suffix, string target)
    {
        try
        {
            var asm = Assembly.GetExecutingAssembly();
            var name = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
            if (name == null) return;
            using var stream = asm.GetManifestResourceStream(name);
            if (stream == null) return;
            var current = File.Exists(target) ? File.ReadAllText(target) : null;
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var text = reader.ReadToEnd();
            if (current == text) return;
            File.WriteAllText(target, text, new UTF8Encoding(false));
        }
        catch { /* não impede o app de abrir */ }
    }

    public static async Task<List<RuntimeStatus>> VerifyAllAsync(string root, IProgress<string>? progress = null)
    {
        var results = new List<RuntimeStatus>();
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
        {
            foreach (var c in Components)
            {
                results.Add(new RuntimeStatus(c, RuntimeState.Missing, 0, "Pasta do runtime não configurada."));
                progress?.Report(c.Id);
            }
            return results;
        }
        // reporta componente a componente, em tempo real, para a tela de Tarefas
        var statuses = await Task.Run(() =>
        {
            var list = new List<RuntimeStatus>(Components.Count);
            foreach (var c in Components)
            {
                list.Add(VerifyOne(root, c));
                progress?.Report(c.Id);
            }
            return list;
        });
        return statuses;
    }

    public static RuntimeStatus VerifyOne(string root, RuntimeComponent c)
    {
        var dir = string.IsNullOrEmpty(c.Folder) ? root : Path.Combine(root, c.Folder);
        int ok = 0, present = 0;
        string? firstProblem = null;
        foreach (var f in c.Files)
        {
            var path = Path.Combine(dir, f.Name.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path)) { firstProblem ??= $"falta {f.Name}"; continue; }
            present++;
            if (string.Equals(Hash(path), f.Sha256, StringComparison.OrdinalIgnoreCase)) ok++;
            else firstProblem ??= $"{f.Name} não bate com o SHA-256";
        }
        var state = ok == c.Files.Length ? RuntimeState.Ok
            : present == 0 ? RuntimeState.Missing
            : RuntimeState.Broken;
        var detail = state == RuntimeState.Ok
            ? $"{c.Files.Length} arquivos verificados"
            : firstProblem + (ok > 0 ? $" · {ok}/{c.Files.Length} OK" : "");
        return new RuntimeStatus(c, state, ok, detail);
    }

    public static string Hash(string path)
    {
        using var sha = SHA256.Create();
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 20);
        return Convert.ToHexString(sha.ComputeHash(fs));
    }

    /// <summary>Inicia o script oficial: powershell -File get-runtimes.ps1 -Destination &lt;root&gt; -Components a,b,c (stdout/stderr redirecionados).</summary>
    public static Process StartInstall(string root, IEnumerable<string> ids)
    {
        EnsureFiles();
        if (!File.Exists(ScriptPath))
            throw new FileNotFoundException("get-runtimes.ps1 não encontrado.", ScriptPath);

        var psi = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = AppPaths.DataDir
        };
        psi.ArgumentList.Add("-NoProfile");
        psi.ArgumentList.Add("-NonInteractive");
        psi.ArgumentList.Add("-ExecutionPolicy");
        psi.ArgumentList.Add("Bypass");
        psi.ArgumentList.Add("-File");
        psi.ArgumentList.Add(ScriptPath);
        psi.ArgumentList.Add("-Destination");
        psi.ArgumentList.Add(root);
        psi.ArgumentList.Add("-Components");
        psi.ArgumentList.Add(string.Join(',', ids));
        var p = Process.Start(psi) ?? throw new InvalidOperationException("Não foi possível iniciar o PowerShell.");
        return p;
    }
}
