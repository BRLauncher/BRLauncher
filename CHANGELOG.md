# Histórico de versões do BRLauncher

Formato baseado em [Keep a Changelog](https://keepachangelog.com/pt-BR/1.1.0/);
o projeto segue versionamento semântico (`MAJOR.MINOR.PATCH`).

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
