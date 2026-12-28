# Qualidade e estabilidade do BRLauncher

Este documento registra os mecanismos que mantêm o launcher confiável, seguro
para os dados do usuário e reproduzível para quem compila ou publica.

## 1. Princípios

1. **Nada é alterado sem backup**: `settings.ini`, `menyooConfig.ini`, arquivos
   da junção, runtime, `.exe` do launcher e mods substituídos ganham cópia em
   `Backups/`.
2. **Integridade antes de aplicar**: downloads e arquivos críticos são
   conferidos por tamanho e SHA-256; pacotes de mods são validados por extensão,
   quantidade de entradas e conteúdo.
3. **Portabilidade**: nenhum caminho pessoal fixo no código ou nos arquivos
   distribuídos; caminhos em `Dados/config.json` são gravados como relativos ou
   com `%APPDATA%`, `%LOCALAPPDATA%`, `%USERPROFILE%`.
4. **Operações destrutivas só com o jogo fechado**: atualização de runtime,
   instalação de mods e junção de pastas verificam se o jogo está rodando.
5. **Preservação de dados do usuário**: atualizações preservam `mods/`, DLLs de
   mods, `settings.ini`, `Dados/`, `Perfis/`, `Backups/` e `Atualizacoes/`.
6. **Sem telemetria e sem credenciais**: o executável não contém tokens/senhas
   e só acessa a rede para atualizações, runtimes oficiais e mods solicitados.

## 2. Qualidade de build

- Projeto WPF `.NET 10` (`net10.0-windows`), nullable e implicit usings
  habilitados, Release sem símbolos (`DebugType=none`).
- Publicação single-file self-contained comprimida (~75 MB), sem exigir .NET
  instalado no PC do usuário.
- Build Release verificado com **0 avisos / 0 erros**.
- Validação feita localmente (build + `--selftest`); o repositório não depende
  de GitHub Actions para compilar ou distribuir.

```powershell
dotnet build Gta6Launcher.csproj -c Release --no-restore
dotnet publish Gta6Launcher.csproj -c Release -r win-x64 --self-contained true `
  /p:PublishSingleFile=true /p:EnableCompressionInSingleFile=true `
  /p:IncludeNativeLibrariesForSelfExtract=true -o publish --no-restore
```

## 3. Autoteste (`--selftest`)

`BRLauncher.exe --selftest` percorre todas as páginas e grava
`Dados/selftest.log` + capturas `Dados/selftest_*.png`:

### Páginas percorridas (11)

Início, Gráficos, PC Setup, Runtimes, Mods, Avançado, Logs, Configurações,
Volante, Temas, Tarefas — cada uma registra título e conteúdo dos controles
principais.

### Validações automáticas

| Verificação | O que confere |
| --- | --- |
| `nome-processo` | `BRLauncherGame.exe` existe e tem o mesmo hash do runtime original; janela = `BRLauncher` |
| `atualizacoes` | Feed padrão do GitHub (`BRLauncher/BRLauncher`), normalização de URLs de repo/release, release com `BRLauncher.exe` avulso e com `.zip` + `SHA256SUMS.txt`, `ParseFirstSha`, SHA-256 e validação de zip offline |
| `inicio` | Layout do botão Jogar (186×60), Atualizar/Carregar shaders (138×28), Parar (332) e abertura/fechamento dos menus |
| `camera` | `first_person=off` no `settings.ini`, Kerosene `menu_key=F4`/`first_person_key=F12`/veículos, Menyoo `detached_cam_hotkey=NONE` e ReShade `[INPUT] KeyOverlay=36,0,0,0` (HOME) em todos os `ReShade.ini` encontrados |
| `telemetria` | Gráficos preenchidos com prévia `--selftest` (`PerfFpsChart`, `HomeFpsSpark`), indicadores atual/média/mínimo/máximo/frame time e índices dos 6 perfis (`ProfileMetrics`: Máximo com maior qualidade, Desempenho = 1,00×, Hardcore mais rápido) |
| `overlay` | Runtime com marca própria, binário contendo `BR LAUNCHER`, especificação de tema com `accent` do tema atual |
| `links` | Botões do site (`br-launcher-boost.base44.app`) e do LivePix (`livepix.gg/brlauncher`) visíveis abaixo do menu e acima do cartão de sistema |
| `juncao` | Build + `early_xmas` montados (exe, `.pad`, `.rpf`), idênticos vs. copiados |
| `biblioteca-mods` | Pasta `Mods/`, fontes, prontos, compilados, pacotes, `SHA256SUMS.txt`/manifesto e zips válidos |
| `lab-portwatch` | Padrão do PortWatch Lab: checklist (aceita DLSS/FSR Qualidade, XeSS Ultra Qualidade e upscaler do jogo em 2/3; recusa FG 2x, MFG-Unlocker, 1440p, RT off, DLSS Desempenho e runtime 0.9.1), `07-PortWatch-Lab.ini`, relatório e reescrita de um `settings.ini` temporário no estado do Hardcore; confere também `LARP_RR_PRESET`, presets DLSS J/K/L/M (A–E → padrão), combos e UI do cartão (sem alterar o `settings.ini` real) |

