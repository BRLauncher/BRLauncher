# Arquitetura do BRLauncher

O BRLauncher é uma aplicação **WPF / .NET 10 (Windows x64)** de arquivo único
(`BRLauncher.exe`). Ele não contém o jogo nem o runtime: é o painel de controle
que configura, verifica, repara e inicia o runtime próprio do BRLauncher
(`Runtime\BRLauncher\BRLauncherGame.exe`).

## 1. Visão em camadas

```text
┌─────────────────────────────────────────────────────────────────────┐
│ Interface WPF (MainWindow.xaml + Theme\Styles.xaml)                 │
│ 11 páginas: Início, Gráficos, PC Setup, Runtimes, Mods, Avançado,  │
│ Logs, Configurações, Volante, Temas, Tarefas                       │
└───────────────────────────────┬─────────────────────────────────────┘
                                │ eventos / tarefas assíncronas
┌───────────────────────────────▼─────────────────────────────────────┐
│ Code-behind e orquestração (MainWindow.xaml.cs)                     │
│ fluxos de jogo, atualização, perfis, mods, setup, autoteste         │
└───────────────────────────────┬─────────────────────────────────────┘
                                │ chamadas estáticas
┌───────────────────────────────▼─────────────────────────────────────┐
│ Serviços (Services\*.cs)                                            │
│ configuração, hardware, junção, runtime, atualização, mods, runtimes│
│ tweaks, temas, logs, volante, migração e utilidades                 │
└───────────────┬──────────────────────────────┬──────────────────────┘
                │                              │
     arquivos locais (portáteis)      processos / rede (HTTPS)
     Dados\, Perfis\, Backups\,       BRLauncherGame.exe, PowerShell,
     Mods\, Runtime\                  get-runtimes.ps1, GitHub, NuGet
```

Princípios:

- **Sem banco de dados**: estado em `Dados\config.json` e arquivos-texto
  (`.ini`, `.log`, `.json`).
- **Serviços estáticos e sem estado global de UI**: a janela mantém `_cfg`
  (`LauncherConfig`) e os serviços recebem o que precisam por parâmetro.
- **Trabalho pesado fora da UI**: `Task.Run` / `async/await` com progresso
  reportado via `TaskCenter` (página **Tarefas**).
- **Nenhum caminho pessoal fixo**: `AppPaths` resolve a raiz portátil e converte
  caminhos para forma relativa ou com variáveis de ambiente.

## 2. Inicialização (`App.xaml.cs`)

Antes de abrir a janela, `App.OnStartup` trata os comandos de linha:

