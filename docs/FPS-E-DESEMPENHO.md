# FPS, desempenho e overlay F9/F10

O BRLauncher foi projetado para mostrar **quantos FPS o jogo está rodando** de
forma clara e agir para manter **qualidade visual** e **estabilidade** em primeiro
lugar, sem prometer ganhos irreais nem forçar configurações arriscadas.

## 1. FPS na página Início

O cartão **FPS AGORA** (`MainWindow.xaml`) exibe:

- **FPS atual** (`FpsValue`) e **tempo de frame** em ms (`FpsSub`);
- resolução de renderização e saída do DLSS (`render ➜ output`) quando o log
  informa;
- alerta do advisor do runtime (`PerfAlert`), quando existir;
- estado `Parado`, `… aguardando o jogo` ou valor numérico.

### De onde vem o número

`Services/LogReader.cs` lê o final do log ao vivo do runtime:

```text
%APPDATA%\BRLauncher\logs\launcher.log
```

O caminho é definido por `LARP_DATA_DIR`/`LARP_CACHE_DIR` e `LARP_LOG=info` no
ambiente de lançamento (`GameRunner.ApplyCommon`). A cada segundo,
`RefreshStats` chama `LogReader.Tail(200)` e `LogReader.Parse(...)`, que
interpretam:

- `<fps> fps, <ms> ms/frame` → FPS e frame time;
- `DLSS: feature made render=<WxH> output=<WxH>` → resoluções de render/output;
- `neural rendering: feature made ... model=<WxH>` → modelo NR;
- `advisor: alert shown kind=<tipo> summary=<texto>` → aviso exibido.

O último valor válido encontrado no trecho lido é usado. Quando o jogo não está
em execução (`GameRunner.IsRunning`), o card mostra `—`. A leitura é somente
local, sem envio de dados para a internet.

O cartão **FPS AGORA** também tem um *sparkline* (`HomeFpsSpark`) com as últimas
60 amostras; clicar no cartão abre a página **PC Setup** (telemetria).

### Gráficos de FPS e de qualidade × FPS

- **FPS em tempo real** (`PerfFpsChart`, `Controls/TelemetryChart.cs`): janela
  de 60 amostras (1 por segundo), eixo automático (30/60/90/120/144/165/240…),
  linha de meta tracejada em 60 FPS, preenchimento em gradiente ciano e ponto
  final destacado. Ao lado aparecem FPS atual, média, mínimo, máximo e frame
  time da janela. Sem jogo em execução o gráfico mostra o estado vazio e o
  histórico é limpo ao parar.
- **Qualidade × FPS por perfil** (`PerfProfileChart`,
  `Controls/ProfileQualityChart.cs` + `Services/ProfileMetrics.cs`): barras
  agrupadas dos 6 perfis rápidos. Cada perfil tem:
  - barra de **qualidade** (0–100) na cor do perfil: `0,7 × √(pixels do perfil /
    pixels do perfil Máximo) × 100 + 0,3 × média dos presets de efeitos × 100`;
  - barra de **FPS relativo** (ciano): `√(custo do Desempenho / custo do perfil)`,
    com Desempenho = 1,00×; o custo combina pixels internos (resolução × escala
    NR/DLSS), custo do Neural Rendering (×1,08) e peso dos efeitos.
  - O perfil ativo (`LastProfile`) ganha contorno rosa e selo **ATIVO**.
  - Esses índices são **estimativas comparativas** entre perfis (úteis para
    escolher entre qualidade e FPS), não uma medição do jogo; o FPS real de uma
    sessão aparece no gráfico ao vivo acima.
- No `--selftest` os dois gráficos recebem uma curva de demonstração marcada
  como `prévia --selftest`; `telemetria: OK` no log valida indicadores, as 60
  amostras, os 6 perfis e as regras do índice (Máximo com maior qualidade,
  Desempenho = 1,00× e Hardcore mais rápido que Desempenho).

## 2. Overlay em jogo (F9 / F10) e ReShade (HOME)

- **F9**: abre/fecha o painel de desempenho (FPS, frame time, GPU/VRAM,
  pipelines e avisos).