Resultado esperado: log termina com todas as linhas `OK` e processo retorna
código `0`.

## 4. Backups e integridade

| Operação | Proteção |
| --- | --- |
| Aplicar perfil de gráficos | Backup do `settings.ini` em `Backups/` |
| Tweaks de câmera/Kerosene/Menyoo | Backup antes de reescrever o `.ini` |
| Tweaks de ReShade (HOME) | Backup do `ReShade.ini` em `Backups/ReShade-<pasta>-<datahora>.ini` antes de gravar `[INPUT] KeyOverlay` |
| Junção build + `early_xmas` | Backup dos arquivos substituídos em `Backups/Jogo_<datahora>/`, escrita por `.brlauncher.tmp` e conferência SHA-256 no destino |
| Atualizar launcher | Backup do `.exe` em `Backups/Atualizacao-<antiga>-para-<nova>-<datahora>/` |
| Atualizar runtime | Backup em `Backups/Runtime-...`, validação SHA-256 do zip/arquivos, aplicação só com o jogo fechado |
| Instalar mod (GitHub ou local) | Backup em `Backups/ModsInstall_<datahora>/`, manifesto em `Dados/mods-install-manifest.json` e log |
| Compilar/empacotar mods | Backup de arquivos substituídos em `Backups/Mods_<datahora>/` |

### Segurança de downloads

- **Runtimes oficiais**: HTTPS para NuGet, GitHub NVIDIA/AMD/Intel/libsdl;
  conferência SHA-256 por arquivo e assinatura Authenticode quando disponível.
- **Launcher/runtime**: HTTPS; release do GitHub oficial
  (`BRLauncher/BRLauncher`) ou manifesto com SHA-256 e tamanho; extração em
  staging; nunca sobrescreve `Dados/`, `Perfis/`, `Backups/`, `Runtime/`
  (mods/settings), `Atualizacoes/` e `Volante/`.
- **Mods do GitHub**: somente `github.com`; limite de 250 MB por download e
  600 MB descompactado; máximo de 4000 entradas; bloqueio de extensões
  executáveis (`.exe`, `.bat`, `.cmd`, `.ps1`, `.msi`, `.scr`, `.com`, `.reg`,
  etc.); validação de caminhos contra traversal; SHA-256 obrigatório quando a
  release publica `digest`/`SHA256SUMS` e registro do hash calculado quando não
  publica.
- **Runtime próprio**: marcador `BRLauncher-runtime.brand` impede substituição
  automática pelo upstream e mantém overlay/marca do BRLauncher.

## 5. Caminhos portáteis e privacidade

- `Services/AppPaths.cs` converte caminhos para forma portátil ao salvar
  (`ToPortablePath`) e expande ao carregar (`ExpandPortablePath`).
- Pastas internas (`Runtime/`, `Dados/`, `Perfis/`, `Backups/`, `Mods/`) viram
  caminhos relativos; pastas de usuário usam variáveis de ambiente.
- Todos os campos de pasta/arquivo têm seletor nativo (`OpenFolderDialog` ou
  `OpenFileDialog`): jogo/build, `early_xmas`, runtime, dados, cache, mods,
  feed de atualização e arquivo de mod local.
- Logs gerados pelo selftest/execução não são versionados e não há nomes de
  usuário fixos no código, no README ou nos dados distribuídos.

## 6. Estabilidade em jogo