| Comando | Comportamento | Código de saída |
| --- | --- | --- |
| `--profile "<nome>"` | Aplica o perfil ao `settings.ini` do runtime e grava `Dados\profile.log` | 0 (ou 1 em erro) |
| `--assemble "<build>" "<early_xmas>"` | Só junta as pastas, grava `Dados\juncao-cli.log` | 0 / 4 |
| `--launch` | Carrega config, garante a junção, salva e inicia o jogo; grava `Dados\launch.log` | 0 / 2 / 3 / 4 |
| `--compilemods` | Importa fontes/prontos, compila e empacota mods em `Mods\Pacotes\` | 0 / 4 |
| `--selftest` | Tratado em `MainWindow` após abrir a janela; percorre as 11 telas e grava `Dados\selftest.log` + capturas | 0 (ou 1 em falha) |

Sem esses parâmetros, `base.OnStartup` abre `MainWindow`. Em `OnLoaded`, o
launcher carrega `LauncherConfig.Load()`, aplica o tema, executa a animação de
introdução, preenche a UI e inicia os temporizadores (1 s para FPS/status do
jogo, tarefas e relógio; verificação automática de atualizações ao abrir e a
cada 6 horas).

## 3. Configuração e pastas

### `Models\LauncherConfig.cs`

- Carrega `Dados\config.json` (migra o antigo `%LOCALAPPDATA%\BRLauncher\config.json`
  na primeira execução).
- `Sanitize()` limita faixas (opacidade 40–100%, escala do menu 75–115%,
  workers 5–8, presets DLSS válidos etc.).
- `AutoDetect()` procura `Runtime\BRLauncher` (e locais legados), define
  `DataDir`/`CacheDir` em `%APPDATA%\BRLauncher` e importa `gameDir`/`modsDir`
  de `%APPDATA%\BRLauncher\launcher-config.json` do runtime, se existir.
- `Save()` grava uma cópia portátil via `AppPaths.ToPortablePath` /
  `ToPortableLocation`.

### Pastas (`Services\AppPaths.cs`)

| Pasta | Conteúdo |
| --- | --- |
| `Dados\` | `config.json`, logs, capturas do selftest, manifestos de mods, `Updates\` |
| `Perfis\` | Perfis `.ini` prontos do runtime |
| `Backups\` | Cópias antes de qualquer alteração (config, jogo, runtime, mods) |
| `Mods\` | Biblioteca própria do launcher (Fontes, Prontos, Compilados, Pacotes) |
| `Runtime\BRLauncher\` | Runtime instalado, DLLs de renderização e `mods\` |
| `%APPDATA%\BRLauncher\` | Dados de execução do runtime (`data\`, `cache\`, `logs\`, `launcher-config.json`) |

### Perfis

`SettingsService` lê/grava `settings.ini` do runtime usando `IniFile`. Há perfis
por GPU/VRAM/RAM/resolução/HAGS/pagefile/modelo NR (Máximo, Qualidade,
Equilibrado, Desempenho, PC Fraco, Hardcore), aplicação com backup e exportação
para `Perfis\`. `HardwareScanner` faz a leitura do hardware e o launcher escolhe
o perfil recomendado; a página **Gráficos** permite sobrescrever as opções.

## 4. Serviços

| Serviço | Responsabilidade |
| --- | --- |
| `AppPaths` | Raiz portátil, pastas, conversão/expansão de caminhos portáteis |
| `GameAssemblyService` | Resolve a build, localiza `early_xmas`, junta por tamanho+SHA-256, backup e validação |
| `GameRunner` | Monta `ProcessStartInfo`, limpa e define `LARP_*`, inicia `BRLauncherGame.exe`, prioridade `AboveNormal`, título da janela |
| `HardwareScanner` | GPU/VRAM/driver, RAM, CPU/threads, tela, pagefile, HAGS, modelo NR e recomendação de perfil |
| `PcSetupService` | Verificações do PC Setup, correções com UAC e preparação offline de shaders (`prepare-shaders`/`translate`) |
| `RuntimesService` | Catálogo de componentes oficiais com SHA-256, verificação e reparo via `get-runtimes.ps1` |
| `UpdateService` | Release do BRLauncher (GitHub `BRLauncher/BRLauncher` por padrão, ou manifesto/URL) e do runtime; SHA-256, extração segura, staging, aplicação e log |
| `RuntimeTweaksService` | `first_person=off`, Kerosene F4/F12, Menyoo `detached_cam_hotkey=NONE`, ReShade `[INPUT] KeyOverlay=36,0,0,0` (HOME), backups |
| `ProfileMetrics` | Índices estimados de qualidade (0–100) e FPS relativo (Desempenho = 1,00×) dos 6 perfis |
| `PortWatchLabService` | Padrão do PortWatch Lab (1440p → 4K, RT, sem Frame Generation): checklist, `ApplyStandard` (backup + `settings.ini` + `config.json`), `BuildLabIniText` (`Perfis\07-PortWatch-Lab.ini`), `BuildReport`/`WriteReport` (`Dados\relatorio-portwatch-lab.txt`) e `SelfTest` |
| `TelemetryChart` / `ProfileQualityChart` (`Controls\`) | Gráficos WPF puros (linha/área de FPS com escalas e meta, e barras qualidade × FPS) nas cores do launcher |
| `CutCornerBorder` / `SegmentedBar` / `RingProgress` (`Controls\`) | Controles visuais da interface Vice Command: borda recortada, barra segmentada de VRAM/commit e anel de progresso das verificações |
| `ModsService` | Lista/ativa/desativa mods, integridade SHA-256 e perfis de mods |
| `ModsLibraryService` | Importa fontes/prontos, compila com `build.bat`/MSVC e gera `.zip`/manifesto |
| `GitHubModInstallService*.cs` | Resolve URL GitHub, baixa release/arquivo, valida e instala mods com backup |
| `ThemeService` / `ColorPickerDialog` | 8 presets (padrão Vice Command `#00E5FF`, com `PinkBrush` fixo `#FF2E9A`), cor personalizada, `AccentFgBrush` por luminância e especificação do overlay |
| `LogReader` | Tail e parser de FPS/frame time/DLSS/NR/alertas de `%APPDATA%\BRLauncher\logs\launcher.log` |
| `WheelBridgeService` / `WheelInputService` | Detecção do Wheel Bridge e leitura de rotação/pedais do HORI Force |
| `LegacyMigrationService` | Migração de `Runtime\VODKA`, `%APPDATA%\app.skuza.vodka` e `%LOCALAPPDATA%\VODKA` |
| `MemoryOptimizer` | Libera memória ociosa apenas do próprio launcher |
| `SystemInfo`, `TaskCenter`, `Fx` | Informações do sistema, tarefas ao vivo e transição de página (`Fx.PlayEnter`); `SynthScene` é legado da interface anterior |
| `SettingsService`, `IniFile` | Perfis do `settings.ini`, leitura/escrita preservando formato |