- **F10**: abre/fecha o menu de ajustes do overlay.
- **ReShade**: `RuntimeTweaksService.ApplyReshadeHomeKey` garante a tecla
  **HOME** no ReShade 6.x gravando `[INPUT] KeyOverlay=36,0,0,0`
  (`tecla,ctrl,shift,alt`; VK_HOME = 0x24 = 36) e removendo a chave antiga
  `[OVERLAY] KeyOverlay`. São verificados os `ReShade.ini` do runtime
  (`RuntimeRoot`, `RuntimeRoot\bin`), de `%LOCALAPPDATA%\BRLauncherRuntime`, da
  pasta do launcher, da build do jogo (`GameDir`, build resolvida e `bin\`) e do
  `ExecPackDir` (`early_xmas`); qualquer alteração gera backup em
  `Backups\ReShade-<pasta>-<datahora>.ini`. O `--selftest` (`camera: OK`) confere
  o valor em todos os arquivos encontrados.
- **F9 é exclusivo da overlay**: `RuntimeTweaksService` altera todos os
  `menyooConfig.ini` do runtime (`detached_cam_hotkey = NONE`) antes de abrir o
  jogo, com backup em `Backups/`. O atalho F9 do Menyoo (Free Cam/Object
  Spooner) deixa de existir.
- O runtime é o `BRLauncherGame.exe` com marca própria
  (`BRLauncher-runtime.brand`), logotipo neon, título **BR LAUNCHER** e paleta
  do launcher.
- O launcher envia ao runtime:
  - `LARP_PERF_OVERLAY=1|0` (liga/desliga o painel);
  - `LARP_OVERLAY_THEME=...` (paleta do tema atual);
  - `LARP_PANEL_POSITION=top-left|top-right|bottom-left|bottom-right`;
  - `LARP_OVERLAY_OPACITY=40%..100%`;
  - `LARP_MENU_SCALE=75%..115%`.

Configurável na página **Temas → OVERLAY EM JOGO (F9 / F10)** ou na seção
correspondente em **Avançado**. Salvar alterações grava em `Dados/config.json`;
o runtime lê as variáveis na próxima inicialização.

### Anti-serrilhado e qualidade visual

O overlay modificado usa logotipo filtrado por área com borda circular suave,
polígonos com 16 amostras verticais e texto por cobertura; a interface WPF usa
`TextFormattingMode=Ideal` e `BitmapScalingMode=HighQuality`.

## 3. Perfis de qualidade e desempenho

O **ESCANEAR PC** (`HardwareScanner` + `HardwareAdvisor`) lê GPU/VRAM/driver
(`nvidia-smi` ou registro), RAM, CPU/threads, resolução/refresh da tela,
pagefile, HAGS e presença de `nvngx_dlssnr.dll` (DLSS 5 NR). A escolha do perfil
segue:

| Perfil | Condição | Ajuste de qualidade |
| --- | --- | --- |
| **Máximo (DLSS 5)** | VRAM ≥ 22 GB, RAM ≥ 30 GB e NR instalado | NR 100%, RT hardware se suportado, DLSS qualidade, FG DLSS 2x |
| **Qualidade (DLSS 5)** | VRAM ≥ 14 GB, RAM ≥ 24 GB e NR instalado | NR 75%, RT hardware se suportado, DLSS qualidade, FG DLSS 2x |
| **Equilibrado** | VRAM ≥ 9,5 GB e RAM ≥ 15,5 GB | NR 50% se disponível, RT hardware se suportado, DLSS qualidade, FG DLSS 2x |
| **Desempenho** | VRAM ≥ 6,5 GB e RAM ≥ 15,5 GB | NR off, DLSS desempenho, FG DLSS 2x, RT hardware se suportado |
| **PC Fraco** | RAM ≤ 12,5 GB, VRAM < 6 GB ou ≤ 4 threads | Tudo no mínimo, RT off, 1920×1080, console Series S |
| **Hardcore** | Perfil extremo opcional | Tudo no mínimo, DLSS desempenho, 1280×720 |

Regras adicionais:

- Em GPU não NVIDIA, o upscaler/frame generation é trocado para **FSR** ou
  **XeSS** e o Neural Rendering é desligado.
- Sem o modelo NR (ou em GPU não NVIDIA), `disableNr` é aplicado e o perfil não
  usa DLSS 5 NR.
- Resolução padrão é a nativa da tela; no PC Fraco vira 1920×1080. Ultrawide é
  ativado conforme a tela.
- O launcher salva backup do `settings.ini` antes de aplicar qualquer perfil.

### Padrão PortWatch Lab (1440p → 4K, RT, sem Frame Generation)

O ranking do [PortWatch Lab](https://portwatch-vi.xyz) usa testes no padrão:
saída **3840×2160**, render em **2560×1440** (DLSS/FSR Qualidade, XeSS Ultra
Qualidade ou upscaler do jogo em 67%), **ray tracing ligado** e **sem Frame
Generation de nenhum tipo**. A nota é 30 pontos na escada até Playable +
70 × (40% FPS médio ÷ 30, 40% fidelidade vs Xbox Series X — cheia a partir de
20 fps — e 20% memória: 60% VRAM + 40% RAM, nota máxima até 8 GB / 16 GB).
Evidência em 4K com overlay F9 pesa 2,5× e log de frame-time pesa 4× mais que
números digitados; relatórios expiram em 14 dias.

O cartão **PortWatch Lab — Padrão de teste** no topo de **Avançado**
(`PortWatchLabService`) avalia a configuração atual (5 requisitos obrigatórios
+ 7 recomendados), aplica o padrão com backup do `settings.ini`
(`upscaler=dlss`, `upscaler_mode=quality`, `scaling_mode=2/3`,
`frame_generation=off`, `neural_rendering=off`, `frame_warp=off`,
`ray_reconstruction=off`, `texture_detail=full`, efeitos e chaves de fidelidade
no ultra, VRS off, chaves de distância/LOD removidas; no `config.json`:
Series X, 3840×2160, RT `hardware`, VSync off, MFG-Unlocker off, aniso 16x,
overlay F9 on) e gera o resumo para colar no formulário do site
(`Dados\relatorio-portwatch-lab.txt`). O perfil de referência
`Perfis\07-PortWatch-Lab.ini` é recriado a cada abertura junto com os 6 perfis
rápidos.

### Limite de FPS e opções de lançamento

Em **Gráficos** e **Avançado** (`Models/LauncherConfig.cs` → `GameRunner`):

- `FrameRate` → `LARP_FRAME_RATE` (limite de FPS; padrão 120);
- `Resolution` → `LARP_RESOLUTION` (ou padrão do runtime);
- `Vsync` → `LARP_VSYNC`; `AllowTearing` → `LARP_NO_TEARING` invertido;
- `AsyncCompute` → `LARP_ASYNC_COMPUTE`;
- `Rt` → `LARP_RT` (`off`/`hardware`/outros suportados);
- `Console` → argumento `--console series-s|series-x`;
- `SkipIntro` → `-skipToIIS`;
- `StreamBudgetMb` / `CardBudgetMb` → `--stream-budget` / `--card-budget`;
- `DlssPreset` → `LARP_DLSS_PRESET` (runtime 0.9.2: `J`, `K`, `L` ou `M`;
  A–E removidos viram `default`); `RrPreset` → `LARP_RR_PRESET`
  (`f`/`e`/`d`; padrão omite a variável e o runtime pede F, caindo para E em
  driver antigo); `DlssInt8` → `LARP_DLSS_INT8` +
  `LARP_DLSS_INT8_DIR`; `MipBias` → `LARP_MIP_BIAS`; `SubrenderWorkers` →
  `LARP_SUBRENDER_WORKERS`;
- `LazyPipelines` → `LARP_LAZY_PIPELINES`; `HidePipelineBanner` →
  `LARP_HIDE_PIPELINE_BANNER`;
- `WeatherFix` / `RainFix` → `LARP_WEATHER_FIX` / `LARP_RAIN_FIX`;
- `GpuCrashDiagnostics` → `LARP_D3D12_DRED`;
- `UseMfgUnlocker` → `LARP_MFG_UNLOCKER`;
- `KeptMipsMb` / `DStorageCacheGb` → `LARP_KEPT_MIPS_MB` /
  `LARP_DSTORAGE_CACHE_GB`;
- `PsInput`, `DsTriggers`, `DsHaptics`, `DsTriggerStrength`, `DsLightbar` →
  variáveis `LARP_DUALSENSE`, `LARP_DS_SDL`, `LARP_DS_TRIGGERS`,
  `LARP_DS_HAPTICS`, `LARP_DS_TRIGGER_STRENGTH`, `LARP_DS_LIGHTBAR`.

`GameRunner` limpa todas as variáveis gerenciadas antes de cada lançamento e
eleva a prioridade da sessão para `AboveNormal` (quando `AutoProcessPriority`
está ligado), sem prioridade `High` nem afinidade fixa — o Windows reverte tudo
naturalmente ao fechar o jogo.

## 4. Preparação offline de shaders

Em **PC Setup** ou no botão **Carregar shaders**, o launcher executa o runtime
com `prepare-shaders` nos modos **Rápido**, **Balanceado** ou **Completo** (ou
fallback `translate` quando o runtime não conhece o subcomando). O objetivo é
evitar engasgos de compilação de shaders durante a partida. O progresso e o log
aparecem ao vivo na página **Tarefas** e em `Dados/`.

## 5. Estabilidade de FPS

O launcher evita promessas agressivas e prioriza ações seguras:

- Perfis conservadores e backup antes de alterar `settings.ini`.
- Verificação de pagefile gerenciado pelo Windows, HAGS, GPU de alto
  desempenho, perfil de shader heap NVIDIA e overlays externos conflitantes no
  **PC Setup**.
- `MemoryOptimizer` libera apenas memória ociosa do próprio launcher; nunca
  força o jogo a paginar para o disco (o que pioraria FPS/stutter).
- Tweak de câmera evita briga entre o override F7 do runtime e o Kerosene F12.
- F9 exclusivo da overlay elimina conflito com o F9 do Menyoo.
- Runtime só é atualizado com o jogo fechado e com backup.

## 6. Diagnóstico rápido de FPS baixo

1. Confira o card **FPS AGORA** e o painel **F9** para ver FPS, frame time e
   alertas.
2. Rode **ESCANEAR PC** e aplique o perfil recomendado; se estiver em
   **Máximo/Qualidade** com pouca VRAM/RAM, teste **Equilibrado** ou
   **Desempenho**.
3. Rode **PC Setup**: pagefile pequeno, HAGS desligado, GPU integrada em uso,
   shader heap baixo e overlays externos (NVIDIA App, Discord, etc.) aparecem
   como avisos com correção quando seguro.
4. Feche programas em segundo plano e confira se a pasta `shader-replace` e o
   modelo DLSS 5 estão completos em **Runtimes**.
5. Se o jogo travar ou cair para poucos FPS, use **PC Fraco** ou **Hardcore**
   como teste de isolamento e verifique os logs em **Logs**.
