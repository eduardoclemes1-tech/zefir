# Changelog — Zefir ⚡

Todas as mudanças notáveis do projeto são documentadas neste arquivo.

## [3.3.2] — 2026-12-16
- **✨ Visual ainda mais limpo na aba `Turbo` (`MainWindow.xaml`):**
  - Movido o card retrátil **Troca Automática de Áudio (Opcional)** da aba principal `Turbo` exclusivamente para a tela de **Ajustes (`SettingsView`)**, mantendo a tela principal focada em desempenho e vídeo (`Auto-Stretch` e `Auto-Vibrance`) e preservando toda a funcionalidade e o anti-conflito automático com o Mixers.

## [3.3.1] — 2026-12-16
- **🎧 Troca Automática de Áudio Opcional + Anti-Conflito Automático com o Mixers (`EcosystemSyncService`):**
  - O card **Troca Automática de Áudio** agora é claramente marcado como **(Opcional)** para quem usa o **Mixers** como gerenciador principal de áudio.
  - Sempre que o **Mixers** estiver rodando com a troca automática ativada (`AutoAudioSwitchOnGame` ou `AutoAudioSwitchOnVoiceCall`), o Zefir detecta via cache por timestamp em `%APPDATA%\Mixers\settings.json` e **cede o controle automaticamente** (sem troca dupla, sem OSD duplicado e sem disputa de dispositivos), exibindo um banner discreto e assumindo de volta apenas se o Mixers for fechado ou tiver a opção desativada.
  - Novo teste unitário em `Zefir.Tests` (`EcosystemSyncService_ParseMixersAutoAudioEnabled_DetectsActiveAndHandlesInvalidJson`).

## [3.3.0] — 2026-12-16
- **💿 Instalador Oficial do Windows (`Zefir-Setup.exe` — Inno Setup em Português):**
  - Instalador per-user (`%LOCALAPPDATA%\Programs\Zefir`, sem precisar de Admin/UAC) gerado automaticamente pelo GitHub Actions junto com o `Zefir.exe` portátil.
  - Cria atalho no **Menu Iniciar** e na **Área de Trabalho**, registra o Zefir oficialmente no **Painel de Controle (Programas e Recursos)** e em **Configurações → Aplicativos Instalados** do Windows 10/11, e oferece **desinstalação 100% limpa** (com opção para remover ou preservar suas configurações em `%APPDATA%\Zefir`).
- **🎨 Ícone Oficial Embutido (`ZefirWpf/Assets/Zefir.ico`):**
  - Ícone multi-resolução (16px a 256px) em estilo Windows 11 Fluent embutido no `Zefir.exe` e no `Zefir-Setup.exe` (visível na Área de Trabalho, Menu Iniciar, Barra de Tarefas, Explorador e Painel de Controle), além do ícone da bandeja acompanhando a cor de destaque do Windows.
- **🧩 Instalação & Desinstalação Nativa nos Ajustes (`InstallationService`):**
  - Novo card **Instalação no Windows** na tela de Ajustes: quem baixar o `Zefir.exe` portátil pode instalar no Menu Iniciar, Área de Trabalho e Painel de Controle em 1 clique (criando atalhos `.lnk` nativos via COM `IShellLinkW` e entrada oficial `Uninstall` com `--uninstall` / `--uninstall --quiet`), recriar atalhos ou desinstalar limpo direto pelo app.
  - Sincronização automática de `DisplayVersion` e `EstimatedSize` no Painel de Controle após cada Auto-Update.

