# Fontes e runtimes do BRLauncher

Este documento descreve **o que é fonte**, **o que é runtime**, de onde cada
componente vem, como é verificado e como o BRLauncher o mantém atualizado sem
perder dados do usuário.

## 1. Fontes do launcher (este repositório)

Todo o código do launcher está em C# / WPF (.NET 10), sem dependências externas
de terceiros no build além do próprio SDK .NET.

| Arquivo / pasta | Responsabilidade |
| --- | --- |
| `App.xaml`, `App.xaml.cs` | Ponto de entrada e comandos `--profile`, `--launch`, `--assemble`, `--compilemods` |
| `MainWindow.xaml`, `MainWindow.xaml.cs` | Interface das 11 páginas, navegação, fluxos, gráficos, temas, tarefas e `--selftest` |
| `Models/LauncherConfig.cs` | Modelo de configuração persistido em `Dados/config.json` |
| `Services/AppPaths.cs` | Resolução da raiz portátil, pastas `Dados/Perfis/Backups/Mods/Runtime` e conversão de caminhos portáteis |
| `Services/GameAssemblyService.cs` | Junção da build (`.rpf`/dados) com `early_xmas` (executável/`.pad`), SHA-256 e backup |
| `Services/GameRunner.cs` | Montagem do ambiente `LARP_*`, prioridade de sessão e inicialização de `BRLauncherGame.exe` |
| `Services/SettingsService.cs`, `Services/IniFile.cs` | Perfis de gráficos, leitura/escrita do `settings.ini` e exportação de perfis |
| `Services/HardwareScanner.cs` | Leitura de GPU/VRAM/driver, RAM, CPU/threads, tela, pagefile, HAGS, modelo NR e recomendação de perfil |
| `Services/PcSetupService.cs` | Checagens do PC Setup, correções com UAC e preparação offline de shaders (`prepare-shaders`/`translate`) |
| `Services/RuntimesService.cs` | Catálogo de componentes de runtime com SHA-256, verificação e reparo |
| `Services/UpdateService.cs` | Atualização automática do BRLauncher (release do GitHub `BRLauncher/BRLauncher` por padrão, ou manifesto/repo/URL) e do runtime (releases, SHA-256, backup) |
| `Services/RuntimeTweaksService.cs` | Ajustes de compatibilidade: câmera 1ª pessoa, Kerosene F4/F12, Menyoo sem F9 e ReShade com HOME (`[INPUT] KeyOverlay=36,0,0,0`) |
| `Services/ProfileMetrics.cs` | Índices estimados de qualidade (0–100) e FPS relativo dos 6 perfis para o gráfico comparativo |
| `Services/PortWatchLabService.cs` | Padrão de teste do PortWatch Lab (1440p → 4K, RT, sem Frame Generation): checklist, aplicação com backup, perfil `07-PortWatch-Lab.ini` e relatório para o formulário do site |
| `Controls/TelemetryChart.cs`, `Controls/ProfileQualityChart.cs` | Gráficos WPF puros de FPS ao vivo (escala máxima/meio/zero, `-60 s`, `agora` e meta de 60 FPS) e de qualidade × FPS por perfil |
| `Controls/CutCornerBorder.cs`, `Controls/SegmentedBar.cs`, `Controls/RingProgress.cs` | Borda recortada, barra segmentada de VRAM/commit e anel de progresso das verificações da interface Vice Command |
| `Services/ThemeService.cs`, `Services/ColorPickerDialog.cs` | 8 temas de cor (padrão Vice Command `#00E5FF`, `PinkBrush` fixo `#FF2E9A`), cor personalizada, contraste do texto do botão primário e especificação de cores do overlay F9/F10 |
| `Services/LogReader.cs` | Leitura do log ao vivo: FPS, ms/frame, DLSS, NR e alertas do advisor |
| `Services/ModsService.cs` | Ativação/desativação de mods (`.off`/`.disabled`), integridade SHA-256 e perfis de mods |
| `Services/ModsLibraryService.cs` | Biblioteca `Mods/`: importação de fontes/prontos, compilação com MSVC e geração de pacotes `.zip` |
| `Services/GitHubModInstallService*.cs` | Instalação de mods via release do GitHub ou arquivo local com validação e backup |
| `Services/WheelBridgeService.cs`, `Services/WheelInputService.cs` | Detecção do Wheel Bridge e leitura da rotação/pedais do volante HORI Force |
| `Services/LegacyMigrationService.cs` | Migração automática do layout antigo (`Runtime/VODKA`, pastas `%APPDATA%`/`%LOCALAPPDATA%`) |
| `Services/MemoryOptimizer.cs` | Libera apenas memória ociosa do próprio launcher; nunca força o jogo a paginar |
| `Services/SystemInfo.cs`, `Services/TaskCenter.cs`, `Services/Fx.cs` | Informações do sistema, tarefas em tempo real e transição de página (`Fx.PlayEnter`); `SynthScene.cs` é legado não usado pela interface 1.14.0 |
| `Theme/Styles.xaml` | Tokens e estilos da paleta Neon Vice 2.0 (fundo roxo `#0B0518 → #05030B`, ciano `#00E5FF`, magenta `#FF2E9A`, âmbar `#FFD166`, verde `#39FF88`, violeta `#9B7BFF`, secundário `#9D8BD0`), cartões recortados, botões, campos, switches e barras |
| `Fonts/` | Orbitron Medium/Bold/Black + licença SIL OFL 1.1 |
| `Assets/` | Banners, fundos e ícone neon usados pela interface |
| `Assets/Referencias/` | Imagens de referência visual (não são compiladas no executável) |
| `Resources/Runtime-LICENSE.txt` | Licença/aviso GPL-3.0-or-later do runtime upstream |
| `Resources/get-runtimes.ps1` | Script oficial de download/verificação de runtimes (GPL-3.0-or-later) |
| `Atualizacoes/` | Exemplo de manifesto e instruções de publicação |
| `docs/` | Documentação técnica (este conjunto de arquivos) |
| `LEIA-ME.txt` | Manual do usuário final |

