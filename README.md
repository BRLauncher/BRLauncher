# BRLauncher

[![Release](https://img.shields.io/github/v/release/BRLauncher/BRLauncher?display_name=tag)](https://github.com/BRLauncher/BRLauncher/releases/latest)
[![License: MIT](https://img.shields.io/badge/license-MIT-ff2e9a.svg)](LICENSE)
[![.NET](https://img.shields.io/badge/.NET-10.0-512bd4.svg)](https://dotnet.microsoft.com/)
[![Windows](https://img.shields.io/badge/Windows-10%2F11%20x64-0078d4.svg)](#requisitos)

Launcher **pt-BR** para Windows (WPF, .NET 10) com **runtime próprio** baseado no
projeto upstream [skuza-oss/vodka](https://github.com/skuza-oss/vodka)
(GPL-3.0-or-later). Reúne detecção de hardware e perfis de qualidade,
monitoramento de **FPS em tempo real** com gráficos nas cores do launcher,
overlay em jogo **F9/F10**, preparação offline de shaders, junção build +
`early_xmas`, biblioteca de mods, instalação segura de mods do GitHub ou de
arquivo local, volante HORI Force (Wheel Bridge) e atualização automática do
launcher (pelo repositório oficial no GitHub) e do runtime.

> O repositório contém **código-fonte, recursos visuais e documentação do
> launcher**. Build do jogo, `early_xmas`, runtime instalado, mods, dados do
> usuário, backups e executáveis gerados **não** são versionados.

## Download

Baixe o executável mais recente em
[**Releases**](https://github.com/BRLauncher/BRLauncher/releases/latest)
(`BRLauncher.exe`, single-file self-contained). O runtime do BRLauncher deve
estar em `Runtime\BRLauncher` ao lado do executável; instalações antigas em
`Runtime\VODKA` são migradas automaticamente.

## Índice

- [Visão geral](#visão-geral)
- [FPS, desempenho e overlay F9/F10](#fps-desempenho-e-overlay-f9f10)
- [Fontes e runtimes](#fontes-e-runtimes)
- [Qualidade e estabilidade](#qualidade-e-estabilidade)
- [Recursos](#recursos)
- [Requisitos](#requisitos)
- [Como compilar e publicar](#como-compilar-e-publicar)
- [Linha de comando](#linha-de-comando)
- [Como o jogo é montado (build + early_xmas)](#como-o-jogo-é-montado-build--early_xmas)
- [Atualização automática](#atualização-automática)
- [Biblioteca de mods (`Mods\`)](#biblioteca-de-mods-mods)
- [Caminhos portáteis e privacidade](#caminhos-portáteis-e-privacidade)
- [Estrutura do projeto](#estrutura-do-projeto)
- [Documentação completa](#documentação-completa)
- [O que fica fora do Git](#o-que-fica-fora-do-git)
- [Licenças e créditos](#licenças-e-créditos)

## Visão geral

O BRLauncher foi feito para entregar a melhor experiência possível de GTA VI no
PC com foco em **qualidade visual**, **estabilidade** e **desempenho previsível**:

- **Qualidade primeiro**: perfis calibrados por GPU/VRAM, RAM, resolução, HAGS,
  pagefile e modelo DLSS 5 (Neural Rendering), com upscalers DLSS, FSR e XeSS.
- **Estabilidade**: backups antes de qualquer alteração, validação SHA-256,
  escrita atômica por arquivo temporário, tweaks de câmera/hotkeys com reversão
  e autoteste completo (`--selftest`).
- **FPS sob controle**: o card **FPS AGORA** na página Início mostra o FPS e o
  tempo de frame (`ms`) lidos do log ao vivo do runtime; o overlay F9 mostra o
  painel de desempenho dentro do jogo.
- **Runtime próprio**: `Runtime\BRLauncher\BRLauncherGame.exe` (baseado no
  runtime upstream `skuza-oss/vodka`, GPL-3.0-or-later), com marca e overlay
  personalizados do BRLauncher.
- **Mods com segurança**: biblioteca local em `Mods\`, instalação a partir de
  release do GitHub (somente `github.com`, HTTPS, limites de tamanho, bloqueio de
  extensões executáveis e verificação de SHA-256) ou de arquivo `.zip/.asi/.dll`
  escolhido pelo usuário.
- **Tudo portátil**: `Dados\`, `Perfis\`, `Backups\`, `Mods\` e `Runtime\` ficam
  ao lado do executável; caminhos pessoais em `config.json` são gravados de
  forma portátil (`%APPDATA%`, `%LOCALAPPDATA%`, `%USERPROFILE%` ou relativos à
  pasta do launcher).

## FPS, desempenho e overlay F9/F10

### Quantos FPS o jogo está rodando

A página **Início** (`MainWindow.xaml`, cartão `FPS AGORA`) atualiza a cada
segundo:

- **FPS atual** e **tempo de frame em ms**;
- *sparkline* com o histórico dos últimos 60 s (`HomeFpsSpark`); clicar no
  cartão abre a página de telemetria;
- resolução de renderização/output do DLSS quando presente;
- alerta do advisor do runtime, quando houver;
- estado do jogo (`Parado`, `Em execução`, `aguardando o jogo`).

Os dados vêm de `LogReader` (`Services\LogReader.cs`), que lê o final de
`%APPDATA%\BRLauncher\logs\launcher.log` e interpreta linhas no formato
`<fps> fps, <ms> ms/frame`, além de linhas de DLSS/Neural Rendering e avisos do
advisor. Nenhum dado sai do PC.

### Gráficos de FPS e de perfis (cores do launcher)

Em **PC Setup → Telemetria** (`MainWindow.xaml`, `Controls\`) há dois gráficos
desenhados nativamente em WPF, sem bibliotecas externas, na paleta Neon Vice
2.0 (roxo profundo + ciano e magenta) do launcher:

- **FPS EM TEMPO REAL** (`TelemetryChart`): FPS atual, média, mínimo, máximo e
  frame time + curva ao vivo com janela de 60 s, preenchimento em gradiente
  neon, grade, escala máxima/meio/zero e linha de meta em 60 FPS;
- **QUALIDADE × FPS POR PERFIL** (`ProfileQualityChart` +
  `Services\ProfileMetrics.cs`): barras agrupadas para os 6 perfis rápidos,
  comparando um **índice de qualidade (0–100)** na cor de cada perfil com o
  **FPS relativo** em ciano (Desempenho = 1,00×), com destaque do perfil ativo.
  O índice é uma **estimativa comparativa** derivada da resolução interna
  (NR%/DLSS), do preset de efeitos e do custo do Neural Rendering — não é FPS
  medido; o FPS real é o do gráfico ao vivo.

No `--selftest` os gráficos recebem uma curva de demonstração (marcada como
`prévia --selftest`) e são validados junto com os indicadores.

### Overlay em jogo

- **F9** = painel de desempenho (FPS, frame time, GPU/VRAM, pipelines e avisos).
- **F10** = menu de ajustes do overlay.
- **F9 é exclusivo da overlay**: antes de abrir o jogo o launcher desliga o
  atalho F9 do Menyoo (`detached_cam_hotkey = NONE` em todos os
  `menyooConfig.ini` do runtime, com backup em `Backups\`).
- **ReShade em HOME**: `RuntimeTweaksService` garante
  `[INPUT] KeyOverlay=36,0,0,0` (VK_HOME no formato do ReShade 6.x
  `tecla,ctrl,shift,alt`) e remove a chave legada `[OVERLAY] KeyOverlay` em
  todos os `ReShade.ini` usados pelo launcher/jogo (runtime, `bin\`,
  `%LOCALAPPDATA%\BRLauncherRuntime`, pasta do launcher, build e `early_xmas`),
  sempre com backup em `Backups\ReShade-<pasta>-<datahora>.ini`.
- O tema, logotipo neon e título **BR LAUNCHER** são embutidos no
  `BRLauncherGame.exe` e sincronizados com o tema do launcher via
  `LARP_OVERLAY_THEME`.
- Configurável em **Temas → OVERLAY EM JOGO (F9 / F10)**:
  ligar/desligar, canto da tela (`LARP_PANEL_POSITION`), opacidade 40–100%
  (`LARP_OVERLAY_OPACITY`) e escala do menu F10 75–115% (`LARP_MENU_SCALE`).

Veja todos os detalhes em [`docs/FPS-E-DESEMPENHO.md`](docs/FPS-E-DESEMPENHO.md).

### Perfis de qualidade e desempenho

| Perfil | Critério principal | Foco |
| --- | --- | --- |
| **Máximo (DLSS 5)** | VRAM ≥ 22 GB, RAM ≥ 30 GB e modelo NR instalado | Qualidade máxima, NR 100%, RT hardware quando suportado |
| **Qualidade (DLSS 5)** | VRAM ≥ 14 GB, RAM ≥ 24 GB e modelo NR instalado | Melhor equilíbrio visual, NR 75% |
| **Equilibrado** | VRAM ≥ 9,5 GB e RAM ≥ 15,5 GB | Mais FPS com boa qualidade, NR 50% |
| **Desempenho** | VRAM ≥ 6,5 GB e RAM ≥ 15,5 GB | Prioridade em FPS, NR off |
| **PC Fraco** | RAM ≤ 12,5 GB, VRAM < 6 GB ou ≤ 4 threads | Mínimo seguro, 1920×1080, Series S, RT off |
| **Hardcore** | Perfil extremo opcional | Tudo no mínimo, DLSS desempenho, 1280×720 |

Para GPUs AMD/Intel ou sem o modelo DLSS 5, o launcher troca automaticamente o
upscaler/frame generation para **FSR** ou **XeSS** e desliga o Neural
Rendering. O limite de FPS fica em **Configurações → Limite de FPS**
(`LARP_FRAME_RATE`), com opções de VSync, tearing, Async Compute, DLSS Preset,
MIP Bias e trabalhadores de sub-render.

#### Padrão PortWatch Lab (1440p → 4K, RT, sem Frame Generation)

Para pontuar no ranking do [PortWatch Lab](https://portwatch-vi.xyz), o teste
precisa seguir a regra do site: saída **3840×2160**, render em **2560×1440**
(DLSS/FSR Qualidade, XeSS Ultra Qualidade ou upscaler do jogo em 67%), **ray
tracing ligado** e **nenhum Frame Generation**. A página **Avançado** traz no
topo o cartão **PortWatch Lab — Padrão de teste** com checklist ao vivo,
**Aplicar padrão do Lab** (grava `settings.ini` com backup + opções de
lançamento no `config.json`), **Copiar resumo do teste** (relatório pronto para
o formulário do site, também salvo em `Dados\relatorio-portwatch-lab.txt`) e
**Reavaliar**. A pasta `Perfis\` ganha o `07-PortWatch-Lab.ini` como perfil de
referência. A nota do Lab é 30 pontos na escada até Playable + 70 × (40% FPS
médio ÷ 30, 40% fidelidade vs Xbox Series X e 20% memória: 60% VRAM + 40% RAM).

No runtime 0.9.2 o **preset DLSS** do Super Resolution usa apenas J/K/L/M
(A–E foram removidos) e o **preset do Ray Reconstruction** (`LARP_RR_PRESET`)
tem combo próprio: Automático (F → E em driver antigo), F, E ou D.

## Fontes e runtimes

- **Fontes do launcher**: C#/WPF (.NET 10) em `App.xaml.cs`, `MainWindow.xaml.cs`
  e `Services\*.cs` (25+ módulos), com estilos em `Theme\Styles.xaml`,
  recursos em `Assets\`, `Fonts\` (Orbitron, SIL OFL 1.1) e `Resources\`.
- **Runtime próprio**: `Runtime\BRLauncher\BRLauncherGame.exe`, derivado de
  `skuza-oss/vodka` **v0.9.2** (GPL-3.0-or-later; base portada de
  `BVRMods/vodka-vr` `v0.9.2-vr.1` após o DMCA do repositório original) com overlay/marca do
  BRLauncher, marcado por `BRLauncher-runtime.brand`, e com o filtro
  anisotrópico configurável por proporção (`LARP_ANISO` / `anisotropic_filtering`:
  `off`, `2x`, `4x`, `8x`, `16x`; padrão `16x`). Licença e créditos em
  `Resources\Runtime-LICENSE.txt` e `Dados\Runtime-LICENSE.txt`.
- **Componentes de runtime verificados por SHA-256**:
  - Microsoft Direct3D 12 Agility SDK **1.620.2**
  - NVIDIA DLSS **310.9.16**, DLSS Ray Reconstruction **310.9.16** (opcional),
    Reflex 2 Frame Warp **310.7** (opcional) e DLSS INT8 Accelerator
    **0.4.3-bugfix2** (opcional)
  - NVIDIA Streamline **2.14.16**
  - Universal MFG-Unlocker **1.7.3** (`dashdogy/MFG-Unlocker`)
  - AMD FidelityFX SDK **2.4.0** (FSR)
  - Intel XeSS SDK **3.0.2**
  - SDL3 **3.4.20**
- **Script oficial de runtimes**: `Resources\get-runtimes.ps1` (GPL-3.0-or-later)
  baixa dos servidores oficiais (NuGet, GitHub NVIDIA/AMD/Intel/libsdl) e
  confere cada arquivo por SHA-256 e assinatura.
- **Mods e ferramentas de terceiros** (instalados localmente pelo usuário, não
  redistribuídos): Kerosene, Menyoo DX12, Wheel Bridge, ViceHook, GTA 6 Custom
  Radio Station e MSVC/Visual Studio Build Tools para compilar mods com
  `build.bat`.
- **Ajustes automáticos de compatibilidade** (`RuntimeTweaksService`):
  `first_person=off` no runtime, Kerosene com menu em **F4** e 1ª pessoa em
  **F12** (inclusive em veículos), e Menyoo sem F9 para o F9 ficar exclusivo da
  overlay. Tudo com backup prévio em `Backups\`.

Tabela completa de módulos, versões, origens e políticas de atualização em
[`docs/FONTES-E-RUNTIMES.md`](docs/FONTES-E-RUNTIMES.md).

## Qualidade e estabilidade

- **Build limpo**: `dotnet build -c Release` sem avisos/erros; publicação
  single-file self-contained comprimida (~75 MB).
- **Autoteste completo** (`BRLauncher.exe --selftest`): percorre as 11 páginas,
  verifica layout do Início e menus, nome do processo/runtime, atualizações e
  hashes, câmera/Kerosene/Menyoo, marca/cores/posição do overlay, junção
  build + `early_xmas`, biblioteca de mods (`SHA-256/zip/manifesto`), os
  presets de DLSS/Ray Reconstruction e o padrão PortWatch Lab (checklist,
  `07-PortWatch-Lab.ini`, relatório e reescrita de um `settings.ini` temporário).
- **Backups automáticos** antes de substituir `settings.ini`, `menyooConfig.ini`,
  arquivos do jogo/runtime, exe do launcher ou mods.
- **Integridade**: validação SHA-256 de downloads, runtime, pacotes de mods,
  arquivos de junção e manifesto de DLLs; cópia por arquivo temporário
  `.brlauncher.tmp`.
- **Atualizações seguras**: só aplica runtime com o jogo fechado, preserva mods,
  DLLs, `settings.ini`, `Dados\`, `Perfis\` e `Backups\`; runtime com marca
  própria não é sobrescrito pelo upstream.
- **Privacidade**: nenhum caminho pessoal fixo no código ou nos dados
  distribuídos; `config.json` usa caminhos portáteis e todos os campos de
  pasta/arquivo têm seletor nativo (pasta ou arquivo).
- **Sem telemetria**: o launcher só acessa a rede para atualizações, runtimes
  oficiais e instalação de mods quando o usuário solicita.

Checklist completo, fluxo de verificação e solução de problemas em
[`docs/QUALIDADE-E-ESTABILIDADE.md`](docs/QUALIDADE-E-ESTABILIDADE.md).

## Recursos

- **Início**: herói com banner e configuração ativa, painel “Pronto para jogar”
  com JOGAR (seleção: Jogar agora ou Carregar shaders e jogar nos modos Rápido,
  Balanceado e Completo), Atualizar e Carregar shaders, cartões de métricas (FPS
  AGORA com sparkline, VRAM DA GPU, MEMÓRIA (COMMIT) e RUNTIME), perfis rápidos
  (grade 2×3 + faixa `MODELO DLSS 5 · NR`) e verificações do sistema.
- **Interface Vice Command (1.14.0)**: Opção H (layout Command Center + pele
  Neon Vice 2.0), só visual — motor e runtime intactos. Fundo roxo profundo
  `#0B0518 → #05030B` com brilhos magenta/ciano/violeta, scanlines suaves e
  grade neon; barra lateral de 206 px com marca recortada, grupos PRINCIPAL /
  JOGO / SISTEMA em Orbitron, 11 itens com ícones em tiles e item ativo em
  gradiente magenta → laranja, links lado a lado e caixa de status do sistema;
  barra superior de 54 px com título/subtítulo em maiúsculas, pill do jogo,
  Online, relógio e botões de janela. Paleta: ciano `#00E5FF`, magenta
  `#FF2E9A`, âmbar `#FFD166`, verde `#39FF88`, violeta `#9B7BFF` e secundário
  `#9D8BD0`. A página Início ganhou herói de 176 px, coluna de ações de 306 px,
  bento de Desempenho ao vivo / Escolha seu perfil / Verificações e linha
  inferior de quatro cartões (VRAM, Memória commit, Runtime e Modelo DLSS 5 ·
  NR). As demais páginas foram recoloridas para a mesma paleta.
- **Gráficos**: resolução, limite de FPS, VSync, tearing, RT, Async Compute,
  DLSS (preset, INT8, MIP bias, workers), consoles Xbox Series S/X e perfis.
- **PC Setup**: verificações de GPU/VRAM, pagefile, HAGS, perfil de shader
  heap/NVIDIA, GPU de alto desempenho, overlays conflitantes, modelo DLSS 5,
  pasta `shader-replace` e preparação offline de shaders pelo runtime.
- **Runtimes**: verificação por SHA-256 dos componentes oficiais e
  instalação/reparo com `get-runtimes.ps1`.
- **Mods**: ativar/desativar, loadouts, integridade SHA-256, instalar de link
  GitHub ou arquivo local (`.zip`, `.asi`, `.dll`), biblioteca `Mods\` com
  importação de fontes/prontos, compilação via `build.bat`/MSVC e geração de
  `.zip` + `SHA256SUMS.txt`.
- **Avançado**: cartão **PortWatch Lab** (checklist do padrão de teste 1440p → 4K,
  aplicar padrão do Lab, copiar resumo do teste), presets DLSS (Super Resolution
  J/K/L/M e Ray Reconstruction F/E/D/automático), variáveis de ambiente `LARP_*`,
  orçamento de streaming/card, cache DStorage, MIPs mantidos, diagnósticos de
  crash, mods nativos, DualSense e perfis de mods. A seção **Gráficos do runtime 0.9.1+** traz Raw reflections
  (`LARP_RR_RAW`), a proporção do filtro anisotrópico (`LARP_ANISO`: Padrão do
  jogo, 2x, 4x, 8x ou 16x, padrão 16x; `LARP_ANISO_16` vai junto para
  compatibilidade) e a interface ultrawide Series X (`LARP_UW_MAP=plane`).
- **Logs**: streaming de `launcher.log` com filtro, status do runtime e logs de
  tarefas.
- **Volante HORI Force**: rotação, telemetria e barras de acelerador/freio
  (somente leitura; `WheelBridge.ini` não é alterado).
- **Temas**: 8 presets de cor (Vice Command, Verde, Ciano, Azul, Roxo,
  Laranja, Vermelho e Lima) + cor personalizada (seletor de cor), com
  sincronização do overlay F9/F10 e destaque no launcher. O visual padrão
  **Vice Command** (1.14.0) usa roxo profundo `#05030B` com destaque ciano
  `#00E5FF` e magenta `#FF2E9A`; o `PinkBrush` de identidade fica fixo em
  `#FF2E9A`, e temas personalizados salvos continuam valendo.
- **Tarefas**: progresso em tempo real de todas as operações.
- **Links rápidos**: no rodapé da barra lateral, botões para o site do
  launcher (`br-launcher-boost.base44.app`) e para apoiar o projeto pelo
  LivePix (`livepix.gg/brlauncher`).
- **Migração automática**: renomeia instalação antiga (`Runtime\VODKA`,
  `%APPDATA%\app.skuza.vodka`, `%LOCALAPPDATA%\VODKA`) sem apagar dados do
  usuário.

## Requisitos

- Windows 10/11 x64
- [.NET 10 SDK](https://dotnet.microsoft.com/) para compilar (o executável
  publicado em Release é self-contained e não exige runtime .NET instalado)
- Runtime do BRLauncher em `Runtime\BRLauncher` com `BRLauncherGame.exe`
- Uma cópia legal do jogo/build do usuário e a pasta do executável (`early_xmas`)

## Como compilar e publicar

```powershell
cd BRLauncher
dotnet build Gta6Launcher.csproj -c Release --nologo -v q
dotnet publish Gta6Launcher.csproj -c Release -r win-x64 --self-contained true `
  /p:PublishSingleFile=true /p:EnableCompressionInSingleFile=true `
  /p:IncludeNativeLibrariesForSelfExtract=true -o publish --no-restore
```

Feche qualquer `BRLauncher.exe` em execução antes de copiar por cima. O publish
gera um único `BRLauncher.exe` (single-file self-contained) e copia
`LEIA-ME.txt` e `Atualizacoes\`.

## Linha de comando

| Comando | Efeito |
| --- | --- |
| `BRLauncher.exe --selftest` | Autoteste das 11 telas, layout, runtime, overlay, tweaks, junção e mods; grava `Dados\selftest.log` e capturas |
| `BRLauncher.exe --profile "PC Fraco"` | Aplica um perfil no `settings.ini` do runtime e sai |
| `BRLauncher.exe --assemble "<build>" "<early_xmas>"` | Só junta as pastas (log em `Dados\juncao-cli.log`) |
| `BRLauncher.exe --launch` | Junta, salva o config e inicia o jogo sem abrir a janela |
| `BRLauncher.exe --compilemods` | Importa fontes/prontos, compila mods com `build.bat` e gera os `.zip` em `Mods\Pacotes\` |

## Como o jogo é montado (build + `early_xmas`)

O runtime valida e executa `<pasta do jogo>\game_scarlett_master.exe`, e o jogo
precisa achar os `.rpf` (`appdata0.rpf` etc.) na mesma pasta. A build baixada
tem os dados na pasta interna; o `early_xmas` tem o executável e os `.pad`.

`Services\GameAssemblyService.cs` faz:

1. **Resolve a build** (`ResolveBuildDir`): aceita a pasta da build ou uma
   acima dela e desce até 3 níveis priorizando a pasta com
   `game_scarlett_master.exe` + `.rpf`.
2. **Localiza o executável** (`FindExecPack`): usa `ExecPackDir` se configurado;
   senão procura `early_xmas` ao lado/acima da build, em pastas vizinhas, em
   `Downloads\early_xmas` ou ao lado do launcher.
3. **Junta** (`Assemble`): copia somente o que falta ou difere (tamanho +
   SHA-256), guarda a versão antiga em `Backups\Jogo_<datahora>\`, escreve por
   `.brlauncher.tmp` e confere o hash no destino. Nada é apagado;
   `BRLauncherGame.exe` e `WheelBridge.ini` nunca são tocados.
4. **Valida e registra**: confere executável, `.pad` e `.rpf`, grava
   `Dados\juncao.log` e normaliza `GameDir`/`ExecPackDir` no `config.json`.

## Atualização automática

Configurável em **Configurações → Atualizações automáticas**:

- **BRLauncher**: por padrão consulta a última release do repositório oficial
  **[BRLauncher/BRLauncher](https://github.com/BRLauncher/BRLauncher)**
  (`https://api.github.com/repos/BRLauncher/BRLauncher/releases/latest`).
  Ordem de prioridade: `BRLAUNCHER_UPDATE_FEED` > campo de atualização em
  **Configurações** > GitHub oficial. O campo aceita o endereço do repositório
  (`https://github.com/DONO/REPO`, com ou sem `/releases`), a API de releases,
  uma URL de manifesto ou um arquivo `.json`; vazio = GitHub oficial. A release
  pode trazer `BRLauncher.exe` avulso (formato das releases publicadas) ou
  `BRLauncher*.zip` com o `BRLauncher.exe` na raiz; o SHA-256 vem do campo
  `digest` do asset ou de um asset `SHA256SUMS.txt`/`*.sha256` da mesma
  release. Se o GitHub não responder, o `Atualizacoes\manifest.json` local
  (quando existir) é usado como reserva. Depois de conferir, o download é
  preparado em `Dados\Updates\staging-launcher-<versão>` e o aplicador faz
  backup em `Backups\Atualizacao-...`, troca o `.exe` com o launcher fechado e
  reabre o BRLauncher (nunca sobrescreve `Dados\`, `Perfis\`, `Backups\`,
  `Runtime\`, `Atualizacoes\` nem `Volante\`).
- **Runtime do BRLauncher**: consulta releases oficiais do upstream
  `skuza-oss/vodka` nesta ordem: `git.vodka.build` (primário), `git.gtahub.st`
  (reserva) e GitHub (último recurso, pois passou a responder 451). Baixa o
  asset win64, confere SHA-256, extrai e adapta o pacote (executável renomeado
  para `BRLauncherGame.exe`), aplica sobre `Runtime\BRLauncher` com backup em
  `Backups\Runtime-...` e preserva `mods\`, DLLs, `settings.ini`, `Dados\`,
  `Perfis\`, `Backups\` e `Atualizacoes\`. Só aplica com o jogo fechado.
  Runtime com o marcador `BRLauncher-runtime.brand` não é substituído pelo
  upstream; a verificação apenas informa se há versão nova (ex.:
  `Upstream v0.9.1 disponível`).

Verificação ao abrir e a cada 6 horas; log em `Dados\Updates\update.log`.

## Biblioteca de mods (`Mods\`)

A página **Mods** tem o cartão *Biblioteca de mods do BRLauncher*, com
**Compilar mods e gerar zips**, **Importar mods do runtime** e **Abrir pasta
Mods**. A pasta fica ao lado do `BRLauncher.exe`:

```text
Mods/
  Fontes/       código-fonte copiado de Runtime\BRLauncher\mods (ex.: Kerosene-main)
  Prontos/      mods prontos (.asi/.dll, pastas de dados e documentação)
  Compilados/   <Mod>\<Mod>.asi + <Mod>\<Mod>\ + build-info.json + build.log
  Pacotes/      .zip do mod compilado e dos mods prontos + SHA256SUMS.txt
  mods-library.json   manifesto (nome, versão, tamanho, arquivos, SHA-256, data)
  LEIA.txt            guia da pasta
```

`Services\ModsLibraryService.cs` importa fontes/prontos **somente para leitura**
do runtime, compila cada fonte com `build.bat` (MSVC/Visual Studio Build Tools
via `vswhere`) em área temporária, empacota os `.zip` com backup e grava
manifesto/SHA256SUMS/log. Nada é instalado no runtime automaticamente.

**Instalar mod**: em **Mods → INSTALAR MOD DO GITHUB** cole o link do
repositório/release; em **INSTALAR MOD DE ARQUIVO** escolha um `.zip`, `.asi`
ou `.dll` local. O instalador baixa apenas de `github.com` (HTTPS), respeita
limites de tamanho, confere SHA-256 quando publicado, bloqueia extensões
executáveis, valida o conteúdo e instala na pasta `mods` do runtime com backup
em `Backups\ModsInstall_<datahora>\` e registro em
`Dados\mods-install-manifest.json` / `Dados\mods-install.log`.

## Caminhos portáteis e privacidade

- `Dados\config.json` nunca contém nome de usuário/máquina fixo: pastas internas
  viram caminhos relativos ao executável; pastas do perfil usam variáveis
  (`%APPDATA%`, `%LOCALAPPDATA%`, `%USERPROFILE%`) e são expandidas ao carregar.
- Todos os campos de pasta/arquivo (jogo, `early_xmas`, runtime, dados, cache,
  mods, feed de atualização e mod local) têm botão de seleção nativa.
- Logs e relatórios gerados em tempo de execução ficam em `Dados\` e podem
  conter caminhos locais da sua máquina; eles não são versionados.
- Nenhum token, senha ou credencial é embutido no executável.

## Estrutura do projeto

```text
BRLauncher/
  App.xaml(.cs)             entrada e comandos de linha (--profile, --assemble, --launch)
  MainWindow.xaml(.cs)      interface, telas, fluxos e autoteste
  Models\LauncherConfig.cs  configuração persistida (Dados\config.json)
  Services\
    AppPaths.cs             raiz portátil, dados, perfis, backups e caminhos portáteis
    GameAssemblyService.cs  junção build + early_xmas com SHA-256 e backup
    GameRunner.cs           ambiente LARP_*, prioridade e inicialização do runtime
    GameRunner.cs / SettingsService.cs / IniFile.cs   perfis e settings.ini
    HardwareScanner.cs      leitura de GPU/VRAM/RAM/CPU/tela/pagefile/HAGS e recomendação
    PcSetupService.cs       PC Setup, correções com UAC e preparação offline de shaders
    RuntimesService.cs      catálogo SHA-256 dos runtimes e verificação/reparo
    UpdateService.cs        atualização do launcher e do runtime
    ModsService.cs          ativar/desativar mods, integridade e perfis
    ModsLibraryService.cs   biblioteca Mods\ (fontes, prontos, compilados, pacotes)
    GitHubModInstallService*.cs  instalação segura de mods do GitHub/arquivo local
    RuntimeTweaksService.cs câmera/Kerosene (F4/F12), F9 exclusivo da overlay e ReShade em HOME
    ProfileMetrics.cs       índices de qualidade × FPS relativo dos 6 perfis (gráfico)
    PortWatchLabService.cs  padrão do PortWatch Lab: checklist, aplicar padrão, perfil 07 e relatório
    ThemeService.cs         temas de cor e especificação do overlay
    ColorPickerDialog.cs    seletor de cor personalizado
    LogReader.cs            leitura de FPS/frame time/DLSS/alertas do log ao vivo
    WheelBridgeService.cs / WheelInputService.cs  volante HORI Force
    LegacyMigrationService.cs  migração automática do layout antigo
    MemoryOptimizer.cs / TaskCenter.cs / SynthScene.cs / Fx.cs / SystemInfo.cs
  Controls\
    TelemetryChart.cs       gráfico de linha/área de FPS (WPF puro, cores do tema)
    ProfileQualityChart.cs  gráfico de barras qualidade × FPS por perfil
    CutCornerBorder.cs      borda recortada (cantos cortados) da interface
    SegmentedBar.cs         barra segmentada de VRAM/commit
    RingProgress.cs         anel de progresso das verificações (6/6)
  Theme\Styles.xaml         estilos e tokens da paleta Neon Vice 2.0 (roxo + ciano/magenta)
  Assets\                   imagens de fundo/banners e ícone (usados na interface)
  Assets\Referencias\       imagens de referência visual (não compiladas no exe)
  Fonts\                    Orbitron (SIL OFL 1.1) + licença
  Resources\                Runtime-LICENSE.txt (GPL-3.0-or-later) e get-runtimes.ps1
  Atualizacoes\             manifest.exemplo.json e LEIA.txt
  docs\                     documentação técnica completa
  CHANGELOG.md              histórico de versões
  LEIA-ME.txt               manual completo do usuário (pt-BR)
```

## Documentação completa

- [`docs/ARQUITETURA.md`](docs/ARQUITETURA.md) — fluxo de inicialização,
  serviços, configuração, variáveis `LARP_*` e comandos.
- [`docs/FONTES-E-RUNTIMES.md`](docs/FONTES-E-RUNTIMES.md) — código-fonte,
  runtime próprio, componentes de runtime com versões/origens/hashes, mods de
  terceiros, licenças e política de atualização.
- [`docs/FPS-E-DESEMPENHO.md`](docs/FPS-E-DESEMPENHO.md) — como o FPS é medido e
  exibido, overlay F9/F10, perfis de qualidade, limites e ajustes de estabilidade.
- [`docs/QUALIDADE-E-ESTABILIDADE.md`](docs/QUALIDADE-E-ESTABILIDADE.md) —
  garantias de qualidade, backups, autoteste, segurança dos downloads e
  checklist de verificação.
- [`CHANGELOG.md`](CHANGELOG.md) — mudanças por versão.
- [`LEIA-ME.txt`](LEIA-ME.txt) — manual do usuário final, com passo a passo,
  pastas, perfis e histórico detalhado.

## O que fica fora do Git

O `.gitignore` exclui:

- `bin/`, `obj/`, `.vs/` e arquivos de usuário/IDE;
- `Dados/`, `Backups/`, `Perfis/`, `Runtime/`, `Volante/` — config local,
  perfis, backups, runtime/mods e volante;
- `Atualizacoes\manifest.json` (feed de produção) e zips de atualização;
- `publish/`, `selftest_*.png` e `selftest.log` (capturas/log de teste);
- logs, temporários e `*.brlauncher.tmp`.

Também não pertencem ao repositório: a build do jogo, `early_xmas`, o jogo em si
e quaisquer executáveis publicados fora das Releases.

## Licenças e créditos

- **BRLauncher**: **MIT License** (veja [`LICENSE`](LICENSE)).
- **Runtime do BRLauncher**: derivado de `skuza-oss/vodka`
  (GPL-3.0-or-later); aviso em `Resources\Runtime-LICENSE.txt`.
- **Script de runtimes**: `get-runtimes.ps1` do upstream (GPL-3.0-or-later).
- **Fonte Orbitron**: SIL Open Font License 1.1 (`Fonts\OFL-Orbitron.txt`).
- **Componentes de runtime**: Microsoft (D3D12 Agility SDK), NVIDIA (DLSS,
  Streamline, Reflex), AMD (FidelityFX/FSR), Intel (XeSS), SDL (SDL3),
  `dashdogy/MFG-Unlocker` e `sdli1995/dlssg_for_sm86`, cada um com sua licença
  preservada nos arquivos baixados.
- **Mods/DLLs de terceiros** (Kerosene, Menyoo DX12, Wheel Bridge, ViceHook,
  GTA 6 Custom Radio etc.): obras de terceiros instaladas localmente pelo
  usuário; este repositório não as redistribui.

**Aviso legal**: GTA VI, GTA e marcas relacionadas pertencem à Rockstar
Games/Take-Two Interactive. Este projeto não é afiliado nem endossado por eles
e não distribui arquivos do jogo.