## [3.2.0] — 2026-12-16
- **✨ Novo Visual Windows 11 Fluent Grafite (100% Adaptado à Cor do Sistema Operacional):**
  - **Sincronização total com a cor do Windows em tempo real (`WindowsThemeService`):** lê automaticamente a cor de destaque do Windows (`AccentColor` / fallback `ColorizationColor`), gera toda a paleta de acentos (`Accent`, `AccentHover`, `AccentSoft`, `AccentBorder`, `AccentText`) e calcula automaticamente o contraste de texto (`AccentOnFill` branco ou grafite escuro por luminância) — se você trocar a cor nas Configurações do Windows, o Zefir acompanha na hora sem reiniciar!
  - **Superfícies grafite limpas e sem poluição visual:** removidas todas as cores fixas/arco-íris e fundos tingidos; cards uniformes com `CornerRadius` consistente, bordas hairline sutis, inputs escuros (`DarkTextBoxStyle`) e preservação total de `ACCENT_ENABLE_BLURBEHIND (3)` com zero `DropShadowEffect` (144Hz–240Hz 100% fluido).
  - **Ícones monocromáticos nativos (`Segoe MDL2 Assets`) & Abas com indicador Underline:** navegação superior limpa substituindo emojis coloridos por glifos vetoriais nativos do Windows e sublinhado dinâmico na cor do SO.
  - **Cards Retráteis (Accordion) na aba `Turbo`:** `Auto-Stretch`, `Troca Automática de Áudio` e `Saturação (Auto-Vibrance)` agora começam recolhidos exibindo bolinha de status + resumo ao vivo no cabeçalho (ex.: `Ativo · Valorant (1440×1080)`, `Ativo · Jogos + Calls`, `Ativo em jogos · 75%`), expandindo em 1 clique para configurar sem poluir a tela inicial.
  - **OSD refinado (`OsdWindow`):** cartões arredondados grafite neutros usando a cor do Windows para acentos/resolução.
- **✅ Testes Automatizados (xUnit) ativos no GitHub Actions:** `dotnet test Zefir.Tests/Zefir.Tests.csproj -c Release` integrado ao `.github/workflows/build-windows.yml` antes de cada publicação de `Zefir.exe`, incluindo testes da nova paleta dinâmica `WindowsThemeService.BuildPalette`.

## [3.1.0] — 2026-12-16
- **🧪 Suite de Testes Automatizados no CI (`Zefir.Tests` — xUnit):** novo projeto de testes unitários rodando automaticamente no GitHub Actions (`dotnet test`) **antes** de compilar o `Zefir.exe`, blindando matemática de sensibilidade (`cm/360°`, `MDH 0%`, anti *pixel skipping*, PSA), parser de atalhos, Auto-Stretch, catálogo & conversão de Auto-Vibrance (NVIDIA/AMD), persistência case-insensitive do `SettingsService`, priorização de perfis no `GameModeService`, lista de proteção anti-cheat e detector Bluetooth HFP. *(Zero dependência NuGet adicionada ao `Zefir.exe` final!)*
- **⚡ Teste de Tempo de Reação (ms) (`ReactionTestWindow`):** novo teste local de 5 rodadas na aba `🎯 Mira` com precisão sub-milissegundo via `Stopwatch` (zero hook global, 0% risco anti-ban), medindo **Média**, **Melhor**, **P95**, **Variação**, detecção de clique antecipado e botão **Copiar Resultado**.
- **📋 Copiar Diagnóstico Completo do PC (1 clique):** novo botão **Copiar** no card *Check-up Gamer* da aba `⚡ Turbo`, gerando um relatório estruturado com versão do Zefir, uptime, monitor/Hz, backend GPU Vibrance, RAM/Disco, plano de energia, mouse `6/11`, áudio padrão, automações ativas e resumo do Check-up Gamer.

## [3.0.0] — 2026-12-16
- **🎨 Auto-Vibrance / Saturação de Cores por Jogo + Catálogo Pro Players (`DisplayVibranceService`):**
  - 100% nativo via API oficial já instalada pelo driver da GPU — **NVIDIA (`nvapi64.dll` `NvAPI_GetDVCInfoEx` / `NvAPI_SetDVCLevelEx`)** e **AMD Radeon (`atiadlxx.dll` `ADL_Display_Color_Set`)**, **zero injeção em jogos, 0% risco anti-ban**.
  - **Catálogo Pro Players pronto em 1 clique:** `Padrão / Natural (50% — aspas/s1mple/ZywOo)`, `NiKo — Controle Fino (60%)`, `FalleN — Equilibrado Pro (70%)`, `Competitivo Recomendado (75%)`, `Shroud / ScreaM (85%)` e `TenZ — Máxima Saturação (100%)`, mais ajuste fino `− / +` de 5% em 5% e botão **Testar agora / Restaurar**.
  - Captura automaticamente a saturação original do desktop antes de aplicar e **restaura automaticamente ao fechar o jogo** (ou ao sair do Zefir), com notificações OSD estilo Mixers.
