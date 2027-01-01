# Histórico de versões do BRLauncher

Formato baseado em [Keep a Changelog](https://keepachangelog.com/pt-BR/1.1.0/);
o projeto segue versionamento semântico (`MAJOR.MINOR.PATCH`).

## [1.14.0] - 2026-12-31

### Alterado
- **Nova interface “Vice Command” (Opção H = layout Command Center + pele Neon
  Vice 2.0), só visual — motor e runtime intactos**:
  - **Paleta e estilos (`Theme\Styles.xaml`)**: fundo roxo profundo
    `#0B0518 → #07040F → #05030B` com brilhos radiais magenta/ciano/violeta,
    scanlines suaves e grade neon no rodapé; ciano `#00E5FF`, magenta `#FF2E9A`,
    âmbar `#FFD166`, verde `#39FF88`, violeta `#9B7BFF` e secundário `#9D8BD0`.
    Títulos e números em Orbitron; textos em Segoe UI.
  - **Barra lateral (206 px)**: marca com corte diagonal, grupos PRINCIPAL /
    JOGO / SISTEMA em Orbitron, 11 itens com ícones em tiles recortados, item
    ativo com gradiente magenta → laranja, barra à esquerda e losango ciano;
    rodapé com Site do launcher e Ajude nosso projeto lado a lado e caixa de
    status do sistema recortada.
  - **Barra superior (54 px)**: `//`, título e subtítulo em maiúsculas, pill do
    jogo, indicador Online, relógio e botões de janela.
  - **Início**: herói de 176 px com banner, sol retrô, tags, título “VI VICE
    CITY” em gradiente, chips (DLSS/FG/NR/Filtro) e coluna de ações de 306 px
    com JOGAR de 50 px, mini botões de 35 px e rodapé de perfil/runtime. Bento
    com **Desempenho ao vivo** (FPS de 54 px, média/mín/máx, selo de
    estabilidade, gráfico com escalas e meta de 60 FPS, medidores de VRAM e
    commit em 14 segmentos), **Escolha seu perfil** (2×3 cartões, selo ATIVO,
    botões OTIMIZAR RAM / ESCANEAR PC no cabeçalho e faixa MODELO DLSS 5 · NR)
    e **Verificações** (anel 6/6, 6 linhas e rodapé). Linha inferior de 116 px
    com VRAM da GPU, Memória (commit), Runtime (chips OVERLAY F9 / F10 AJUSTES)
    e grade 2×2 do Modelo DLSS 5 · NR.
  - **Demais páginas**: Gráficos, PC Setup, Runtimes, Mods, Avançado, Logs,
    Configurações, Volante, Temas e Tarefas foram recoloridas para a paleta
    Neon Vice; a abertura e os menus Início/Jogar/Carregar shaders seguem o
    mesmo tema.
  - **Controles e gráficos**: novos `Controls\CutCornerBorder.cs`,
    `SegmentedBar.cs` e `RingProgress.cs`; `TelemetryChart` redesenhado (escala
    máxima/meio/zero, `-60 s`, `agora` e `meta 60 FPS` sem sobreposição);
    `ProfileQualityChart`, `ProfileMetrics` e `ColorPickerDialog` recoloridos.
  - **Temas (`Services\ThemeService.cs`)**: tema padrão agora é **Vice Command
    (padrão)** `#00E5FF` (suave `#7DF9FF`, gradiente até `#FF2E9A`); os 8 presets
    foram atualizados para a nova paleta. O rosa `PinkBrush` ficou fixo em
    `#FF2E9A` como cor de identidade e não é mais sobrescrito pelo tema.
    Temas personalizados salvos continuam valendo. O overlay F9/F10 continua
    com a mesma estrutura (`bg=#05030f` e destaque do tema/preset); o padrão
    passa a usar `#00E5FF` como destaque, e `GameRunner.OverlayThemeSpec`
    permanece intacto.
- **Autoteste (`--selftest`)**: `inicio` valida JOGAR 306×50 + Atualizar e
  Carregar shaders 149×35 lado a lado e iguais; `links` confere os dois botões
  lado a lado abaixo do menu e acima do status; `overlay` compara o destaque
  com o preset/cor personalizada; `telemetria` valida a curva de prévia, os
  seis perfis e os novos indicadores.

### Corrigido
- Modelo dinâmico dos perfis rápidos sem estouro de texto: nome com margem para
  o selo ATIVO no canto superior direito e faixa `MODELO DLSS 5 · NR` com
  rótulo acima dos pares de resolução.
- Versão do launcher e documentação atualizadas para 1.14.0.

## [1.13.0] - 2026-12-29

### Alterado
- **Nova interface “Studio Minimal” (Opção C), só visual — motor e runtime
  intactos**: o launcher troca o visual neon/synthwave por uma interface plana
  em grafite + ciano elétrico:
  - **Paleta e estilos (`Theme\Styles.xaml`)**: fundo `#101114`, barra lateral
    `#0C0D10` (210 px, borda `#1E2026`), superfícies e cartões `#14161B` com
    borda `#22252D`, textos `#E8E9ED`/`#F4F5F7`, secundários `#7D828F`/`#676C79`,
    destaque ciano `#22D3EE`, sucesso `#3DD68C`, alerta `#FFB454`, erro
    `#FF5D7E`, raio 9–12 px, fonte Segoe UI Variable (Orbitron só no selo “VI”).
    Sem brilhos, scanlines, molduras HUD ou inclinação 3D; o botão primário usa
    texto escuro (`#06171C`) sobre o ciano e se adapta a qualquer cor de destaque.
  - **Barra lateral**: marca BR Launcher + VI, grupos PRINCIPAL / JOGO / SISTEMA,
    item ativo `#17191F` com barra ciano de 2 px à esquerda, rodapé com links
    (Site do launcher, Ajude nosso projeto) e status do sistema.
  - **Barra superior**: título da página + subtítulo (`PageSubtitle`), pill do
    jogo, indicador Online, relógio (`HudClock`) e botões da janela.
  - **Início**: herói com banner (`Assets\GtaVI\banner-home-studio.png`), selo
    `BRLauncher · Xbox Series S`, resolução, título “VI Vice City”, chips de
    configuração e aviso de VRAM; painel “Pronto para jogar” com JOGAR (menu
    Jogar agora / Carregar shaders e jogar), Atualizar, Carregar shaders e
    perfil ativo; quatro cartões de métricas (FPS AGORA com sparkline, VRAM DA
    GPU, MEMÓRIA (COMMIT), RUNTIME) com barras finas e valores divididos; cartão
    PERFIS RÁPIDOS (grade 2×3, selo de resolução compacto, faixa
    `MODELO DLSS 5 · NR`); cartão VERIFICAÇÕES com 6 linhas de pontos e rodapé
    “Última verificação · hh:mm / Tudo pronto”.
  - **Demais páginas**: removidos os fundos de página com imagem, brilhos e
    inclinação 3D; cartões, campos, combos, switches, listas e botões seguem a
    mesma paleta; novas CheckBoxes e botões desabilitados legíveis; listas de
    Runtimes e Tarefas e o seletor de cor sem as cores antigas.
  - **Gráficos (`Controls\TelemetryChart.cs`, `ProfileQualityChart.cs`,
    `Services\ProfileMetrics.cs`)**: cores atualizadas para a paleta Studio
    Minimal (ciano `#22D3EE`, perfis `#FF4FA3`/`#22D3EE`/`#9B7BFF`/`#3DD68C`/
    `#FFB454`/`#FF5D7E`, grade `#22252D`, textos `#F4F5F7`/`#7D828F`).
  - **Temas (`Services\ThemeService.cs`)**: tema padrão agora é
    **Studio Minimal (padrão)** `#22D3EE`; os 8 presets foram renomeados e
    recoloridos (Studio Minimal, Verde, Ciano, Azul, Roxo, Laranja, Vermelho,
    Lima). Temas personalizados salvos continuam valendo (o destaque escolhido
    pelo usuário é reaplicado sobre a nova paleta).
  - **Intro**: a abertura ficou plana (barra ciano + logotipo VI + status
    “CARREGANDO O RUNTIME BRLAUNCHER · 1.8”), sem cena 3D/tilt.
- **Autoteste (`--selftest`)**: o teste `inicio` valida o layout do cartão de
  ações (JOGAR maior que os botões secundários, Atualizar e Carregar shaders
  lado a lado e do mesmo tamanho, Parar oculto em repouso) e a abertura/fechamento
  dos menus Jogar e Carregar shaders; o `overlay` continua conferindo as cores
  do tema (fundo `#05030f`, destaque do preset) e a marca BR LAUNCHER.

### Corrigido
- **Autoteste de telemetria (`telemetria`)**: a curva de demonstração da prévia
  não é mais apagada quando as sondas do PC Setup iniciam o runtime por alguns
  instantes durante o `--selftest`; a linha volta a ficar `telemetria: OK` com
  as 60 amostras, os 6 perfis e os indicadores conferidos.
- Versão do launcher e documentação atualizadas para 1.13.0.

## [1.12.0] - 2026-12-28

### Adicionado
- **Modo PortWatch Lab (`Services\PortWatchLabService.cs`)**: padrão de teste do
  ranking [PortWatch Lab](https://portwatch-vi.xyz) (1440p → 4K, RT ligado, sem
  Frame Generation) dentro do BRLauncher:
  - **Cartão no topo da página Avançado** com checklist ao vivo (5 requisitos
    obrigatórios + 7 recomendados), selo `PRONTO PARA O LAB` / `FALTAM
    REQUISITOS` e botões **Aplicar padrão do Lab**, **Copiar resumo do teste** e
    **Reavaliar**;
  - **Aplicar padrão do Lab**: grava `settings.ini` (DLSS Qualidade, render
    2560×1440 em saída 4K, `frame_generation=off`, DLSS 5/Frame Warp/RT
    reconstruction off, texturas completas, efeitos e chaves de fidelidade no
    ultra, VRS off, Async Compute on, reflexões d'água 2048×1024, `scaling_mode=2/3`
    e remoção das chaves de distância/LOD dos perfis econômicos) e o lançamento
    no `config.json` (Series X, 3840×2160, RT hardware, VSync off, tearing
    permitido, MFG-Unlocker off, aniso 16x, overlay F9 on), com backup do
    `settings.ini` em `Backups\`;
  - **Copiar resumo do teste**: gera o relatório de texto (runtime, hardware,
    configuração, checklist, campos do formulário do Lab e fórmula da nota),
    copia para a área de transferência e salva em
    `Dados\relatorio-portwatch-lab.txt`;
  - **Perfil de referência `Perfis\07-PortWatch-Lab.ini`**, recriado a cada
    abertura ao lado dos 6 perfis rápidos;
  - Linha `lab-portwatch` no `--selftest`: confere a checklist (aceita DLSS/FSR
    Qualidade, XeSS Ultra Qualidade e upscaler do jogo em 2/3; recusa FG 2x,
    MFG-Unlocker, 1440p, RT off, DLSS Desempenho e runtime 0.9.1), o perfil
    `07-PortWatch-Lab.ini`, o relatório e a reescrita de um `settings.ini` no
    estado do Hardcore para o padrão do Lab (em arquivo temporário; não altera o
    seu `settings.ini`).
- **Preset DLSS Ray Reconstruction (`LARP_RR_PRESET`, runtime 0.9.2+)**: novo
  combo em Avançado → DLSS 5 e Frame Generation (`Automático` = F → E em driver
  antigo, F, E ou D), gravado em `RrPreset` no `config.json`; só tem efeito com
  Ray Reconstruction ligado em Gráficos.

### Alterado
- **Presets DLSS Super Resolution no runtime 0.9.2**: o combo agora oferece
  apenas Padrão (auto), J, K, L e M; A–E foram removidos do DLSS SR na 0.9.2 e
  configs antigos com A–E são convertidos para Padrão. `LARP_RR_PRESET` entrou
  na lista de variáveis protegidas (`GameRunner.ManagedVars`).
- Versão do launcher e documentação atualizadas para 1.12.0.

## [1.11.0] - 2026-12-27

### Alterado
- **Motor do BRLauncher atualizado para a base 0.9.2** (`BRLauncherGame.exe`, sem nome antigo
  em arquivos, título da janela `BRLauncher` e overlay F9/F10 neon com paleta BRLauncher):
  - **Frame pacing dividido** entre o flip do jogo e o `Present` final sob um único prazo
    (`LARP_PRESENT_GATE`, ligado por padrão; `0` restaura o comportamento antigo) e relatórios
    de *hitches* separando espera do apresentador, envio de comandos e apresentação;
  - **Pressão de VRAM e DLSS 5**: presets separados para DLSS SR e Ray Reconstruction,
    retentativa mais lenta sob pressão de VRAM, prioridade de residentes e correção de
    leituras da GPU; `LARP_FRAME_GENERATOR=3` habilita XeSS FG;
  - **DualSense e controles** (USB/Bluetooth, alto-falante, remapeamento e *prompts*
    por último dispositivo) e correções de inicialização/diagnóstico, incluindo o
    reconhecimento da falha do compilador de shaders no driver NVIDIA 621.47;
  - **Compatibilidade preservada**: cache de shaders e tabela de tradução da 0.9.1
    reaproveitados (**0 recompilações de shaders / 0 mudanças na tabela**), com o filtro
    anisotrópico configurável (`LARP_ANISO`: `off`, `2x`, `4x`, `8x`, `16x`; legado
    `LARP_ANISO_16`) e o overlay/marca próprios do BRLauncher mantidos.
- Versão do launcher e documentação atualizadas para o runtime 0.9.2.

## [1.10.0] — 2026-12-23

### Adicionado
- **Gráficos de telemetria nas cores do launcher**:
  - `Controls\TelemetryChart.cs` — gráfico de linha/área desenhado em WPF
    (`FrameworkElement` + `DrawingContext`, sem bibliotecas externas) com grade,
    escala automática, preenchimento em gradiente, brilho, ponto final e linha
    de meta tracejada;
  - página **Início**: o cartão **FPS AGORA** ganhou um *sparkline* ao vivo
    (`HomeFpsSpark`) e, ao clicar, abre a página de telemetria;
  - página **PC Setup**: cartão **FPS EM TEMPO REAL** (FPS atual, média, mínimo,
    máximo, frame time e gráfico de 60 s com meta de 60 FPS) alimentado pelo log
    do runtime a cada segundo;
  - página **PC Setup**: cartão **QUALIDADE × FPS POR PERFIL**
    (`Controls\ProfileQualityChart.cs` + `Services\ProfileMetrics.cs`) com
    barras agrupadas dos 6 perfis — qualidade (índice 0–100 na cor do perfil) e
    FPS relativo (Desempenho = 1,00×, em ciano) — e destaque do perfil ativo.
    O índice é uma estimativa comparativa (resolução interna/NR + presets de
    efeitos), não um FPS medido.
- **Atualização automática pelo repositório oficial no GitHub**: o feed padrão
  do BRLauncher passa a ser
  `https://api.github.com/repos/BRLauncher/BRLauncher/releases/latest`
  (`UpdateService.LauncherRepo` / `LauncherApiLatest`). Aceita o asset
  `BRLauncher.exe` avulso (formato das releases publicadas) ou um pacote
  `BRLauncher*.zip`, com SHA-256 vindo do `digest` da release ou de um asset
  `SHA256SUMS.txt`/`*.sha256`. `NormalizeGitHubRepoFeed` aceita também o
  endereço do repositório (`github.com/DONO/REPO`, `/releases`,
  `/releases/latest`, `/releases/tag/vX.Y.Z`). O `manifest.json` local em
  `Atualizacoes\` continua como reserva quando o GitHub falha.
- **ReShade com tecla HOME automática**: `RuntimeTweaksService` grava
  `[INPUT] KeyOverlay=36,0,0,0` (VK_HOME no formato do ReShade 6.x
  `tecla,ctrl,shift,alt`) e remove a chave legada `[OVERLAY] KeyOverlay` em
  todos os `ReShade.ini` usados pelo launcher/jogo (runtime, `bin\`,
  `%LOCALAPPDATA%\BRLauncherRuntime`, pasta do launcher, build e `early_xmas`),
  com backup em `Backups\ReShade-<pasta>-<datahora>.ini`.
- Pasta `Assets\Referencias\` para as imagens de referência visual que não são
  compiladas no executável (antes misturadas com os recursos da interface).

### Qualidade
- `--selftest` ganhou `telemetria: OK (...)`: confere os gráficos preenchidos
  com uma prévia demonstrativa (`--selftest`), os indicadores de FPS e os
  índices dos 6 perfis (Máximo com maior qualidade, Desempenho = 1,00×,
  Hardcore com FPS relativo maior que Desempenho, perfil ativo destacado).
- `camera: OK` agora valida `[INPUT] KeyOverlay=36,0,0,0` (HOME) em todos os
  `ReShade.ini` encontrados e informa quantos arquivos foram conferidos.
- `atualizacoes: OK` valida o feed padrão do GitHub (`BRLauncher/BRLauncher`),
  a normalização de URLs de repositório/release, release com `BRLauncher.exe`
  avulso e com `.zip` + `SHA256SUMS.txt`, e `ParseFirstSha`.
- `.gitignore` ignora `publish/`, `selftest_*.png` e `selftest.log`.

## [1.9.0] — 2026-12-23

### Adicionado
- Escolha da proporção do **filtro anisotrópico** na página **Avançado**
  (seção **GRÁFICOS DO RUNTIME 0.9.1+**): **Padrão do jogo (original)**, **2x**,
  **4x**, **8x** ou **16x** (padrão 16x). O launcher envia `LARP_ANISO`
  (`off`/`2x`/`4x`/`8x`/`16x`) sempre e mantém `LARP_ANISO_16` (`0`/`1`) para
  compatibilidade com runtimes 0.9.1 que só conhecem o interruptor de 16x;
  ambos ficam em `ManagedVars`.
- Runtime 0.9.1 do BRLauncher recompilado com a proporção configurável: os
  samplers anisotrópicos estáticos (pré-aquecidos) e dinâmicos do título passam
  a respeitar `LARP_ANISO` (ou `anisotropic_filtering` no `settings.ini`,
  valores `off`, `2x`, `4x`, `8x`, `16x`; `LARP_ANISO_16` e `on`/`off`/`1`/`0`
  continuam aceitos como aliases) e o cache/identidade das pipelines distingue
  cada proporção (buckets de pipelines aquecidas `offline-pipelines-v3`).

### Alterado
- Configuração `DisableAniso16` (caixa "Desligar filtro anisotrópico 16x")
  substituída por `AnisoFilter`; configs antigas com `DisableAniso16: true`
  são migradas automaticamente para `off` (e `false`/ausente para `16x`).

### Qualidade
- `--selftest` (`graficos-0.9`) confere `LARP_ANISO` em `off`, `2x`, `4x`, `8x`
  e `16x`, o `LARP_ANISO_16` correspondente e a presença de ambos em `ManagedVars`.

## [1.8.0] — 2026-12-23

### Adicionado
- Runtime próprio recompilado sobre o upstream **VODKA 0.9.1** mantendo o
  overlay/marca do BRLauncher (logotipo, `BR LAUNCHER`, tema e `BRLauncher-runtime.brand`):
  raw reflections, filtro anisotrópico 16x, streaming mais rápido ao dirigir,
  correções de sombras/iluminação de estrada, frame pacing e DLSS 5 ao vivo.
- Seção **GRÁFICOS DO RUNTIME 0.9.1+** na página **Avançado**: Raw reflections
  (`LARP_RR_RAW`), desligar filtro anisotrópico 16x (`LARP_ANISO_16=0`, já que
  no 0.9.x vem ligado por padrão) e interface ultrawide Series X
  (`LARP_UW_MAP=plane`).
- A verificação de atualizações passa a consultar primeiro `git.vodka.build`,
  depois `git.gtahub.st` e o GitHub como última reserva.
- Com runtime de overlay próprio, a verificação informa a versão do upstream
  disponível (ex.: `Upstream v0.9.1 disponível`) sem baixar nem substituir o
  executável — a marca do BRLauncher continua preservada.

### Alterado
- `LARP_RAIN_FIX` é enviado sempre (`1`/`0`) para o check **Correção de chuva**
  refletir exatamente o padrão do runtime 0.9.x (ligado por padrão).
- `shader-replace` do runtime atualizado com os shaders oficiais do 0.9.1
  (estrada sob faróis e sombras locais), com backup em `Backups\Runtime-0.8.1-para-0.9.1-*`.

### Qualidade
- `--selftest` confere as novas variáveis `LARP_RR_RAW`, `LARP_ANISO_16=0`,
  `LARP_UW_MAP=plane` e `LARP_RAIN_FIX` (ligadas e desligadas) e as fontes de
  release do runtime.

## [1.7.0] — 2026-12-22

### Adicionado
- Overlay em jogo **F9/F10** com logotipo neon do BRLauncher, título `BR LAUNCHER`,
  paleta sincronizada com o tema do launcher (`LARP_OVERLAY_THEME`) e opções de
  posição, opacidade e escala do menu.
- Página **Temas** com 8 presets neon, cor personalizada com seletor nativo e
  configuração do overlay.
- Biblioteca de mods `Mods\` (Fontes, Prontos, Compilados, Pacotes) com
  compilação via `build.bat`/MSVC e geração de `.zip` + `SHA256SUMS.txt`.
- Instalação segura de mods pelo GitHub ou por arquivo local (`.zip`, `.asi`,
  `.dll`), com limites de tamanho, bloqueio de executáveis, SHA-256 e backup.
- Botões de link no rodapé da barra lateral: **Site do launcher**
  (`https://br-launcher-boost.base44.app`) e **Ajude nosso projeto**
  (`https://livepix.gg/brlauncher`).

### Alterado
- Runtime próprio renomeado para `BRLauncherGame.exe` em `Runtime\BRLauncher`.
- Tweak de câmera: `first_person=off` no runtime e Kerosene em F4/F12 (1ª pessoa
  inclusive em veículos).
- `detached_cam_hotkey` do Menyoo passa a `NONE` em todos os `menyooConfig.ini`
  do runtime, deixando **F9 exclusivo da overlay**.
- README, LEIA-ME e documentação técnica (`docs/`) revisados.

### Corrigido
- Removido código morto de hotkey/injeção Alt+F3 que não era utilizado pelo
  runtime atual.
- Sanitização de caminhos pessoais no manual e nos dados distribuídos.

### Qualidade
- Antisserrilhado no overlay (cobertura de área para o logo, polígonos com 16
  amostras) e nas telas WPF (`TextFormattingMode=Ideal`,
  `BitmapScalingMode=HighQuality`).
- Autoteste (`--selftest`) ampliado para verificar marca, ícone, título e cores
  do overlay, tweaks de câmera/Menyoo, junção e biblioteca de mods.

## [1.6.0] — 2026-12-19

### Adicionado
- Runtime próprio do BRLauncher com marca `BRLauncher-runtime.brand`
  (`brlauncher-overlay`), protegido contra sobrescrita automática pelo upstream.
- Migração automática do layout antigo (`Runtime\VODKA`,
  `%APPDATA%\app.skuza.vodka`, `%LOCALAPPDATA%\VODKA`) sem apagar dados.
- Documentação técnica completa em `docs/`.

### Alterado
- Removida a nomenclatura antiga do runtime dos caminhos e nomes exibidos.
- Atualização do runtime preserva `mods/`, DLLs, `settings.ini`, `Dados/`,
  `Perfis/`, `Backups/` e `Atualizacoes/`.

## [1.5.0] — 2026-12-18

### Adicionado
- Biblioteca de mods `Mods\` com importação de fontes/prontos do runtime.
- Compilação do Kerosene e de outros mods com `build.bat`/MSVC.
- Pacotes `.zip` de mods com `SHA256SUMS.txt` e manifesto da biblioteca.
- Página **Mods** com integridade SHA-256, ativação/desativação e loadouts.

## [1.4.0] — 2026-12-18

### Adicionado
- Junção automática da build do jogo (`.rpf`/dados) com a pasta do executável
  (`early_xmas`), com cópia por temporário e verificação SHA-256.
- Atualização automática do launcher e do runtime (manifesto JSON ou releases
  GitHub/Gitea), com backup e aplicação apenas com o jogo fechado.
- Tweaks de câmera: runtime sem override de 1ª pessoa, Kerosene em F4/F12.
- Ícone neon e identidade visual do BRLauncher.

## [1.0.0 – 1.3.x]

- Base do launcher WPF (.NET 10): perfis de qualidade por GPU/VRAM/RAM,
  detecção de hardware, PC Setup, catálogo/verificação de runtimes oficiais,
  leitura de FPS pelo log ao vivo, páginas de Logs/Tarefas e suporte inicial a
  volante HORI Force (Wheel Bridge).
