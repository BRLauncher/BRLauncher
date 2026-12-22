# BRLauncher

Launcher **pt-BR** para Windows (WPF, .NET 10) com runtime próprio do BRLauncher
para o GTA VI. O runtime é baseado no projeto upstream
[skuza-oss/vodka](https://github.com/skuza-oss/vodka) (GPL-3.0-or-later) e roda como
`Runtime\BRLauncher\BRLauncherGame.exe`. Reúne detecção de hardware e perfis
gráficos, ajustes de mods/DLLs, preparação offline de shaders, volante HORI Force
(Wheel Bridge), atualização automática do launcher e do runtime — e junta a
build do jogo com a pasta do executável (`early_xmas`) antes de abrir o jogo.

> Este repositório contém **apenas o código e os recursos do launcher**. Build do
> jogo, `early_xmas`, runtime, mods, dados de usuário, backups e executáveis
> gerados **não** são versionados (veja [O que fica fora do Git](#o-que-fica-fora-do-git)).

## Recursos

- **Início**: botão JOGAR com seleção (Jogar agora ou Carregar shaders e jogar nos
  modos Rápido, Balanceado e Completo), além dos botões Atualizar e Carregar shaders.
- **Runtime próprio**: pasta `Runtime\BRLauncher` com `BRLauncherGame.exe` como único
  executável (GPL-3.0-or-later, baseado no runtime upstream `skuza-oss/vodka`); o
  jogo aparece como BRLauncher. Licença em `Dados\Runtime-LICENSE.txt`.
- **Junção build + executável**: o runtime exige `game_scarlett_master.exe`,
  os `.pad` e os `.rpf` na mesma pasta; o BRLauncher resolve a build, encontra o
  `early_xmas` e sobrepõe os arquivos com backup e conferência SHA-256.
- **Perfis rápidos e ESCANEAR PC**: Máximo, Qualidade, Equilibrado, Desempenho,
  PC Fraco e Hardcore (1280×720), com detecção de GPU/VRAM, driver, RAM, resolução,
  pagefile, HAGS e modelo DLSS 5.
- **PC Setup e shaders offline**: verificações do PC e preparação de shaders pelo
  runtime, com log ao vivo.
- **Mods, DLLs, runtimes e opções avançadas**: manifesto com SHA-256, ativar/desativar
  mods, loadouts, verificação de DLLs e ajustes de lançamento (`LARP_*`).
- **Biblioteca de mods (`Mods\`)**: pasta própria do launcher com fontes, mods prontos,
  binários compilados e pacotes `.zip`; compila os mods com código-fonte (`build.bat`/MSVC)
  sem instalar nada em `Runtime\BRLauncher`.
- **Volante HORI Force**: página Volante com rotação, telemetria e barras de
  acelerador/freio (somente leitura). O BRLauncher não altera `WheelBridge.ini`.
- **Overlay F9/F10 do BRLauncher**: o overlay em jogo (F9 desempenho, F10 ajustes e
  avisos) usa o logotipo neon do BRLauncher, o nome **BR LAUNCHER** e a paleta do
  launcher (`Theme\Styles.xaml` — fundo `#05030F`, superfícies `#0B0720`/`#120C2D`,
  destaque `#FF2E9A`, texto `#F5F3FF`). O `BRLauncherGame.exe` é compilado com o
  overlay modificado (`BRLauncher-runtime.brand`) e o launcher envia a paleta em
  `LARP_OVERLAY_THEME`. Renderização com anti-aliasing por cobertura: logotipo
  filtrado por área com borda circular suave, polígonos com 16 amostras verticais e
  texto com máscaras de cobertura; a interface WPF usa `TextFormattingMode=Ideal` e
  `BitmapScalingMode=HighQuality`.
- **Câmera**: desliga o override de 1ª pessoa do runtime (`first_person = off` e
  `LARP_FIRST_PERSON=off`) e deixa o controle com o Kerosene (menu em **F4**,
  1ª pessoa em **F12**, inclusive em veículos).
- **Atualização automática**: verifica o BRLauncher (manifesto JSON/API de releases),
  baixa com SHA-256/tamanho, faz backup, troca o `.exe` e reinicia; atualiza o
  runtime do BRLauncher a partir da release oficial do upstream (`skuza-oss/vodka`),
  preservando mods, DLLs e `settings.ini` (o runtime próprio com overlay/marca do
  BRLauncher, marcado por `BRLauncher-runtime.brand`, não é substituído pelo upstream).
- **Migração automática**: na primeira execução após a atualização, a instalação
  antiga (`Runtime\VODKA`, `%APPDATA%\app.skuza.vodka`, `%LOCALAPPDATA%\VODKA`,
  `Dados\VODKA-LICENSE.txt`) é renomeada para o layout do BRLauncher, sem apagar
  dados do usuário.
- **Extras**: tarefas com progresso em tempo real, logs e ícone neon próprio.

## Requisitos

- Windows 10/11 x64
- [.NET 10 SDK](https://dotnet.microsoft.com/) para compilar (o publish atual é
  framework-dependent: o PC precisa do .NET 10 Desktop Runtime)
- Runtime do BRLauncher em `Runtime\BRLauncher` (com `BRLauncherGame.exe`; uma
  instalação antiga em `Runtime\VODKA` é migrada sozinha)
- Uma cópia legal do jogo/build do usuário e a pasta do executável (`early_xmas`)

## Compilar e publicar

```powershell
cd Gta6Launcher
dotnet build Gta6Launcher.csproj -c Release --nologo -v q
dotnet publish Gta6Launcher.csproj -c Release -r win-x64 --self-contained false -o "C:\caminho\BRLauncher" --nologo -v q
```

Feche o `BRLauncher.exe` em execução antes de publicar por cima. O publish gera um
único `BRLauncher.exe` (single-file) e copia `LEIA-ME.txt` e `Atualizacoes\`.

### Linha de comando

| Comando | Efeito |
| --- | --- |
| `BRLauncher.exe --selftest` | Autoteste das telas e dos ajustes; grava `Dados\selftest.log` e capturas |
| `BRLauncher.exe --profile "PC Fraco"` | Aplica um perfil no `settings.ini` do runtime e sai |
| `BRLauncher.exe --assemble "<build>" "<early_xmas>"` | Só junta as pastas (log em `Dados\juncao-cli.log`) |
| `BRLauncher.exe --launch` | Junta, salva o config e inicia o jogo sem abrir a janela |
| `BRLauncher.exe --compilemods` | Importa fontes/prontos, compila os mods com `build.bat` e gera os `.zip` em `Mods\Pacotes\` (log em `Dados\mods-library.log`) |

## Como o jogo é montado (build + `early_xmas`)

O runtime não faz uma fusão mágica de pastas: ele valida e executa
`<pasta do jogo>\game_scarlett_master.exe`, e o jogo precisa achar os `.rpf`
(`appdata0.rpf` etc.) na mesma pasta. A build baixada (ex.:
`hJ0loApXBB5IUcZWBQhK\gta vli xbox\GTA6.Xbox.v1.0.2.1-CYBERLEEK`) tem os dados;
o `early_xmas` tem o executável e os `.pad` (`11264`, `127265`).

`Services\GameAssemblyService.cs` faz o seguinte antes de abrir o jogo (e também
no PC Setup, na preparação de shaders e no botão **Configurações → Juntar pastas
agora**):

1. **Resolve a build** (`ResolveBuildDir`): aceita a pasta da build ou a pasta raiz
   baixada (`hJ0lo…`) e desce até 3 níveis priorizando a pasta com
   `game_scarlett_master.exe` + `.rpf`, ignorando `cache`, `data`, `pack`, `bin`,
   `mods` etc.
2. **Localiza o executável** (`FindExecPack`): usa `ExecPackDir` se configurado;
   senão procura `early_xmas` ao lado/acima da build, em pastas vizinhas, em
   `Downloads\early_xmas` ou ao lado do launcher. Rejeita pastas com `.rpf` (outra
   build) ou que contenham a build.
3. **Junta** (`Assemble`): para cada arquivo do pacote, se o destino não existe ou
   tem conteúdo diferente (tamanho + SHA-256), guarda a versão antiga em
   `Backups\Jogo_<datahora>\`, copia por arquivo temporário `.brlauncher.tmp` e
   confere o SHA-256 no destino. Arquivos idênticos não são escritos. Nada é
   apagado; `BRLauncherGame.exe` e `WheelBridge.ini` nunca são tocados.
4. **Valida e registra**: confere executável, `.pad` e `.rpf`, grava
   `Dados\juncao.log` e normaliza `GameDir`/`ExecPackDir` no `config.json`.

No estado atual, o executável e os `.pad` do `early_xmas` já são byte-idênticos aos
da build — a junção apenas confere (`3 idênticos, 0 copiados`). Se o `early_xmas`
mudar, só o que diferir é substituído, com backup.

## Atualização automática

Configurável em **Configurações → Atualizações automáticas**:

- **BRLauncher**: fonte por `BRLAUNCHER_UPDATE_FEED` (variável de ambiente) >
  campo *URL do manifesto* > `Atualizacoes\manifest.json` ao lado do `.exe`. Aceita
  manifesto JSON simples (`version`, `url`, `sha256`, `size`, `notes`, `published`) ou
  API de releases GitHub/Gitea (asset `BRLauncher*.zip`). O zip precisa ter
  `BRLauncher.exe` na raiz; depois de conferir, o aplicador faz backup em
  `Backups\Atualizacao-…`, troca o `.exe` e reabre o launcher. Modelo em
  `Atualizacoes\manifest.exemplo.json`.
- **Runtime do BRLauncher**: consulta as releases oficiais do upstream
  `skuza-oss/vodka`, baixa o asset win64 (`vodka-win64.zip`), confere o SHA-256,
  extrai e adapta o pacote (executável renomeado para `BRLauncherGame.exe`;
  launcher e documentação antigos descartados) e aplica sobre `Runtime\BRLauncher`
  com backup em `Backups\Runtime-…`, preservando `mods\`, DLLs, `settings.ini`,
  `Dados\`, `Perfis\`, `Backups\`, e `Atualizacoes\`. Só aplica com o jogo fechado.
  Se a pasta do runtime tiver o marcador `BRLauncher-runtime.brand` (runtime
  compilado com o overlay/logotipo/cores do BRLauncher), a troca pelo pacote do
  upstream é desativada para não perder a marca; o status informa isso.

Verificação ao abrir e a cada 6 h; logs em `Dados\Updates\update.log`.

## Biblioteca de mods (`Mods\`)

A página **Mods** tem o cartão *Biblioteca de mods do BRLauncher*, com os botões
**Compilar mods e gerar zips**, **Importar mods do runtime** e **Abrir pasta Mods**.
A pasta fica ao lado do `BRLauncher.exe` e é gerada em tempo de execução (não entra
no Git):

```text
Mods/
  Fontes/       código-fonte copiado de Runtime\BRLauncher\mods (ex.: Kerosene-main)
  Prontos/      mods prontos (.asi/.dll, pastas de dados e documentação)
  Compilados/   <Mod>\<Mod>.asi + <Mod>\<Mod>\ (dados) + build-info.json + build.log
  Pacotes/      .zip do mod compilado e dos mods prontos + SHA256SUMS.txt
  mods-library.json   manifesto (nome, versão, tamanho, arquivos, SHA-256, data)
  LEIA.txt            guia da pasta
```

`Services\ModsLibraryService.cs` faz o fluxo:

1. **Importa** fontes e mods prontos de `Runtime\BRLauncher\mods` **somente para leitura**
   (o runtime não é alterado). Logs, `.off`/`.disabled` e pastas `*UpdateStaging_*`
   são ignorados; `WheelBridge.ini` nunca é sobrescrito na biblioteca.
2. **Compila** cada fonte com `build.bat` (MSVC/Visual Studio Build Tools, via
   `vswhere`) numa área temporária; o artefato (`build\*.asi`/`*.dll`) e a pasta
   `data\` vão para `Compilados\<Mod>\`, com `build-info.json` e SHA-256.
3. **Empacota**: o mod compilado vira `Pacotes\<Mod>-<versão>.zip` (asi + dados +
   `LEIA.txt` + licenças) e os mods prontos viram `Pacotes\<nome>.zip`. Arquivos
   substituídos são guardados antes em `Backups\Mods_<datahora>\`.
4. **Registra**: grava `mods-library.json`, `Pacotes\SHA256SUMS.txt` e
   `Dados\mods-library.log`.

Nada é instalado no runtime automaticamente: para usar o mod compilado, copie o
conteúdo do `.zip` para `Runtime\BRLauncher\mods` com o jogo fechado (instruções no
`LEIA.txt` do pacote). O autoteste confere a pasta, os hashes, os zips e o manifesto
(`biblioteca-mods: OK`).

## Estrutura do projeto

```text
Gta6Launcher/
  App.xaml(.cs)           ponto de entrada e comandos (--profile, --assemble, --launch)
  MainWindow.xaml(.cs)    interface, telas, fluxos e autoteste
  Models\LauncherConfig.cs  configuração persistida (config.json em Dados\)
  Services\
    GameAssemblyService.cs  junção build + early_xmas
    GameRunner.cs           monta o ambiente LARP_* e inicia o BRLauncherGame.exe
    LegacyMigrationService.cs  migra a instalação antiga para o layout do BRLauncher
    ModsLibraryService.cs   pasta Mods\, importação, compilação e pacotes .zip
    RuntimeTweaksService.cs câmera 1ª pessoa/Kerosene (F4/F12), com backup
    UpdateService.cs        auto-atualização do launcher e do runtime
    PcSetupService.cs       verificações do PC Setup e preparação de shaders
    SettingsService.cs      perfis e settings.ini do runtime
    (demais serviços: mods, runtimes, DLLs, volante, logs etc.)
  Theme\Styles.xaml       estilos e cores neon
  Assets\                 imagens de fundo/banners e arte do ícone
  Fonts\                  Orbitron (SIL OFL 1.1) + OFL-Orbitron.txt
  Resources\              Runtime-LICENSE.txt, get-runtimes.ps1
  Atualizacoes\           manifest.exemplo.json e LEIA.txt
  LEIA-ME.txt             manual completo do usuário
  app.ico, app.manifest, AssemblyInfo.cs, Gta6Launcher.csproj
```

## O que fica fora do Git

O `.gitignore` exclui:

- `bin/`, `obj/`, `.vs/` e arquivos de usuário/IDE;
- `Dados/`, `Backups/`, `Perfis/`, `Runtime/`, `Volante/` — config local, perfis,
  backups, runtime/mods e volante;
- `Atualizacoes\manifest.json` (feed de produção) e zips de atualização;
- logs, temporários e `*.brlauncher.tmp`.

Também não pertencem ao repositório: a build do jogo, `early_xmas`, o jogo em si e
quaisquer executáveis publicados.

## Terceiros, licenças e marcas

- **Runtime do BRLauncher**: derivado do runtime upstream `skuza-oss/vodka`
  (GPL-3.0-or-later). O BRLauncher usa o runtime instalado localmente e inclui o
  aviso da licença em `Resources\Runtime-LICENSE.txt` (extraído para
  `Dados\Runtime-LICENSE.txt`).
- **Fonte Orbitron**: SIL Open Font License 1.1 (`Fonts\OFL-Orbitron.txt`).
- **Wheel Bridge** e demais mods/DLLs: obras de terceiros, instaladas no ambiente
  local do usuário; não são redistribuídas neste repositório. O BRLauncher não
  modifica `WheelBridge.ini` nem o executável do runtime.
- **GTA VI / GTA** são marcas da Rockstar Games/Take-Two. Este projeto não é
  afiliado nem endossado por eles e não distribui arquivos do jogo.

### Licen?a do BRLauncher

O c?digo do BRLauncher ? licenciado sob a **MIT License** (veja `LICENSE`).

Isso permite usar, modificar e redistribuir (inclusive comercialmente), desde que
o aviso de copyright e o texto da licen?a sejam mantidos. O software ? fornecido
"no estado em que se encontra" (AS IS), sem garantias.

> Observa??o: componentes de terceiros mant?m suas pr?prias licen?as (por exemplo,
> o runtime derivado de `skuza-oss/vodka` ? GPL-3.0-or-later; a fonte Orbitron ?
> SIL OFL 1.1). Ao redistribuir um runtime derivado, cumpra tamb?m a licen?a dele.

## Publicar no GitHub

```powershell
cd Gta6Launcher
git remote add origin https://github.com/<seu-usuario>/<seu-repo>.git
git push -u origin main
```

Antes do push, ajuste a identidade dos commits (veja abaixo) e crie o repositório
vazio no GitHub (sem README/.gitignore para não conflitar). O push exige
credenciais do GitHub configuradas na máquina (Git Credential Manager, token ou
chave SSH).

```powershell
# identidade do autor (o commit inicial foi feito com identidade neutra local)
git config user.name "Seu Nome"
git config user.email "voce@exemplo.com"
git commit --amend --reset-author --no-edit
```