- **🧠 Auto-ISLC: Guardião Automático de Memória Standby (Interface Limpa):**
  - Substituídos os botões manuais redundantes de RAM (*Otimizar RAM* na aba Turbo, *Otimizar memória RAM* na bandeja e *Purgar Memória Standby* manual no Modo Avançado) pelo toggle inteligente **`Auto-ISLC: Guardião Automático de RAM Standby`**.
  - Monitora a RAM física livre durante jogos/Modo Game e purga automaticamente o cache Standby ocioso via `NtSetSystemInformation(MemoryPurgeStandbyList)` apenas quando a RAM livre cair abaixo de `1,5 GB` (com cooldown mínimo de 2 min e notificação OSD com a quantidade de RAM liberada). **Zero handle em jogos — 0% risco anti-cheat.**

## [2.8.0] — 2026-12-16
- **Sistema de Notificações Flutuantes Empilhadas (OSD estilo Mixers — `OsdWindow`):**
  - Redesign completo das notificações flutuantes: cartões com barra lateral colorida por categoria (**Roxo** = Resolução/Stretch, **Ciano** = Áudio/Call, **Esmeralda** = Modo Game/Ativado, **Âmbar** = Aviso/Restaurado), título + subtítulo descritivo e **empilhamento de até 4 avisos simultâneos** (sem sobrescrever quando Stretch + Áudio + Modo Game disparam juntos!).
  - **Corrigida supressão em jogos Janela Sem Borda:** agora o OSD aparece normalmente sobre jogos em Janela Sem Borda sem jamais roubar foco (`WS_EX_NOACTIVATE | WS_EX_TRANSPARENT`), suprimindo apenas em Direct3D Fullscreen Exclusive real (`QUNS_RUNNING_D3D_FULL_SCREEN`).
  - Cobertura completa de avisos para **toda ação e opção importante** (*"Iniciando VALORANT em 1440×1080 @ 144 Hz"*, *"Mudando resolução → ..."*, *"Modo Game ATIVO"* com lista exata de serviços iniciados, *"Áudio → Fone / Caixa"*, *"Call no Discord → Fone ativado"*, todos os toggles em Ajustes) + novo controle **"Notificações flutuantes na tela (OSD)"** em Ajustes.
- **6 Bugs Reais Corrigidos (Auditoria Completa):**
  - **Anti-deadlock de pipes (`NativeProcessRunner`):** drenagem assíncrona concorrente de `StdOut`/`StdErr` com timeout seguro em `winget` (`EcosystemSyncService`), `ReTRIM`/`DISM`/`SFC` (`AdvancedTweaksService`), `Ponto de Restauração` (`SystemDiagnosticsService`) e `netsh`/`ipconfig` (`TweaksService`), eliminando travamentos de buffer e vazamento de handles `Process`.
  - **Fix race condition ao elevar para Modo Admin:** `RestartAsAdmin` agora passa `--elevate` e a nova instância aguarda até ~3,75 s pela liberação do `Mutex` pela instância antiga antes de desistir.
  - **Caixa-Preta Forense precisa (`ForensicBlackBoxService`):** picos de CPU (`>= 93%`) agora medem delta real de `GetProcessTimes` (300 ms) em processos de fundo para apontar o verdadeiro culpado de CPU (em vez de RAM), e o ping usa `CancellationToken` (`WaitAsync`).
  - **Guardião de Setup (`SetupGuardianService`):** agora realmente detecta e restaura em 1 clique caso o **TRIM do SSD** (`NtfsDisableDeleteNotify`) seja desativado.
  - **Topologia de CPU (`CpuTopologyService`):** corrigidas checagens de limite off-by-2 (`+42` / `+50`) na leitura de `GetLogicalProcessorInformationEx`.
  - **Proteção & Limpeza:** adicionados `Vesktop`, `ArmCord` e `TeamSpeak 5` nas listas protegidas (`SystemHealthService`, `EcoQosService`, `CpuTopologyService`); `CleanerService.CleanDirectorySafe` convertido para pilha iterativa (sem risco de stack overflow) e respeitando `gameCurrentlyRunning`.
- **Otimização & Completude:**
  - `EcoQosService` e `CpuTopologyService` migrados de `Process.GetProcesses()` para snapshot Win32 ultraleve (`GetRunningProcessMapFast`), e loop de fundo reutiliza o mesmo snapshot em `FindRunningWatchedGame(runningProcs)` (metade das chamadas de processo).
  - Utilitários compartilhados consolidados em `SystemHelpers.cs` (Registro + Rede física) e suporte a **`HKLM\...\WOW6432Node\...\Run`** adicionado ao Gerenciador de Boot (`StartupService`).