- **Câmera**: desliga o override de 1ª pessoa do runtime (`first_person=off`,
  `LARP_FIRST_PERSON=off`) e deixa o Kerosene controlar com F12 (inclusive em
  veículos), evitando o conflito documentado entre os dois.
- **Hotkeys**: Kerosene em F4/F12; Menyoo sem F9 (`NONE`); F9/F10 reservados
  para a overlay.
- **Sessão**: prioridade `AboveNormal` sem `High`/afinidade fixa; limpeza de
  todas as variáveis `LARP_*` gerenciadas antes de cada lançamento.
- **Memória**: `MemoryOptimizer` só libera working set ocioso do próprio
  launcher; o jogo não é forçado a paginar.
- **Shader stutter**: preparação offline de shaders (Rápido/Balanceado/Completo)
  e fallback `translate` quando necessário.
- **Correções assistidas no PC Setup**: pagefile gerenciado, HAGS, GPU de alto
  desempenho, perfil de shader heap NVIDIA e correção do preset por VRAM usam
  UAC apenas quando o usuário escolhe aplicar a correção.

## 7. Checklist de publicação de release

1. Atualizar `<Version>` em `Gta6Launcher.csproj` e `CHANGELOG.md`.
2. Rodar `dotnet build -c Release` (0 avisos/erros).
3. Publicar single-file self-contained e copiar `BRLauncher.exe` + `LEIA-ME.txt`.
4. Rodar `BRLauncher.exe --selftest` e confirmar todas as linhas `OK` e exit 0.
5. Conferir ausência de caminhos pessoais em textos/logs publicados.
6. Gerar SHA-256 do `BRLauncher.exe` (`Get-FileHash ... -Algorithm SHA256`).
7. Publicar GitHub Release no repositório `BRLauncher/BRLauncher` com tag
   `vX.Y.Z`, anexar `BRLauncher.exe` e descrever novidades, hash e observações
   legais. O launcher lê essa release sozinho (`releases/latest`); o SHA-256
   pode vir do `digest` da release ou de um asset `SHA256SUMS.txt`/`*.sha256`.
8. Opcional: anexar também `BRLauncher-X.Y.Z-win-x64.zip` (com `BRLauncher.exe`
   na raiz) e/ou manter um `manifest.json` local em `Atualizacoes/` como reserva
   para quando o GitHub estiver indisponível.

## 8. Diagnóstico de problemas comuns

| Sintoma | Causa provável | Ação |
| --- | --- | --- |
| Runtime não encontrado | Pasta `Runtime/BRLauncher` ausente ou caminho errado | Configurações → Procurar pasta do runtime; ou Runtimes → Verificar tudo |
| Jogo não abre / build ausente | `GameDir` ou `early_xmas` não localizados | Configurações → selecionar pasta do jogo e pasta do executável; usar Juntar pastas |
| Erro 0x887A0005 / 0xC0000409 / 1455 | Shader heap, pagefile ou GPU errada | PC Setup → aplicar correções sugeridas (pagefile/HAGS/perfil NVIDIA/GPU) |
| FPS baixo ou stutter | Perfil agressivo, overlays externos, shaders frios | ESCANEAR PC, rodar PC Setup, fechar overlays, preparar shaders |
| F9 abre câmera do Menyoo | Config antiga do Menyoo com F9 | Abrir o launcher (ele ajusta todos os `menyooConfig.ini` para `NONE` e faz backup) |
| ReShade não abre com HOME | `ReShade.ini` com chave antiga ou sem `[INPUT]` | Abrir o launcher (grava `[INPUT] KeyOverlay=36,0,0,0` com backup em `Backups/ReShade-*`) |
| Atualização do launcher não aparece | Release sem `BRLauncher.exe`/zip, SHA-256 ausente ou GitHub fora do ar | Publicar release no `BRLauncher/BRLauncher` com asset e `digest`/`SHA256SUMS.txt`; log em `Dados/Updates/update.log` |
| Atualização do runtime não instala | Jogo aberto ou runtime com marca própria | Fechar o jogo; runtime com marca é protegido por design |
| Logs úteis | — | Página Logs (`launcher.log`), `Dados/selftest.log`, `Dados/Updates/update.log`, `Dados/mod-library.log` |
