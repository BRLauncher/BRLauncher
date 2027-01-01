using Path = System.IO.Path;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using Gta6Launcher.Models;
using Gta6Launcher.Services;

namespace Gta6Launcher;

public partial class MainWindow : Window
{
    private readonly LauncherConfig _cfg;
    private readonly DispatcherTimer _statsTimer;
    private readonly DispatcherTimer _logTimer;
    private readonly DispatcherTimer _wheelInputTimer;
    private readonly DispatcherTimer _tasksTimer;
    private readonly DispatcherTimer _updateTimer;
    private readonly WheelInputReader _wheelReader = new();
    private readonly ToggleButton[] _nav;
    private readonly FrameworkElement[] _pages;
    private long _tasksVersion = -1;
    private string _logRaw = "";
    private bool _loadedOnce;
    private bool _scanning;
    private string _dlssText = "";
    private bool _setupBusy;
    private bool _runtimesBusy;
    private bool _runtimesVerified;
    private bool _modsLibraryBusy;
    private readonly bool _isSelfTest = Environment.GetCommandLineArgs().Contains("--selftest");
    private readonly List<double> _fpsSamples = new();
    private const int FpsHistoryCapacity = 60;
    private bool _telemetryPreview;
    private readonly Dictionary<string, CheckBox> _runtimeChecks = new();
    // atualizações automáticas (BRLauncher + runtime do jogo)
    private bool _uiReady;
    private bool _loadingConfigUi;
    private bool _updateCheckRunning;
    private bool _updatesBusy;
    private bool _runtimeUpdating;
    private bool _runtimeAutoPending;
    private bool _closingForUpdate;
    private LauncherUpdateInfo? _launcherUpdate;
    private RuntimeUpdateInfo? _runtimeUpdate;
    private string? _stagedLauncher;
    private ShaderPrepRun? _prepRun;
    // Overlay em jogo: F9 (desempenho) / F10 (ajustes) são tratados nativamente pelo
    // BRLauncherGame.exe; o launcher não registra atalho global (o F9 do Menyoo é
    // desligado em RuntimeTweaksService para F9 ficar exclusivo da overlay).

    public MainWindow()
    {
        InitializeComponent();

        _nav = new ToggleButton[] { NavHome, NavGraphics, NavPerf, NavRuntimes, NavMods, NavAdvanced, NavLogs, NavSettings, NavWheel, NavThemes, NavTasks };
        _pages = new FrameworkElement[] { PageHome, PageGraphics, PagePerf, PageRuntimes, PageMods, PageAdvanced, PageLogs, PageSettings, PageWheel, PageThemes, PageTasks };

        // Vice Command (Neon Vice): herói e cartões são planos (sem cena 3D nem tilt)
        _cfg = LauncherConfig.Load();
        ThemeService.ApplyFromConfig(_cfg);
        BuildThemeUi();
        LoadConfigIntoUi();
        LoadGraphicsIntoUi();

        _statsTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _statsTimer.Tick += (_, _) => { RefreshStats(); TryStartPendingRuntimeUpdate(); };

        _logTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        // 16 ms (~60 Hz): acompanha a rotação do HORI Force com fluidez
        _wheelInputTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _wheelInputTimer.Tick += (_, _) => RefreshWheelInput();
        _tasksTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _tasksTimer.Tick += (_, _) => RefreshTasksTick();
        _logTimer.Tick += (_, _) => RefreshLogs();
        _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(6) };
        _updateTimer.Tick += (_, _) => _ = AutoCheckUpdatesAsync(allowApplyLauncher: false);

        Loaded += OnLoaded;
        Closing += (_, _) =>
        {
            _cfg.Save();
            _statsTimer.Stop();
            _logTimer.Stop();
            _wheelInputTimer.Stop();
            _tasksTimer.Stop();
            _updateTimer.Stop();
        };
        StateChanged += (_, _) => MaxButton.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
        _uiReady = true;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _loadedOnce = true;

        // mantém a pasta Perfis\ sempre igual aos perfis desta versão
        SettingsService.ExportProfileFiles(AppPaths.ProfilesDir);
        PortWatchLabService.ExportLabProfile(AppPaths.ProfilesDir);