## [2.7.0] — 2026-12-16
- **Calibração Automática 1:1 Real (`AutoSensWizardWindow`):**
  - Corrigida a escala angular (`pxPerRad` agora usa a largura real do monitor em vez da largura da janelinha) e adicionado **Modo Tela Cheia (1:1 Real)** por padrão, deixando a velocidade da mira fisicamente idêntica à do jogo.
  - Adicionado confinamento seguro do cursor (`ClipCursor` + `GetClientRect` imune a escala DPI 125%/150%) durante as etapas ativas — fim dos cliques fora da janela em flicks rápidos (sempre liberado em `Esc`/cancelamento/fechamento).
  - Velocidade da Etapa 3 (Tracking) agora é baseada em tempo real (`elapsedSec`) em vez de ticks do timer, e o resultado exibe diagnóstico detalhado de *overshoots*, *undershoots* e *tracking*.
- **Polling Rate 4K/8K verdadeiramente Zero-Alloc (`RawMouseLabService`):** substituído LINQ/sort por pacote por *ring buffer* pré-alocado e cálculo estatístico/UI a ~20 Hz, eliminando sobrecarga na UI thread e jitter P99 artificial em mouses de 4000–8000 Hz.
- **Áudio Automático mais inteligente (`AudioSwitchService` + `MainWindow.Audio`):**
  - Suporte expandido a chamadas de voz em **Discord, Discord PTB/Canary, Vesktop, ArmCord e TeamSpeak 3/5**.
  - Nova guarda inteligente **"Só voltar para a caixa se o Zefir tiver trocado"**: se você já estava no fone manualmente antes do jogo/call, o Zefir respeita sua escolha e não joga de volta para a caixa de som.
  - Zero troca redundante (`SetDefaultEndpoint` ignorado se já for o dispositivo padrão — sem estalo no áudio), atualização automática **Plug & Play** (`WM_DEVICECHANGE`) ao conectar/desconectar fones USB/Bluetooth e aviso automático ao escolher microfone **Bluetooth Hands-Free (HFP)**.
- **Novos Atalhos Globais (`HotkeyService`):** agora você pode configurar atalhos de teclado dedicados para **Alternar Áudio (Headset ↔ Caixa)** e **Alternar Resolução (Esticada ↔ Nativa)** sem sair do jogo.
- **Auto-Stretch & Verificador CS2 (`DisplayStretchService` + `GameModeService`):** corrigido salvamento da resolução nativa real via `EnumRegistrySettings` (evita salvar modo esticado como nativo após reinício), priorização estrita do jogo ativo em `ResolveStretchTarget` e novo verificador somente-leitura para `cs2_video.txt` do **CS2**.
- **Hardening & Modularização:**
  - Corrigida regressão case-sensitive nos `HashSet`s após desserialização do `settings.json` e versão de schema no `ImportFromFile`.
  - Corrigido vazamento de `HICON` em `TrayService`, adicionada rotação automática de `zefir.log` (máx. 512 KB) e validação de cabeçalho PE (`MZ`) + tamanho mínimo em `UpdateService` antes de substituir o executável.
  - `MainWindow.xaml.cs` (5.051 linhas) modularizado em **8 arquivos `partial class MainWindow`** limpos por responsabilidade (`MainWindow.xaml.cs`, `Aim`, `Turbo`, `Audio`, `Cleaner`, `Startup`, `Tweaks`, `Settings`).

## [2.6.0] — 2026-12-15
- **Áudio Automático em Calls do Discord (`AudioSwitchService`):** detecta automaticamente quando você entra ou sai de uma chamada de voz no **Discord** (`Discord`, `DiscordPTB`, `DiscordCanary`) via sessões de captura ativas do Windows Core Audio (`IAudioSessionManager2`), mudando para o **Fone** na hora e mantendo o fone ativo mesmo se você fechar o jogo enquanto ainda estiver em call (com carência de ~5s ao trocar de canal de voz para não piscar para a caixa de som). 0% toque em memória/arquivos do Discord ou jogos (0% risco anti-ban).
- **Dica de integração:** no Discord (*Voz e Vídeo*), deixe Saída e Entrada em **"Padrão"** para acompanhar as trocas automáticas do Zefir sem esforço.