## 5. Fluxo de iniciar o jogo

1. `Play_Click` abre o menu **JOGAR**; `PlayMenu_Click` ou `ShaderMenu_Click`
   escolhe o modo (jogar agora ou preparar shaders Rápido/Balanceado/Completo).
2. `StartGameNowAsync` valida a configuração, salva `config.json` e chama
   `GameRunner.Start(cfg)`.
3. `GameRunner.Start`:
   - resolve `BRLauncherGame.exe` (migra nome legado se preciso);
   - `GameAssemblyService.EnsureReady` garante a junção build + executável;
   - recusa iniciar se já houver jogo em execução;
   - `RuntimeTweaksService.Apply` ajusta câmera/Kerosene/Menyoo (com backup);
   - `ApplyCommon` limpa todas as variáveis gerenciadas e define as opções
     atuais (`LARP_*`, `--stream-budget`, `--card-budget`, `--console`,
     `-skipToIIS`);
   - inicia o processo com `run <game> --execute --console ... -- [opções]`.
4. `Task.Run` opcional ajusta prioridade (`AboveNormal`) e título da janela.
5. O jogo abre; o launcher acompanha o processo e, a cada segundo,
   `RefreshStats` lê o log ao vivo para exibir FPS e frame time.

## 6. Variáveis de ambiente e argumentos

- `LARP_HOME`/`LARP_DATA_DIR`/`LARP_CACHE_DIR`: dados e cache em
  `%APPDATA%\BRLauncher`.
- `LARP_LOG=info`, `NO_COLOR=1`.
- `LARP_PERF_OVERLAY`, `LARP_PANEL_POSITION`, `LARP_OVERLAY_OPACITY`,
  `LARP_MENU_SCALE`, `LARP_OVERLAY_THEME`: overlay F9/F10.
- `LARP_GAME_DIR`, `LARP_GAME_LANGUAGE`, `LARP_RESOLUTION`, `LARP_FRAME_RATE`,
  `LARP_ULTRAWIDE`, `LARP_RT`, `LARP_VSYNC`, `LARP_NO_TEARING`,
  `LARP_ASYNC_COMPUTE`, `LARP_FIRST_PERSON`.
- `LARP_DLSS_PRESET` (no runtime 0.9.2: `J`, `K`, `L` ou `M`; A–E foram
  removidos e caem no padrão automático), `LARP_RR_PRESET` (`f`/`e`/`d`;
  padrão = F com queda para E em driver antigo; só vale com
  `ray_reconstruction=on`), `LARP_DLSS_INT8`, `LARP_DLSS_INT8_DIR`,
  `LARP_MIP_BIAS`, `LARP_SUBRENDER_WORKERS`, `LARP_DLSS_PATH`,
  `LARP_STREAMLINE_DIR`, `LARP_FSR_PATH`, `LARP_XESS_PATH`, `LARP_SHADER_REPLACE`.
- `LARP_LAZY_PIPELINES`, `LARP_HIDE_PIPELINE_BANNER`, `LARP_WEATHER_FIX`,
  `LARP_RAIN_FIX`, `LARP_D3D12_DRED`, `LARP_KEPT_MIPS_MB`,
  `LARP_DSTORAGE_CACHE_GB`, `LARP_MFG_UNLOCKER`.
- Gráficos do runtime 0.9.x: `LARP_RR_RAW=1` (Raw reflections),
  `LARP_ANISO=off|2x|4x|8x|16x` (proporção do filtro anisotrópico; padrão 16x;
  `LARP_ANISO_16=0/1` continua junto para compatibilidade) e
  `LARP_UW_MAP=plane` (interface ultrawide Series X).
- `LARP_NO_MODS` ou `LARP_MODS_DIR`.
- `LARP_DUALSENSE`, `LARP_DS_SDL`, `LARP_DS_TRIGGERS`, `LARP_DS_HAPTICS`,
  `LARP_DS_TRIGGER_STRENGTH`, `LARP_DS_LIGHTBAR`.
- `BRLAUNCHER_UPDATE_FEED`: sobrescreve a fonte de atualização do launcher
  (vazio = release oficial `github.com/BRLauncher/BRLauncher`).

Argumentos do runtime: `run <game.exe> --execute --console <series-s|series-x>
--stream-budget <MB> --card-budget <MB> -- <opções do jogo>`; para shaders:
`prepare-shaders` (ou fallback `translate`) nos modos do `PrepareMode`.

## 7. Atualizações e verificação de integridade