## 2. Runtime próprio do BRLauncher

O runtime fica fora do Git (é instalado/atualizado localmente) em:

```text
Runtime/BRLauncher/
  BRLauncherGame.exe          executável único do runtime/jogo
  BRLauncher-runtime.brand    marcador do runtime próprio (conteúdo: brlauncher-overlay)
  BRLauncher-runtime.version  versão do runtime instalada
  D3D12/                      Direct3D 12 Agility SDK
  dlss/                       DLSS / DLSS RR / Reflex 2
  dlss-int8/                  DLSS INT8 Accelerator (opcional)
  streamline/                 NVIDIA Streamline
  mfg/                        Universal MFG-Unlocker
  fsr/                        AMD FidelityFX/FSR
  xess/                       Intel XeSS
  shader-replace/             shaders substituídos oficiais
  mods/                       mods instalados pelo usuário e configs (Kerosene, Menyoo, etc.)
  menyooStuff/                configuração ativa do Menyoo DX12
```

- **Origem**: derivado do runtime upstream
  [`skuza-oss/vodka`](https://github.com/skuza-oss/vodka) sob
  **GPL-3.0-or-later**. O launcher mantém a licença em
  `Resources/Runtime-LICENSE.txt` e extrai uma cópia para
  `Dados/Runtime-LICENSE.txt`.
- **Marca própria**: o marcador `BRLauncher-runtime.brand` com
  `brlauncher-overlay` indica que o `BRLauncherGame.exe` foi compilado com o
  overlay/logotipo/cores do BRLauncher e que o processo/janela aparecem como
  `BRLauncherGame.exe` / `BRLauncher`.
- **Proteção contra sobrescrita**: enquanto o marcador existir, a atualização
  automática do upstream é desativada para não substituir a build personalizada
  por uma build sem marca; a verificação apenas informa a versão disponível no
  upstream. O launcher ainda permite atualizar manualmente os componentes de
  runtime via `Runtimes`. O runtime instalado é a v0.9.2 recompilada com o
  overlay do BRLauncher e com o filtro anisotrópico configurável por proporção
  (`LARP_ANISO` / `anisotropic_filtering`: `off`, `2x`, `4x`, `8x`, `16x`;
  `LARP_ANISO_16` continua aceito como alias de 0/1) (marcador e versão em
  `BRLauncher-runtime.version`). Na 0.9.2 o limitador de FPS divide a espera entre
  flip e `Present` (`LARP_PRESENT_GATE`, ligado por padrão), os presets de DLSS SR
  e Ray Reconstruction são separados e há melhorias de VRAM/DualSense mantendo o
  cache de shaders da 0.9.1.
- **Atualização do runtime**: quando habilitada para uma instalação sem marca,
  consulta as releases oficiais (`git.vodka.build/skuza/vodka`, reserva
  `git.gtahub.st/skuza/vodka`, GitHub por último), baixa `vodka-win64.zip` + `SHA256SUMS.txt`,
  confere o SHA-256, extrai em staging, renomeia o executável para
  `BRLauncherGame.exe` e aplica somente com o jogo fechado, com backup em
  `Backups/Runtime-<antiga>-para-<nova>-<datahora>/`. Mods, DLLs de mods,
  `settings.ini`, `Dados/`, `Perfis/`, `Backups/` e `Atualizacoes/` são
  preservados.
- **Tweaks automáticos antes do jogo abrir** (`RuntimeTweaksService`):
  - `settings.ini do jogo`: `[picture] first_person=off` e template
    `00000000/settings.ini` idem; `LARP_FIRST_PERSON=off` no ambiente.
  - Kerosene (`mods/Kerosene/settings.ini`): `menu_key=F4`,
    `first_person_key=F12`, `first_person_vehicles=1` (evita conflito com o
    toggle F7 do runtime e mantém a 1ª pessoa nativa do jogo).
  - Menyoo DX12 (`menyooStuff/menyooConfig.ini` e cópias em `mods/`):
    `detached_cam_hotkey` deixa de ser `F9` e vira `NONE`, liberando **F9**
    exclusivamente para a overlay do BRLauncher.
  - Todos os ajustes guardam backup em `Backups/` antes de alterar e ignoram
    arquivos ausentes (mod não instalado).

## 3. Componentes de runtime (verificados por SHA-256)

O catálogo fica em `Services/RuntimesService.cs` e é espelhado em
`Resources/get-runtimes.ps1` (embutido no executável e extraído para
`Dados/get-runtimes.ps1`). A página **Runtimes** verifica cada arquivo por
SHA-256 e baixa/repara os selecionados diretamente dos servidores oficiais.

| Componente | Versão | Origem oficial | Obrigatório | Observação |
| --- | --- | --- | --- | --- |
| D3D12 | Microsoft Direct3D 12 Agility SDK **1.620.2** | NuGet `microsoft.direct3d.d3d12` | Sim | `D3D12Core.dll` + licenças |
| DLSS | NVIDIA DLSS **310.9.16** | GitHub `NVIDIA/DLSS` | Sim | `nvngx_dlss.dll` |
| DLSSRR | NVIDIA DLSS Ray Reconstruction **310.9.16** | GitHub `NVIDIA/DLSS` | Opcional | `nvngx_dlssd.dll` |
| DLSSLATEWARP | NVIDIA Reflex 2 Frame Warp **310.7** | GitHub `skuza-oss/vodka-runtimes` | Opcional | `nvngx_latewarp.dll` |
| DLSSINT8 | DLSS INT8 Accelerator **0.4.3-bugfix2** | GitHub `sdli1995/dlssg_for_sm86` | Opcional | `dlssg_sm86.dll` e kernels |
| Streamline | NVIDIA Streamline **2.14.16** | GitHub `NVIDIA-RTX/Streamline` | Sim | `sl.*.dll`, `nvngx_dlssg.dll` |
| MFG | Universal MFG-Unlocker **1.7.3** | GitHub `dashdogy/MFG-Unlocker` | Sim | `MFGUnlocker.dll` |
| FSR | AMD FidelityFX SDK **2.4.0** | GitHub `GPUOpen-LibrariesAndSDKs/FidelityFX-SDK` | Sim | loader/upscaler/frame generation |
| XeSS | Intel XeSS SDK **3.0.2** | GitHub `intel/xess` | Sim | `libxess.dll`, `libxess_fg.dll`, `libxell.dll` |
| SDL3 | SDL3 **3.4.20** | GitHub `libsdl-org/SDL` | Sim | `SDL3.dll` (controle/entrada) |
| Modelo NR | `nvngx_dlssnr.dll` | runtime instalado | Verificado no PC Setup | Habilita DLSS 5 Neural Rendering quando presente |

Além dos arquivos acima, o `get-runtimes.ps1` mantém hashes SHA-256 de cada
DLL, licença e arquivo de terceiros. O script valida assinatura Authenticode
quando aplicável (`Microsoft Corporation`, `NVIDIA Corporation`,
`Advanced Micro Devices`, `Intel Corporation`) e baixa por HTTPS.

### Onde ficam os runtimes

- **`Runtime/BRLauncher/`**: runtime e DLLs de renderização/frame generation
  usados pelo jogo (`D3D12`, `dlss`, `dlss-int8`, `streamline`, `mfg`, `fsr`,
  `xess`, `SDL3`, `shader-replace`).
- **`mods/`**: mods e DLLs de terceiros instalados pelo usuário (Kerosene,
  Menyoo DX12, Wheel Bridge, ViceHook, GTA 6 Custom Radio, etc.) — não são
  baixados nem redistribuídos pelo BRLauncher.
- **`Dados/`**: configuração do launcher, logs, scripts extraídos e backups.
- **`Mods/`** (ao lado do exe): biblioteca própria do launcher para fontes,
  prontos, compilados e pacotes `.zip` dos mods.

## 4. Mods e ferramentas de terceiros

| Nome | Uso | Origem/licença | Como o BRLauncher lida |
| --- | --- | --- | --- |
| Kerosene | Menu/mod de câmera e utilitários | Projeto de terceiros instalado pelo usuário | Ajusta `menu_key=F4`, `first_person_key=F12`, `first_person_vehicles=1` com backup |
| Menyoo DX12 | Trainer/menu | Projeto de terceiros instalado pelo usuário | Desliga `detached_cam_hotkey=F9` → `NONE` para F9 ficar com a overlay |
| Wheel Bridge | Suporte a volante HORI Force | Projeto original de terceiros (créditos na pasta do mod) | Somente leitura de telemetria; nunca altera `WheelBridge.ini` |
| ViceHook / plugins | Base para mods/hooks | Projeto de terceiros | Não é redistribuído; preservado em atualizações |
| GTA 6 Custom Radio Station | Rádio customizada | Projeto open-source de terceiros | Pode aparecer em `Mods/Fontes` quando presente no runtime |
| MSVC / Visual Studio Build Tools | Compilar mods com `build.bat` | Microsoft | Detectado via `vswhere`; usado apenas ao compilar na biblioteca |
| .NET 10 SDK | Compilar e publicar o launcher | Microsoft | Requisito somente para desenvolvimento (Release é self-contained) |
| Orbitron | Fonte da interface | SIL OFL 1.1 (`Fonts/OFL-Orbitron.txt`) | Embarcada no executável |

Nenhum desses mods é baixado automaticamente pelo launcher; eles só são
usados/gerenciados se já estiverem instalados na pasta do runtime ou forem
instalados manualmente pelo usuário (inclusive pela ferramenta de instalação de
mods do GitHub/arquivo local, com validação e backup).

## 5. Política de atualização e integridade

- **Launcher**: release oficial do GitHub `BRLauncher/BRLauncher` por padrão
  (`releases/latest`; asset `BRLauncher.exe` avulso ou `BRLauncher*.zip`), ou
  manifesto JSON local/URL/`BRLAUNCHER_UPDATE_FEED` como alternativa/reserva;
  valida versão, tamanho e SHA-256 antes de trocar o `.exe`; backup em
  `Backups/Atualizacao-...`; reinicia o launcher.
- **Runtime sem marca**: releases oficiais do upstream com `SHA256SUMS.txt` e
  `digest` da release; aplica apenas com o jogo fechado e preserva dados.
- **Runtime com marca BRLauncher**: atualização automática do upstream
  desativada para manter o overlay/marca; componentes podem ser reparados pela
  página **Runtimes**.
- **Runtimes oficiais**: verificação SHA-256 arquivo a arquivo em
  `RuntimesService` e `get-runtimes.ps1`; log em `Dados/` e tarefas ao vivo.
- **Mods do GitHub/arquivo local**: somente HTTPS em `github.com`; limites de
  250 MB por download e 600 MB descompactado; extensões executáveis bloqueadas
  (`.exe`, `.bat`, `.cmd`, `.ps1`, `.msi`, `.scr`, `.com`, `.reg`, etc.);
  SHA-256 conferido quando publicado; instalação com backup em
  `Backups/ModsInstall_<datahora>/` e manifesto em
  `Dados/mods-install-manifest.json`.

## 6. Licenças

- **Código do BRLauncher**: MIT (`LICENSE`).
- **Runtime derivado de `skuza-oss/vodka`**: GPL-3.0-or-later
  (`Resources/Runtime-LICENSE.txt`).
- **`get-runtimes.ps1`**: GPL-3.0-or-later (cabeçalho/arquivo de licença do
  upstream extraído para `Dados/`).
- **Orbitron**: SIL Open Font License 1.1.
- **D3D12**: Microsoft; **DLSS/Streamline/Reflex**: NVIDIA; **FSR**: AMD;
  **XeSS**: Intel; **SDL3**: zlib/SDL license; **MFG-Unlocker** e
  **dlssg_for_sm86**: licenças dos respectivos autores, arquivos preservados
  junto aos downloads.
- **GTA VI / GTA**: marcas da Rockstar Games/Take-Two. Este projeto não é
  afiliado nem endossado e não distribui arquivos do jogo.