## [2.5.0] — 2026-12-14
- **Troca Automática de Áudio (`AudioSwitchService`):** alterna automaticamente a saída de áudio padrão do Windows (Headset ao abrir o jogo ↔ Caixa de Som ao fechar) e opcionalmente o microfone padrão via COM nativo Core Audio (`IMMDeviceEnumerator` + `IPolicyConfig`), sem dependências NuGet e com 0% risco anti-ban.
- **Controle fácil no topo + Bandeja:** card `🎧 Troca Automática de Áudio` na aba `⚡ Turbo` (com botão **Alternar agora** e proteção contra dispositivos desconectados) e atalho **Alternar áudio (Headset ↔ Caixa)** no menu da bandeja.

## [2.4.0] — 2026-12-14
- **Calibração Automática de Sensibilidade (`AutoSensWizardWindow`):** encontra sua sensibilidade ideal em ~35s dentro do próprio Zefir (sem sair do jogo e **sem mexer na DPI do seu mouse**), passando por 3 etapas automáticas (alvos médios, ajuste fino e alvo em movimento) com `WM_INPUT` (`Flags = 0` restrito à janela, 0% risco anti-ban).
- **Resoluções Pré-Definidas em 1 Clique (`StretchPreset`):** 4 botões claros no topo da aba `⚡ Turbo` (`🖥️ Nativa`, `🎯 4:3 Nítida`, `🔥 4:3 Clássica Pro`, `⚡ Ultra Esticada`), com resposta automática mais rápida (2,5s) ao abrir/fechar o jogo e opção `Outra...` recolhida para modos extras.
- **Aba `🎯 Mira` redesenhada para simplicidade (`✨ Fácil | 🔄 Outros Jogos | ⚙️ Avançado`):** tela inicial limpa sem jargão técnico, resumo humano da sensibilidade, cópia rápida em 1 clique e recursos técnicos organizados em `⚙️ Avançado`.

## [2.3.1] — 2026-12-14
- **Auto-Stretch em destaque no topo da aba `⚡ Turbo`:** card movido para logo abaixo dos 4 Cenários (visível imediatamente ao abrir, sem rolar) com **dropdowns escuros** de Jogo e Resolução (`ComboBox`).
- **Verificador de Prontidão (Valorant / CS2):** novo botão **Verificar** somente-leitura que checa se o driver suporta o modo e alerta caso o `GameUserSettings.ini` do Valorant esteja com `bShouldLetterbox=True` (barras pretas) ou `FullscreenMode=0` (Tela Cheia).
- **Auto-Update sem atraso de CDN:** adicionado cache-buster `?t=` + `Cache-Control: no-cache` no fallback web de `UpdateService`.

## [2.3.0] — 2026-12-14
- **Auto-Stretch Real corrigido e direto no painel:** agora possui seletor de jogo + botão **Ativar** direto na aba `⚡ Turbo` (sem precisar entrar em Ajustes), roda de forma independente mesmo se o Modo Game automático estiver desligado, suporta aliases (`VALORANT` / `VALORANT-Win64-Shipping`, `Fortnite`, `R6`, `CoD`) e valida `ChangeDisplaySettingsExW` com fallback seguro + `DMDFO_STRETCH`.
- **Nova aba `🎯 Mira` guiada em 3 sub-abas (`Achar Sens`, `Converter`, `Sensor`):** fluxo passo a passo muito mais intuitivo, com persistência automática em `settings.json` e por perfil de jogo.
- **Assistente PSA aprimorado + Mini Arena de Diagnóstico (25s):** PSA pode partir da sua sensibilidade atual ou do mousepad, inclui **Empate**, **Desfazer rodada** e botão de copiar por opção; nova **Arena de Diagnóstico** WPF local mede **Overshoot vs. Undershoot** em 25s e sugere ajuste exato da sensibilidade.
- **Matemática corrigida na Calculadora:** pixel skipping no centro da projeção perspectiva, FOV configurável, aspect ratio real do monitor, toggle **Mesmo Giro (`cm/360°`) vs. Mesma Visão (`MDH 0%`)**, recomendações ADS/Zoom e botão de copiar por jogo.
- **Laboratório do Sensor (`WM_INPUT` zero hook global):** buffer nativo reutilizável (zero alocação em mouses 4K/8K), Polling Rate com **Jitter P99 + Estabilidade % + Sparkline ao vivo**, DPI Real (10/20/30 cm) acionado por **tecla Espaço** (sem erro de clique), **Ângulo da Pegada (`Sensor Rotation`)** e **Detector de Aceleração Oculta**.
- **Guardião de Setup:** agora também vigia se o ponteiro do Windows saiu da escala `6/11` (`1:1`).