- **Launcher**: `UpdateService.ResolveLauncherFeed` escolhe
  `BRLAUNCHER_UPDATE_FEED` > `UpdateFeed` > release oficial
  `github.com/BRLauncher/BRLauncher` (`DefaultLauncherFeed =
  https://api.github.com/repos/BRLauncher/BRLauncher/releases/latest`).
  `NormalizeGitHubRepoFeed` converte URLs de repositório/`/releases`/`/releases/tag`
  em API de releases. `CheckLauncherAsync` lê `BRLauncher.exe` avulso ou
  `BRLauncher*.zip`, valida versão/tamanho/SHA-256 (`digest` ou
  `SHA256SUMS.txt`/`*.sha256`) e usa `Atualizacoes\manifest.json` como reserva
  se o GitHub falhar; `PrepareLauncherUpdateAsync` baixa (zip ou exe), extrai o
  zip em staging e confere o `BRLauncher.exe`; o aplicador faz backup em
  `Backups\Atualizacao-...` e troca o exe com o launcher fechado.
- **Runtime**: `CheckRuntimeAsync` consulta releases oficiais do upstream em
  `git.vodka.build`, depois `git.gtahub.st` e o GitHub; `UpdateRuntimeAsync`
  baixa com SHA-256, extrai com limites, renomeia `BRLauncherGame.exe`, marca
  `BRLauncher-runtime.brand` e aplica com o jogo fechado, preservando
  dados/mods/settings. Com runtime de overlay próprio, a checagem só informa
  a versão do upstream (`RuntimeCheckResult.InfoNote`) e não aplica nada.
- **Runtimes**: `RuntimesService` verifica SHA-256 de D3D12, DLSS, Streamline,
  FSR, XeSS, SDL3 etc.; o reparo executa `Dados\get-runtimes.ps1` (extraído do
  recurso embutido) com elevação quando necessária.
- **Mods**: `GitHubModInstallService` só aceita `github.com`/HTTPS, limites de
  download/descompactação, bloqueio de extensões executáveis, valida SHA-256 e
  instala em `Runtime\BRLauncher\mods` com backup em `Backups\ModsInstall_*`.

## 8. FPS e overlay

- `LogReader.Tail` lê as últimas linhas de `%APPDATA%\BRLauncher\logs\launcher.log`;
  `LogReader.Parse` interpreta linhas `X fps, Y ms/frame`, resoluções DLSS/NR e
  alertas do advisor.
- `RefreshStats` (timer de 1 s) atualiza `FpsValue`, `FpsSub`, `PerfAlert`, o
  estado do jogo, o sparkline `HomeFpsSpark` e os indicadores/gráficos de
  telemetria (`UpdateFpsTelemetry`, janela de 60 amostras em `_fpsSamples`).
- `RefreshProfileChart` calcula `ProfileMetrics.Build(_cfg.LastProfile)` e
  alimenta `PerfProfileChart` (e o resumo do perfil ativo); é chamado em
  `LoadConfigIntoUi`, `RefreshHero` e na inicialização.
- `ThemeService.GetOverlayThemeSpec` gera a paleta do overlay a partir do tema
  atual; `GameRunner` envia via `LARP_OVERLAY_THEME` junto com posição,
  opacidade e escala.

## 9. Autoteste

`--selftest` (`MainWindow.SelfTestAsync`) percorre as 11 páginas, tira capturas
e valida: nome/hash do processo do runtime, parser de atualizações (feed do
GitHub `BRLauncher/BRLauncher`, exe avulso e zip + SHA256SUMS), layout dos
botões e menus do Início, tweaks de câmera/Kerosene/Menyoo e ReShade em HOME,
marca/ícone/título/cores do overlay, gráficos de telemetria (prévia
demonstrativa e índices dos 6 perfis), variáveis gráficas do runtime 0.9.x
(`LARP_RR_RAW`, `LARP_ANISO` em `off`/`2x`/`4x`/`8x`/`16x`, `LARP_ANISO_16`,
`LARP_UW_MAP`, `LARP_RAIN_FIX`), junção build+`early_xmas`, biblioteca de mods,
os presets de DLSS/Ray Reconstruction (`LARP_RR_PRESET`, sanitização de
`DlssPreset`/`RrPreset`) e o padrão PortWatch Lab (linha `lab-portwatch`:
checklist, `07-PortWatch-Lab.ini`, relatório e reescrita de um `settings.ini`
temporário partindo do perfil Hardcore).
O resultado é gravado em `Dados\selftest.log`; todas as linhas devem terminar
em `OK`.

## 10. Dependências e licenças

- Launcher: somente BCL do .NET 10 + WPF; nenhum pacote NuGet de terceiros.
- Runtime: derivado de `skuza-oss/vodka` (GPL-3.0-or-later); script de runtimes
  do upstream (GPL-3.0-or-later); DLLs oficiais Microsoft/NVIDIA/AMD/Intel/SDL
  e dos projetos MFG-Unlocker e dlssg_for_sm86, cada um com sua licença.
- Fonte Orbitron: SIL OFL 1.1.