        ShowLastScan();
        RefreshStats();
        RefreshLogs();
        RefreshProfileChart();
        try { RuntimesService.EnsureFiles(); } catch { }
        LoadAdvancedIntoUi();
        _ = RefreshSetupAsync();
        _statsTimer.Start();
        _logTimer.Start();
        _wheelInputTimer.Start();
        _tasksTimer.Start();
        Fx.PlayEnter(PageHome, 7, 18);
        // ajustes de compatibilidade no runtime/mods (câmera 1ª pessoa sem conflito, menu Kerosene em F4, F9 só overlay)
        RuntimeTweaksService.Apply(_cfg);
        if (_isSelfTest)
        {
            IntroOverlay.Visibility = Visibility.Collapsed;
            _ = SelfTestAsync();
        }
        else
        {
            _ = PlayIntroAsync();
            ApplyUpdateSchedule();
            if (_cfg.AutoCheckUpdates) _ = AutoCheckUpdatesAsync(allowApplyLauncher: true, delayMs: 3500);
        }
    }
    /// <summary>Percorre todas as páginas, registra erros e salva capturas (BRLauncher.exe --selftest).</summary>
    private async Task PlayIntroAsync()
    {
        try
        {
            var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
            IntroLogo.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(650)) { EasingFunction = ease });
            IntroLogo.RenderTransform.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, new System.Windows.Media.Animation.DoubleAnimation(0.82, 1.0, TimeSpan.FromMilliseconds(900)) { EasingFunction = ease });
            IntroLogo.RenderTransform.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, new System.Windows.Media.Animation.DoubleAnimation(0.82, 1.0, TimeSpan.FromMilliseconds(900)) { EasingFunction = ease });
            IntroSubtitle.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(700)) { BeginTime = TimeSpan.FromMilliseconds(300), EasingFunction = ease });
            IntroStatus.Text = "CARREGANDO O RUNTIME BRLAUNCHER · 1.8";
            IntroLine.BeginAnimation(WidthProperty, new System.Windows.Media.Animation.DoubleAnimation(20, 360, TimeSpan.FromMilliseconds(1100)) { BeginTime = TimeSpan.FromMilliseconds(250), EasingFunction = ease });
            await Task.Delay(2100);
            var fade = new System.Windows.Media.Animation.DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(520)) { EasingFunction = ease };
            fade.Completed += (_, _) => IntroOverlay.Visibility = Visibility.Collapsed;
            IntroOverlay.BeginAnimation(OpacityProperty, fade);
        }
        catch { IntroOverlay.Visibility = Visibility.Collapsed; }
    }
    private async Task SelfTestAsync()
    {
        var log = new System.Text.StringBuilder();
        var dir = AppPaths.DataDir;
        try { Directory.CreateDirectory(dir); } catch { }
        log.AppendLine($"BRLauncher selftest {DateTime.Now:u}");
        await Task.Delay(1500);
        PrepareTelemetryPreview();
        var names = new[] { "Início", "Gráficos", "PC Setup", "Runtimes", "Mods", "Avançado", "Logs", "Configurações", "Volante", "Temas", "Tarefas" };
        void Shot(string fileName)
        {
            var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)ActualWidth, (int)ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            bmp.Render(this);
            var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
            using var fs = File.Create(Path.Combine(dir, fileName));
            enc.Save(fs);
        }
        for (int i = 0; i < _pages.Length; i++)
        {
            try
            {
                NavigateTo(i);
                var t0 = PageTitle.Text;
                await Task.Delay(i is 2 or 3 ? 4000 : 2000);
                var sb = new System.Text.StringBuilder();
                foreach (var nm in new[] { "SetupStatus", "SetupList", "PrepStatus", "RuntimesStatus", "ModsLibraryStatus", "ModsStatus", "AdvancedStatus", "WheelAsiStatus", "WheelFolderStatus", "WheelToggleButton", "TasksSummaryText", "TasksList" })
                    if (FindName(nm) is FrameworkElement fe)
                        sb.Append($"{nm}={(fe is System.Windows.Controls.TextBlock tb ? tb.Text : fe is Panel pn ? pn.Children.Count + " itens" : "?")}; ");
                log.AppendLine($"    conteúdo: {sb}");
                Shot($"selftest_{i}.png");
                if (i == 0)
                {
                    // novos menus do Início: seleção do Jogar e seleção de shaders
                    ToggleHomeMenu(PlayMenuOverlay);
                    await Task.Delay(300);
                    Shot("selftest_0b.png");
                    ToggleHomeMenu(ShaderMenuOverlay);
                    await Task.Delay(300);
                    Shot("selftest_0c.png");
                    CloseHomeMenus();
                }
                if (i == 7)
                {
                    // rodapé de Configurações (cartão de atualizações)
                    PageSettings.ScrollToVerticalOffset(PageSettings.ScrollableHeight);
                    await Task.Delay(450);
                    Shot("selftest_7b.png");
                }
                log.AppendLine($"[{i}] {names[i]}: OK (título '{PageTitle.Text}')");
            }
            catch (Exception ex) { log.AppendLine($"[{i}] {names[i]}: ERRO {ex.GetType().Name}: {ex.Message}"); }
        }
        try
        {
            var branded = GameRunner.LaunchExe(_cfg);
            var original = GameRunner.RuntimeExe(_cfg);
            bool same = branded != null && original != null && File.Exists(branded) && File.Exists(original) &&
                        Path.GetFileName(branded).Equals("BRLauncherGame.exe", StringComparison.OrdinalIgnoreCase) &&
                        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(branded))) ==
                        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(original)));
            log.AppendLine($"nome-processo: {(same ? "OK" : "FALHA")} (BRLauncherGame.exe é o executável do runtime; janela = {GameRunner.WindowTitle})");
        }
        catch (Exception ex) { log.AppendLine("nome-processo: ERRO " + ex.GetType().Name + ": " + ex.Message); }
        try
        {
            var (uok, udetail) = UpdateService.SelfTest();
            log.AppendLine($"atualizacoes: {(uok ? "OK" : "FALHA")} ({udetail})");
        }
        catch (Exception ex) { log.AppendLine("atualizacoes: ERRO " + ex.GetType().Name + ": " + ex.Message); }
        try
        {
            var (pmOk, pmDetail) = ProfileMetrics.SelfTest();
            var chartSamples = PerfFpsChart?.Values?.Count ?? 0;
            var chartProfiles = PerfProfileChart?.Metrics?.Count ?? 0;
            var chartsOk = chartSamples > 0 && chartProfiles == SettingsService.Profiles.Length &&
                           HomeFpsSpark?.Values?.Count == chartSamples &&
                           PerfFpsNow.Text != "—" && PerfFpsAvg.Text != "—" && PerfFpsMin.Text != "—" &&
                           PerfFpsMax.Text != "—" && PerfFpsMs.Text != "—";
            var ok = pmOk && chartsOk;
            log.AppendLine($"telemetria: {(ok ? "OK" : "FALHA")} (gráfico FPS={chartSamples} amostras de prévia · atual {PerfFpsNow.Text} · média {PerfFpsAvg.Text} · mín {PerfFpsMin.Text} · máx {PerfFpsMax.Text} · frame {PerfFpsMs.Text}; gráfico de perfis={chartProfiles}; {pmDetail})");
        }
        catch (Exception ex) { log.AppendLine("telemetria: ERRO " + ex.GetType().Name + ": " + ex.Message); }
        try
        {
            // Vice Command (Neon Vice): botão JOGAR largo no painel de ações, dois botões secundários lado a lado
            // (ATUALIZAR / Carregar shaders) e "Parar jogo" só aparece com o jogo em execução.
            var upPos = HomeUpdateButton.TranslatePoint(new Point(0, 0), PageHome);
            var shPos = HomeShaderButton.TranslatePoint(new Point(0, 0), PageHome);
            var sideBySide = Math.Abs(upPos.Y - shPos.Y) < 1 && shPos.X > upPos.X + 20;
            var miniEqual = Math.Abs(HomeUpdateButton.ActualWidth - HomeShaderButton.ActualWidth) < 2;
            var playWide = PlayButton.ActualWidth > 200 && PlayButton.ActualWidth > HomeUpdateButton.ActualWidth * 1.6;
            var heightsOk = Math.Abs(PlayButton.ActualHeight - 50) < 2 &&
                            Math.Abs(HomeUpdateButton.ActualHeight - 35) < 2 &&
                            Math.Abs(HomeShaderButton.ActualHeight - 35) < 2;
            var stopIdle = StopButton.Visibility != Visibility.Visible || StopButton.ActualWidth < 1;
            var layoutOk = sideBySide && miniEqual && playWide && heightsOk && stopIdle;
            ToggleHomeMenu(PlayMenuOverlay);
            var open1 = PlayMenuOverlay.Visibility == Visibility.Visible && ShaderMenuOverlay.Visibility == Visibility.Collapsed;
            ToggleHomeMenu(ShaderMenuOverlay);
            var open2 = ShaderMenuOverlay.Visibility == Visibility.Visible && PlayMenuOverlay.Visibility == Visibility.Collapsed;
            CloseHomeMenus();
            var closed = PlayMenuOverlay.Visibility == Visibility.Collapsed && ShaderMenuOverlay.Visibility == Visibility.Collapsed;
            var ok = layoutOk && open1 && open2 && closed && HomeStatus != null;
            log.AppendLine($"inicio: {(ok ? "OK" : "FALHA")} (layout Jogar {PlayButton.ActualWidth:0}×{PlayButton.ActualHeight:0} + Atualizar {HomeUpdateButton.ActualWidth:0}×{HomeUpdateButton.ActualHeight:0} + Shaders {HomeShaderButton.ActualWidth:0}×{HomeShaderButton.ActualHeight:0}, lado a lado={sideBySide}, iguais={miniEqual}, Parar oculto={stopIdle}; menu Jogar={open1}, menu Shaders={open2}, fecham={closed})");
        }
        catch (Exception ex) { log.AppendLine("inicio: ERRO " + ex.GetType().Name + ": " + ex.Message); }
        try
        {
            var (tok, tdetail) = RuntimeTweaksService.SelfTest(_cfg);
            log.AppendLine($"camera: {(tok ? "OK" : "FALHA")} ({tdetail})");
        }
        catch (Exception ex) { log.AppendLine("camera: ERRO " + ex.GetType().Name + ": " + ex.Message); }
        try
        {
            var exe = GameRunner.LaunchExe(_cfg);
            var custom = GameRunner.HasCustomOverlay(_cfg.RuntimeRoot);
            var brand = System.Text.Encoding.UTF8.GetBytes("BR LAUNCHER");
            var exeHasBrand = exe != null && File.Exists(exe) &&
                              File.ReadAllBytes(exe).AsSpan().IndexOf(brand) >= 0;
            var spec = ThemeService.GetOverlayThemeSpec(_cfg);
            var expectedAccent = "accent=" + (_cfg.ThemePreset == "custom"
                ? ThemeService.ToHex(ThemeService.TryParseColor(_cfg.ThemeAccent) ?? ThemeService.Default.Accent)
                : ThemeService.ToHex(ThemeService.FindPreset(_cfg.ThemePreset).Accent)).ToLowerInvariant();
            var specOk = spec.StartsWith("brlauncher;", StringComparison.Ordinal) &&
                         spec.Contains("bg=#05030f", StringComparison.Ordinal) &&
                         spec.Contains(expectedAccent, StringComparison.Ordinal) &&
                         GameRunner.OverlayThemeSpec.Contains("accent=#ff2e9a", StringComparison.Ordinal);
            var ok = custom && exeHasBrand && specOk;
            log.AppendLine($"overlay: {(ok ? "OK" : "FALHA")} (marca própria={custom}, ícone/título BR LAUNCHER={exeHasBrand}, cores do tema {_cfg.ThemePreset}={specOk}, posição={_cfg.OverlayPosition}, opacidade={_cfg.OverlayOpacity}%, menu={_cfg.OverlayMenuScale}%)");
        }
        catch (Exception ex) { log.AppendLine("overlay: ERRO " + ex.GetType().Name + ": " + ex.Message); }
        try
        {
            var probe = new LauncherConfig
            {
                RuntimeRoot = _cfg.RuntimeRoot,
                DataDir = _cfg.DataDir,
                CacheDir = _cfg.CacheDir,
                RainFix = true,
                RawReflections = true,
                AnisoFilter = "8x",
                UltrawidePlane = true
            };
            var psi = GameRunner.NewRuntimeStart(probe);
            GameRunner.ApplyCommon(psi, probe);
            var rawOk = psi.Environment.TryGetValue("LARP_RR_RAW", out var raw) && raw == "1";
            var anisoOk = psi.Environment.TryGetValue("LARP_ANISO", out var aniso) && aniso == "8x" &&
                          psi.Environment.TryGetValue("LARP_ANISO_16", out var anisoLegacy) && anisoLegacy == "1";
            var uwOk = psi.Environment.TryGetValue("LARP_UW_MAP", out var uw) && uw == "plane";
            var rainOn = psi.Environment.TryGetValue("LARP_RAIN_FIX", out var rain1) && rain1 == "1";
            probe.RawReflections = false; probe.AnisoFilter = "off"; probe.UltrawidePlane = false; probe.RainFix = false;
            var psiOff = GameRunner.NewRuntimeStart(probe);
            GameRunner.ApplyCommon(psiOff, probe);
            var rawOffOk = !psiOff.Environment.ContainsKey("LARP_RR_RAW");
            var anisoOffOk = psiOff.Environment.TryGetValue("LARP_ANISO", out var aniso0) && aniso0 == "off" &&
                             psiOff.Environment.TryGetValue("LARP_ANISO_16", out var anisoLegacy0) && anisoLegacy0 == "0";
            var uwOffOk = !psiOff.Environment.ContainsKey("LARP_UW_MAP");
            var rainOff = psiOff.Environment.TryGetValue("LARP_RAIN_FIX", out var rain0) && rain0 == "0";
            var anisoRatiosOk = true;
            foreach (var ratio in new[] { "2x", "4x", "8x", "16x" })
            {
                probe.AnisoFilter = ratio;
                var psiRatio = GameRunner.NewRuntimeStart(probe);
                GameRunner.ApplyCommon(psiRatio, probe);
                anisoRatiosOk &= psiRatio.Environment.TryGetValue("LARP_ANISO", out var rv) && rv == ratio &&
                                 psiRatio.Environment.TryGetValue("LARP_ANISO_16", out var rl) && rl == "1";
            }
            probe.AnisoFilter = "16x";
            var managedOk = GameRunner.ManagedVars.Contains("LARP_RR_RAW") && GameRunner.ManagedVars.Contains("LARP_ANISO") && GameRunner.ManagedVars.Contains("LARP_ANISO_16") && GameRunner.ManagedVars.Contains("LARP_UW_MAP") && GameRunner.ManagedVars.Contains("LARP_RAIN_FIX");
            var switchesOk = RawReflectionsSwitch != null && AnisoFilterCombo != null && AnisoFilterCombo.Items.Count >= 5 && UltrawidePlaneSwitch != null;
            var ver = SystemInfo.RuntimeVersion(_cfg.RuntimeRoot) ?? "?";
            var ok = rawOk && anisoOk && anisoRatiosOk && uwOk && rainOn && rawOffOk && anisoOffOk && uwOffOk && rainOff && managedOk && switchesOk;
            log.AppendLine($"graficos-0.9: {(ok ? "OK" : "FALHA")} (LARP_RR_RAW={rawOk}/{rawOffOk}, LARP_ANISO=8x/off+2x..16x:{anisoOk}/{anisoOffOk}/{anisoRatiosOk}, LARP_UW_MAP=plane={uwOk}/{uwOffOk}, LARP_RAIN_FIX=1/0:{rainOn}/{rainOff}, protegidos={managedOk}, runtime={ver})");
        }
        catch (Exception ex) { log.AppendLine("graficos-0.9: ERRO " + ex.GetType().Name + ": " + ex.Message); }
        try
        {
            var sitePos = SideSiteButton.TranslatePoint(new Point(0, 0), this);
            var supportPos = SideSupportButton.TranslatePoint(new Point(0, 0), this);
            var tasksBottom = NavTasks.TranslatePoint(new Point(0, NavTasks.ActualHeight), this).Y;
            var statusTop = SideStatusCard.TranslatePoint(new Point(0, 0), this).Y;
            var siteBelowMenu = sitePos.Y >= tasksBottom - 1;
            var supportBelowMenu = supportPos.Y >= tasksBottom - 1;
            var sideBySide = Math.Abs(sitePos.Y - supportPos.Y) < 1 && supportPos.X > sitePos.X + 20;
            var fitsAboveStatus = sitePos.Y + SideSiteButton.ActualHeight <= statusTop + 1 &&
                                  supportPos.Y + SideSupportButton.ActualHeight <= statusTop + 1;
            var visible = SideSiteButton.IsVisible && SideSupportButton.IsVisible &&
                          SideSiteButton.ActualHeight > 0 && SideSupportButton.ActualHeight > 0;
            var ok = visible && siteBelowMenu && supportBelowMenu && sideBySide && fitsAboveStatus &&
                     SiteUrl == "https://br-launcher-boost.base44.app" && SupportUrl == "https://livepix.gg/brlauncher";
            log.AppendLine($"links: {(ok ? "OK" : "FALHA")} (site={SiteUrl}, apoio={SupportUrl}, abaixo-menu={siteBelowMenu}/{supportBelowMenu}, apoio-ao-lado-do-site={sideBySide}, cabe-acima-status={fitsAboveStatus})");
        }
        catch (Exception ex) { log.AppendLine("links: ERRO " + ex.GetType().Name + ": " + ex.Message); }
        try
        {
            var (jok, jdetail) = GameAssemblyService.SelfTest(_cfg);
            log.AppendLine($"juncao: {(jok ? "OK" : "FALHA")} ({jdetail})");
        }
        catch (Exception ex) { log.AppendLine("juncao: ERRO " + ex.GetType().Name + ": " + ex.Message); }
        try
        {
            var (mok, mdetail) = ModsLibraryService.SelfTest();
            log.AppendLine($"biblioteca-mods: {(mok ? "OK" : "FALHA")} ({mdetail})");
        }
        catch (Exception ex) { log.AppendLine("biblioteca-mods: ERRO " + ex.GetType().Name + ": " + ex.Message); }
        try
        {
            var (lok, ldetail) = PortWatchLabService.SelfTest();
            // LARP_RR_PRESET (0.9.2): sai com f/e/d e some no padrão; DLSS SR só aceita J/K/L/M (A–E voltam para default).
            var probe = new LauncherConfig { RrPreset = "e", DlssPreset = "K" };
            var psi = GameRunner.NewRuntimeStart(probe);
            GameRunner.ApplyCommon(psi, probe);
            var envOn = psi.Environment.TryGetValue("LARP_RR_PRESET", out var rrEnv) && rrEnv == "e" &&
                        psi.Environment.TryGetValue("LARP_DLSS_PRESET", out var dpEnv) && dpEnv == "K";
            probe.RrPreset = "default"; probe.DlssPreset = "default";
            var psiOff = GameRunner.NewRuntimeStart(probe);
            GameRunner.ApplyCommon(psiOff, probe);
            var envOff = !psiOff.Environment.ContainsKey("LARP_RR_PRESET") && !psiOff.Environment.ContainsKey("LARP_DLSS_PRESET");
            var sanitize = new LauncherConfig { DlssPreset = "e", RrPreset = "F" };
            sanitize.Sanitize();
            var sanitizeOk = sanitize.DlssPreset == "default" && sanitize.RrPreset == "f";
            var combosOk = DlssPresetCombo != null && DlssPresetCombo.Items.Count == 5 && RrPresetCombo != null && RrPresetCombo.Items.Count == 4;
            var uiOk = LabChecklistText != null && LabChecklistText.Text.Contains("Saída 3840×2160 (4K)", StringComparison.Ordinal) &&
                       LabChecklistText.Text.Contains("Ray tracing ligado", StringComparison.Ordinal) &&
                       LabBadge != null && LabBadge.Text.Contains("/5 obrigatórios", StringComparison.Ordinal);
            var managedRr = GameRunner.ManagedVars.Contains("LARP_RR_PRESET");
            var ok = lok && envOn && envOff && managedRr && sanitizeOk && combosOk && uiOk;
            log.AppendLine($"lab-portwatch: {(ok ? "OK" : "FALHA")} ({ldetail}; LARP_RR_PRESET=e/ausente={envOn}/{envOff} protegido={managedRr}; presets A–E→default e RR F→f={sanitizeOk}; combos={combosOk}; ui={uiOk})");
        }
        catch (Exception ex) { log.AppendLine("lab-portwatch: ERRO " + ex.GetType().Name + ": " + ex.Message); }
        try { File.WriteAllText(Path.Combine(dir, "selftest.log"), log.ToString()); } catch { }
        Application.Current.Shutdown();
    }

    // ============================================================
    //  Navegação / janela
    // ============================================================
    private void Nav_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton clicked) return;
        if (!int.TryParse(clicked.Tag?.ToString(), out var index)) return;
        NavigateTo(index);
    }
    private void NavigateTo(int index)
    {
        if (index < 0 || index >= _pages.Length) return;
        CloseHomeMenus();

        var changed = _pages[index].Visibility != Visibility.Visible;

        for (int i = 0; i < _nav.Length; i++)
        {
            _nav[i].IsChecked = i == index;
            _pages[i].Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
        }

        if (changed) Fx.PlayEnter(_pages[index], 8, 18);

        PageTitle.Text = (index switch
        {
            0 => "Início",
            1 => "Gráficos",
            2 => "PC Setup",
            3 => "Runtimes",
            4 => "Mods",
            5 => "Avançado",
            6 => "Logs",
            7 => "Configurações",
            8 => "Volante · Wheel Bridge",
            9 => "Temas · Cores",
            _ => "Tarefas · Progresso em tempo real"
        }).ToUpperInvariant();
        if (PageSubtitle != null)
        {
            PageSubtitle.Text = (index switch
            {
                0 => "visão geral",
                1 => "configuração de renderização",
                2 => "desempenho e telemetria",
                3 => "camada de compatibilidade",
                4 => "biblioteca e load order",
                5 => "ajustes do runtime",
                6 => "launcher.log em tempo real",
                7 => "preferências do BRLauncher",
                8 => "Wheel Bridge",
                9 => "cores do launcher",
                _ => "progresso em tempo real"
            }).ToUpperInvariant();
        }

        if (index == 2 && changed) _ = RefreshSetupAsync();
        if (index == 3 && changed && !_runtimesVerified) _ = RefreshRuntimesAsync();
        if (index == 4 && changed) RefreshMods();
        if (index == 5 && changed) LoadAdvancedIntoUi();
        if (index == 8 && changed) { WheelStatus.Text = ""; RefreshWheelPage(); }
        if (index == 9 && changed) RefreshThemeUi();
        if (index == 10 && changed) { _tasksVersion = -1; RefreshTasksTick(); }
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch { }
        }
    }

    private void Min_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Max_Click(object sender, RoutedEventArgs e) => ToggleMaximize();

    private void ToggleMaximize() =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    // ============================================================
    //  Início
    // ============================================================
    // Botão JOGAR: abre a seleção (Jogar agora / Carregar shaders e jogar).
    private void Play_Click(object sender, RoutedEventArgs e)
    {
        if (_runtimeUpdating || _closingForUpdate)
        {
            ShowInfo("A atualização do runtime BRLauncher está sendo aplicada. Aguarde alguns instantes.");
            return;
        }
        if (GameRunner.IsRunning)
        {
            ShowInfo("O jogo já está em execução.");
            return;
        }
        if (_prepRun != null && _prepRun.IsRunning)
        {
            ShowInfo("A preparação de shaders já está em andamento. Aguarde terminar (o progresso está em PC Setup).");
            return;
        }
        ToggleHomeMenu(PlayMenuOverlay);
    }

    // Botão CARREGAR SHADERS ao lado do Jogar: escolhe o modo e prepara sem abrir o jogo.
    private void HomeShader_Click(object sender, RoutedEventArgs e)
    {
        if (GameRunner.IsRunning)
        {
            ShowInfo("Feche o jogo antes de carregar shaders.");
            return;
        }
        if (_prepRun != null && _prepRun.IsRunning)
        {
            ShowInfo("A preparação de shaders já está em andamento. Aguarde terminar (o progresso está em PC Setup).");
            return;
        }
        ToggleHomeMenu(ShaderMenuOverlay);
    }

    private void HomeMenuBackdrop_Click(object sender, MouseButtonEventArgs e) => CloseHomeMenus();

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && (PlayMenuOverlay.Visibility == Visibility.Visible || ShaderMenuOverlay.Visibility == Visibility.Visible))
        {
            CloseHomeMenus();
            e.Handled = true;
        }
    }

    private void ToggleHomeMenu(Grid overlay)
    {
        var other = ReferenceEquals(overlay, PlayMenuOverlay) ? ShaderMenuOverlay : PlayMenuOverlay;
        other.Visibility = Visibility.Collapsed;
        overlay.Visibility = overlay.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
    }

    private void CloseHomeMenus()
    {
        if (PlayMenuOverlay != null) PlayMenuOverlay.Visibility = Visibility.Collapsed;
        if (ShaderMenuOverlay != null) ShaderMenuOverlay.Visibility = Visibility.Collapsed;
    }

    private async void PlayMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.Tag is not string tag) return;
        CloseHomeMenus();
        if (tag == "now")
        {
            await StartGameNowAsync();
            return;
        }
        if (tag.StartsWith("shaders:", StringComparison.Ordinal))
            await RunShaderPrepFlowAsync(tag["shaders:".Length..], launchAfter: true);
    }

    private async void ShaderMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.Tag is not string mode) return;
        CloseHomeMenus();
        await RunShaderPrepFlowAsync(mode, launchAfter: false);
    }

    // Botão ATUALIZAR ao lado do Jogar: verifica e, se houver novidade, pergunta antes de aplicar.
    private async void HomeUpdate_Click(object sender, RoutedEventArgs e)
    {
        CloseHomeMenus();
        if (_updatesBusy || _updateCheckRunning) return;
        UpdateOptionsFromUi(save: true);
        if (!await RunUpdateCheckAsync(manual: true)) return;

        if (_launcherUpdate == null && _runtimeUpdate == null)
        {
            ShowInfo(UpdateStatus.Text);
            UpdateHomeButtonsState();
            return;
        }

        if (_runtimeUpdate != null)
        {
            if (_cfg.AutoInstallRuntimeUpdates) await HandleRuntimeAutoInstallAsync(announcePending: true);
            else ShowInfo($"Runtime BRLauncher {_runtimeUpdate.Version} disponível. Ligue \"Instalar runtime BRLauncher sozinho\" em Configurações → Atualizações ou use o botão Atualizar runtime BRLauncher.");
        }

        if (_launcherUpdate != null)
        {
            var info = _launcherUpdate;
            var answer = MessageBox.Show(this,
                $"Nova versão do BRLauncher disponível: {info.Version} (atual {UpdateService.AppVersion}).\n\n" +
                "Baixar agora, conferir SHA-256, trocar o executável com backup em Backups\\ e reiniciar o BRLauncher?",
                "BRLauncher", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer == MessageBoxResult.Yes) await InstallLauncherUpdateAsync();
        }
        else if (_runtimeUpdate != null && GameRunner.IsRunning)
        {
            ShowInfo($"Runtime BRLauncher {_runtimeUpdate.Version} será instalado automaticamente assim que o jogo fechar.");
        }
        UpdateHomeButtonsState();
    }

    /// <summary>Inicia o jogo agora com as configurações atuais (usado por "Jogar agora" e após preparar shaders).</summary>
    private async Task<bool> StartGameNowAsync()
    {
        if (_runtimeUpdating || _closingForUpdate)
        {
            ShowInfo("A atualização do runtime BRLauncher está sendo aplicada. Aguarde alguns instantes.");
            return false;
        }
        if (GameRunner.IsRunning)
        {
            ShowInfo("O jogo já está em execução.");
            return false;
        }

        var task = TaskCenter.Begin("Iniciar jogo", "JOGO");
        task.Report(8, "Salvando configurações atuais...");
        SaveConfigFromUi(silent: true);

        // Junta a build (dados .rpf) com a pasta do executável (early_xmas): o runtime BRLauncher exige
        // game_scarlett_master.exe + .pad na mesma pasta dos dados do jogo.
        task.Report(24, "Unindo build + pasta do executável (early_xmas) e validando o jogo...");
        var assembly = await Task.Run(() => GameAssemblyService.EnsureReady(_cfg));
        if (!assembly.Ok)
        {
            task.Fail(assembly.Message);
            MessageBox.Show(this, assembly.Message, "BRLauncher", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        _cfg.Save();
        if (GameDirBox != null) GameDirBox.Text = _cfg.GameDir;
        if (ExecPackBox != null) ExecPackBox.Text = _cfg.ExecPackDir;
        if (AssembleStatus != null) { AssembleStatus.Text = assembly.Message; AssembleStatus.Foreground = Good; }

        task.Report(52, "Executável conferido na build. Iniciando pelo BRLauncherGame.exe...");
        var (ok, error) = GameRunner.Start(_cfg);
        if (!ok)
        {
            task.Fail(error);
            MessageBox.Show(this, error, "BRLauncher", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        task.Report(82, "Jogo iniciado — aguardando o runtime abrir...");
        SetGameStatus(running: true);
        RefreshStats();

        // igual ao autoMinimize do BRLauncher: sai da frente quando o jogo abre
        await Task.Delay(1500);
        var alive = GameRunner.IsRunning;
        task.Complete(alive
            ? "Missão dada é missão cumprida: jogo em execução pelo BRLauncher. Prioridade de sessão ativada."
            : "Comando de início enviado ao BRLauncher.");
        if (alive) WindowState = WindowState.Minimized;
        return true;
    }

    private void Stop_Click(object sender, RoutedEventArgs e)
    {
        if (!GameRunner.IsRunning)
        {
            SetGameStatus(running: false);
            return;
        }

        var answer = MessageBox.Show(this, "Fechar o jogo agora?", "BRLauncher",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;

        var task = TaskCenter.Begin("Fechar jogo", "JOGO");
        task.Report(20, "Enviando pedido de fechamento ao jogo e ao BRLauncher...");
        GameRunner.Stop();
        task.Report(80, "Finalizando sessão...");
        SetGameStatus(running: false);
        RefreshStats();
        task.Complete("Fechamento solicitado. O Windows conclui o encerramento dos processos.");
    }

    private void Profile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button) return;
        var profile = button.Tag?.ToString();
        if (string.IsNullOrWhiteSpace(profile)) return;

        var path = SettingsService.FindSettingsPath(_cfg.DataDir);
        if (!File.Exists(path))
        {
            ShowInfo($"settings.ini não encontrado em:\n{path}");
            return;
        }

        var task = TaskCenter.Begin($"Aplicar perfil {profile}", "PERFIS");
        task.Report(15, "Preparando opções de lançamento e backup do settings.ini...");

        // Os perfis PC Fraco e Hardcore também ajustam as opções de lançamento (RT, console, resolução, ultrawide).
        // As opções anteriores ficam guardadas e são restauradas ao escolher qualquer outro perfil.
        var previous = _cfg.LastProfile;
        var weak = profile == SettingsService.WeakProfile;
        var hardcore = profile == SettingsService.HardcoreProfile;
        var low = weak || hardcore;
        var wasLow = previous == SettingsService.WeakProfile || previous == SettingsService.HardcoreProfile;
        var launchChanged = false;

        if (low)
        {
            if (!wasLow) _cfg.SavedLaunch = LaunchSnapshot.Capture(_cfg);
            _cfg.Console = "series-s";
            _cfg.Rt = "off";
            _cfg.Resolution = hardcore ? "1280x720" : "1920x1080";
            _cfg.Ultrawide = false;
            launchChanged = true;
        }
        else if (wasLow && _cfg.SavedLaunch != null)
        {
            _cfg.SavedLaunch.RestoreTo(_cfg);
            _cfg.SavedLaunch = null;
            launchChanged = true;
        }

        task.Report(45, "Fazendo backup e gravando o perfil no settings.ini...");
        var backup = SettingsService.ApplyProfile(path, profile);
        _cfg.LastProfile = profile;
        task.Report(75, "Salvando configuração do BRLauncher...");
        _cfg.Save();

        task.Report(90, "Atualizando perfis, gráficos e herói...");
        LoadGraphicsIntoUi();
        if (launchChanged) LoadConfigIntoUi();
        RefreshHero();

        var restored = launchChanged && !low ? " · opções de lançamento restauradas" : "";
        var resultText = GameRunner.IsRunning
            ? $"Perfil \"{profile}\" salvo{restored}. Reinicie o jogo para aplicar."
            : $"Perfil \"{profile}\" aplicado{restored}." + (backup != null ? " Backup salvo em Backups\\." : "");
        SaveStatus.Text = resultText;
        task.Complete(resultText);
    }

    // ============================================================
    //  Escanear PC → melhor perfil automático
    // ============================================================
    private async void MemoryOptimize_Click(object sender, RoutedEventArgs e)
    {
        if (MemoryOptimizeButton != null) MemoryOptimizeButton.IsEnabled = false;
        var task = TaskCenter.Begin("Otimizar RAM", "SISTEMA");
        task.Report(25, "Coletando memória do próprio BRLauncher...");
        try
        {
            var result = MemoryOptimizer.OptimizeLauncher();
            var text = MemoryOptimizer.Format(result);
            task.Report(85, $"Coleta concluída: {text}");
            ProfilesHint.Text = $"▸ RAM: {text}. Não foi alterada a memória do jogo.";
            ProfilesHint.Foreground = Good;
            if (MemoryOptimizeLabel != null) MemoryOptimizeLabel.Text = "RAM OTIMIZADA";
            await Task.Delay(2200);
            task.Complete($"RAM otimizada: {text}. A memória do jogo não foi alterada.");
        }
        catch (Exception ex)
        {
            task.Fail("Otimização de RAM não disponível: " + ex.Message);
            ProfilesHint.Text = "▸ Otimização de RAM não disponível: " + ex.Message;
            ProfilesHint.Foreground = Warn;
        }
        finally
        {
            if (MemoryOptimizeLabel != null) MemoryOptimizeLabel.Text = "OTIMIZAR RAM";
            if (MemoryOptimizeButton != null) MemoryOptimizeButton.IsEnabled = true;
        }
    }
    private async void ScanPc_Click(object sender, RoutedEventArgs e)
    {
        if (_scanning) return;

        var path = SettingsService.FindSettingsPath(_cfg.DataDir);
        if (!File.Exists(path))
        {
            ShowInfo($"settings.ini não encontrado em:\n{path}");
            return;
        }

        _scanning = true;
        var task = TaskCenter.Begin("Escanear PC", "HARDWARE");
        task.Report(3, "Iniciando escaneamento do PC...");
        ScanPcButton.IsEnabled = false;
        ScanPcLabel.Text = "ESCANEANDO...";
        ProfilesHint.Foreground = ScanProgressBrush;
        ProfilesHint.ToolTip = null;
        ProfilesHint.Text = "▸ Iniciando escaneamento do PC...";

        try
        {
            var progress = new Progress<string>(msg =>
            {
                ProfilesHint.Text = "▸ " + msg;
                var pct = msg.StartsWith("Lendo GPU", StringComparison.Ordinal) ? 8
                    : msg.StartsWith("GPU:", StringComparison.Ordinal) ? 28
                    : msg.StartsWith("RAM ", StringComparison.Ordinal) ? 50
                    : msg.StartsWith("Calculando", StringComparison.Ordinal) ? 82
                    : 35;
                task.Report(pct, msg);
            });
            var hw = await Task.Run(() => HardwareScanner.Scan(_cfg.RuntimeRoot, progress));
            task.Report(88, "Calculando o perfil e os ajustes ideais para este hardware...");
            var rec = HardwareAdvisor.Recommend(hw);

            // deixa a última etapa visível antes de mostrar o resultado
            await Task.Delay(350);

            task.Report(93, $"Aplicando perfil recomendado: {rec.Profile} · salvando backup do settings.ini...");
            var backup = SettingsService.ApplyTune(path, rec);

            // adota as opções de lançamento recomendadas para este hardware.
            // Se o PC for fraco, guarda as opções atuais para voltarem ao escolher outro perfil depois.
            if (rec.Profile == SettingsService.WeakProfile)
            {
                if (_cfg.LastProfile != SettingsService.WeakProfile && _cfg.LastProfile != SettingsService.HardcoreProfile && _cfg.SavedLaunch == null)
                    _cfg.SavedLaunch = LaunchSnapshot.Capture(_cfg);
            }
            else
            {
                _cfg.SavedLaunch = null;
            }

            _cfg.Console = rec.Console;
            _cfg.Resolution = rec.Resolution;
            _cfg.Ultrawide = rec.Ultrawide;
            _cfg.Rt = rec.Rt;
            _cfg.LastProfile = rec.Profile;

            var when = DateTime.Now.ToString("dd/MM HH:mm");
            _cfg.LastScan = new LastScanInfo
            {
                Date = when,
                Hardware = rec.HardwareLine,
                Applied = rec.AppliedLine,
                Profile = rec.Profile,
                Details = rec.Details
            };
            task.Report(97, "Salvando configuração e atualizando a interface...");
            _cfg.Save();

            LoadGraphicsIntoUi();
            LoadConfigIntoUi();
            RefreshHero();

            var summary = $"{when} · {rec.HardwareLine} → {rec.AppliedLine}";
            if (rec.Notes.Count > 0) summary += " · ⚠ " + rec.Notes[0];
            var details = rec.Details +
                          (backup != null ? $"\nBackup: Backups\\{Path.GetFileName(backup)}" : "");

            if (!_scanning) return; // usuário fechou a janela durante o escaneamento
            ProfilesHint.Text = summary;
            ProfilesHint.Foreground = ScanDoneBrush;
            ProfilesHint.ToolTip = details;
            SaveStatus.Text = GameRunner.IsRunning
                ? $"Escanear PC: perfil \"{rec.Profile}\" adotado. Reinicie o jogo para aplicar."
                : $"Escanear PC: perfil \"{rec.Profile}\" adotado e salvo no settings.ini.";
            task.Complete($"{rec.Profile} adotado · {rec.HardwareLine} · {rec.AppliedLine}" +
                          (backup != null ? $" · backup {Path.GetFileName(backup)}" : ""));
        }
        catch (Exception ex)
        {
            task.Fail("Falha no escaneamento: " + ex.Message);
            ProfilesHint.Text = "Falha no escaneamento: " + ex.Message;
            ProfilesHint.Foreground = Warn;
            ProfilesHint.ToolTip = null;
        }
        finally
        {
            _scanning = false;
            ScanPcButton.IsEnabled = true;
            ScanPcLabel.Text = "ESCANEAR PC";
        }
    }

    private void ShowLastScan()
    {
        var last = _cfg.LastScan;
        if (last == null || string.IsNullOrWhiteSpace(last.Applied) || _scanning) return;

        ProfilesHint.Text = $"{last.Date} · {last.Hardware} → {last.Applied}";
        ProfilesHint.Foreground = Muted;
        ProfilesHint.ToolTip = string.IsNullOrWhiteSpace(last.Details)
            ? null
            : $"Último escaneamento ({last.Date})\n{last.Details}";
    }

    // ============================================================
    //  Gráficos
    // ============================================================
    private void LoadGraphicsIntoUi()
    {
        var path = SettingsService.FindSettingsPath(_cfg.DataDir);
        if (!File.Exists(path))
        {
            SaveStatus.Text = "settings.ini ainda não existe — abra o jogo uma vez.";
            return;
        }

        var s = SettingsService.Load(path);

        SelectTag(UpscalerCombo, s.Upscaler);
        SelectTag(UpscalerModeCombo, s.UpscalerMode);
        SelectTag(FrameGenTypeCombo, s.FrameGenerator);
        SelectTag(FrameGenCombo, s.FrameGeneration);
        SelectTag(ReflexCombo, s.Reflex);
        SelectTag(NrScaleCombo, s.NeuralScale);
        SelectTag(TextureDetailCombo, s.TextureDetail);
        SelectTag(ShadowCombo, s.DirectionalShadow);
        SelectTag(VolumetricsCombo, s.Volumetrics);
        SelectTag(WaterCombo, s.Water);
        SelectTag(ReflectionCombo, s.Reflection);
        SelectTag(MirrorCombo, s.Mirror);
        SelectTag(LightingCombo, s.Lighting);
        SelectTag(ParticleCombo, s.Particle);
        SelectTag(TreeCombo, s.Tree);

        FrameWarpSwitch.IsChecked = s.FrameWarp;
        NrSwitch.IsChecked = s.NeuralRendering;
        RrSwitch.IsChecked = s.RayReconstruction;
        HdrSwitch.IsChecked = s.Hdr;
        HeatHazeSwitch.IsChecked = s.HeatHaze;

        RefreshHero();
        UpdateResolutionLabels();
    }

    private void SaveGraphics_Click(object sender, RoutedEventArgs e)
    {
        var path = SettingsService.FindSettingsPath(_cfg.DataDir);
        if (!File.Exists(path))
        {
            ShowInfo($"settings.ini não encontrado em:\n{path}");
            return;
        }

        var task = TaskCenter.Begin("Salvar ajustes gráficos", "GRÁFICOS");
        task.Report(20, "Lendo settings.ini atual...");
        var s = SettingsService.Load(path);

        s.Upscaler = SelectedTag(UpscalerCombo);
        s.UpscalerMode = SelectedTag(UpscalerModeCombo);
        s.FrameGenerator = SelectedTag(FrameGenTypeCombo);
        s.FrameGeneration = SelectedTag(FrameGenCombo);
        s.Reflex = SelectedTag(ReflexCombo);
        s.NeuralScale = SelectedTag(NrScaleCombo);
        s.TextureDetail = SelectedTag(TextureDetailCombo);
        s.DirectionalShadow = SelectedTag(ShadowCombo);
        s.Volumetrics = SelectedTag(VolumetricsCombo);
        s.Water = SelectedTag(WaterCombo);
        s.Reflection = SelectedTag(ReflectionCombo);
        s.Mirror = SelectedTag(MirrorCombo);
        s.Lighting = SelectedTag(LightingCombo);
        s.Particle = SelectedTag(ParticleCombo);
        s.Tree = SelectedTag(TreeCombo);

        s.FrameWarp = FrameWarpSwitch.IsChecked == true;
        s.NeuralRendering = NrSwitch.IsChecked == true;
        s.RayReconstruction = RrSwitch.IsChecked == true;
        s.Hdr = HdrSwitch.IsChecked == true;
        s.HeatHaze = HeatHazeSwitch.IsChecked == true;

        task.Report(70, "Gravando settings.ini...");
        SettingsService.Save(s, path);
        task.Report(90, "Atualizando o herói com o upscaler e o Neural Rendering ativos...");
        RefreshHero();

        SaveStatus.Text = GameRunner.IsRunning
            ? "Salvo no settings.ini. Reinicie o jogo para aplicar."
            : "Salvo no settings.ini.";
        task.Complete(SaveStatus.Text);
    }

    private void ReloadGraphics_Click(object sender, RoutedEventArgs e)
    {
        LoadGraphicsIntoUi();
        SaveStatus.Text = "Recarregado do settings.ini.";
    }

    private void RefreshHero()
    {
        HeroRes.Text = string.IsNullOrWhiteSpace(_cfg.Resolution) ? "—" : _cfg.Resolution.Replace('x', '×');
        HeroTag.Text = _cfg.Console switch
        {
            "series-s" => "BRLAUNCHER · XBOX SERIES S",
            _ => "BRLAUNCHER · XBOX SERIES X"
        };
        if (HeroAniso != null)
            HeroAniso.Text = _cfg.AnisoFilter is "off" ? "off" : _cfg.AnisoFilter;

        // Rodapé do painel de ações: perfil atual + resolução em destaque.
        if (HeroProfileText != null)
        {
            var profile = (_cfg.LastProfile ?? "").Split('(')[0].Trim();
            HeroProfileText.Text = (profile.Length > 0 ? profile : "Qualidade").ToUpperInvariant();
        }
        if (HeroProfileRes != null)
            HeroProfileRes.Text = BadgeRes(ConfiguredResolution()).ToUpperInvariant();

        var path = SettingsService.FindSettingsPath(_cfg.DataDir);
        if (!File.Exists(path)) return;

        var s = SettingsService.Load(path);

        HeroNr.Text = s.NeuralRendering ? $"DLSS 5 · NR {s.NeuralScale}".ToUpperInvariant() : "DLSS 5 · NR OFF";
        HeroDlss.Text = $"{UpscalerName(s.Upscaler)} {UpscalerLabel(s.UpscalerMode)}".ToUpperInvariant();
        HeroFg.Text = s.FrameGeneration.Equals("off", StringComparison.OrdinalIgnoreCase)
            ? "FRAME GEN · OFF"
            : $"FRAME GEN · {s.FrameGeneration}".ToUpperInvariant();

        // Aviso de perfil pesado em VRAM (16 GB com NR ligado não perdoa).
        var warn = new List<string>();
        var mode = s.UpscalerMode.ToLowerInvariant();
        if (mode is "native" or "ultra quality")
            warn.Add($"upscaler em {UpscalerLabel(s.UpscalerMode)}");
        if (s.TextureDetail.Equals("full", StringComparison.OrdinalIgnoreCase))
            warn.Add("texturas completas");
        if (s.RayReconstruction)
            warn.Add("Ray Reconstruction ligado");
        if (s.NeuralRendering && s.NeuralScale.StartsWith("100"))
            warn.Add($"NR 100% (modelo {FmtRes(ConfiguredResolution())})");

        if (warn.Count > 0)
        {
            HeroWarn.Text = $"⚠ Perfil pesado em VRAM: {string.Join(" · ", warn)}. " +
                            "Se o jogo travar ou cair para ~10 fps, aplique o perfil Qualidade, PC Fraco ou Hardcore.";
            HeroWarn.Visibility = Visibility.Visible;
        }
        else
        {
            HeroWarn.Visibility = Visibility.Collapsed;
        }
        RefreshProfileChart();
    }

    private static string UpscalerName(string upscaler) => upscaler.ToLowerInvariant() switch
    {
        "fsr" => "FSR",
        "xess" => "XeSS",
        "off" => "TAAU",
        _ => "DLSS"
    };

    private static string UpscalerLabel(string mode) => mode.ToLowerInvariant() switch
    {
        "native" => "Native",
        "ultra quality" => "Ultra qualidade",
        "quality" => "Qualidade",
        "balanced" => "Equilibrado",
        "performance" => "Desempenho",
        "ultra performance" => "Ultra desempenho",
        _ => mode
    };

    // ============================================================
    //  Logs
    // ============================================================
    private void RefreshLogs()
    {
        if (LogAuto.IsChecked != true) return;

        var text = LogReader.Tail();
        if (string.IsNullOrEmpty(text))
        {
            _logRaw = "";
            LogBox.Text = "launcher.log ainda não existe. Inicie o jogo pelo BRLauncher.";
            return;
        }

        if (text == _logRaw)
        {
            ApplyLogFilter();
            return;
        }

        _logRaw = text;
        ApplyLogFilter();
    }

    private void ApplyLogFilter()
    {
        var filter = LogFilter.Text?.Trim() ?? "";
        var shown = string.IsNullOrEmpty(filter)
            ? _logRaw
            : string.Join('\n', _logRaw.Split('\n')
                .Where(l => l.Contains(filter, StringComparison.OrdinalIgnoreCase)));

        if (LogBox.Text == shown) return;

        var offset = LogBox.VerticalOffset;
        var wasAtEnd = offset >= LogBox.ExtentHeight - LogBox.ViewportHeight - 2;

        LogBox.Text = shown;
        LogBox.UpdateLayout();

        if (wasAtEnd) LogBox.ScrollToEnd();
        else LogBox.ScrollToVerticalOffset(offset);
    }

    private void LogFilter_TextChanged(object sender, TextChangedEventArgs e)
    {
        LogFilterHint.Visibility = string.IsNullOrEmpty(LogFilter.Text) ? Visibility.Visible : Visibility.Collapsed;
        ApplyLogFilter();
    }

    private void OpenLogs_Click(object sender, RoutedEventArgs e)
    {
        var path = LogReader.LogPath;
        try
        {
            if (File.Exists(path))
                Process.Start("explorer.exe", $"/select,\"{path}\"");
            else
                Process.Start("explorer.exe", $"\"{Path.GetDirectoryName(path)}\"");
        }
        catch { }
    }

    // ============================================================
    //  Desempenho
    // ============================================================
    private const string SiteUrl = "https://br-launcher-boost.base44.app";
    private const string SupportUrl = "https://livepix.gg/brlauncher";

    private void OpenSite_Click(object sender, RoutedEventArgs e) => TryStart(SiteUrl);
    private void OpenSupport_Click(object sender, RoutedEventArgs e) => TryStart(SupportUrl);

    private void OpenAdvanced_Click(object sender, RoutedEventArgs e) => TryStart("SystemPropertiesAdvanced.exe");

    private void OpenPerfOptions_Click(object sender, RoutedEventArgs e) => TryStart("SystemPropertiesPerformance.exe");

    // ============================================================
    //  Seletores de pasta / arquivo (Configurações e Mods)
    // ============================================================
    /// <summary>Devolve a pasta existente mais próxima do caminho informado (para abrir o diálogo já nela).</summary>
    private static string? ExistingFolderOrParent(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        try
        {
            var path = AppPaths.ExpandPortablePath(raw);
            if (File.Exists(path)) path = Path.GetDirectoryName(path) ?? "";
            while (!string.IsNullOrEmpty(path) && !Directory.Exists(path))
                path = Path.GetDirectoryName(path) ?? "";
            return string.IsNullOrEmpty(path) ? null : path;
        }
        catch { return null; }
    }

    private void PickFolderInto(TextBox box, string title, string? fallbackDir = null)
    {
        var dlg = new OpenFolderDialog { Title = title, Multiselect = false };
        var start = ExistingFolderOrParent(box.Text) ?? ExistingFolderOrParent(fallbackDir);
        if (start != null) dlg.InitialDirectory = start;
        if (dlg.ShowDialog(this) != true) return;
        box.Text = dlg.FolderName ?? "";
        if (ConfigStatus != null)
        {
            ConfigStatus.Text = "Pasta selecionada — clique em Salvar configurações.";
            ConfigStatus.Foreground = Muted;
        }
    }

    private void BrowseGameDir_Click(object sender, RoutedEventArgs e) =>
        PickFolderInto(GameDirBox, "Selecionar a pasta do jogo (build)",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));

    private void BrowseExecPack_Click(object sender, RoutedEventArgs e) =>
        PickFolderInto(ExecPackBox, "Selecionar a pasta do executável (early_xmas)",
            string.IsNullOrWhiteSpace(GameDirBox.Text) ? _cfg.GameDir : GameDirBox.Text);

    private void BrowseRuntimeRoot_Click(object sender, RoutedEventArgs e) =>
        PickFolderInto(RuntimeRootBox, "Selecionar a pasta do motor (runtime)", AppPaths.RuntimeDir);

    private void BrowseDataDir_Click(object sender, RoutedEventArgs e) =>
        PickFolderInto(DataDirBox, "Selecionar a pasta de dados (LARP_DATA_DIR)", Path.Combine(AppPaths.RoamingDir, "data"));

    private void BrowseCacheDir_Click(object sender, RoutedEventArgs e) =>
        PickFolderInto(CacheDirBox, "Selecionar a pasta de cache (LARP_CACHE_DIR)", Path.Combine(AppPaths.RoamingDir, "cache"));

    private void BrowseModsDir_Click(object sender, RoutedEventArgs e)
    {
        var runtime = string.IsNullOrWhiteSpace(RuntimeRootBox.Text) ? AppPaths.RuntimeDir : RuntimeRootBox.Text.Trim();
        PickFolderInto(ModsDirBox, "Selecionar a pasta de mods", Path.Combine(runtime, "mods"));
    }

    private void BrowseUpdateFeed_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Selecionar manifesto de atualização (.json)",
            Filter = "Manifesto de atualização (*.json)|*.json|Todos os arquivos (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };
        var start = ExistingFolderOrParent(UpdateFeedBox.Text)
                    ?? ExistingFolderOrParent(_cfg.UpdateFeed)
                    ?? ExistingFolderOrParent(Path.Combine(AppPaths.Root, "Atualizacoes"));
        if (start != null) dlg.InitialDirectory = start;
        if (dlg.ShowDialog(this) != true) return;
        UpdateFeedBox.Text = dlg.FileName ?? "";
        UpdateOptionsFromUi(save: true);
        if (UpdateStatus != null)
        {
            UpdateStatus.Text = "Manifesto selecionado: " + Path.GetFileName(dlg.FileName ?? "");
            UpdateStatus.Foreground = Muted;
        }
    }

    // ============================================================
    //  Configurações
    // ============================================================
    private void LoadConfigIntoUi()
    {
        _loadingConfigUi = true;
        try
        {
            GameDirBox.Text = _cfg.GameDir;
            ExecPackBox.Text = _cfg.ExecPackDir;
            RuntimeRootBox.Text = _cfg.RuntimeRoot;
            DataDirBox.Text = _cfg.DataDir;
            CacheDirBox.Text = _cfg.CacheDir;
            ModsDirBox.Text = _cfg.ModsDir;
            ResolutionBox.Text = _cfg.Resolution;
            FrameRateBox.Text = _cfg.FrameRate.ToString();
            LanguageBox.Text = _cfg.Language;

            SelectTag(ConsoleCombo, _cfg.Console);
            SelectTag(RtCombo, _cfg.Rt);

            VsyncSwitch.IsChecked = _cfg.Vsync;
            UltrawideSwitch.IsChecked = _cfg.Ultrawide;
            TearingSwitch.IsChecked = _cfg.AllowTearing;
            AsyncSwitch.IsChecked = _cfg.AsyncCompute;

            UpdateFeedBox.Text = _cfg.UpdateFeed;
            AutoCheckUpdatesSwitch.IsChecked = _cfg.AutoCheckUpdates;
            AutoRuntimeUpdatesSwitch.IsChecked = _cfg.AutoInstallRuntimeUpdates;
            if (AutoLauncherUpdatesSwitch != null) AutoLauncherUpdatesSwitch.IsChecked = _cfg.AutoInstallLauncherUpdates;
            RefreshVersionLabels();
            UpdateResolutionLabels();
            UpdateUpdateButtonsState();
            RefreshProfileChart();
        }
        finally { _loadingConfigUi = false; }
    }

    // ============================================================
    //  Gráficos de telemetria (FPS ao vivo + qualidade × FPS)
    // ============================================================
    private void OpenFpsCharts_Click(object sender, MouseButtonEventArgs e)
    {
        if (_pages != null && _pages.Length > 2) NavigateTo(2);
    }

    /// <summary>Atualiza o gráfico de perfis com o perfil ativo vindo da configuração.</summary>
    private void RefreshProfileChart()
    {
        if (PerfProfileChart == null) return;
        var metrics = ProfileMetrics.Build(_cfg.LastProfile);
        PerfProfileChart.Metrics = metrics;
        var active = metrics.FirstOrDefault(m => m.Active);
        if (PerfFpsQuality != null)
            PerfFpsQuality.Text = active == null
                ? "Perfil ativo não identificado — escolha um perfil rápido no Início."
                : $"Perfil ativo: {active.Tag} · qualidade {active.Quality:0}/100 · FPS relativo {active.FpsFactor:0.00}× (estimativa)";
        if (PerfProfileStatus != null)
            PerfProfileStatus.Text = active == null
                ? "Nenhum perfil ativo identificado — escolha um perfil rápido no Início."
                : $"Perfil ativo: {active.Tag} · qualidade {active.Quality:0}/100 · FPS relativo {active.FpsFactor:0.00}× — use os perfis no Início para trocar e comparar.";
    }

    /// <summary>
    /// Alimenta o gráfico de FPS ao vivo e os indicadores (atual, média, mínimo, máximo, frame time).
    /// A janela guarda as últimas 60 amostras (1 por segundo) do log do runtime.
    /// </summary>
    private void UpdateFpsTelemetry(bool running, LogReader.LiveInfo live)
    {
        // No --selftest a curva de exemplo fica fixa: as sondas do PC Setup iniciam o runtime por
        // alguns instantes e não podem apagar a prévia (nem derrubar o teste de telemetria).
        if (_isSelfTest && _telemetryPreview) return;
        if (!running)
        {
            if (_telemetryPreview) return;
            FpsValue.Text = "—";
            FpsSub.Text = "";
            _fpsSamples.Clear();
            ResetPerfFpsStats();
            SetHomeFpsState("SEM JOGO", "AGUARDANDO JOGO", false);
            if (PerfFpsChart != null)
            {
                PerfFpsChart.EmptyText = "Sem jogo em execução — inicie o jogo para gravar o FPS ao vivo";
                if (PerfFpsChart.Values is not { Count: 0 }) PerfFpsChart.Values = Array.Empty<double>();
            }
            if (HomeFpsSpark != null && HomeFpsSpark.Values is not { Count: 0 })
                HomeFpsSpark.Values = Array.Empty<double>();
            return;
        }

        _telemetryPreview = false;
        if (live.Fps > 0)
        {
            FpsValue.Text = live.Fps.ToString("0");
            FpsSub.Text = string.IsNullOrEmpty(_dlssText)
                ? $"{live.Ms:0.0} ms"
                : $"{live.Ms:0.0} ms · {_dlssText}";
            _fpsSamples.Add(live.Fps);
            if (_fpsSamples.Count > FpsHistoryCapacity) _fpsSamples.RemoveAt(0);
            var snapshot = _fpsSamples.ToArray();
            if (PerfFpsChart != null)
            {
                PerfFpsChart.EmptyText = "";
                PerfFpsChart.Values = snapshot;
            }
            if (HomeFpsSpark != null) HomeFpsSpark.Values = snapshot;
            UpdatePerfFpsStats(snapshot, live.Ms, preview: false);
        }
        else
        {
            FpsValue.Text = "…";
            FpsSub.Text = "aguardando o jogo";
            ResetPerfFpsStats();
            SetHomeFpsState("AGUARDANDO", "AGUARDANDO JOGO", false);
            if (PerfFpsChart != null)
            {
                PerfFpsChart.EmptyText = "Aguardando leitura de FPS no log do runtime…";
                if (PerfFpsChart.Values is not { Count: 0 }) PerfFpsChart.Values = Array.Empty<double>();
            }
            if (HomeFpsSpark != null && HomeFpsSpark.Values is not { Count: 0 })
                HomeFpsSpark.Values = Array.Empty<double>();
        }
    }

    private void ResetPerfFpsStats()
    {
        if (PerfFpsNow != null)
        {
            PerfFpsNow.Text = "—";
            PerfFpsSub.Text = "sem jogo";
            PerfFpsAvg.Text = "—";
            PerfFpsMin.Text = "—";
            PerfFpsMax.Text = "—";
            PerfFpsMs.Text = "—";
        }
        if (FpsAvgMinMax != null) FpsAvgMinMax.Text = "média -- · mín -- · máx --";
    }

    /// <summary>Atualiza o selo de estabilidade e o modo do painel de desempenho do Início.</summary>
    private void SetHomeFpsState(string chip, string mode, bool live)
    {
        if (FpsStability != null)
        {
            FpsStability.Text = chip;
            FpsStability.Foreground = live
                ? new SolidColorBrush(Color.FromRgb(0x7C, 0xE8, 0xB8))
                : Muted;
        }
        if (FpsStabilityChip != null)
        {
            FpsStabilityChip.Background = new SolidColorBrush(live
                ? Color.FromArgb(0x1F, 0x39, 0xFF, 0x88)
                : Color.FromArgb(0x1F, 0x8E, 0x7B, 0xC4));
            FpsStabilityChip.BorderBrush = new SolidColorBrush(live
                ? Color.FromArgb(0x59, 0x39, 0xFF, 0x88)
                : Color.FromArgb(0x59, 0x8E, 0x7B, 0xC4));
        }
        if (HomeFpsMode != null) HomeFpsMode.Text = mode;
    }

    private void UpdatePerfFpsStats(IReadOnlyList<double> samples, double ms, bool preview)
    {
        if (samples.Count == 0) return;
        double sum = 0, min = double.MaxValue, max = 0;
        for (int i = 0; i < samples.Count; i++)
        {
            var v = samples[i];
            sum += v;
            if (v < min) min = v;
            if (v > max) max = v;
        }
        var avg = sum / samples.Count;
        var current = samples[^1];
        if (PerfFpsNow != null)
        {
            PerfFpsNow.Text = current.ToString("0");
            PerfFpsSub.Text = preview ? "prévia --selftest" : (ms > 0 ? $"{ms:0.0} ms/frame" : "ao vivo");
            PerfFpsAvg.Text = avg.ToString("0");
            PerfFpsMin.Text = min.ToString("0");
            PerfFpsMax.Text = max.ToString("0");
            var frameMs = ms > 0 ? ms : 1000.0 / Math.Max(1, avg);
            PerfFpsMs.Text = $"{frameMs:0.0} ms";
        }
        if (FpsAvgMinMax != null)
            FpsAvgMinMax.Text = $"média {avg:0} · mín {min:0} · máx {max:0}";
        // Estável quando a variação entre amostras fica dentro de uma faixa confortável.
        var stable = samples.Count < 3 || (max - min) <= Math.Max(12, avg * 0.5);
        SetHomeFpsState(stable ? "ESTÁVEL" : "OSCILANDO", preview ? "PRÉVIA --SELFTEST" : "AO VIVO", true);
    }

    /// <summary>Só no --selftest: preenche os gráficos com uma curva de exemplo para validar o desenho.</summary>
    private void PrepareTelemetryPreview()
    {
        if (!_isSelfTest || GameRunner.IsRunning) return;
        var demo = new double[FpsHistoryCapacity];
        for (int i = 0; i < demo.Length; i++)
        {
            var t = i / (double)(demo.Length - 1);
            demo[i] = 86 + 12 * Math.Sin(t * Math.PI * 2.3) + 3.5 * Math.Sin(t * Math.PI * 11.0);
        }
        _telemetryPreview = true;
        var current = demo[^1];
        var ms = 1000.0 / current;
        FpsValue.Text = current.ToString("0");
        FpsSub.Text = "prévia --selftest";
        UpdatePerfFpsStats(demo, ms, preview: true);
        if (PerfFpsChart != null)
        {
            PerfFpsChart.EmptyText = "";
            PerfFpsChart.Values = demo;
        }
        if (HomeFpsSpark != null) HomeFpsSpark.Values = demo;
    }

    // ============================================================
    //  Resolução proporcional (rótulos dinâmicos de perfis, upscaling e NR)
    // ============================================================
    private static bool TryParseResolution(string? text, out int w, out int h)
    {
        w = 0; h = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var m = System.Text.RegularExpressions.Regex.Match(text, @"(\d+)\s*[x×*]\s*(\d+)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (!m.Success) return false;
        return int.TryParse(m.Groups[1].Value, out w) && int.TryParse(m.Groups[2].Value, out h) && w > 0 && h > 0;
    }

    private (int W, int H) ConfiguredResolution()
    {
        if (TryParseResolution(ResolutionBox?.Text, out var w, out var h)) return (w, h);
        if (TryParseResolution(_cfg?.Resolution, out w, out h)) return (w, h);
        return (3440, 1440);
    }

    private static (int W, int H) ScaleRes((int W, int H) r, double f) =>
        ((int)Math.Round(r.W * f, MidpointRounding.AwayFromZero),
         (int)Math.Round(r.H * f, MidpointRounding.AwayFromZero));

    private static string FmtRes((int W, int H) r) => $"{r.W}×{r.H}";

    /// <summary>Resolução curta para os selos dos perfis (4K, 1440p, 1080p, 720p...).</summary>
    private static string BadgeRes((int W, int H) r) => r.H >= 2000 ? "4K" : $"{r.H}p";

    private static readonly string[] UpModeNames = { "Native (DLAA)", "Ultra qualidade", "Qualidade", "Equilibrado", "Desempenho", "Ultra desempenho" };
    private static readonly double[] UpModeRatios = { 1.0, 0.77, 2.0 / 3.0, 0.58, 0.50, 1.0 / 3.0 };

    private void ResolutionBox_TextChanged(object sender, TextChangedEventArgs e) => UpdateResolutionLabels();

    private void UpdateResolutionLabels()
    {
        if (ResolutionBox == null) return;
        var cfgRes = ConfiguredResolution();
        var res = FmtRes(cfgRes);

        // Modo de upscaling: resolução interna aproximada para a resolução configurada.
        var modeItems = new[] { UpModeNative, UpModeUltraQuality, UpModeQuality, UpModeBalanced, UpModePerformance, UpModeUltraPerformance };
        for (var i = 0; i < modeItems.Length && i < UpModeRatios.Length; i++)
        {
            var item = modeItems[i];
            if (item == null) continue;
            item.Content = $"{UpModeNames[i]} · {FmtRes(ScaleRes(cfgRes, UpModeRatios[i]))}";
        }
        var q = FmtRes(ScaleRes(cfgRes, 2.0 / 3.0));
        var b = FmtRes(ScaleRes(cfgRes, 0.58));
        var p = FmtRes(ScaleRes(cfgRes, 0.50));
        if (UpscalerModeHint != null)
            UpscalerModeHint.Text = $"Interno em {res}: Qualidade {q} · Equilibrado {b} · Desempenho {p}.";

        // Escala do modelo NR (100/75/50/25%).
        var nr100 = FmtRes(cfgRes);
        var nr75 = FmtRes(ScaleRes(cfgRes, 0.75));
        var nr50 = FmtRes(ScaleRes(cfgRes, 0.50));
        var nr25 = FmtRes(ScaleRes(cfgRes, 0.25));
        if (NrScale100Item != null) NrScale100Item.Content = $"100% · {nr100}";
        if (NrScale75Item != null) NrScale75Item.Content = $"75% · {nr75}";
        if (NrScale50Item != null) NrScale50Item.Content = $"50% · {nr50}";
        if (NrScale25Item != null) NrScale25Item.Content = $"25% · {nr25}";
        if (NrScaleHint != null)
            NrScaleHint.Text = $"Presets válidos: 25, 50, 75 e 100%. 100% = {res}.";

        if (NrGrid100Res != null) NrGrid100Res.Text = nr100;
        if (NrGrid75Res != null) NrGrid75Res.Text = nr75;
        if (NrGrid50Res != null) NrGrid50Res.Text = nr50;
        if (NrGrid25Res != null) NrGrid25Res.Text = nr25;

        if (NrResReference != null)
        {
            var label = new SolidColorBrush(Color.FromRgb(0xFF, 0xD1, 0x66));
            var value = new SolidColorBrush(Color.FromRgb(0xB9, 0xAB, 0xDF));
            NrResReference.Inlines.Clear();
            var pairs = new[] { ("100%", nr100), ("75%", nr75), ("50%", nr50), ("25%", nr25) };
            for (var i = 0; i < pairs.Length; i++)
            {
                if (i > 0) NrResReference.Inlines.Add(new Run("   "));
                NrResReference.Inlines.Add(new Run(pairs[i].Item1) { Foreground = label, FontWeight = FontWeights.Bold });
                NrResReference.Inlines.Add(new Run(" " + pairs[i].Item2) { Foreground = value });
            }
        }

        // Cartões dos perfis: selo com a resolução curta e descrição curta (a resolução interna do NR fica na faixa MODELO DLSS 5 · NR).
        if (ProfileMaxRes != null) { ProfileMaxRes.Text = BadgeRes(cfgRes); ProfileMaxHint.Text = "NR 100% · RT hardware"; }
        if (ProfileQualityRes != null) { ProfileQualityRes.Text = BadgeRes(cfgRes); ProfileQualityHint.Text = "NR 75% · RT hardware"; }
        if (ProfileBalancedRes != null) { ProfileBalancedRes.Text = BadgeRes(cfgRes); ProfileBalancedHint.Text = "NR 50% · RT hardware"; }
        if (ProfilePerfRes != null) { ProfilePerfRes.Text = BadgeRes(cfgRes); ProfilePerfHint.Text = "NR off · RT hardware"; }
        var weakRes = (W: 1920, H: 1080);
        if (ProfileWeakRes != null)
        {
            ProfileWeakRes.Text = BadgeRes(weakRes);
            ProfileWeakHint.Text = "RT off · Series S";
        }
        var hardcoreRes = (W: 1280, H: 720);
        if (ProfileHardcoreRes != null)
        {
            ProfileHardcoreRes.Text = BadgeRes(hardcoreRes);
            ProfileHardcoreHint.Text = "DLSS Desempenho";
        }
    }

    private void RefreshWheelInput()
    {
        if (WheelDirectionValue == null || WheelSpinTransform == null) return;
        var r = _wheelReader.Poll();
        UpdatePedalTelemetry(r);
        if (!r.Connected)
        {
            WheelSpinTransform.Angle = 0;
            WheelDirectionValue.Text = "AGUARDANDO VOLANTE";
            WheelAxisValue.Text = "XInput: nenhum controle conectado";
            WheelCalibrationValue.Text = r.Backend + " — conecte o HORI Force na USB";
            return;
        }

        if (!r.Calibrated)
        {
            // primeiros ~250 ms: acha o repouso real do sensor (o HORI tem pequena deriva de centro)
            WheelSpinTransform.Angle = 0;
            WheelDirectionValue.Text = "CALIBRANDO CENTRO…";
            WheelAxisValue.Text = $"{r.DeviceLabel} · LX bruto {r.RawAxis:+0;-0;0}";
            WheelCalibrationValue.Text = "Solte o volante por um instante para eu aprender o ponto de repouso.";
            return;
        }

        var angle = r.AngleDegrees;
        WheelSpinTransform.Angle = angle;
        // zona morta visual de 1,2° só para a agulha não tremer com o ruído do sensor em repouso
        var shown = Math.Abs(angle) < 1.2 ? 0.0 : angle;
        var side = shown > 0 ? "DIREITA" : shown < 0 ? "ESQUERDA" : "CENTRO";
        var pct = (int)Math.Round(Math.Abs(r.Normalized) * 100);
        WheelDirectionValue.Text = shown == 0 ? "CENTRO  ·  0°" : $"{side}  ·  {shown:+0;-0;0}°";
        WheelAxisValue.Text = $"{r.DeviceLabel} · LX {r.RawAxis:+0;-0;0} · {(r.Normalized * 100):+0;-0;0}%";
        WheelCalibrationValue.Text = $"Curso ±{r.MaxAngleDegrees:0}° ({r.RangeDegrees:0}° total) · centro calibrado em {r.CenterRaw:+0;-0;0} · posição {pct}%";
    }

    private const double PedalBarWidth = 190.0; // largura fixa das barras de pedal na página Volante

    /// <summary>
    /// Mostra os gatilhos do XInput (RT = acelerador, LT = freio) como barras de 0 a 100%, com o
    /// valor bruto 0..255 ao lado. É só leitura/telemetria: o GTA VI lê o HORI direto pelo XInput
    /// e não tem ajuste de sensibilidade do gatilho; o BRLauncher não altera a curva do jogo.
    /// </summary>
    private void UpdatePedalTelemetry(WheelInputReading r)
    {
        if (WheelThrottleFill == null || WheelBrakeFill == null) return;
        var thr = r.Connected ? r.ThrottlePercent : 0;
        var brk = r.Connected ? r.BrakePercent : 0;
        WheelThrottleFill.Width = PedalBarWidth * thr / 100.0;
        WheelBrakeFill.Width = PedalBarWidth * brk / 100.0;
        WheelThrottleValue.Text = r.Connected ? $"{thr}%  RT {r.RawThrottle}" : "—  RT —";
        WheelBrakeValue.Text = r.Connected ? $"{brk}%  LT {r.RawBrake}" : "—  LT —";
    }

    private void WheelRecenter_Click(object sender, RoutedEventArgs e)
    {
        _wheelReader.Recenter();
        WheelDirectionValue.Text = "CALIBRANDO CENTRO…";
        WheelCalibrationValue.Text = "Solte o volante por um instante…";
    }

    private void WheelScene_MouseMove(object sender, MouseEventArgs e) { if(WheelScene==null) return; var p=e.GetPosition(WheelScene); WheelTilt.AngleY=(p.X-WheelScene.ActualWidth/2)/18.0; WheelTilt.AngleX=-(p.Y-WheelScene.ActualHeight/2)/18.0; }
    private void WheelScene_MouseLeave(object sender, MouseEventArgs e) { WheelTilt.AngleX=0; WheelTilt.AngleY=0; }

    /// <summary>
    /// Painel do Wheel Bridge original: só mostra o estado do pacote oficial e liga/desliga o .asi.
    /// O WheelBridge.ini é do mod — o BRLauncher não grava nem altera esse arquivo.
    /// </summary>
    private void RefreshWheelPage()
    {
        var s = WheelBridgeService.Inspect(_cfg);
        WheelModsPath.Text = $"Pasta de mods: {s.ModsDir}";

        if (!s.Installed)
        {
            WheelAsiStatus.Text = "WheelBridge.asi · NÃO ENCONTRADO na pasta de mods";
            WheelAsiStatus.Foreground = Bad;
            WheelBadgeText.Text = "MOD AUSENTE";
            WheelToggleButton.IsEnabled = false;
            WheelToggleButton.Content = "Desativar mod";
        }
        else
        {
            var state = s.Enabled ? "ativo" : "desativado (.disabled)";
            WheelAsiStatus.Text = s.AsiOfficial
                ? $"WheelBridge.asi · oficial v{WheelBridgeService.Version} (SHA-256 confere) · {state}"
                : $"WheelBridge.asi · ATENÇÃO: diferente do oficial v{WheelBridgeService.Version} · {state}";
            WheelAsiStatus.Foreground = s.AsiOfficial ? Good : Bad;
            WheelBadgeText.Text = s.AsiOfficial ? $"ORIGINAL · v{WheelBridgeService.Version}" : "ATENÇÃO · VERIFICAR";
            WheelToggleButton.IsEnabled = true;
            WheelToggleButton.Content = s.Enabled ? "Desativar mod" : "Ativar mod";
        }

        WheelIniStatus.Text = s.IniPresent
            ? "WheelBridge.ini · presente (as opções são salvas pelo próprio mod)"
            : "WheelBridge.ini · ausente (o mod recria o padrão ao iniciar)";
        WheelIniStatus.Foreground = s.IniPresent ? Good : Warn;

        WheelFolderStatus.Text = s.FolderOk
            ? $"Pasta WheelBridge\\ · OK ({s.FolderFiles} arquivos: menu e skins oficiais)"
            : "Pasta WheelBridge\\ · ausente ou incompleta (menu e skins do mod)";
        WheelFolderStatus.Foreground = s.FolderOk ? Good : Bad;

        WheelLiveReadout.Text = !s.Installed
            ? $"WHEEL BRIDGE ORIGINAL · v{WheelBridgeService.Version} · AUSENTE"
            : s.Enabled
                ? $"WHEEL BRIDGE ORIGINAL · v{WheelBridgeService.Version} · ATIVO"
                : $"WHEEL BRIDGE ORIGINAL · v{WheelBridgeService.Version} · DESATIVADO";
    }

    private void WheelToggle_Click(object sender, RoutedEventArgs e)
    {
        var before = WheelBridgeService.Inspect(_cfg);
        if (!before.Installed) { WheelStatus.Text = "WheelBridge.asi não está na pasta de mods."; WheelStatus.Foreground = Bad; return; }
        var task = TaskCenter.Begin(before.Enabled ? "Wheel Bridge · desativar mod" : "Wheel Bridge · ativar mod", "VOLANTE");
        task.Report(45, "Renomeando WheelBridge.asi na pasta de mods oficial...");
        var (ok, err) = WheelBridgeService.SetEnabled(_cfg, !before.Enabled);
        RefreshWheelPage();
        WheelStatus.Text = ok
            ? (before.Enabled
                ? "Wheel Bridge desativado (.asi.disabled). Reinicie o jogo para aplicar."
                : "Wheel Bridge reativado. Reinicie o jogo para aplicar.")
            : "Não foi possível alterar: " + err;
        WheelStatus.Foreground = ok ? Good : Bad;
        if (ok) task.Complete(WheelStatus.Text); else task.Fail(WheelStatus.Text);
    }

    private void WheelOpenMods_Click(object sender, RoutedEventArgs e)
    {
        var mods = WheelBridgeService.ModsFolder(_cfg);
        Directory.CreateDirectory(mods);
        TryStart("explorer.exe", $"\"{mods}\"");
    }

    private void WheelGuide_Click(object sender, RoutedEventArgs e) => TryStart(WheelBridgeService.RepoUrl);

    // ============================================================
    //  Tarefas · progresso em tempo real
    // ============================================================
    private void RefreshTasksTick()
    {
        if (PageTasks == null || PageTasks.Visibility != Visibility.Visible) return;
        var version = TaskCenter.Version;
        var tasks = TaskCenter.Snapshot();
        var anyRunning = tasks.Any(t => t.IsRunning);
        if (version == _tasksVersion && !anyRunning) return;
        _tasksVersion = version;
        RenderTasks(tasks);
    }

    private void TasksClear_Click(object sender, RoutedEventArgs e)
    {
        TaskCenter.ClearFinished();
        _tasksVersion = -1;
        RefreshTasksTick();
    }

    private void RenderTasks(IReadOnlyList<LauncherTaskSnapshot> tasks)
    {
        var running = tasks.Count(t => t.IsRunning);
        var done = tasks.Count(t => t.State == LauncherTaskState.Completed);
        var failed = tasks.Count(t => t.State == LauncherTaskState.Failed);
        var canceled = tasks.Count(t => t.State == LauncherTaskState.Canceled);
        TasksCountRunning.Text = running.ToString();
        TasksCountDone.Text = done.ToString();
        TasksCountFailed.Text = (failed + canceled).ToString();
        TasksCountTotal.Text = tasks.Count.ToString();
        TasksSummaryText.Text = running > 0
            ? $"{running} tarefa(s) em andamento · atualizando ao vivo"
            : tasks.Count > 0 ? "Nenhuma tarefa em andamento · histórico desta sessão" : "Nenhuma tarefa registrada ainda";
        TasksSummaryText.Foreground = running > 0 ? ScanProgressBrush : Muted;
        TasksClearButton.IsEnabled = canceled + done + failed > 0;

        TasksList.Children.Clear();
        if (tasks.Count == 0)
        {
            var empty = new Border { Style = (Style)FindResource("Card"), Padding = new Thickness(24, 22, 24, 22) };
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = "TUDO TRANQUILO POR AQUI", Style = (Style)FindResource("Caption") });
            sp.Children.Add(new TextBlock
            {
                Text = "Quando você escanear o PC, aplicar perfis, preparar shaders, instalar runtimes ou iniciar o jogo, cada tarefa aparece aqui com barra de progresso, etapa atual, tempo decorrido e registros ao vivo.",
                Foreground = (Brush)FindResource("MutedBrush"),
                FontSize = 12.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 10, 0, 0)
            });
            empty.Child = sp;
            TasksList.Children.Add(empty);
            return;
        }

        foreach (var t in tasks) TasksList.Children.Add(BuildTaskCard(t));
    }

    private Border BuildTaskCard(LauncherTaskSnapshot t)
    {
        var stateRgb = t.State switch
        {
            LauncherTaskState.Running => Color.FromRgb(0x22, 0xD3, 0xEE),
            LauncherTaskState.Completed => Color.FromRgb(0x3D, 0xD6, 0x8C),
            LauncherTaskState.Failed => Color.FromRgb(0xFF, 0x5D, 0x7E),
            _ => Color.FromRgb(0xFF, 0xB4, 0x54)
        };
        var stateColor = new SolidColorBrush(stateRgb);
        var stateSoft = new SolidColorBrush(Color.FromArgb(32, stateRgb.R, stateRgb.G, stateRgb.B));
        var card = new Border
        {
            Style = (Style)FindResource("Card"),
            Padding = new Thickness(16, 13, 16, 13),
            Margin = new Thickness(0, 0, 0, 10),
            CornerRadius = new CornerRadius(10),
            Background = t.IsRunning ? new SolidColorBrush(Color.FromRgb(0x11, 0x1A, 0x1F)) : (Brush)FindResource("SurfaceBrush"),
            BorderBrush = t.IsRunning ? new SolidColorBrush(Color.FromArgb(170, stateRgb.R, stateRgb.G, stateRgb.B))
                : (Brush)FindResource("BorderBrush2"),
            BorderThickness = new Thickness(1)
        };

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // ---------- linha 1: título, categoria, horário/duração e selo de estado ----------
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var dot = new Ellipse { Width = 8, Height = 8, Fill = stateColor, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 9, 0) };
        if (t.IsRunning)
        {
            // pulso visual do LED de tarefa ativa
            var pulse = new System.Windows.Media.Animation.DoubleAnimation(1.0, 0.25, TimeSpan.FromMilliseconds(650))
            {
                AutoReverse = true,
                RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever
            };
            dot.BeginAnimation(OpacityProperty, pulse);
        }
        left.Children.Add(dot);
        var title = new TextBlock
        {
            Text = t.Title,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("TextBrush"),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            ToolTip = t.Title
        };
        left.Children.Add(title);
        left.Children.Add(new TextBlock
        {
            Text = "// " + t.Category,
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
            FontSize = 9.5,
            Foreground = t.IsRunning ? (Brush)FindResource("CyanBrush") : Muted,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(11, 1, 0, 0)
        });

        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
        right.Children.Add(new TextBlock
        {
            Text = $"{t.StartedAt:HH:mm:ss} · {t.ElapsedLabel}",
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
            FontSize = 10.5,
            Foreground = t.IsRunning ? ScanProgressBrush : Muted,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 11, 0)
        });
        var badgeText = t.State switch
        {
            LauncherTaskState.Running => "EM ANDAMENTO",
            LauncherTaskState.Completed => "CONCLUÍDA",
            LauncherTaskState.Failed => "FALHOU",
            _ => "CANCELADA"
        };
        right.Children.Add(new Border
        {
            Background = stateSoft,
            BorderBrush = stateColor,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(8, 3, 8, 3),
            Child = new TextBlock
            {
                Text = badgeText,
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = 9.5,
                FontWeight = FontWeights.Bold,
                Foreground = stateColor
            }
        });
        Grid.SetColumn(right, 1);
        header.Children.Add(left);
        header.Children.Add(right);
        Grid.SetRow(header, 0);
        root.Children.Add(header);

        // ---------- linha 2: etapa atual / resultado ----------
        var detailText = string.IsNullOrWhiteSpace(t.Detail)
            ? t.State switch
            {
                LauncherTaskState.Running => "Executando...",
                LauncherTaskState.Completed => "Tarefa concluída.",
                LauncherTaskState.Failed => "A tarefa não pôde ser concluída.",
                _ => "Tarefa cancelada."
            }
            : t.Detail;
        var detail = new TextBlock
        {
            Text = detailText,
            FontSize = 12.5,
            Foreground = t.State == LauncherTaskState.Failed ? Bad : (Brush)FindResource("TextBrush"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(17, 7, 0, 0)
        };
        Grid.SetRow(detail, 1);
        root.Children.Add(detail);

        // ---------- linha 3: barra de progresso + percentual / AO VIVO ----------
        var progressRow = new Grid { Margin = new Thickness(17, 10, 0, 0) };
        progressRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        progressRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
        var bar = new ProgressBar
        {
            Style = (Style)FindResource("Bar"),
            Height = 8,
            Maximum = 100,
            Minimum = 0,
            Value = t.IsIndeterminate ? 0 : t.State == LauncherTaskState.Running ? Math.Clamp(t.Progress, 0, 100) : t.State == LauncherTaskState.Completed ? 100 : Math.Clamp(t.Progress < 0 ? 0 : t.Progress, 0, 100),
            IsIndeterminate = t.IsIndeterminate,
            Foreground = t.State == LauncherTaskState.Running ? (Brush)FindResource("AccentGradient") : stateColor,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(bar, 0);
        progressRow.Children.Add(bar);
        var progressLabel = new TextBlock
        {
            Text = t.ProgressLabel,
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
            FontSize = 11,
            FontWeight = FontWeights.Bold,
            Foreground = stateColor,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (t.IsIndeterminate)
        {
            var blink = new System.Windows.Media.Animation.DoubleAnimation(1.0, 0.35, TimeSpan.FromMilliseconds(650))
            {
                AutoReverse = true,
                RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever
            };
            progressLabel.BeginAnimation(OpacityProperty, blink);
        }
        Grid.SetColumn(progressLabel, 1);
        progressRow.Children.Add(progressLabel);
        Grid.SetRow(progressRow, 2);
        root.Children.Add(progressRow);

        // ---------- linha 4: última linha de saída ao vivo (processos externos) ----------
        if (!string.IsNullOrWhiteSpace(t.LogLine))
        {
            var log = new TextBlock
            {
                Text = "› " + t.LogLine,
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = 10.5,
                Foreground = t.State == LauncherTaskState.Failed ? new SolidColorBrush(Color.FromRgb(0xFF, 0x8F, 0xA6)) : new SolidColorBrush(Color.FromRgb(0xD9, 0xDC, 0xE3)),
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(17, 8, 0, 0),
                ToolTip = t.LogLine
            };
            Grid.SetRow(log, 3);
            root.Children.Add(log);
        }

        card.Child = root;
        return card;
    }

    private void SaveConfig_Click(object sender, RoutedEventArgs e)
    {
        SaveConfigFromUi(silent: false);
        ConfigStatus.Text = "Configurações salvas.";
    }

    private void SaveConfigFromUi(bool silent)
    {
        _cfg.GameDir = GameDirBox.Text.Trim();
        _cfg.ExecPackDir = ExecPackBox.Text.Trim();
        _cfg.RuntimeRoot = RuntimeRootBox.Text.Trim();
        _cfg.DataDir = DataDirBox.Text.Trim();
        _cfg.CacheDir = CacheDirBox.Text.Trim();
        _cfg.ModsDir = ModsDirBox.Text.Trim();
        _cfg.Resolution = string.IsNullOrWhiteSpace(ResolutionBox.Text) ? _cfg.Resolution : ResolutionBox.Text.Trim();

        if (int.TryParse(FrameRateBox.Text.Trim(), out var fps) && fps > 0) _cfg.FrameRate = fps;
        _cfg.Language = string.IsNullOrWhiteSpace(LanguageBox.Text) ? "pt-BR" : LanguageBox.Text.Trim();
        _cfg.Console = SelectedTag(ConsoleCombo) is { Length: > 0 } c ? c : _cfg.Console;
        _cfg.Rt = SelectedTag(RtCombo) is { Length: > 0 } rt ? rt : _cfg.Rt;
        _cfg.Vsync = VsyncSwitch.IsChecked == true;
        _cfg.Ultrawide = UltrawideSwitch.IsChecked == true;
        _cfg.AllowTearing = TearingSwitch.IsChecked == true;
        _cfg.AsyncCompute = AsyncSwitch.IsChecked == true;
        UpdateOptionsFromUi(save: false);

        _cfg.Save();
        ApplyUpdateSchedule();
        UpdateResolutionLabels();

        if (!silent)
        {
            RefreshVersionLabels();
            RefreshHero();
        }
    }

    private void DetectRuntime_Click(object sender, RoutedEventArgs e)
    {
        _cfg.AutoDetect(fillMissingOnly: false);
        _cfg.Save();
        LoadConfigIntoUi();
        ConfigStatus.Text = "Caminhos detectados automaticamente.";
    }

    private void OpenGameFolder_Click(object sender, RoutedEventArgs e)
    {
        var raw = string.IsNullOrWhiteSpace(_cfg.GameDir) ? GameDirBox.Text.Trim() : _cfg.GameDir;
        var dir = GameAssemblyService.ResolveBuildDir(raw) ?? raw;
        if (!Directory.Exists(dir))
        {
            ShowInfo($"Pasta não encontrada:\n{dir}");
            return;
        }
        TryStart("explorer.exe", $"\"{dir}\"");
    }

    /// <summary>
    /// Configurações → "Juntar pastas agora": resolve a build, localiza a pasta do executável
    /// (early_xmas) e sobrepõe o executável/.pad à build, mostrando o resultado.
    /// </summary>
    private async void AssembleGame_Click(object sender, RoutedEventArgs e)
    {
        CloseHomeMenus();
        SaveConfigFromUi(silent: true);
        var task = TaskCenter.Begin("Juntar pastas do jogo", "JOGO");
        task.Report(15, "Localizando a build e a pasta do executável (early_xmas)...");
        if (AssembleStatus != null)
        {
            AssembleStatus.Text = "Juntando build + executável…";
            AssembleStatus.Foreground = ScanProgressBrush;
        }
        if (AssembleButton != null) AssembleButton.IsEnabled = false;
        try
        {
            var res = await Task.Run(() => GameAssemblyService.EnsureReady(_cfg));
            if (res.Ok)
            {
                _cfg.Save();
                GameDirBox.Text = _cfg.GameDir;
                ExecPackBox.Text = _cfg.ExecPackDir;
                if (AssembleStatus != null)
                {
                    AssembleStatus.Text = res.Message;
                    AssembleStatus.Foreground = Good;
                }
                ConfigStatus.Text = "Pastas do jogo unidas.";
                task.Complete(res.Message);
            }
            else
            {
                if (AssembleStatus != null)
                {
                    AssembleStatus.Text = res.Message;
                    AssembleStatus.Foreground = Bad;
                }
                task.Fail(res.Message);
                MessageBox.Show(this, res.Message, "BRLauncher", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        catch (Exception ex)
        {
            if (AssembleStatus != null)
            {
                AssembleStatus.Text = "Falha: " + ex.Message;
                AssembleStatus.Foreground = Bad;
            }
            task.Fail("Falha ao juntar pastas: " + ex.Message);
        }
        finally
        {
            if (AssembleButton != null) AssembleButton.IsEnabled = true;
            UpdateHomeButtonsState();
        }
    }

    // ============================================================
    //  Atualizações automáticas (BRLauncher + runtime BRLauncher)
    // ============================================================
    private void RefreshVersionLabels()
    {
        var launcher = $"BRLauncher {UpdateService.AppVersion}";
        var motor = SystemInfo.RuntimeVersion(_cfg.RuntimeRoot) ?? "?";
        SideVersion.Text = $"{launcher} · motor {motor}";
        if (UpdatesVersionText != null) UpdatesVersionText.Text = $"{launcher} · Runtime BRLauncher instalado: {motor}";
        if (HeroVersionText != null) HeroVersionText.Text = launcher;
        if (HeroRuntimeLabel != null) HeroRuntimeLabel.Text = $"runtime {motor}";
        if (RuntimeValue != null) RuntimeValue.Text = motor;
    }

    private void ApplyUpdateSchedule()
    {
        if (_updateTimer == null) return;
        if (_loadedOnce && !_isSelfTest && _cfg.AutoCheckUpdates)
        {
            if (!_updateTimer.IsEnabled) _updateTimer.Start();
        }
        else _updateTimer.Stop();
    }

    private void UpdateOptionsFromUi(bool save)
    {
        if (!_uiReady || _loadingConfigUi) return;
        _cfg.UpdateFeed = UpdateFeedBox.Text.Trim();
        _cfg.AutoCheckUpdates = AutoCheckUpdatesSwitch.IsChecked == true;
        _cfg.AutoInstallRuntimeUpdates = AutoRuntimeUpdatesSwitch.IsChecked == true;
        _cfg.AutoInstallLauncherUpdates = AutoLauncherUpdatesSwitch.IsChecked == true;
        if (!save) return;
        _cfg.Save();
        ApplyUpdateSchedule();
        if (!_cfg.AutoInstallRuntimeUpdates) _runtimeAutoPending = false;
    }

    private void UpdateOption_Changed(object sender, RoutedEventArgs e) => UpdateOptionsFromUi(save: true);

    private void UpdateFeedBox_LostFocus(object sender, RoutedEventArgs e) => UpdateOptionsFromUi(save: true);

    private void UpdateUpdateButtonsState()
    {
        if (CheckUpdatesButton == null) return;
        var busy = _updatesBusy || _updateCheckRunning;
        CheckUpdatesButton.IsEnabled = !busy;
        UpdateFeedBox.IsEnabled = !busy;
        AutoCheckUpdatesSwitch.IsEnabled = !busy;
        AutoRuntimeUpdatesSwitch.IsEnabled = !busy;
        AutoLauncherUpdatesSwitch.IsEnabled = !busy;
        InstallLauncherButton.Content = _stagedLauncher != null ? "Instalar e reiniciar" : "Baixar e instalar BRLauncher";
        InstallLauncherButton.IsEnabled = !busy && _launcherUpdate != null;
        UpdateRuntimeButton.IsEnabled = !busy && _runtimeUpdate != null;
        UpdateHomeButtonsState();
    }

    /// <summary>Estado dos botões do Início: Jogar, Atualizar, Carregar shaders e a linha de status.</summary>
    private void UpdateHomeButtonsState()
    {
        if (PlayButton == null || HomeUpdateButton == null || HomeShaderButton == null || HomeStatus == null) return;

        var running = GameRunner.IsRunning;
        var prepRunning = _prepRun != null && _prepRun.IsRunning;
        var updateBusy = _updatesBusy || _updateCheckRunning || _runtimeUpdating || _closingForUpdate;

        PlayButton.IsEnabled = !running;
        StopButton.IsEnabled = running;
        HomeUpdateButton.IsEnabled = !updateBusy;
        HomeShaderButton.IsEnabled = !running && !prepRunning && !_runtimeUpdating && !_closingForUpdate;

        if (HomeUpdateLabel != null)
            HomeUpdateLabel.Text = _launcherUpdate != null ? $"INSTALAR {_launcherUpdate.Version}"
                : _runtimeUpdate != null && !_cfg.AutoInstallRuntimeUpdates ? "ATUALIZAR RUNTIME"
                : "ATUALIZAR";

        if (_runtimeUpdating || _closingForUpdate)
        {
            HomeStatus.Text = "Aplicando atualização… aguarde (backup em Backups\\).";
            HomeStatus.Foreground = ScanProgressBrush;
        }
        else if (updateBusy)
        {
            HomeStatus.Text = "Verificando / baixando atualização…";
            HomeStatus.Foreground = ScanProgressBrush;
        }
        else if (prepRunning)
        {
            HomeStatus.Text = "Preparando shaders em segundo plano…";
            HomeStatus.Foreground = ScanProgressBrush;
        }
        else if (_launcherUpdate != null || _runtimeUpdate != null)
        {
            var parts = new List<string>();
            if (_launcherUpdate != null) parts.Add($"BRLauncher {_launcherUpdate.Version}");
            if (_runtimeUpdate != null) parts.Add($"runtime BRLauncher {_runtimeUpdate.Version}");
            var tail = running && _runtimeUpdate != null ? " — instala ao fechar o jogo" : "";
            HomeStatus.Text = "▲ Atualização: " + string.Join(" · ", parts) + tail;
            HomeStatus.Foreground = Warn;
        }
        else if (running)
        {
            HomeStatus.Text = "Jogo em execução pelo BRLauncher.";
            HomeStatus.Foreground = Good;
        }
        else
        {
            HomeStatus.Text = $"BRLauncher {UpdateService.AppVersion} · runtime BRLauncher {SystemInfo.RuntimeVersion(_cfg.RuntimeRoot) ?? "?"} · pronto para jogar";
            HomeStatus.Foreground = Muted;
        }
    }

    private static string Shorten(string? text, int max) =>
        string.IsNullOrEmpty(text) ? "" : (text.Length <= max ? text : text[..(max - 1)] + "…");

    private void SetSideUpdate(string text)
    {
        if (SideUpdateText == null) return;
        SideUpdateText.Text = text;
        SideUpdateText.Visibility = string.IsNullOrWhiteSpace(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ShowUpdateBadge()
    {
        if (_launcherUpdate == null && _runtimeUpdate == null)
        {
            if (!_updatesBusy && !_updateCheckRunning) SetSideUpdate("");
            return;
        }
        var parts = new List<string>();
        if (_launcherUpdate != null) parts.Add($"BRLauncher {_launcherUpdate.Version}");
        if (_runtimeUpdate != null) parts.Add($"runtime BRLauncher {_runtimeUpdate.Version}");
        SetSideUpdate("▲ ATUALIZAÇÃO: " + string.Join(" · ", parts) + " — clique para abrir");
    }

    private void SideUpdate_Click(object sender, MouseButtonEventArgs e) => NavigateTo(7);

    private void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        UpdateOptionsFromUi(save: true);
        _ = ManualCheckUpdatesAsync();
    }

    private async Task ManualCheckUpdatesAsync()
    {
        if (_updatesBusy || _updateCheckRunning) return;
        if (!await RunUpdateCheckAsync(manual: true)) return;
        await HandleRuntimeAutoInstallAsync(announcePending: true);
    }

    private async Task AutoCheckUpdatesAsync(bool allowApplyLauncher, int delayMs = 0)
    {
        if (_isSelfTest) return;
        if (delayMs > 0) await Task.Delay(delayMs);
        if (_updatesBusy || _updateCheckRunning || !_cfg.AutoCheckUpdates) return;
        if (!await RunUpdateCheckAsync(manual: false)) return;

        if (_launcherUpdate != null && _cfg.AutoInstallLauncherUpdates)
        {
            if (allowApplyLauncher)
            {
                await InstallLauncherUpdateAsync();
                return;
            }
            if (_stagedLauncher == null) await PrepareLauncherUpdateAsync();
        }
        await HandleRuntimeAutoInstallAsync(announcePending: true);
    }

    /// <summary>Com "Instalar runtime BRLauncher sozinho" ligado, baixa/aplica a release nova (jogo fechado) ou fica pendente.</summary>
    private async Task HandleRuntimeAutoInstallAsync(bool announcePending)
    {
        if (_runtimeUpdate == null || !_cfg.AutoInstallRuntimeUpdates) return;
        if (GameRunner.IsRunning)
        {
            _runtimeAutoPending = true;
            if (announcePending)
                UpdateStatus.Text += $"\nRuntime BRLauncher: feche o jogo para instalar {_runtimeUpdate.Version} automaticamente.";
            return;
        }
        await InstallRuntimeUpdateAsync(auto: true);
    }

    /// <summary>Chamado a cada segundo pelo timer: aplica a atualização pendente assim que o jogo fecha.</summary>
    private void TryStartPendingRuntimeUpdate()
    {
        if (!_runtimeAutoPending || _runtimeUpdate == null || _updatesBusy || _updateCheckRunning || _runtimeUpdating || _isSelfTest) return;
        if (!_cfg.AutoInstallRuntimeUpdates || GameRunner.IsRunning) return;
        _ = InstallRuntimeUpdateAsync(auto: true);
    }

        private async Task<bool> RunUpdateCheckAsync(bool manual)
    {
        if (_updateCheckRunning || _updatesBusy) return false;
        _updateCheckRunning = true;
        var task = TaskCenter.Begin(manual ? "Verificar atualizações" : "Verificar atualizações (automático)", "UPDATE");
        task.Report(5, "Consultando release do BRLauncher no GitHub e release do runtime...");
        if (manual) UpdateStatus.Text = "Verificando atualizações do BRLauncher e do runtime BRLauncher...";
        HomeStatus.Text = "Verificando atualizações...";
        HomeStatus.Foreground = ScanProgressBrush;
        UpdateUpdateButtonsState();
        try
        {
            task.Report(15, "Consultando BRLauncher e runtime BRLauncher em paralelo...");
            var lTask = UpdateService.CheckLauncherAsync(_cfg);
            var rTask = UpdateService.CheckRuntimeAsync(_cfg);
            var progressTask = Task.Run(async () =>
            {
                var pct = 18.0;
                while (!lTask.IsCompleted || !rTask.IsCompleted)
                {
                    pct = Math.Min(85, pct + 4);
                    var parts = new List<string>();
                    parts.Add(lTask.IsCompleted ? "BRLauncher OK" : "BRLauncher...");
                    parts.Add(rTask.IsCompleted ? "runtime OK" : "runtime...");
                    task.Report(pct, "Aguardando resposta: " + string.Join(" • ", parts));
                    await Task.Delay(350).ConfigureAwait(false);
                }
            });
            await Task.WhenAll(lTask, rTask);
            await progressTask;

            var (linfo, lerr, lnotconfigured) = lTask.Result;
            var rres = rTask.Result;
            var rinfo = rres.Info;
            var rerr = rres.Error;
            var rnote = rres.InfoNote;
            task.Report(90, "Processando resultado da verificação...");
            if (linfo?.Version != _launcherUpdate?.Version)
            {
                _launcherUpdate = linfo;
                _stagedLauncher = null;
            }
            else _launcherUpdate = linfo;
            _runtimeUpdate = rinfo;
            if (rinfo == null || !_cfg.AutoInstallRuntimeUpdates) _runtimeAutoPending = false;

            var lines = new List<string>();
            if (linfo != null)
                lines.Add($"BRLauncher: nova versão {linfo.Version} disponível (atual {linfo.CurrentVersion}).");
            else if (lnotconfigured)
                lines.Add($"BRLauncher {UpdateService.AppVersion}: sem fonte de atualização configurada (deixe o campo vazio para usar github.com/BRLauncher/BRLauncher ou informe uma URL/manifesto).");
            else if (!string.IsNullOrWhiteSpace(lerr))
                lines.Add("BRLauncher: " + lerr);
            else
                lines.Add($"BRLauncher {UpdateService.AppVersion}: você está na versão mais recente.");

            var motor = SystemInfo.RuntimeVersion(_cfg.RuntimeRoot) ?? "?";
            if (rinfo != null)
                lines.Add($"Runtime BRLauncher: nova versão {rinfo.Version} disponível (instalada {rinfo.CurrentVersion}).");
            else if (!string.IsNullOrWhiteSpace(rerr))
                lines.Add("Runtime BRLauncher: " + rerr);
            else if (!string.IsNullOrWhiteSpace(rnote))
                lines.Add(char.ToUpperInvariant(rnote[0]) + rnote[1..]);
            else
                lines.Add($"Runtime BRLauncher: {motor} é a versão mais recente.");
            lines.Add($"Última verificação: {DateTime.Now:HH:mm:ss}");
            UpdateStatus.Text = string.Join("\n", lines);

            var notes = new List<string>();
            if (linfo != null && !string.IsNullOrWhiteSpace(linfo.Notes)) notes.Add($"BRLauncher {linfo.Version}:\n{linfo.Notes.Trim()}");
            if (rinfo != null && !string.IsNullOrWhiteSpace(rinfo.Notes)) notes.Add($"Runtime BRLauncher {rinfo.Version}:\n{Shorten(rinfo.Notes.Trim(), 700)}");
            UpdateNotes.Text = string.Join("\n\n", notes);
            UpdateNotes.Visibility = notes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

            var summary = (linfo != null || rinfo != null)
                ? $"Atualizações encontradas: {(linfo != null ? "BRLauncher " + linfo.Version : "")}{(linfo != null && rinfo != null ? " • " : "")}{(rinfo != null ? "Runtime " + rinfo.Version : "")}"
                : "Nenhuma atualização encontrada.";
            if (!string.IsNullOrWhiteSpace(lerr) || !string.IsNullOrWhiteSpace(rerr))
                summary += " (alguma fonte falhou; veja Configurações/Atualizações)";
            else if (!string.IsNullOrWhiteSpace(rnote))
                summary = "Nenhuma atualização aplicável. " + Shorten(rnote, 120);
            task.Complete(summary);
            HomeStatus.Text = summary;
            HomeStatus.Foreground = (linfo != null || rinfo != null) ? Good : Muted;
            return true;
        }
        catch (Exception ex)
        {
            if (manual) UpdateStatus.Text = "Falha ao verificar atualizações: " + ex.Message;
            UpdateService.Log("falha na verificação: " + ex.Message);
            task.Fail("Falha ao verificar atualizações: " + ex.Message);
            HomeStatus.Text = "Falha ao verificar atualizações.";
            HomeStatus.Foreground = Bad;
            return false;
        }
        finally
        {
            _updateCheckRunning = false;
            UpdateUpdateButtonsState();
            ShowUpdateBadge();
        }
    }
private async Task PrepareLauncherUpdateAsync()
    {
        if (_launcherUpdate == null || _updatesBusy || _stagedLauncher != null) return;
        var info = _launcherUpdate;
        _updatesBusy = true;
        UpdateStatus.Text = $"Baixando BRLauncher {info.Version}…";
        UpdateProgress.Value = 0;
        UpdateProgress.Visibility = Visibility.Visible;
        UpdateUpdateButtonsState();
        SetSideUpdate($"Baixando BRLauncher {info.Version}…");
        var task = TaskCenter.Begin("Baixar BRLauncher " + info.Version, "UPDATE");
        try
        {
            var progress = new Progress<UpdateProgress>(p =>
            {
                UpdateProgress.Value = p.Percent;
                UpdateStatus.Text = p.Message;
                SetSideUpdate(Shorten(p.Message, 64));
                task.Report(p.Percent, p.Message);
            });
            _stagedLauncher = await UpdateService.PrepareLauncherUpdateAsync(info, progress);
            task.Complete($"BRLauncher {info.Version} baixado e conferido (SHA-256).");
            UpdateStatus.Text = $"BRLauncher {info.Version} baixado e conferido (SHA-256). Use \"Instalar e reiniciar\" para aplicar (backup em Backups\\) ou ele será aplicado na próxima abertura.";
        }
        catch (Exception ex)
        {
            task.Fail("Falha ao baixar BRLauncher: " + ex.Message);
            UpdateStatus.Text = "Falha ao baixar o BRLauncher: " + ex.Message;
            UpdateService.Log("erro download launcher: " + ex.Message);
        }
        finally
        {
            _updatesBusy = false;
            UpdateProgress.Visibility = Visibility.Collapsed;
            UpdateUpdateButtonsState();
            ShowUpdateBadge();
        }
    }

    private async Task InstallLauncherUpdateAsync()
    {
        if (_launcherUpdate == null || _updatesBusy || _closingForUpdate) return;
        if (_stagedLauncher == null) await PrepareLauncherUpdateAsync();
        if (_stagedLauncher == null || _launcherUpdate == null) return;
        var info = _launcherUpdate;
        try
        {
            _cfg.Save();
            _closingForUpdate = true;
            UpdateStatus.Text = $"Aplicando BRLauncher {info.Version}: fechando para trocar o executável (backup em Backups\\)…";
            UpdateService.StartLauncherUpdate(_stagedLauncher, info.Version);
            var task = TaskCenter.Begin("Instalar BRLauncher " + info.Version, "UPDATE");
            task.Complete("Aplicador iniciado: o BRLauncher fecha, troca o exe com backup e reabre sozinho.");
            await Task.Delay(300);
            Close();
        }
        catch (Exception ex)
        {
            _closingForUpdate = false;
            UpdateStatus.Text = "Falha ao iniciar o aplicador da atualização: " + ex.Message;
            UpdateService.Log("erro aplicador launcher: " + ex.Message);
            ShowInfo("Não foi possível iniciar a atualização do BRLauncher:\n" + ex.Message);
        }
    }

    private async Task InstallRuntimeUpdateAsync(bool auto)
    {
        if (_runtimeUpdate == null || _updatesBusy || _runtimeUpdating) return;
        if (GameRunner.IsRunning)
        {
            if (auto) _runtimeAutoPending = true;
            UpdateStatus.Text = "Feche o jogo antes de atualizar o runtime BRLauncher.";
            return;
        }
        var info = _runtimeUpdate;
        _updatesBusy = true;
        _runtimeUpdating = true;
        _runtimeAutoPending = false;
        UpdateProgress.Value = 0;
        UpdateProgress.Visibility = Visibility.Visible;
        UpdateStatus.Text = $"Baixando e aplicando runtime BRLauncher {info.Version}…";
        SetSideUpdate($"Baixando runtime BRLauncher {info.Version}…");
        UpdateUpdateButtonsState();
        var task = TaskCenter.Begin(auto ? "Atualizar runtime BRLauncher (automático)" : "Atualizar runtime BRLauncher", "UPDATE");
        try
        {
            var progress = new Progress<UpdateProgress>(p =>
            {
                UpdateProgress.Value = p.Percent;
                UpdateStatus.Text = p.Message;
                SetSideUpdate(Shorten(p.Message, 64));
                task.Report(p.Percent, p.Message);
            });
            await UpdateService.UpdateRuntimeAsync(_cfg, info, progress);
            _runtimeUpdate = null;
            _runtimeAutoPending = false;
            _runtimesVerified = false;
            RefreshVersionLabels();
            RefreshHero();
            task.Complete($"Runtime BRLauncher {info.Version} instalado. Backup em Backups\\Runtime-…; mods preservados e BRLauncherGame.exe sincronizado.");
            UpdateStatus.Text = $"Runtime BRLauncher atualizado para {info.Version}. Backup em Backups\\Runtime-…; mods e BRLauncherGame.exe preservados.";
            UpdateService.Log($"runtime {info.Version} instalado via UI (auto={auto}).");
        }
        catch (Exception ex)
        {
            task.Fail("Falha ao atualizar o runtime BRLauncher: " + ex.Message);
            UpdateStatus.Text = "Falha ao atualizar o runtime BRLauncher: " + ex.Message;
            UpdateService.Log("erro runtime: " + ex.Message);
        }
        finally
        {
            _updatesBusy = false;
            _runtimeUpdating = false;
            UpdateProgress.Visibility = Visibility.Collapsed;
            UpdateUpdateButtonsState();
            ShowUpdateBadge();
        }
    }

    private void InstallLauncherUpdate_Click(object sender, RoutedEventArgs e)
    {
        UpdateOptionsFromUi(save: false);
        _ = InstallLauncherUpdateAsync();
    }

    private void UpdateRuntime_Click(object sender, RoutedEventArgs e)
    {
        UpdateOptionsFromUi(save: false);
        _ = InstallRuntimeUpdateAsync(auto: false);
    }

    private void OpenUpdatesFolder_Click(object sender, RoutedEventArgs e)
    {
        try { Directory.CreateDirectory(UpdateService.UpdatesDir); } catch { }
        if (Directory.Exists(UpdateService.UpdatesDir))
            TryStart("explorer.exe", $"\"{UpdateService.UpdatesDir}\"");
        else
            ShowInfo("Não foi possível abrir a pasta de atualizações:\n" + UpdateService.UpdatesDir);
    }

    // ============================================================
    //  Monitor em tempo real
    // ============================================================
    private void RefreshStats()
    {
        if (!_loadedOnce) return;

        HudClock.Text = $"{DateTime.Now:HH:mm}";

        // ---------- GPU ----------
        var gpu = SystemInfo.QueryGpu();
        if (gpu != null)
        {
            SideGpuName.Text = gpu.Name;
            SideDriver.Text = $"{gpu.TotalGb:0.0} GB · driver {gpu.Driver}";
            ChkGpuDot.Fill = Good;
            ChkGpuText.Text = $"{gpu.TotalGb:0.#} GB";
            ChkGpuText.Foreground = ValueMuted;

            var vramPct = Math.Min(100, gpu.UsedPercent);
            var vramBrush = gpu.UsedPercent > 92 ? Bad : gpu.UsedPercent > 80 ? Warn : Accent;
            var vramHead = $"{gpu.UsedGb:0.0} GB";
            var vramExtra = $"{gpu.UsedPercent:0}% · {gpu.FreeGb:0.0} GB livres";
            VramValue.Text = vramHead;
            if (VramTotal != null) VramTotal.Text = $"/ {gpu.TotalGb:0.0} GB";
            VramSeg.Value = vramPct;
            VramSeg.Fill = vramBrush;
            VramSub.Text = $"{vramExtra} · {gpu.Temp:0} °C";
            VramFootValue.Text = vramHead;
            VramFootExtra.Text = $"/ {gpu.TotalGb:0.0} GB";
            VramFootSeg.Value = vramPct;
            VramFootSeg.Fill = vramBrush;

            PerfVramValue.Text = $"{gpu.UsedGb:0.00} / {gpu.TotalGb:0.00} GB";
            PerfVramBar.Value = vramPct;
            PerfVramBar.Foreground = vramBrush;
            PerfVramSub.Text = $"{gpu.UsedPercent:0}% em uso · {gpu.FreeGb:0.00} GB livres · {gpu.Name}";
        }
        else
        {
            SideGpuName.Text = "nvidia-smi indisponível";
            SideDriver.Text = "";
            ChkGpuDot.Fill = Bad;
            ChkGpuText.Text = "—";
            ChkGpuText.Foreground = Bad;
            VramValue.Text = "—";
            if (VramTotal != null) VramTotal.Text = "";
            VramSeg.Value = 0;
            VramSub.Text = "Driver NVIDIA não respondeu.";
            VramFootValue.Text = "—";
            VramFootExtra.Text = "";
            VramFootSeg.Value = 0;
            PerfVramValue.Text = "—";
            PerfVramSub.Text = "nvidia-smi não encontrado.";
        }

        // ---------- Memória ----------
        var mem = SystemInfo.GetMemory();
        var commitPct = mem.CommitLimitGb <= 0 ? 0 : mem.CommitUsedGb / mem.CommitLimitGb * 100.0;
        var commitPctClamped = Math.Min(100, commitPct);
        var commitBrush = commitPct > 92 ? Bad : commitPct > 80 ? Warn : Violet;
        var commitHead = $"{mem.CommitUsedGb:0.0} GB";
        CommitValue.Text = commitHead;
        if (CommitTotal != null) CommitTotal.Text = $"/ {mem.CommitLimitGb:0.0} GB";
        CommitSeg.Value = commitPctClamped;
        CommitSeg.Fill = commitBrush;
        CommitSub.Text = $"livre {mem.CommitFreeGb:0.0} GB · física {mem.PhysFreeGb:0.0} de {mem.PhysTotalGb:0.0} GB";
        CommitFootValue.Text = commitHead;
        CommitFootExtra.Text = $"/ {mem.CommitLimitGb:0.0} GB";
        CommitFootSeg.Value = commitPctClamped;
        CommitFootSeg.Fill = commitBrush;

        PerfCommitValue.Text = $"{mem.CommitUsedGb:0.00} / {mem.CommitLimitGb:0.00} GB";
        PerfCommitBar.Value = commitPctClamped;
        PerfCommitBar.Foreground = commitBrush;
        PerfCommitSub.Text = $"Commit livre {mem.CommitFreeGb:0.0} GB · RAM física {mem.PhysFreeGb:0.0} GB livres de {mem.PhysTotalGb:0.0} GB";

        var pagefile = SystemInfo.GetPagefile();
        var pagefileOk = pagefile.MaxMb >= 16384 || pagefile.MaxMb == 0;
        ChkPagefileDot.Fill = pagefileOk ? Good : Warn;
        ChkPagefileText.Text = pagefile.MaxMb > 0
            ? $"{pagefile.InitialMb} / {pagefile.MaxMb} MB"
            : "GERENCIADO PELO WINDOWS";
        ChkPagefileText.Foreground = pagefileOk ? ValueMuted : Warn;
        PerfPagefile.Text = $"Pagefile: {pagefile.Name} · inicial {pagefile.InitialMb} MB · máximo {pagefile.MaxMb} MB";

        // ---------- HAGS ----------
        var hags = SystemInfo.HagsEnabled();
        ChkHagsDot.Fill = hags == true ? Good : hags == false ? Warn : Muted;
        ChkHagsText.Text = hags == true ? "ATIVO" : hags == false ? "DESATIVADO" : "—";
        ChkHagsText.Foreground = hags == true ? Accent : hags == false ? Warn : ValueMuted;

        // ---------- Runtime / NR ----------
        var hasNr = SystemInfo.NeuralModelInstalled(_cfg.RuntimeRoot);
        ChkNrDot.Fill = hasNr ? Good : Bad;
        ChkNrText.Text = hasNr ? "INSTALADO" : "AUSENTE";
        ChkNrText.Foreground = hasNr ? ValueMuted : Bad;

        var runtimeExe = GameRunner.LaunchExe(_cfg);
        var hasRuntime = runtimeExe != null && File.Exists(runtimeExe);
        ChkRuntimeDot.Fill = hasRuntime ? Good : Bad;
        ChkRuntimeText.Text = hasRuntime ? (SystemInfo.RuntimeVersion(_cfg.RuntimeRoot) ?? "OK").ToUpperInvariant() : "NÃO ENCONTRADO";
        ChkRuntimeText.Foreground = hasRuntime ? Accent : Bad;

        // ---------- Jogo ----------
        var running = GameRunner.IsRunning;
        SetGameStatus(running);

        var gameExe = _cfg.GameExe;
        ChkGameDot.Fill = gameExe != null ? Good : Bad;
        ChkGameText.Text = gameExe != null ? "OK" : "NÃO ENCONTRADO";
        ChkGameText.Foreground = gameExe != null ? Good : Bad;

        // resumo das verificações (6 itens)
        var okCount = (gpu != null ? 1 : 0) + (hasNr ? 1 : 0) + (hasRuntime ? 1 : 0) +
                      (gameExe != null ? 1 : 0) + (pagefileOk ? 1 : 0) + (hags == true ? 1 : 0);
        var checkStatus = okCount == 6 ? Good : okCount >= 4 ? Warn : Bad;
        var checkBadge = okCount == 6 ? "TUDO PRONTO" : okCount >= 4 ? "QUASE PRONTO" : "REVISAR PENDÊNCIAS";
        ChecksSummary.Text = $"{okCount} de 6 OK";
        ChecksSummary.Foreground = checkStatus;
        ChecksBar.Value = okCount;
        ChecksBar.Foreground = checkStatus;
        ChecksRing.Value = okCount;
        ChecksRingValue.Text = $"{okCount}/6";
        ChecksRingOk.Text = okCount == 6 ? "OK" : okCount >= 4 ? "!" : "X";
        ChecksRingOk.Foreground = checkStatus;
        ChecksRingTitle.Text = okCount == 6 ? "Sistema aprovado" : okCount >= 4 ? "Quase pronto" : "Revisar pendências";
        ChecksRingDesc.Text = okCount == 6
            ? "Pagefile, HAGS, DLSS 5, jogo, motor e GPU conferidos."
            : $"Faltam {6 - okCount} de 6 itens — veja a lista abaixo e o PC Setup.";
        ChecksRingChip.BorderBrush = TintBrush(checkStatus, 0x52);
        ChecksRingChip.Background = TintBrush(checkStatus, 0x1A);
        ChecksRingChipText.Text = checkBadge;
        ChecksRingChipText.Foreground = checkStatus;
        if (ChecksTime != null) ChecksTime.Text = $"ÚLTIMA VERIFICAÇÃO · {DateTime.Now:HH:mm}";
        if (ChecksFootStatus != null)
        {
            ChecksFootStatus.Text = checkBadge;
            ChecksFootStatus.Foreground = checkStatus;
        }

        // ---------- FPS / log ----------
        var live = LogReader.Parse(LogReader.Tail(200));
        if (live.DlssRender != null) _dlssText = $"{live.DlssRender} → {live.DlssOutput}";
        UpdateFpsTelemetry(running, live);

        PerfAlert.Text = string.IsNullOrWhiteSpace(live.Alert)
            ? ""
            : $"Aviso do advisor: {live.Alert}";
    }

    private void SetGameStatus(bool running)
    {
        GameDot.Fill = running ? Good : Muted;
        GameChipText.Text = running ? "JOGO EM EXECUÇÃO" : "JOGO PARADO";
        GameValue.Text = running ? "Em execução" : "Parado";
        GameSub.Text = running
            ? "Motor gráfico ativo — o jogo está renderizando pela camada BRLauncher."
            : "Pronto para iniciar pelo BRLauncher.";
        if (RuntimeSub != null)
            RuntimeSub.Text = running
                ? "BRLauncherGame.exe · em execução"
                : "BRLauncherGame.exe · pronto para jogar";
        PlayLabel.Text = running ? "RODANDO" : "JOGAR";
        UpdateHomeButtonsState();
    }


    // ============================================================
    //  PC Setup (checagens + correções) e shaders offline
    // ============================================================
    private async Task RefreshSetupAsync()
    {
        if (_setupBusy) return;
        _setupBusy = true;
        var task = TaskCenter.Begin("Verificar PC Setup", "SISTEMA");
        task.Report(4, "Iniciando checagem do PC...");
        SetupStatus.Text = "Verificando (perfil NVIDIA, pagefile, GPU, mods...)…";
        SetupStatus.Foreground = Muted;
        try
        {
            var checks = await Task.Run(() => PcSetupService.Run(_cfg, (pct, msg) => task.Report(pct, msg)));
            task.Report(96, "Consolidando resultado das verificações...");
            RenderSetup(checks);

            int ok = checks.Count(c => c.Status == CheckStatus.Ok);
            int warn = checks.Count(c => c.Status == CheckStatus.Warn);
            int bad = checks.Count(c => c.Status == CheckStatus.Bad);
            SetupStatus.Text = $"{ok} OK · {warn} aviso(s) · {bad} problema(s)";
            SetupStatus.Foreground = bad > 0 ? Bad : warn > 0 ? Warn : Good;
            task.Complete($"{checks.Count} verificações concluídas · {ok} OK · {warn} aviso(s) · {bad} problema(s)");
        }
        catch (Exception ex)
        {
            SetupStatus.Text = "Falha na checagem: " + ex.Message;
            SetupStatus.Foreground = Bad;
            task.Fail("Falha na checagem: " + ex.Message);
        }
        finally { _setupBusy = false; }
    }

    private void SetupRefresh_Click(object sender, RoutedEventArgs e) => _ = RefreshSetupAsync();

    private void RenderSetup(List<SetupCheck> checks)
    {
        SetupList.Children.Clear();
        foreach (var c in checks)
        {
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 9) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var dot = new Ellipse { Width = 8, Height = 8, Fill = StatusBrush(c.Status), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 5, 0, 0) };
            grid.Children.Add(dot);

            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = c.Title, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("TextBrush") });
            sp.Children.Add(new TextBlock { Text = c.Detail, TextWrapping = TextWrapping.Wrap, FontSize = 11, Foreground = (Brush)FindResource("MutedBrush"), Margin = new Thickness(0, 2, 0, 0) });
            Grid.SetColumn(sp, 1);
            grid.Children.Add(sp);

            if (!string.IsNullOrEmpty(c.FixLabel))
            {
                var btn = new Button
                {
                    Style = (Style)FindResource("GhostButton"),
                    Content = c.FixLabel,
                    Tag = c.Id,
                    Height = 30,
                    Padding = new Thickness(12, 0, 12, 0),
                    FontSize = 11,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(8, 0, 0, 0),
                    ToolTip = c.NeedsAdmin ? "Precisa de administrador (UAC)" : null
                };
                btn.Click += Fix_Click;
                Grid.SetColumn(btn, 2);
                grid.Children.Add(btn);
            }
            SetupList.Children.Add(grid);
        }
    }

    private async void Fix_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.Tag is not string id) return;
        if (id is "pagefile" or "hags" or "nvprofile")
        {
            var answer = MessageBox.Show(this, "Esta correção pede permissão de administrador (UAC). Continuar?", "BRLauncher",
                MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes) return;
        }

        b.IsEnabled = false;
        var fixName = id switch
        {
            "pagefile" => "pagefile",
            "hags" => "HAGS",
            "nvprofile" => "perfil de shader da NVIDIA",
            "gpupref" => "GPU de alto desempenho",
            "preset" => "ajustes recomendados para a VRAM",
            _ => id
        };
        var task = TaskCenter.Begin($"Aplicar correção · {fixName}", "SISTEMA");
        task.Report(-1, $"Aplicando {fixName}... aguarde a conclusão.");
        SetupStatus.Text = "Aplicando correção…";
        var res = await Task.Run(() => PcSetupService.ApplyFix(id, _cfg));
        if (res.Ok) task.Complete("Correção aplicada: " + res.Message);
        else task.Fail("Não foi possível aplicar: " + res.Message);
        MessageBox.Show(this, res.Message, "BRLauncher", MessageBoxButton.OK,
            res.Ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        LoadConfigIntoUi();
        RefreshHero();
        await RefreshSetupAsync();
    }

    private void PrepShaders_Click(object sender, RoutedEventArgs e)
    {
        var mode = SelectedTag(PrepareModeCombo);
        if (string.IsNullOrEmpty(mode)) mode = "full";
        _ = RunShaderPrepFlowAsync(mode, launchAfter: false);
    }

    /// <summary>
    /// Fluxo único de preparação offline de shaders: usado pelo cartão do PC Setup, pelo menu
    /// CARREGAR SHADERS e por "Carregar shaders e jogar" (launchAfter = true abre o jogo ao terminar).
    /// </summary>
    private async Task RunShaderPrepFlowAsync(string mode, bool launchAfter)
    {
        if (_prepRun != null && _prepRun.IsRunning)
        {
            ShowInfo("A preparação de shaders já está em andamento. Aguarde terminar (o progresso está em PC Setup).");
            return;
        }
        if (GameRunner.IsRunning)
        {
            ShowInfo("Feche o jogo antes de preparar shaders.");
            return;
        }
        if (mode is not ("fast" or "balanced")) mode = "full";

        CloseHomeMenus();
        SelectTag(PrepareModeCombo, mode);
        _cfg.PrepareMode = mode;

        // Junta a build com a pasta do executável (early_xmas) antes de preparar os shaders.
        var assembly = await Task.Run(() => GameAssemblyService.EnsureReady(_cfg));
        if (!assembly.Ok)
        {
            PrepStatus.Text = assembly.Message;
            PrepStatus.Foreground = Bad;
            ShowInfo(assembly.Message);
            return;
        }
        _cfg.Save();
        if (GameDirBox != null) GameDirBox.Text = _cfg.GameDir;
        if (ExecPackBox != null) ExecPackBox.Text = _cfg.ExecPackDir;
        if (AssembleStatus != null) { AssembleStatus.Text = assembly.Message; AssembleStatus.Foreground = Good; }

        PrepLogBox.Text = $"> junção: {assembly.Message}{Environment.NewLine}";
        PrepShadersButton.IsEnabled = false;
        CancelPrepButton.IsEnabled = true;
        PrepStatus.Text = "Preparando shaders… (pode levar de minutos a horas no modo completo)";
        PrepStatus.Foreground = ScanProgressBrush;
        HomeStatus.Text = $"Preparando shaders ({mode})…";
        HomeStatus.Foreground = ScanProgressBrush;

        var modeLabel = mode switch { "fast" => "rápido", "balanced" => "balanceado", _ => "completo" };
        var task = TaskCenter.Begin($"Preparar shaders · modo {modeLabel}", "SHADERS");
        task.Report(-1, "Iniciando BRLauncherGame.exe prepare-shaders e preparando o cache offline...");
        var sb = new System.Text.StringBuilder();
        try
        {
            _prepRun = PcSetupService.StartShaderPrep(_cfg, mode,
                line => Dispatcher.BeginInvoke(() =>
                {
                    sb.AppendLine(line);
                    if (sb.Length > 120_000) sb.Remove(0, sb.Length - 90_000);
                    PrepLogBox.Text = sb.ToString();
                    PrepLogBox.ScrollToEnd();
                    task.Log(line);
                }),
                (ok, msg, compat) => Dispatcher.BeginInvoke(() =>
                {
                    PrepStatus.Text = msg + (compat ? " (modo compatibilidade)" : "");
                    PrepStatus.Foreground = ok ? Good : Bad;
                    PrepShadersButton.IsEnabled = true;
                    CancelPrepButton.IsEnabled = false;
                    UpdateHomeButtonsState();
                    if (ok) task.Complete(msg + (compat ? " · modo compatibilidade" : "") + " · pipelines prontos para o jogo.");
                    else if (msg.Contains("cancelada", StringComparison.OrdinalIgnoreCase)) task.Cancel(msg);
                    else task.Fail(msg + (compat ? " (modo compatibilidade)" : ""));

                    if (ok && launchAfter) _ = StartGameNowAsync();
                }));
        }
        catch (Exception ex)
        {
            task.Fail("Falha ao iniciar a preparação: " + ex.Message);
            PrepStatus.Text = "Falha: " + ex.Message;
            PrepStatus.Foreground = Bad;
            PrepShadersButton.IsEnabled = true;
            CancelPrepButton.IsEnabled = false;
            UpdateHomeButtonsState();
        }
    }

    private void CancelPrep_Click(object sender, RoutedEventArgs e)
    {
        if (_prepRun == null) return;
        var answer = MessageBox.Show(this, "Cancelar a preparação de shaders agora?", "BRLauncher",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer == MessageBoxResult.Yes) _prepRun.Cancel();
    }

    // ============================================================
    //  Runtimes
    // ============================================================
    private async Task RefreshRuntimesAsync()
    {
        if (_runtimesBusy) return;
        _runtimesBusy = true;
        var task = TaskCenter.Begin("Verificar runtimes do BRLauncher", "RUNTIMES");
        task.Report(2, "Preparando verificação dos componentes...");
        RuntimesVerifyButton.IsEnabled = false;
        RuntimesStatus.Text = "Verificando SHA-256 dos arquivos (alguns segundos)…";
        try
        {
            int done = 0;
            var total = RuntimesService.Components.Count;
            var progress = new Progress<string>(id =>
            {
                done++;
                var comp = RuntimesService.Components.FirstOrDefault(c => c.Id == id);
                var pct = 5 + 90.0 * Math.Clamp(done / (double)total, 0, 1);
                task.Report(pct, $"Conferindo SHA-256: {comp?.Label ?? id} ({Math.Min(done, total)}/{total})");
            });
            var st = await RuntimesService.VerifyAllAsync(_cfg.RuntimeRoot, progress);
            RenderRuntimes(st);
            _runtimesVerified = true;
            int ok = st.Count(x => x.State == RuntimeState.Ok);
            var nr = SystemInfo.NeuralModelInstalled(_cfg.RuntimeRoot) ? "instalado" : "ausente";
            task.Complete($"{ok} de {st.Count} componentes OK · assinaturas SHA-256 conferidas · modelo NR: {nr}");
        }
        catch (Exception ex)
        {
            RuntimesStatus.Text = "Falha na verificação: " + ex.Message;
            task.Fail("Falha na verificação: " + ex.Message);
        }
        finally
        {
            _runtimesBusy = false;
            RuntimesVerifyButton.IsEnabled = true;
        }
    }

    private void RenderRuntimes(List<RuntimeStatus> states)
    {
        RuntimesList.Children.Clear();
        _runtimeChecks.Clear();

        foreach (var st in states)
        {
            var c = st.Component;
            var grid = new Grid { Margin = new Thickness(0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var cb = new CheckBox
            {
                Tag = c.Id,
                VerticalAlignment = VerticalAlignment.Center,
                IsChecked = st.State != RuntimeState.Ok,
                IsEnabled = !_runtimesBusy,
                Margin = new Thickness(0, 0, 0, 0)
            };
            _runtimeChecks[c.Id] = cb;
            grid.Children.Add(cb);

            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = c.Label + (c.Required ? "" : "  (opcional)"), FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("TextBrush") });
            sp.Children.Add(new TextBlock { Text = st.Detail + "  ·  " + (string.IsNullOrEmpty(c.Folder) ? "raiz" : c.Folder + "\\"), TextWrapping = TextWrapping.Wrap, FontSize = 10.5, Foreground = (Brush)FindResource("MutedBrush"), Margin = new Thickness(0, 1, 0, 0) });
            Grid.SetColumn(sp, 1);
            grid.Children.Add(sp);

            var badge = new TextBlock
            {
                Text = st.State == RuntimeState.Ok ? "OK" : st.State == RuntimeState.Missing ? "AUSENTE" : "REPARAR",
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = 10.5,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = st.State == RuntimeState.Ok ? Good : st.State == RuntimeState.Missing ? Bad : Warn,
                Margin = new Thickness(8, 0, 8, 0)
            };
            Grid.SetColumn(badge, 2);
            grid.Children.Add(badge);

            var btn = new Button
            {
                Style = (Style)FindResource("GhostButton"),
                Content = "Reparar",
                Tag = c.Id,
                Height = 28,
                Padding = new Thickness(12, 0, 12, 0),
                FontSize = 11,
                IsEnabled = !_runtimesBusy,
                Visibility = st.State == RuntimeState.Ok ? Visibility.Collapsed : Visibility.Visible
            };
            btn.Click += RuntimeRepairOne_Click;
            Grid.SetColumn(btn, 3);
            grid.Children.Add(btn);

            var tile = new Border { Background = new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1B)), BorderBrush = new SolidColorBrush(Color.FromRgb(0x22, 0x25, 0x2D)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(9), Padding = new Thickness(10, 8, 8, 8), Margin = new Thickness(0, 0, 0, 6), Child = grid };
            RuntimesList.Children.Add(tile);
        }

        int ok = states.Count(x => x.State == RuntimeState.Ok);
        var nr = SystemInfo.NeuralModelInstalled(_cfg.RuntimeRoot) ? "instalado" : "ausente";
        RuntimesStatus.Text = $"{ok} de {states.Count} componentes verificados · modelo NR: {nr}";
        RuntimesStatus.Foreground = ok == states.Count ? Good : Warn;
    }

    private void RuntimeRepairOne_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button b && b.Tag is string id) _ = InstallRuntimesAsync(new[] { id });
    }

    private void RuntimesVerify_Click(object sender, RoutedEventArgs e) => _ = RefreshRuntimesAsync();

    private void RuntimesPending_Click(object sender, RoutedEventArgs e)
    {
        if (_runtimeChecks.Count == 0)
        {
            _ = RefreshRuntimesAsync().ContinueWith(_ => Dispatcher.BeginInvoke(() => SelectPending()), TaskScheduler.Default);
            return;
        }
        SelectPending();
    }

    private void SelectPending()
    {
        foreach (var kv in _runtimeChecks)
        {
            var status = RuntimesService.Components.First(x => x.Id == kv.Key);
            var isOk = RuntimesService.VerifyOne(_cfg.RuntimeRoot, status).State == RuntimeState.Ok;
            kv.Value.IsChecked = !isOk;
        }
    }

    private void RuntimesInstall_Click(object sender, RoutedEventArgs e)
    {
        var ids = _runtimeChecks.Where(kv => kv.Value.IsChecked == true).Select(kv => kv.Key).ToList();
        if (ids.Count == 0)
        {
            ShowInfo("Marque pelo menos um componente (ou use \"Selecionar pendentes\").");
            return;
        }
        var answer = MessageBox.Show(this, $"Baixar e verificar {ids.Count} componente(s)?\n\nOs arquivos vêm dos servidores oficiais e são conferidos por SHA-256.", "BRLauncher",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer == MessageBoxResult.Yes) _ = InstallRuntimesAsync(ids);
    }

    private async Task InstallRuntimesAsync(IEnumerable<string> ids)
    {
        if (_runtimesBusy) return;
        _runtimesBusy = true;
        var idList = ids.ToList();
        var labels = idList.Select(id => RuntimesService.Components.FirstOrDefault(c => c.Id == id)?.Label ?? id).ToList();
        var task = TaskCenter.Begin(
            idList.Count == 1 ? $"Instalar/Reparar runtime · {labels[0]}" : $"Instalar/Reparar {idList.Count} runtimes",
            "RUNTIMES");
        task.Report(3, "Preparando script oficial get-runtimes.ps1...");
        RuntimesInstallButton.IsEnabled = false;
        RuntimesVerifyButton.IsEnabled = false;
        RuntimesPendingButton.IsEnabled = false;
        RuntimesLogBox.Clear();
        RuntimesStatus.Text = "Instalando/reparando (baixa e verifica cada arquivo)…";
        RuntimesStatus.Foreground = ScanProgressBrush;

        int exitCode = -1;
        int concluded = 0;
        void Observe(string line)
        {
            task.Log(line);
            if (line.Contains("is already verified", StringComparison.OrdinalIgnoreCase))
            {
                concluded = Math.Min(idList.Count, concluded + 1);
                var label = line.Split(" is already verified")[0].Trim().TrimStart('[');
                task.Report(5 + 88.0 * concluded / idList.Count, $"Já verificado: {label} ({concluded}/{idList.Count})");
            }
            else if (line.StartsWith("Downloading ", StringComparison.OrdinalIgnoreCase))
            {
                var what = line["Downloading ".Length..].Trim().TrimEnd('.');
                task.Report(Math.Min(92, 5 + 88.0 * (concluded + 0.25) / idList.Count), $"Baixando e conferindo assinatura: {what}...");
            }
            else if (line.StartsWith("Verified runtime files are in", StringComparison.OrdinalIgnoreCase))
            {
                concluded = Math.Min(idList.Count, concluded + 1);
                task.Report(Math.Min(95, 5 + 88.0 * concluded / idList.Count), $"Arquivos verificados por SHA-256 e gravados ({concluded}/{idList.Count})");
            }
        }
        try
        {
            if (string.IsNullOrWhiteSpace(_cfg.RuntimeRoot) || !Directory.Exists(_cfg.RuntimeRoot))
            {
                task.Fail("Pasta do motor não configurada ou não encontrada.");
                ShowInfo("Configure a pasta do motor em Configurações.");
                return;
            }

            var proc = RuntimesService.StartInstall(_cfg.RuntimeRoot, idList);
            var sb = new System.Text.StringBuilder();
            proc.OutputDataReceived += (_, ev) => { if (ev.Data != null) { AppendRuntimeLog(sb, ev.Data); Observe(ev.Data); } };
            proc.ErrorDataReceived += (_, ev) => { if (ev.Data != null) { AppendRuntimeLog(sb, ev.Data); Observe(ev.Data); } };
            proc.EnableRaisingEvents = true;
            var exited = new TaskCompletionSource<int>();
            proc.Exited += (_, _) => exited.TrySetResult(proc.ExitCode);
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();

            exitCode = await Task.WhenAny(exited.Task, Task.Delay(TimeSpan.FromMinutes(30))) == exited.Task
                ? await exited.Task
                : -1;
            AppendRuntimeLog(sb, exitCode == 0 ? "== Concluído sem erros ==" : $"== Terminou com código {exitCode} ==");
            if (exitCode == 0) task.Report(97, "Instalação concluída sem erros. Revalidando os runtimes...");
            else task.Fail(exitCode == -1 ? "Tempo limite de 30 minutos excedido." : $"O instalador terminou com código {exitCode}. Veja o log na aba Runtimes.");
        }
        catch (Exception ex)
        {
            task.Fail("Falha ao instalar: " + ex.Message);
            AppendRuntimeLog(new System.Text.StringBuilder(), "ERRO: " + ex.Message);
        }
        finally
        {
            _runtimesBusy = false;
            RuntimesInstallButton.IsEnabled = true;
            RuntimesVerifyButton.IsEnabled = true;
            RuntimesPendingButton.IsEnabled = true;
            await RefreshRuntimesAsync();
            if (exitCode == 0) task.Complete($"Concluído: {idList.Count} componente(s) processado(s) e revalidado(s) por SHA-256.");
        }
    }

    private void AppendRuntimeLog(System.Text.StringBuilder sb, string line)
    {
        Dispatcher.BeginInvoke(() =>
        {
            sb.AppendLine(line);
            if (sb.Length > 120_000) sb.Remove(0, sb.Length - 90_000);
            RuntimesLogBox.Text = sb.ToString();
            RuntimesLogBox.ScrollToEnd();
        });
    }

    private void RuntimesOpen_Click(object sender, RoutedEventArgs e)
    {
        var dir = _cfg.RuntimeRoot;
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
        {
            ShowInfo("Pasta do motor não encontrada.");
            return;
        }
        TryStart("explorer.exe", $"\"{dir}\"");
    }

    // ============================================================
    //  Mods
    // ============================================================
    private void RefreshMods()
    {
        RefreshModsLibrary();
        var list = ModsService.Scan(_cfg);
        ModsList.Children.Clear();
        ModsDisableNativeSwitch.IsChecked = _cfg.DisableNativeMods;

        if (list.Count == 0)
        {
            var folder = ModsService.MainFolder(_cfg) ?? "?";
            ModsList.Children.Add(new TextBlock
            {
                Text = $"Nenhum mod encontrado em {folder}.\nColoque .dll ou .asi confiáveis ali (ou aponte a pasta extra em Configurações).",
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12,
                Foreground = (Brush)FindResource("MutedBrush"),
                Margin = new Thickness(0, 6, 0, 6)
            });
            ModsStatus.Text = "0 mods";
            ModsStatus.Foreground = Muted;
            return;
        }

        foreach (var m in list)
        {
            var grid = new Grid { Margin = new Thickness(0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var dot = new Ellipse
            {
                Width = 8, Height = 8,
                Fill = m.Conflict ? Bad : m.Enabled ? Good : Muted,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 0)
            };
            grid.Children.Add(dot);

            var sp = new StackPanel();
            sp.Children.Add(new TextBlock
            {
                Text = m.Name + (m.Conflict ? "  ·  CONFLITO (mesmo nome nas duas pastas)" : ""),
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = m.Enabled ? (Brush)FindResource("TextBrush") : (Brush)FindResource("MutedBrush")
            });
            sp.Children.Add(new TextBlock
            {
                Text = $"{m.Folder}  ·  {m.Size / 1024.0:0} KB  ·  {(m.Enabled ? "ativo" : "desativado (.off)")}",
                TextWrapping = TextWrapping.Wrap,
                FontSize = 10.5,
                Foreground = (Brush)FindResource("MutedBrush"),
                Margin = new Thickness(0, 1, 0, 0)
            });
            Grid.SetColumn(sp, 1);
            grid.Children.Add(sp);

            var btn = new Button
            {
                Style = (Style)FindResource("GhostButton"),
                Content = m.Enabled ? "Desativar" : "Ativar",
                Tag = m,
                Height = 28,
                Padding = new Thickness(12, 0, 12, 0),
                FontSize = 11,
                Margin = new Thickness(8, 0, 0, 0)
            };
            btn.Click += ModToggle_Click;
            Grid.SetColumn(btn, 2);
            grid.Children.Add(btn);

            ModsList.Children.Add(grid);
        }

        int on = list.Count(x => x.Enabled), off = list.Count - on, conflict = list.Count(x => x.Conflict);
        ModsStatus.Text = $"{on} ativo(s) · {off} desativado(s)" + (conflict > 0 ? $" · {conflict} em conflito" : "");
        ModsStatus.Foreground = conflict > 0 ? Bad : on > 0 ? Good : Muted;
    }

    private void LoadModProfilesIntoUi()
    {
        if (ModProfileCombo == null) return;
        var selected = ModProfileCombo.SelectedItem?.ToString();
        ModProfileCombo.Items.Clear();
        foreach (var name in ModsService.ListProfiles()) ModProfileCombo.Items.Add(name);
        if (!string.IsNullOrWhiteSpace(selected)) ModProfileCombo.SelectedItem = selected;
    }

    private async void ModsIntegrity_Click(object sender, RoutedEventArgs e)
    {
        ModsIntegrityStatus.Text = "Calculando hashes...";
        var task = TaskCenter.Begin("Gerar manifesto de integridade dos mods", "MODS");
        task.Report(-1, "Calculando SHA-256 de cada DLL/ASI da pasta de mods...");
        try
        {
            var path = await Task.Run(() => ModsService.SaveIntegrityReport(_cfg));
            var count = ModsService.BuildIntegrity(_cfg).Count;
            ModsIntegrityStatus.Text = $"{count} arquivo(s) · manifesto salvo";
            ModsIntegrityStatus.Foreground = Good;
            task.Complete($"{count} arquivo(s) conferido(s) · manifesto salvo em Dados\\{Path.GetFileName(path)}.");
        }
        catch (Exception ex) { ModsIntegrityStatus.Text = "Falha: " + ex.Message; ModsIntegrityStatus.Foreground = Bad; task.Fail("Falha: " + ex.Message); }
    }

    private void ModsSaveProfile_Click(object sender, RoutedEventArgs e)
    {
        var task = TaskCenter.Begin("Salvar loadout de mods", "MODS");
        task.Report(35, "Lendo mods ativos e gravando o loadout...");
        try { var path = ModsService.SaveProfile(_cfg, ModProfileNameBox.Text); task.Report(90, $"Loadout gravado: {Path.GetFileName(path)}"); LoadModProfilesIntoUi(); ModProfileCombo.SelectedItem = Path.GetFileNameWithoutExtension(path); ModsIntegrityStatus.Text = "Loadout salvo sem apagar arquivos."; ModsIntegrityStatus.Foreground = Good; task.Complete($"Loadout \"{Path.GetFileNameWithoutExtension(path)}\" salvo sem apagar arquivos."); }
        catch (Exception ex) { ModsIntegrityStatus.Text = ex.Message; ModsIntegrityStatus.Foreground = Warn; task.Fail(ex.Message); }
    }

    private void ModsApplyProfile_Click(object sender, RoutedEventArgs e)
    {
        if (GameRunner.IsRunning) { ShowInfo("Feche o jogo antes de aplicar um loadout."); return; }
        var name = ModProfileCombo.SelectedItem?.ToString();
        if (string.IsNullOrWhiteSpace(name)) { ModsIntegrityStatus.Text = "Selecione um loadout."; ModsIntegrityStatus.Foreground = Warn; return; }
        var task = TaskCenter.Begin($"Aplicar loadout de mods · {name}", "MODS");
        task.Report(25, "Comparando os mods ativos com o loadout e renomeando os arquivos...");
        var r = ModsService.ApplyProfile(_cfg, name); RefreshMods();
        ModsIntegrityStatus.Text = $"Loadout aplicado: {r.Changed} alterado(s)" + (r.Failed > 0 ? $" · {r.Failed} falha(s)" : "");
        ModsIntegrityStatus.Foreground = r.Failed > 0 ? Warn : Good;
        if (r.Failed > 0) task.Fail(ModsIntegrityStatus.Text); else task.Complete(ModsIntegrityStatus.Text);
    }
    private void ModToggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.Tag is not ModEntry m) return;
        if (GameRunner.IsRunning)
        {
            ShowInfo("Feche o jogo antes de ativar/desativar mods.");
            return;
        }
        var task = TaskCenter.Begin((m.Enabled ? "Desativar mod · " : "Ativar mod · ") + m.Name, "MODS");
        task.Report(45, $"Renomeando {m.Name} em {m.Folder}...");
        var r = ModsService.SetEnabled(m, !m.Enabled);
        if (!r.Ok) { task.Fail("Não foi possível: " + r.Error); ShowInfo("Não foi possível: " + r.Error); }
        else task.Complete(m.Enabled ? $"{m.Name} desativado (renomeado para .off)." : $"{m.Name} reativado.");
        RefreshMods();
    }

    private void ModsRefresh_Click(object sender, RoutedEventArgs e) => RefreshMods();

    private void ModsAllOn_Click(object sender, RoutedEventArgs e) => ModsSetAll(true);

    private void ModsAllOff_Click(object sender, RoutedEventArgs e) => ModsSetAll(false);

    private void ModsSetAll(bool enabled)
    {
        if (GameRunner.IsRunning)
        {
            ShowInfo("Feche o jogo antes de ativar/desativar mods.");
            return;
        }
        var answer = MessageBox.Show(this, enabled ? "Ativar todos os mods?" : "Desativar todos os mods? (nada é apagado, só renomeado com .off)", "BRLauncher",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;
        var task = TaskCenter.Begin(enabled ? "Ativar todos os mods" : "Desativar todos os mods", "MODS");
        task.Report(20, "Renomeando os arquivos .dll/.asi conforme solicitado...");
        var (changed, failed) = ModsService.SetAll(_cfg, enabled);
        RefreshMods();
        ModsStatus.Text = $"{changed} alterado(s)" + (failed > 0 ? $" · {failed} falha(s)" : "");
        if (failed > 0) task.Fail(ModsStatus.Text); else task.Complete(ModsStatus.Text);
    }

    private void ModsOpen_Click(object sender, RoutedEventArgs e)
    {
        var dir = ModsService.MainFolder(_cfg);
        if (dir == null || !Directory.Exists(dir))
        {
            ShowInfo("Pasta mods\\ não encontrada ao lado do motor gráfico.");
            return;
        }
        TryStart("explorer.exe", $"\"{dir}\"");
    }

    // ============================================================
    //  Instalação de mod por link do GitHub (somente GitHub, com SHA-256)
    // ============================================================
    private async void ModsInstallFromGitHub_Click(object sender, RoutedEventArgs e)
    {
        if (_modsLibraryBusy)
        {
            ShowInfo("Aguarde terminar a operação atual de mods.");
            return;
        }
        var link = (GitHubModLinkBox.Text ?? "").Trim();
        if (string.IsNullOrWhiteSpace(link))
        {
            GitHubModStatus.Text = "Informe o link do mod no GitHub (repositório ou release).";
            GitHubModStatus.Foreground = Warn;
            return;
        }
        if (GameRunner.IsRunning)
        {
            ShowInfo("Feche o jogo antes de instalar mods.");
            return;
        }

        var answer = MessageBox.Show(this,
            "Instalar mod a partir deste link do GitHub?\n\n" + link + "\n\nO BRLauncher vai baixar apenas do github.com, conferir SHA-256 quando publicado, verificar os arquivos e instalar na pasta mods com backup.",
            "BRLauncher", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;

        _modsLibraryBusy = true;
        var task = TaskCenter.Begin("Instalar mod do GitHub", "MODS");
        GitHubModStatus.Text = "Consultando release no GitHub...";
        GitHubModStatus.Foreground = Muted;
        try
        {
            var res = await Task.Run(() => GitHubModInstallService.InstallAsync(_cfg, link, new Progress<UpdateProgress>(p =>
            {
                Dispatcher.Invoke(() =>
                {
                    GitHubModStatus.Text = p.Message;
                    task.Report(p.Percent, p.Message);
                });
            }), CancellationToken.None));

            RefreshMods();
            RefreshModsLibrary();
            if (res.Ok)
            {
                var warn = res.Warnings.Count > 0 ? " Avisos: " + string.Join(" | ", res.Warnings) : "";
                GitHubModStatus.Text = "✅ " + res.Message + (string.IsNullOrWhiteSpace(res.Sha256) ? "" : " SHA-256: " + res.Sha256[..12] + "…") + warn;
                GitHubModStatus.Foreground = Good;
                task.Complete(res.Message);
                ShowInfo(res.Message + "\n\nPasta: " + res.InstalledPath + (res.InstalledFiles.Count > 0 ? "\nArquivos: " + string.Join(", ", res.InstalledFiles.Select(Path.GetFileName)) : "") + warn);
            }
            else
            {
                GitHubModStatus.Text = "❌ " + res.Message;
                GitHubModStatus.Foreground = Bad;
                task.Fail(res.Message);
                ShowInfo(res.Message);
            }
        }
        catch (Exception ex)
        {
            GitHubModStatus.Text = "❌ Falha: " + ex.Message;
            GitHubModStatus.Foreground = Bad;
            task.Fail(ex.Message);
            ShowInfo("Falha ao instalar mod do GitHub: " + ex.Message);
        }
        finally
        {
            _modsLibraryBusy = false;
        }
    }

    // ============================================================
    //  Instalar mod de arquivo local (.zip/.asi/.dll)
    // ============================================================
    private void ModsBrowseLocal_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Selecionar arquivo do mod (.zip, .asi ou .dll)",
            Filter = "Mods (*.zip;*.asi;*.dll)|*.zip;*.asi;*.dll|Pacotes ZIP (*.zip)|*.zip|Mods ASI/DLL (*.asi;*.dll)|*.asi;*.dll|Todos os arquivos (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };
        var start = ExistingFolderOrParent(LocalModFileBox.Text)
                    ?? ExistingFolderOrParent(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));
        if (start != null) dlg.InitialDirectory = start;
        if (dlg.ShowDialog(this) != true) return;
        LocalModFileBox.Text = dlg.FileName ?? "";
        LocalModStatus.Text = "Arquivo selecionado — clique em Instalar arquivo.";
        LocalModStatus.Foreground = Muted;
    }

    private async void ModsInstallLocal_Click(object sender, RoutedEventArgs e)
    {
        if (_modsLibraryBusy)
        {
            ShowInfo("Aguarde terminar a operação atual de mods.");
            return;
        }
        var file = (LocalModFileBox.Text ?? "").Trim();
        if (string.IsNullOrWhiteSpace(file) || !File.Exists(file))
        {
            LocalModStatus.Text = "Escolha um arquivo .zip, .asi ou .dll.";
            LocalModStatus.Foreground = Warn;
            return;
        }
        if (GameRunner.IsRunning)
        {
            ShowInfo("Feche o jogo antes de instalar mods.");
            return;
        }

        var answer = MessageBox.Show(this,
            $"Instalar mod a partir do arquivo?\n\n{Path.GetFileName(file)}\n\nO BRLauncher valida o conteúdo, faz backup dos arquivos substituídos em Backups\\ModsInstall_<datahora>\\ e instala na pasta mods do runtime.",
            "BRLauncher", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;

        _modsLibraryBusy = true;
        if (LocalModInstallButton != null) LocalModInstallButton.IsEnabled = false;
        var task = TaskCenter.Begin("Instalar mod de arquivo", "MODS");
        LocalModStatus.Text = "Verificando e instalando arquivo...";
        LocalModStatus.Foreground = Muted;
        try
        {
            var res = await GitHubModInstallService.InstallLocalFileAsync(_cfg, file, new Progress<UpdateProgress>(p =>
            {
                Dispatcher.Invoke(() =>
                {
                    LocalModStatus.Text = p.Message;
                    task.Report(p.Percent, p.Message);
                });
            }));

            RefreshMods();
            RefreshModsLibrary();
            if (res.Ok)
            {
                LocalModStatus.Text = "✅ " + res.Message;
                LocalModStatus.Foreground = Good;
                task.Complete(res.Message);
                ShowInfo(res.Message + "\n\nPasta: " + res.InstalledPath
                    + (res.InstalledFiles.Count > 0 ? "\nArquivos: " + string.Join(", ", res.InstalledFiles.Select(Path.GetFileName)) : ""));
            }
            else
            {
                LocalModStatus.Text = "❌ " + res.Message;
                LocalModStatus.Foreground = Bad;
                task.Fail(res.Message);
                ShowInfo(res.Message);
            }
        }
        catch (Exception ex)
        {
            LocalModStatus.Text = "❌ Falha: " + ex.Message;
            LocalModStatus.Foreground = Bad;
            task.Fail(ex.Message);
            ShowInfo("Falha ao instalar mod do arquivo: " + ex.Message);
        }
        finally
        {
            _modsLibraryBusy = false;
            if (LocalModInstallButton != null) LocalModInstallButton.IsEnabled = true;
        }
    }

    // ============================================================
    //  Biblioteca de mods do BRLauncher (pasta Mods\)
    // ============================================================
    private void RefreshModsLibrary()
    {
        try
        {
            var s = ModsLibraryService.Snapshot();
            ModsLibraryStatus.Text = s.Detail;
            ModsLibraryStatus.Foreground = s.Exists ? Good : Muted;
        }
        catch (Exception ex)
        {
            ModsLibraryStatus.Text = "Não foi possível ler a biblioteca Mods\\: " + ex.Message;
            ModsLibraryStatus.Foreground = Warn;
        }
    }

    private async void ModsLibraryCompile_Click(object sender, RoutedEventArgs e)
    {
        if (_modsLibraryBusy)
        {
            ShowInfo("A biblioteca de mods já está sendo processada. Aguarde terminar.");
            return;
        }
        _modsLibraryBusy = true;
        var task = TaskCenter.Begin("Compilar mods e gerar pacotes .zip", "MODS");
        ModsLibraryStatus.Text = "Preparando a biblioteca Mods\\...";
        ModsLibraryStatus.Foreground = Muted;
        try
        {
            task.Report(1, "Criando/importando fontes e prontos e compilando com build.bat...");
            var res = await Task.Run(() => ModsLibraryService.BuildAll(_cfg, (msg, pct) => task.Report(pct, msg)));
            RefreshModsLibrary();
            if (res.Ok)
            {
                task.Complete(res.Message);
                var extra = res.PackagePath.Length > 0 ? $"\n\nPacote do mod compilado:\n{res.PackagePath}" : "";
                if (res.Warnings.Count > 0) extra += "\n\nAvisos: " + string.Join(" | ", res.Warnings);
                ShowInfo(res.Message + extra);
            }
            else
            {
                task.Fail(res.Message);
                ShowInfo("A biblioteca foi concluída com falhas:\n" + res.Message);
            }
        }
        catch (Exception ex)
        {
            ModsLibraryStatus.Text = "Falha: " + ex.Message;
            ModsLibraryStatus.Foreground = Bad;
            task.Fail("Falha: " + ex.Message);
        }
        finally { _modsLibraryBusy = false; }
    }

    private async void ModsLibraryImport_Click(object sender, RoutedEventArgs e)
    {
        if (_modsLibraryBusy)
        {
            ShowInfo("A biblioteca de mods já está sendo processada. Aguarde terminar.");
            return;
        }
        _modsLibraryBusy = true;
        var task = TaskCenter.Begin("Importar mods do runtime para Mods\\", "MODS");
        task.Report(1, "Copiando fontes e mods prontos do runtime (somente leitura)...");
        try
        {
            var res = await Task.Run(() => ModsLibraryService.Import(_cfg, (msg, pct) => task.Report(pct, msg)));
            RefreshModsLibrary();
            if (res.Ok) task.Complete(res.Message);
            else task.Fail(res.Message);
            ShowInfo(res.Message);
        }
        catch (Exception ex)
        {
            ModsLibraryStatus.Text = "Falha: " + ex.Message;
            ModsLibraryStatus.Foreground = Bad;
            task.Fail("Falha: " + ex.Message);
        }
        finally { _modsLibraryBusy = false; }
    }

    private void ModsLibraryOpen_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            ModsLibraryService.EnsureStructure();
            RefreshModsLibrary();
            TryStart("explorer.exe", $"\"{ModsLibraryService.LibraryDir}\"");
        }
        catch (Exception ex) { ShowInfo("Não foi possível abrir a pasta Mods\\: " + ex.Message); }
    }

    private void ModsDisableNative_Click(object sender, RoutedEventArgs e)
    {
        _cfg.DisableNativeMods = ModsDisableNativeSwitch.IsChecked == true;
        _cfg.Save();
        RefreshMods();
    }

    // ============================================================
    //  Avançado
    // ============================================================
    private void LoadAdvancedIntoUi()
    {
        SelectTag(DlssPresetCombo, _cfg.DlssPreset);
        SelectTag(RrPresetCombo, _cfg.RrPreset);
        SelectTag(DlssInt8Combo, _cfg.DlssInt8);
        SelectTag(SubrenderWorkersCombo, _cfg.SubrenderWorkers.ToString(System.Globalization.CultureInfo.InvariantCulture));
        SelectTag(PsInputCombo, _cfg.PsInput);
        SelectTag(DsStrengthCombo, _cfg.DsTriggerStrength);
        SelectTag(DsLightbarCombo, _cfg.DsLightbar);
        SelectTag(PrepareModeCombo, _cfg.PrepareMode);

        MipBiasBox.Text = _cfg.MipBias?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "";
        StreamBudgetBox.Text = _cfg.StreamBudgetMb?.ToString() ?? "";
        CardBudgetBox.Text = _cfg.CardBudgetMb?.ToString() ?? "";
        KeptMipsBox.Text = _cfg.KeptMipsMb?.ToString() ?? "";
        DstorageBox.Text = _cfg.DStorageCacheGb?.ToString() ?? "";

        LazyPipelinesSwitch.IsChecked = _cfg.LazyPipelines;
        MfgSwitch.IsChecked = _cfg.UseMfgUnlocker;
        PerfOverlaySwitch.IsChecked = _cfg.PerfOverlay;
        OverlayEnableSwitch.IsChecked = _cfg.PerfOverlay;
        HideBannerSwitch.IsChecked = _cfg.HidePipelineBanner;
        DredSwitch.IsChecked = _cfg.GpuCrashDiagnostics;
        WeatherSwitch.IsChecked = _cfg.WeatherFix;
        RainSwitch.IsChecked = _cfg.RainFix;
        SkipIntroSwitch.IsChecked = _cfg.SkipIntro;
        DsTriggersSwitch.IsChecked = _cfg.DsTriggers;
        DsHapticsSwitch.IsChecked = _cfg.DsHaptics;
        RawReflectionsSwitch.IsChecked = _cfg.RawReflections;
        SelectTag(AnisoFilterCombo, _cfg.AnisoFilter);
        UltrawidePlaneSwitch.IsChecked = _cfg.UltrawidePlane;
        RefreshLabChecklist();
    }

    private void SaveAdvanced_Click(object sender, RoutedEventArgs e)
    {
        var task = TaskCenter.Begin("Salvar opções avançadas", "AVANÇADO");
        task.Report(30, "Validando e gravando opções LARP_* em Dados\\config.json...");
        _cfg.DlssPreset = SelectedTag(DlssPresetCombo) is { Length: > 0 } p ? p : "default";
        _cfg.RrPreset = SelectedTag(RrPresetCombo) is { Length: > 0 } rr ? rr : "default";
        _cfg.DlssInt8 = SelectedTag(DlssInt8Combo) is { Length: > 0 } i ? i : "off";
        _cfg.SubrenderWorkers = int.TryParse(SelectedTag(SubrenderWorkersCombo), out var w) ? w : 0;
        _cfg.PsInput = SelectedTag(PsInputCombo) is { Length: > 0 } ps ? ps : "auto";
        _cfg.DsTriggerStrength = SelectedTag(DsStrengthCombo) is { Length: > 0 } ds ? ds : "strong";
        _cfg.DsLightbar = SelectedTag(DsLightbarCombo) is { Length: > 0 } lb ? lb : "dynamic";
        _cfg.PrepareMode = SelectedTag(PrepareModeCombo) is { Length: > 0 } pm ? pm : "full";

        _cfg.MipBias = ParseDoubleBox(MipBiasBox);
        _cfg.StreamBudgetMb = ParseLongBox(StreamBudgetBox);
        _cfg.CardBudgetMb = ParseLongBox(CardBudgetBox);
        _cfg.KeptMipsMb = ParseLongBox(KeptMipsBox);
        _cfg.DStorageCacheGb = ParseLongBox(DstorageBox);

        _cfg.LazyPipelines = LazyPipelinesSwitch.IsChecked == true;
        _cfg.UseMfgUnlocker = MfgSwitch.IsChecked == true;
        _cfg.PerfOverlay = PerfOverlaySwitch.IsChecked == true;
        OverlayEnableSwitch.IsChecked = _cfg.PerfOverlay;
        _cfg.HidePipelineBanner = HideBannerSwitch.IsChecked == true;
        _cfg.GpuCrashDiagnostics = DredSwitch.IsChecked == true;
        _cfg.WeatherFix = WeatherSwitch.IsChecked == true;
        _cfg.RainFix = RainSwitch.IsChecked == true;
        _cfg.SkipIntro = SkipIntroSwitch.IsChecked == true;
        _cfg.DsTriggers = DsTriggersSwitch.IsChecked == true;
        _cfg.DsHaptics = DsHapticsSwitch.IsChecked == true;
        _cfg.RawReflections = RawReflectionsSwitch.IsChecked == true;
        _cfg.AnisoFilter = SelectedTag(AnisoFilterCombo) is { Length: > 0 } af ? af : "16x";
        _cfg.UltrawidePlane = UltrawidePlaneSwitch.IsChecked == true;

        _cfg.Save();
        LoadAdvancedIntoUi();
        AdvancedStatus.Text = GameRunner.IsRunning ? "Salvo. Reinicie o jogo para aplicar." : "Salvo.";
        AdvancedStatus.Foreground = Good;
        task.Complete(GameRunner.IsRunning
            ? "Opções avançadas salvas. Reinicie o jogo para aplicar."
            : "Opções avançadas salvas em config.json.");
    }

    private void ResetAdvanced_Click(object sender, RoutedEventArgs e)
    {
        var task = TaskCenter.Begin("Restaurar opções avançadas padrão", "AVANÇADO");
        task.Report(35, "Gravando valores padrão do runtime em config.json...");
        var d = new LauncherConfig();
        _cfg.DlssPreset = d.DlssPreset; _cfg.RrPreset = d.RrPreset; _cfg.DlssInt8 = d.DlssInt8; _cfg.MipBias = null;
        _cfg.SubrenderWorkers = 0; _cfg.LazyPipelines = false; _cfg.UseMfgUnlocker = true;
        _cfg.PerfOverlay = d.PerfOverlay; OverlayEnableSwitch.IsChecked = _cfg.PerfOverlay; _cfg.HidePipelineBanner = false; _cfg.GpuCrashDiagnostics = false;
        _cfg.WeatherFix = false; _cfg.RainFix = false; _cfg.SkipIntro = true;
        _cfg.PsInput = "auto"; _cfg.DsTriggers = true; _cfg.DsHaptics = true;
        _cfg.DsTriggerStrength = "strong"; _cfg.DsLightbar = "dynamic";
        _cfg.StreamBudgetMb = null; _cfg.CardBudgetMb = null; _cfg.KeptMipsMb = null; _cfg.DStorageCacheGb = null;
        _cfg.RawReflections = false; _cfg.AnisoFilter = d.AnisoFilter; _cfg.UltrawidePlane = false;
        _cfg.PrepareMode = "full";
        _cfg.Save();
        LoadAdvancedIntoUi();
        AdvancedStatus.Text = "Padrões restaurados.";
        AdvancedStatus.Foreground = Warn;
        task.Complete("Padrões restaurados e salvos.");
    }

    // ============================================================
    //  PortWatch Lab: padrão de teste (1440p → 4K, RT, sem FG)
    // ============================================================
    private void RefreshLabChecklist()
    {
        if (LabChecklistText == null || LabBadge == null || LabApplyButton == null) return;
        var path = SettingsService.FindSettingsPath(_cfg.DataDir);
        var hasIni = File.Exists(path);
        var s = hasIni ? SettingsService.Load(path) : new GameSettings();
        var eval = PortWatchLabService.Evaluate(_cfg, s, SystemInfo.RuntimeVersion(_cfg.RuntimeRoot),
            PortWatchLabService.ReadScalingMode(path));

        var sb = new System.Text.StringBuilder();
        foreach (var c in eval.Checks)
        {
            var tag = c.Ok ? "[OK]" : c.Advisory ? "[REC]" : "[FALTA]";
            sb.AppendLine($"{tag} {c.Label} — {c.Detail}");
        }
        LabChecklistText.Text = sb.ToString().TrimEnd();

        LabBadge.Text = eval.Ready
            ? $"PRONTO PARA O LAB · {eval.HardOk}/{eval.HardTotal} obrigatórios · {eval.AdvisoryOk}/{eval.AdvisoryTotal} recomendados"
            : $"FALTAM REQUISITOS · {eval.HardOk}/{eval.HardTotal} obrigatórios · {eval.AdvisoryOk}/{eval.AdvisoryTotal} recomendados";
        LabBadge.Foreground = eval.Ready ? Good : Warn;
        LabApplyButton.IsEnabled = hasIni;
        if (!hasIni && string.IsNullOrEmpty(LabStatusText.Text))
        {
            LabStatusText.Text = "settings.ini ainda não existe — abra o jogo uma vez pelo BRLauncher para o runtime criá-lo; depois aplique o padrão do Lab.";
            LabStatusText.Foreground = Warn;
        }
    }

    private void LabApply_Click(object sender, RoutedEventArgs e)
    {
        var path = SettingsService.FindSettingsPath(_cfg.DataDir);
        var task = TaskCenter.Begin("Aplicar padrão do PortWatch Lab", "AVANÇADO");
        task.Report(25, "Fazendo backup do settings.ini e gravando o padrão do Lab (4K, DLSS Qualidade, RT, sem Frame Generation)...");
        var res = PortWatchLabService.ApplyStandard(_cfg, path);
        if (!res.Ok)
        {
            LabStatusText.Text = res.Message;
            LabStatusText.Foreground = Bad;
            task.Fail(res.Message);
            return;
        }

        task.Report(65, "Salvando as opções de lançamento em Dados\\config.json...");
        _cfg.Save();
        task.Report(85, "Atualizando Gráficos, Início e a conferência do Lab...");
        LoadConfigIntoUi();
        LoadGraphicsIntoUi();
        RefreshHero();
        RefreshLabChecklist();

        var msg = res.Message + (GameRunner.IsRunning
            ? " · reinicie o jogo para aplicar."
            : " · abra o jogo pelo BRLauncher e siga a checklist.");
        LabStatusText.Text = msg;
        LabStatusText.Foreground = Good;
        task.Complete(msg);
    }

    private async void LabCopyReport_Click(object sender, RoutedEventArgs e)
    {
        var task = TaskCenter.Begin("Gerar resumo do teste do Lab", "AVANÇADO");
        task.Report(20, "Lendo settings.ini, runtime e hardware...");
        var path = SettingsService.FindSettingsPath(_cfg.DataDir);
        var s = File.Exists(path) ? SettingsService.Load(path) : new GameSettings();
        var rtVer = SystemInfo.RuntimeVersion(_cfg.RuntimeRoot);
        var eval = PortWatchLabService.Evaluate(_cfg, s, rtVer, PortWatchLabService.ReadScalingMode(path));

        task.Report(50, "Lendo hardware (GPU, CPU, RAM, tela)...");
        HardwareProfile? hw = null;
        try { hw = await Task.Run(() => HardwareScanner.Scan(_cfg.RuntimeRoot)); } catch { }

        var text = PortWatchLabService.BuildReport(_cfg, s, eval, hw, rtVer, DateTime.Now);
        var saved = PortWatchLabService.WriteReport(text);

        var copied = false;
        for (int attempt = 0; attempt < 3 && !copied; attempt++)
        {
            try { Clipboard.SetText(text); copied = true; }
            catch { await Task.Delay(120); }
        }

        var lines = text.Split('\n').Length;
        var parts = new List<string>
        {
            copied ? "Resumo copiado para a área de transferência" : "Não foi possível copiar para a área de transferência"
        };
        if (saved != null) parts.Add($"salvo em Dados\\{Path.GetFileName(saved)}");
        var msg = string.Join(" · ", parts) + $" ({lines} linhas · {eval.HardOk}/{eval.HardTotal} obrigatórios · {eval.AdvisoryOk}/{eval.AdvisoryTotal} recomendados).";
        LabStatusText.Text = msg;
        LabStatusText.Foreground = copied || saved != null ? Good : Warn;
        if (copied || saved != null) task.Complete(msg);
        else task.Fail(msg);
    }

    private void LabRefresh_Click(object sender, RoutedEventArgs e)
    {
        RefreshLabChecklist();
        if (File.Exists(SettingsService.FindSettingsPath(_cfg.DataDir)))
        {
            LabStatusText.Text = $"Checklist reavaliada às {DateTime.Now:HH:mm:ss}.";
            LabStatusText.Foreground = Muted;
        }
    }

    private static long? ParseLongBox(TextBox box) =>
        long.TryParse(box.Text?.Trim(), out var v) && v >= 0 ? v : null;

    private static double? ParseDoubleBox(TextBox box) =>
        double.TryParse(box.Text?.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && double.IsFinite(v)
            ? v : null;

    private static Brush StatusBrush(CheckStatus s) => s switch
    {
        CheckStatus.Ok => Good,
        CheckStatus.Warn => Warn,
        CheckStatus.Bad => Bad,
        _ => Muted
    };

    private static Brush TintBrush(Brush source, byte alpha) =>
        source is SolidColorBrush s ? new SolidColorBrush(Color.FromArgb(alpha, s.Color.R, s.Color.G, s.Color.B)) : source;

    // ============================================================
    //  Helpers
    // ============================================================
    // Paleta Neon Vice (espelha Theme\Styles.xaml e Services\ThemeService.cs)
    private static readonly System.Windows.Media.Brush Accent =
        new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x00, 0xE5, 0xFF));

    private static readonly System.Windows.Media.Brush Good =
        new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x39, 0xFF, 0x88));

    private static readonly System.Windows.Media.Brush Warn =
        new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xFF, 0xD1, 0x66));

    private static readonly System.Windows.Media.Brush Bad =
        new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xFF, 0x5D, 0x7E));

    private static readonly System.Windows.Media.Brush Muted =
        new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x9D, 0x8B, 0xD0));

    private static readonly System.Windows.Media.Brush ValueMuted =
        new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xB9, 0xAB, 0xDF));

    private static readonly System.Windows.Media.Brush Violet =
        new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x9B, 0x7B, 0xFF));

    private static readonly System.Windows.Media.Brush ScanProgressBrush =
        new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x00, 0xE5, 0xFF));

    private static readonly System.Windows.Media.Brush ScanDoneBrush =
        new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x39, 0xFF, 0x88));

    private static void SelectTag(ComboBox combo, string? tag)
    {
        foreach (var item in combo.Items.OfType<ComboBoxItem>())
        {
            if (string.Equals(item.Tag as string, tag, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = item;
                return;
            }
        }
        if (combo.SelectedIndex < 0 && combo.Items.Count > 0) combo.SelectedIndex = 0;
    }

    private static string SelectedTag(ComboBox combo) => (combo.SelectedItem as ComboBoxItem)?.Tag as string ?? "";

    private void ShowInfo(string message) =>
        MessageBox.Show(this, message, "BRLauncher", MessageBoxButton.OK, MessageBoxImage.Information);

    private static void TryStart(string file, string? args = null)
    {
        try
        {
            var psi = new ProcessStartInfo(file) { UseShellExecute = true };
            if (!string.IsNullOrWhiteSpace(args)) psi.Arguments = args;
            Process.Start(psi);
        }
        catch { }
    }

    // ============================================================
    //  Temas e cores (página Temas)
    // ============================================================
    private static readonly string[] ThemePaletteHex =
    [
        "#00E5FF", "#7DF9FF", "#FF2E9A", "#FF8A3D", "#FFD166",
        "#FFB454", "#FF6B5E", "#FF5D7E", "#FF4FA3", "#9B7BFF",
        "#39FF88", "#7CE8B8", "#FFB13D", "#E9E1FF", "#DCD0FF",
        "#B9ABDF", "#9D8BD0", "#8E7BC4", "#38BDF8", "#4D8DFF",
        "#C9B8FF", "#FFE08A", "#FFE3F1", "#FFE0B0", "#5BE8A4",
        "#00C8FF", "#FF8CC6", "#FFFFFF", "#F1EBFF", "#CFC2F2",
        "#1E1246", "#120A2A", "#07040F", "#0A0518", "#3A2670"
    ];

    private void BuildThemeUi()
    {
        var swatchStyle = (Style)FindResource("ThemeSwatchButton");

        ThemePresetsPanel.Children.Clear();
        foreach (var preset in ThemeService.Presets)
        {
            var btn = new Button
            {
                Style = swatchStyle,
                Background = new SolidColorBrush(preset.Accent),
                Foreground = ContrastText(preset.Accent),
                Content = preset.Name,
                Tag = preset.Id,
                ToolTip = preset.Description
            };
            btn.Click += (_, _) => ThemeSelectPreset(preset.Id);
            ThemePresetsPanel.Children.Add(btn);
        }

        ThemePalettePanel.Children.Clear();
        foreach (var hex in ThemePaletteHex)
        {
            var color = ThemeService.TryParseColor(hex) ?? Colors.White;
            var btn = new Button
            {
                Style = swatchStyle,
                Background = new SolidColorBrush(color),
                Width = 34,
                Height = 34,
                Padding = new Thickness(0),
                Margin = new Thickness(0, 0, 8, 8),
                ToolTip = hex,
                Tag = hex
            };
            btn.Click += (_, _) =>
            {
                ThemeHexBox.Text = hex;
                SetThemePickPreview(color);
                ThemeApplyCustomColor(color);
            };
            ThemePalettePanel.Children.Add(btn);
        }

        RefreshThemeUi();
        LoadOverlayIntoUi();
    }

    private void RefreshThemeUi()
    {
        var id = ( _cfg.ThemePreset ?? "default").Trim().ToLowerInvariant();
        string name, desc, hex;
        var color = ThemeService.Default.Accent;

        if (id == "custom")
        {
            color = ThemeService.TryParseColor(_cfg.ThemeAccent) ?? ThemeService.Default.Accent;
            hex = ThemeService.ToHex(color);
            name = "Personalizado";
            desc = "Cor escolhida na paleta ou informada em HEX; mantém o mesmo layout do launcher.";
        }
        else
        {
            var p = ThemeService.FindPreset(id);
            color = p.Accent;
            hex = ThemeService.ToHex(color);
            name = p.Name;
            desc = p.Description;
        }

        SetThemePreview(ThemeCurrentPreview, color);
        SetThemePickPreview(color);
        ThemeCurrentName.Text = name;
        ThemeCurrentDesc.Text = desc;
        ThemeCurrentHex.Text = "Cor de destaque: " + hex;
        ThemeHexBox.Text = hex;

        foreach (var btn in ThemePresetsPanel.Children.OfType<Button>())
            btn.Opacity = string.Equals(btn.Tag as string, id, StringComparison.OrdinalIgnoreCase) ? 1 : 0.78;
    }

    private static void SetThemePreview(Border border, System.Windows.Media.Color color)
    {
        if (border.Background is SolidColorBrush b && !b.IsFrozen) b.Color = color;
        else border.Background = new SolidColorBrush(color);
    }

    private void SetThemePickPreview(System.Windows.Media.Color color) => SetThemePreview(ThemePickPreview, color);

    private static Brush ContrastText(System.Windows.Media.Color c)
    {
        var lum = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
        return new SolidColorBrush(lum > 150 ? System.Windows.Media.Color.FromRgb(0x05, 0x18, 0x1D) : Colors.White);
    }

    private void ThemeSelectPreset(string id)
    {
        var p = ThemeService.FindPreset(id);
        ThemeService.ApplyPreset(p);
        _cfg.ThemePreset = p.Id;
        _cfg.ThemeAccent = ThemeService.ToHex(p.Accent);
        _cfg.Save();
        RefreshThemeUi();
        ThemeStatus.Text = "Tema aplicado: " + p.Name + " (" + ThemeService.ToHex(p.Accent) + ")";
        var task = TaskCenter.Begin("Aplicar tema " + p.Name, "TEMA");
        task.Complete("Tema " + p.Name + " aplicado e salvo; layout original preservado.");
    }

    private void ThemeApplyCustomColor(System.Windows.Media.Color color)
    {
        ThemeService.ApplyCustom(color);
        var hex = ThemeService.ToHex(color);
        _cfg.ThemePreset = "custom";
        _cfg.ThemeAccent = hex;
        _cfg.Save();
        RefreshThemeUi();
        ThemeStatus.Text = "Cor personalizada aplicada: " + hex + " (salva para próximas aberturas).";
        var task = TaskCenter.Begin("Aplicar cor " + hex, "TEMA");
        task.Complete("Cor " + hex + " aplicada ao launcher e salva no config.");
    }

    private void ThemeApplyCustom_Click(object sender, RoutedEventArgs e)
    {
        var color = ThemeService.TryParseColor(ThemeHexBox.Text);
        if (color == null)
        {
            ThemeStatus.Text = "Cor inválida. Use um código HEX como #00E5FF ou 39FF88.";
            ThemeStatus.Foreground = Bad;
            return;
        }
        ThemeStatus.Foreground = Muted;
        SetThemePickPreview(color.Value);
        ThemeApplyCustomColor(color.Value);
    }

    private void ThemePreviewHex_Click(object sender, RoutedEventArgs e)
    {
        var color = ThemeService.TryParseColor(ThemeHexBox.Text);
        if (color == null)
        {
            ThemeStatus.Text = "Cor inválida. Use um código HEX como #00E5FF ou 39FF88.";
            ThemeStatus.Foreground = Bad;
            return;
        }
        ThemeStatus.Foreground = Muted;
        SetThemePickPreview(color.Value);
        ThemeStatus.Text = "Prévia: " + ThemeService.ToHex(color.Value) + ". Clique em \"Aplicar cor\" para salvar.";
    }

        private void ThemeOpenPalette_Click(object sender, RoutedEventArgs e)
    {
        var current = ThemeService.TryParseColor(_cfg.ThemePreset == "custom" ? _cfg.ThemeAccent : null)
                      ?? ThemeService.FindPreset(_cfg.ThemePreset).Accent;
        var picker = new ColorPickerDialog(current) { Owner = this };
        if (picker.ShowDialog() != true) return;
        ThemeHexBox.Text = ThemeService.ToHex(picker.SelectedColor);
        SetThemePickPreview(picker.SelectedColor);
        ThemeApplyCustomColor(picker.SelectedColor);
    }

private void ThemeReset_Click(object sender, RoutedEventArgs e) => ThemeSelectPreset("default");

    // ============================================================
    //  Overlay F9/F10 do BRLauncher (cores e ícone do launcher)
    // ============================================================
    private void LoadOverlayIntoUi()
    {
        OverlayEnableSwitch.IsChecked = _cfg.PerfOverlay;
        SelectTag(OverlayPositionCombo, _cfg.OverlayPosition);
        SelectTag(OverlayOpacityCombo, _cfg.OverlayOpacity.ToString(System.Globalization.CultureInfo.InvariantCulture));
        SelectTag(OverlayMenuScaleCombo, _cfg.OverlayMenuScale.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    private void OverlayEnable_Click(object sender, RoutedEventArgs e) =>
        PerfOverlaySwitch.IsChecked = OverlayEnableSwitch.IsChecked;

    private void OverlaySave_Click(object sender, RoutedEventArgs e)
    {
        var task = TaskCenter.Begin("Configurar overlay F9/F10", "OVERLAY");
        task.Report(20, "Validando posição, opacidade e escala...");
        var position = SelectedTag(OverlayPositionCombo) is { Length: > 0 } pos ? pos : "top-left";
        var opacity = int.TryParse(SelectedTag(OverlayOpacityCombo), out var op) ? Math.Clamp(op, 40, 100) : 80;
        var scale = int.TryParse(SelectedTag(OverlayMenuScaleCombo), out var sc) ? Math.Clamp(sc, 75, 115) : 100;
        var enabled = OverlayEnableSwitch.IsChecked == true;

        task.Report(55, "Gravando configuração da overlay e paleta do tema...");
        _cfg.PerfOverlay = enabled;
        PerfOverlaySwitch.IsChecked = enabled;
        _cfg.OverlayPosition = position;
        _cfg.OverlayOpacity = opacity;
        _cfg.OverlayMenuScale = scale;
        _cfg.Save();

        task.Report(85, "Aplicando cores do tema e ícone BR LAUNCHER ao runtime...");
        var spec = ThemeService.GetOverlayThemeSpec(_cfg);
        LoadOverlayIntoUi();
        OverlayStatus.Text = "Overlay salva: " + (enabled ? "ligada" : "desligada") +
                             " · " + position + " · opacidade " + opacity + "% · menu F10 " + scale + "% · cor " +
                             (spec.Contains("accent=") ? spec.Split("accent=")[1].Split(';')[0] : "#FF2E9A") +
                             ". Reinicie o jogo para aplicar.";
        OverlayStatus.Foreground = Good;
        task.Complete("Overlay F9/F10 configurada com o tema e o ícone do BRLauncher. Reinicie o jogo para aplicar.");
    }

    private void OverlayReset_Click(object sender, RoutedEventArgs e)
    {
        var task = TaskCenter.Begin("Restaurar overlay padrão", "OVERLAY");
        task.Report(40, "Gravando posição, opacidade e escala padrão...");
        var d = new LauncherConfig();
        _cfg.PerfOverlay = d.PerfOverlay;
        _cfg.OverlayPosition = d.OverlayPosition;
        _cfg.OverlayOpacity = d.OverlayOpacity;
        _cfg.OverlayMenuScale = d.OverlayMenuScale;
        _cfg.Save();
        LoadOverlayIntoUi();
        OverlayStatus.Text = "Padrão restaurado: F9/F10 desligada, superior esquerdo, 80% de opacidade, menu 100%.";
        OverlayStatus.Foreground = Warn;
        task.Complete("Overlay restaurada para o padrão do BRLauncher.");
    }
}