## [2.2.0] — 2026-12-14
- **Nova aba `🎯 Mira` (Laboratório Matemático de Sensibilidade):** 100% nativo, zero hook global e 0% risco anti-cheat.
- **Auditoria 1:1 do Mouse no Windows:** verifica e calibra em 1 clique o ponteiro para `6/11` (escala exata 1:1) e aceleração `OFF`.
- **Calculadora Universal (`cm/360°`) & Anti Pixel-Skipping:** converte sensibilidade com precisão matemática entre 7 jogos FPS (Valorant, CS2, Apex, Fortnite, CoD, OW2, R6), detecta *pixel skipping*, calcula equivalente em `1600 DPI`, fator de velocidade visual em resoluções esticadas (`4:3`, `5:4`, `1:1`, `16:10`) e `Focal Length 0%` (ADS/Scope).
- **Assistente PSA (Busca Binária em 7 Rodadas):** algoritmo matemático passo a passo que converge em ±1% para a sensibilidade natural da sua mão a partir da largura do seu mousepad.
- **Laboratório Real do Mouse (`WM_INPUT` Raw Input):** medidor de Polling Rate (Hz) ao vivo + calibrador de DPI Real (teste dos 10 cm no mousepad com cálculo automático de correção de desvio do sensor).

## [2.1.0] — 2026-12-14
- **Auto-Stretch Real por Jogo (FPS):** novo serviço nativo (`ChangeDisplaySettingsExW` temporário com `CDS_FULLSCREEN`) que aplica a resolução esticada real do monitor (4:3, 5:4, 1:1, 16:10 na maior taxa de Hz) ao abrir o jogo e **restaura somente ao fechar o jogo** — garantindo Alt+Tab instantâneo sem piscadas em Janela Sem Borda.
- **Teste Seguro de 10 segundos:** testa qualquer resolução esticada com reversão automática caso você não confirme (zero risco de tela preta).
- **Perfis por Jogo + Bandeja:** configuração de resolução esticada individual por jogo em *Ajustes → Jogos monitorados*, guia rápido de escala NVIDIA/AMD e opção **"Restaurar resolução nativa"** no clique direito da bandeja.

## [2.0.2] — 2026-12-03
- **Fix DWM 144Hz–240Hz / Windows 11:** substituído `ACCENT_ENABLE_ACRYLICBLURBEHIND (4)` por `ACCENT_ENABLE_BLURBEHIND (3)` e removida reaplicação redundante no `ShowFlyout`, eliminando travamentos de tela/cursor causados por stall no DWM.
- **Monitor em segundo plano blindado:** trava de reentrância no `_bgMonitorTimer` (8 s), eliminação da varredura pesada de disco no boot minimizado (`--minimized`) e checagem de tela cheia apenas quando o agendamento de limpeza vence.
- **Zero atrito com anti-cheats:** `GetForegroundProcessName()` migrado para `QueryFullProcessImageName` / `CreateToolhelp32Snapshot` sem alocar `System.Diagnostics.Process`.
- **Caixa-Preta Forense mais leve:** troca de `GetHealthSnapshot()` (`DriveInfo`) por `GetRamSnapshot()` puro em memória, intervalo de 3 s e `FindTopNonGameCulprit()` fora do lock com cooldown de 60 s.
- **Aba Windows instantânea:** `LoadAdvancedTweaks` agora roda assincronamente sob demanda com cache da busca PCI da GPU.

## [2.0.1] — 2026-12-03
- **UX do Modo Avançado:** filtros rápidos por categoria (`Todos`, `Jogos & HW`, `Políticas GPO`, `Manutenção`).
- **System Tray:** novo submenu **Cenários do PC** (`Normal`, `Competitivo`, `Streamer`, `Foco / Trabalho`, `Silencioso`) direto no clique direito da bandeja.
- **Documentação:** `README.md` atualizado para a geração `v2.0` e adição deste `CHANGELOG.md`.

## [2.0.0] — 2026-12-03
- **Caixa-Preta Forense Pós-Partida:** monitoramento leve sem injeção de DLL nem handles em jogos/anti-cheats, gerando relatório de gargalos (CPU, RAM, rede) ao fechar o jogo com botão 1 clique para EcoQoS.
- **Isolamento Inteligente de E-Cores / CCD Secundário:** leitura nativa da topologia via `GetLogicalProcessorInformationEx` isolando apenas apps comuns da lista branca de fundo durante o Modo Game (0% toque em jogos).
- **Guardião de Setup (Anti-Reset):** snapshot de Hz, Game DVR, Modo de Jogo, Fast Startup e GPOs com detecção automática de regressões após Windows Update e restauração em 1 clique.
- **Orquestrador de 4 Cenários:** `Competitivo`, `Streamer` (OBS/Discord blindados), `Foco / Trabalho` e `Silencioso / Economia`.
- **Raio-X de Rede Gamer:** detecção de cabo Ethernet capado em 100 Mbps + Jitter + Perda de Pacotes (Roteador vs. Internet) com sparkline ao vivo.
- **Termômetro de Fluidez (Jitter) & Zefir Score:** medição real do agendador do Windows com sparkline e comparação histórica Antes vs. Depois.

## [1.5.0] — 2026-12-03
- **EcoQoS nativo (`SetProcessInformation`)** para apps de fundo sem fechá-los + `SetThreadExecutionState` (não apagar tela jogando no controle).
- **6 Políticas de Grupo oficiais (`HKLM\SOFTWARE\Policies`)** com modal de benefícios/malefícios (drivers no Windows Update, bloqueio de reinício logado, Widgets, Copilot, Bloatware Microsoft, Telemetria mínima).
- **Manutenção sob demanda:** `ReTRIM` no SSD (`C:\`) e reparo de integridade `DISM + SFC`.
- **Ecossistema opcional:** ponte local independente **Zefir ↔ Mixers**, **MSI Afterburner CLI**, **FanControl CLI**, detector OBS + RTSS no Check-up e atualizador de runtimes/apps via `winget`.

## [1.4.0] — 2026-12-03
- **Check-up Gamer do PC (somente leitura):** Monitor Hz, RAM SMBIOS/XMP, folga SSD, GPU MSI, HAGS, HVCI e Uptime.
- **Top 5 Consumo de RAM** com proteção total contra encerramento de processos do sistema/jogos.
- **Analisador de Arquivos Grandes (> 250 MB)** com envio seguro para a Lixeira.
- **Ponto de Restauração do Windows** em 1 clique.
- **6 novas opções avançadas:** Suspensão Seletiva de USB, Economia PCIe (ASPM), Modo MSI da GPU, `WSearch`, `SysMain` e Energia Automática Tomada/Bateria.
- **Perfis individuais por jogo**, **Backup Exportar/Importar `.json`** e **Histórico visual de ações**.

## [1.3.0] — 2026-12-03
- **Modo Avançado (Power User)** opcional com modal obrigatório de *O que faz / Benefícios / Malefícios / Reversibilidade*: HVCI/VBS, HAGS, MPO, Core Parking (`CPMINCORES`), Fast Startup, Timer 0,5 ms exclusivo do Modo Game e Purga sob demanda de Memória Standby.

## [1.2.0] — 2026-12-03
- **Blindagem total para jogos:** remoção definitiva da categoria `gpu_shaders` e do `Windows\Prefetch`.
- Substituição completa de `powercfg.exe` por API nativa `powrprof.dll` com desbloqueio automático de Desempenho Máximo.
- Polling ultraleve via `CreateToolhelp32Snapshot` e pausa universal em tela cheia (`SHQueryUserNotificationState`).
- Otimização TCP (Nagle), teste de Ping, indicador de Uptime real e listas editáveis de jogos e apps na UI.

## [1.1.1] — 2026-11-28
- Hardening de segurança, guarda FSE no OSD, filtro de adaptadores VPN no DNS e proteção ampliada no gerenciador de boot.

## [1.0.0] — 2026-11-27
- Lançamento inicial do Zefir (C# + WPF `.NET 8`, Acrylic UI, Modo Game, Limpador Inteligente, Boot Manager, Tweaks Windows & Auto-Update).
