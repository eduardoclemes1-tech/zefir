# IA_MEMORY — Zefir ⚡

> Arquivo de memória persistente para sessões de desenvolvimento com IA (sincronizado via GitHub entre máquinas).
> Sempre leia este arquivo no início da sessão e atualize o histórico ao encerrar mudanças relevantes.

## 1. Visão Geral do Projeto
- **Nome:** Zefir
- **Repositório:** `https://github.com/eduardoclemes1-tech/zefir`
- **Plataforma:** Windows 10 e Windows 11 (`win-x64`, 100% nativo)
- **Stack:** C# + WPF (`.NET 8`, `net8.0-windows10.0.19041.0`), zero dependências NuGet pesadas, single-file self-contained (`Zefir.exe`)
- **Identidade visual:** Vidro fosco Acrylic real (`SetWindowCompositionAttribute`), cantos retos/clean, cor automática sincronizada com o Windows (`AccentColor`), atalho global (`Ctrl+Alt+Z`), System Tray e Auto-Update via GitHub Releases.
- **Versão atual:** `v2.6.0` (tag `v2.6.0`)

## 2. Arquitetura (`ZefirWpf/`)
- `App.xaml` / `App.xaml.cs` — Instância única (reabre janela existente no 2º clique), handler global de erros, versão do app (`AppVersion`).
- `MainWindow.xaml` / `MainWindow.xaml.cs` — Interface principal com os 4 módulos + aba de Ajustes + integração com OSD, Tray e Hotkey.
- `Controls/OsdWindow.cs` — Aviso flutuante click-through com guarda para jogos em Fullscreen Exclusive (FSE).
- `Controls/ThinSliderControl.cs` — Slider fino nativo GPU.
- `Controls/AimArenaWindow.cs` — Mini Arena local de diagnóstico de mira (25s, Overshoot vs. Undershoot em Canvas WPF puro, zero hook global).
- `Controls/AutoSensWizardWindow.cs` — Assistente Automático de Sensibilidade (~35s em 3 etapas: alvos médios, finos e tracking; mantém a DPI do usuário e usa `WM_INPUT` com `Flags = 0` apenas focado na janela).
- `Models/OptimizerModels.cs` — Modelos de dados dos módulos.
- `Services/`:
  - `GameModeService.cs` — Modo Game/Turbo (plano de energia Alto Desempenho reversível, prioridade `AboveNormal` segura para jogos, encerramento seguro de apps em segundo plano).
  - `CleanerService.cs` — Limpeza inteligente (`%TEMP%` com proteção 24h, `Windows\Temp`, Shaders de GPU, cache de navegadores/Electron sem apagar senhas/cookies, logs, Windows Update, Lixeira) com agendamento automático.
  - `StartupService.cs` — Gerenciador de inicialização nativo via `StartupApproved` com proteção de itens críticos de boot.
  - `TweaksService.cs` — Ajustes reversíveis do Windows (Xbox Game DVR, Modo de Jogo, aceleração do mouse, TCP NoDelay, Modo Visual Leve sem quebrar Acrylic, telemetria/background apps) + Flush DNS / Cloudflare / Google / Automático com filtro de VPN + Teste de Ping.
  - `AdvancedTweaksService.cs` — Modo Avançado (Power User) opcional com modal obrigatório de benefícios/malefícios (13 opções): HVCI/VBS, HAGS, GPU MSI Mode, MPO, Core Parking (`CPMINCORES`), Suspensão Seletiva de USB, Economia PCIe (ASPM), Fast Startup, Timer 0,5 ms no Modo Game, Energia Automática Tomada/Bateria, Windows Search (`WSearch`), SysMain (`SysMain`) e Purga sob demanda de Standby Memory.
  - `SystemDiagnosticsService.cs` — Check-up Gamer somente-leitura (Monitor Hz via `EnumDisplaySettingsW`, RAM XMP/SMBIOS Type 17, espaço livre SSD, GPU MSI, HAGS/HVCI/Uptime), Top 5 consumo de RAM com proteção contra encerramento, Analisador de Arquivos Grandes (> 250 MB) com envio seguro para Lixeira (`SHFileOperationW`) e Ponto de Restauração (`Checkpoint-Computer`).
  - `EcoQosService.cs` — Modo Eficiência nativo do Windows 11 (`SetProcessInformation` / `ProcessPowerThrottling` / E-Cores) para apps de fundo durante o Modo Game + `SetThreadExecutionState` (impede tela de apagar no controle).
  - `EcosystemSyncService.cs` — Ponte local opcional `Zefir ↔ Mixers` (JSON + `EventWaitHandle`, zero dependência), MSI Afterburner CLI (`-ProfileN`), FanControl CLI (`-c`), detector Streamer Seguro (OBS + RTSS) e atualizador sob demanda via `winget`.
  - `CpuTopologyService.cs` — Isolamento Inteligente de E-Cores / CCD Secundário via `GetLogicalProcessorInformationEx` ("Process Lasso Reverso": age EXCLUSIVAMENTE na lista branca de apps de fundo, ZERO toque em jogos/anti-cheats).
  - `ForensicBlackBoxService.cs` — Caixa-Preta Forense Pós-Partida (ZERO DLL injection, ZERO handle em jogos/anti-cheats; usa `GetSystemTimes`, RAM global e ping externo para apontar gargalos ao fechar o jogo).
  - `SetupGuardianService.cs` — Guardião de Setup Anti-Reset (snapshot de Hz, Game DVR, Modo de Jogo, Fast Startup e GPOs com detecção automática de regressões do Windows Update e restauração em 1 clique).
  - `BenchmarkAndXRayService.cs` — Termômetro de Fluidez (Jitter do agendador + sparkline), Raio-X de Rede Gamer (alerta de cabo 100 Mbps + Jitter/Perda + sparkline) e Zefir Score Pessoal (Antes vs. Depois).
  - `DisplayStretchService.cs` — Auto-Stretch Real por Jogo via `EnumDisplaySettingsW` + `ChangeDisplaySettingsExW` (`CDS_FULLSCREEN` temporário sem gravar no Registro). Aplica uma vez ao abrir o jogo e restaura SOMENTE ao fechar o jogo (Alt+Tab instantâneo sem piscadas em Janela Sem Borda), com teste seguro de 10s (reversão automática) e atalho de restauração na bandeja.
  - `AudioSwitchService.cs` — Troca Automática de Áudio 100% nativa via Core Audio COM (`IMMDeviceEnumerator` + `IPolicyConfig` + `IAudioSessionManager2`): alterna Headset ao jogar ou entrar em call do Discord ↔ Caixa de Som quando ambos encerram (+ microfone opcional), com fallback por nome e zero risco anti-ban.
  - `SensitivityLabService.cs` — Motor matemático puro de sensibilidade FPS: `cm/360°`, conversão exata entre 7 FPS, verificador Anti Pixel-Skipping + sugestão 1600 DPI, matemática de resolução esticada (`k`, `m_yaw`, `Focal Length 0%`) e Assistente PSA (busca binária em 7 rodadas).
  - `RawMouseLabService.cs` — Laboratório nativo de mouse via `WM_INPUT` (apenas focado na janela do Zefir, zero hook global / 0% risco anti-cheat): Polling Rate real (Hz), Calibrador de DPI Real (10 cm) e Auditoria/Calibração 6/11 (1:1) do Windows.
  - `ActivityLogService.cs` — Histórico transparente de ações do Zefir (`%APPDATA%\Zefir\history.json`).
  - `SystemHealthService.cs` — Telemetria de RAM/Disco e `EmptyWorkingSet` protegido.
  - `SettingsService.cs` — Persistência e migração de configurações em `%APPDATA%\Zefir`.
  - `WindowsThemeService.cs` — Cor de destaque do Windows, Acrylic, autostart e área útil.
  - `HotkeyService.cs`, `TrayService.cs`, `IconService.cs`, `UpdateService.cs`.

## 3. Regras de Ouro & Hardening (NUNCA regredir!)
1. **100% reversível e zero risco ao sistema:** todo tweak/plano de energia deve restaurar o estado original.
2. **Proteção de processos críticos:** `EmptyWorkingSet` nunca pode tocar em DWM, drivers de GPU ou processos anti-cheat.
3. **NUNCA mexer em cache de jogos/GPU:** a categoria `gpu_shaders` (D3DSCache/DXCache/GLCache) foi removida definitivamente (histórico de tela preta e travamento). Também nunca limpar `Windows\Prefetch`.
4. **Proteção durante jogos:** pausar auto-clean/scans e `EmptyWorkingSet` sempre que houver jogo listado ou qualquer app D3D/Tela Cheia ativo (`SHQueryUserNotificationState`); guardar OSD em Fullscreen Exclusive (FSE); usar prioridade `AboveNormal` apenas se nenhum anti-cheat de kernel estiver ativo, restaurando para `Normal` ao desativar.
5. **Zero processos-filho desnecessários:** usar `powrprof.dll` nativo (nunca `powercfg.exe` em loop) e `CreateToolhelp32Snapshot` no monitor em segundo plano.
6. **Proteção de apps ativos na limpeza:** pular caches de navegadores/apps Electron em uso tanto no Scan quanto na Limpeza.
7. **Proteção de rede e boot:** filtrar interfaces de VPN ao alterar DNS/TCP; proteger entradas críticas de boot (anti-cheats, drivers de vídeo/áudio/periféricos) no `StartupService`.
8. **Build & Release:** `.github/workflows/build-windows.yml` compila automaticamente `Zefir.exe` e `Zefir-Windows.zip` em `windows-latest` e publica Release ao subir tags `v*`.

## 4. Histórico de Versões
- **`v1.0.0`** (2026-11-27): Release inicial — Modo Game, Smart Cleaner, Startup Manager, Windows Tweaks, Acrylic UI e Auto-Update.
- **`v1.0.1`** (2026-11-28): Inicialização do `TrayService` antes do `ApplyTheme` e reabertura da janela ao abrir uma segunda instância.
- **`v1.1.0`** (2026-11-28): Proteção de DWM/GPU/anti-cheat no `EmptyWorkingSet`, bloqueio de limpeza de shaders durante jogos e prioridade segura `AboveNormal`.
- **`v1.1.1`** (2026-11-28): Deep system hardening (migração de settings, guarda FSE no OSD, skip de cache de apps ativos, filtro de VPN no DNS, proteção de boot).
- **`v1.2.0`** (2026-12-03): Blindagem total para jogos e performance nativa — remoção definitiva de `gpu_shaders` e `Prefetch`; API nativa `powrprof.dll` com desbloqueio automático do Desempenho Máximo (zero `powercfg.exe`); polling ultraleve via `CreateToolhelp32Snapshot`; detecção universal de jogos Direct3D em tela cheia (`SHQueryUserNotificationState`); pausa de auto-clean/scans em tela cheia; `OptimizeRam` seguro (não roda em jogos nem com RAM < 75%); restauração de prioridade ao desativar Modo Game e detecção de anti-cheats de kernel; fechamento gentil de apps de nuvem; tweak `TCPNoDelay` (Nagle) + teste de ping na aba Rede; `light_visual_mode` preservando Acrylic + `RestoreAllDefaults` corrigido; indicador de Uptime real do Windows; listas editáveis de jogos e apps direto na UI; proteção ampliada de boot.
- **`v1.3.0`** (2026-12-03): Modo Avançado (Power User) 100% opcional com modal de aviso transparente (o que faz + benefícios reais + malefícios/riscos + reversibilidade) antes de ativar qualquer opção: HVCI/VBS, HAGS, MPO, Core Parking (`powrprof` `CPMINCORES`), Fast Startup, Timer de Alta Precisão 0,5 ms exclusivo do Modo Game (`NtSetTimerResolution`) e Purga sob demanda de Memória Standby (`NtSetSystemInformation`).
- **`v1.4.0`** (2026-12-03): Suite completa centrada na escolha do usuário — Check-up Gamer somente-leitura (Monitor Hz, RAM SMBIOS/XMP, SSD, GPU MSI, HAGS, HVCI, Uptime); Top 5 Consumo de RAM com bloqueio de processos protegidos e confirmação; Analisador de Arquivos Grandes (> 250 MB) com envio seguro para Lixeira; Ponto de Restauração do Windows em 1 clique; 6 novas opções avançadas com modal educativo (USB Selective Suspend, PCIe ASPM, GPU MSI Mode, Windows Search, SysMain e Energia Automática Tomada/Bateria); Perfis individuais por jogo; Backup Exportar/Importar `.json` e Histórico visual de ações.
- **`v1.5.0`** (2026-12-03): Motor EcoQoS + Políticas de Grupo Oficiais + Ecossistema — Modo Eficiência (`SetProcessInformation`/E-Cores) sem fechar apps de fundo; `SetThreadExecutionState` (não apagar tela no controle); 6 Políticas de Grupo oficiais (`ExcludeWUDriversInQualityUpdate`, `NoAutoRebootWithLoggedOnUsers`, `AllowNewsAndInterests`, `TurnOffWindowsCopilot`, `DisableWindowsConsumerFeatures`, `AllowTelemetry=1`); Manutenção real sob demanda (`ReTRIM` SSD + `DISM/SFC`); detector OBS + RTSS no Check-up; atualizador sob demanda de Runtimes/Apps via `winget`; sincronização opcional com **Mixers** (ponte local independente), **MSI Afterburner** e **FanControl**.
- **`v2.0.0`** (2026-12-03): Revolução anti-ban — Caixa-Preta Forense Pós-Partida (zero DLL/handles em jogos); Isolamento Inteligente de E-Cores / CCD Secundário via `GetLogicalProcessorInformationEx` (apenas lista branca de apps de fundo); Guardião de Setup Anti-Reset do Windows Update; Termômetro de Fluidez (Jitter) e Raio-X de Rede Gamer (alerta de cabo 100 Mbps + sparklines WPF); Orquestrador de 4 Cenários (Competitivo, Streamer, Foco, Silencioso) e Zefir Score Pessoal (Antes vs. Depois).
- **`v2.0.1`** (2026-12-03): Polimento final — filtros rápidos no Modo Avançado (`Todos | Jogos & HW | Políticas GPO | Manutenção`), submenu de Cenários do PC direto no ícone da bandeja (`TrayService`), `README.md` v2.0 e `CHANGELOG.md`.
- **`v2.0.2`** (2026-12-03): Correção definitiva de travamento de tela/cursor e gargalos — substituição de `ACCENT_ENABLE_ACRYLICBLURBEHIND (4)` por `ACCENT_ENABLE_BLURBEHIND (3)` (elimina stall do DWM em 144–240Hz/Windows 11), trava de reentrância no `_bgMonitorTimer` (8s) sem scan no boot minimizado, `GetForegroundProcessName()` nativo zero-alocação/zero-atrito com anti-cheats, `ForensicBlackBoxService` usando `GetRamSnapshot()` (zero `DriveInfo` a cada 2s) com `FindTopNonGameCulprit()` fora do lock, e `LoadAdvancedTweaks` assíncrono com cache de varredura PCI.
- **`v2.1.0`** (2026-12-14): Auto-Stretch Real por Jogo (`DisplayStretchService`) — troca temporária (`CDS_FULLSCREEN`) para resoluções esticadas reais do monitor (4:3, 5:4, 1:1, 16:10) na maior taxa de Hz ao abrir o jogo, restaurando SOMENTE ao fechar o jogo (zero piscada no Alt+Tab em Janela Sem Borda), com teste seguro de 10s com reversão automática, guia NVIDIA/AMD e restauração de emergência na bandeja.
- **`v2.2.0`** (2026-12-14): Nova 5ª aba **`🎯 Mira` (Laboratório Matemático de Sensibilidade)** — Auditoria/Calibração 1:1 do Windows (`6/11` + Aceleração OFF), Calculadora Universal (`cm/360°`, `eDPI`, Anti Pixel-Skipping, equivalente `1600 DPI`, fator de resolução esticada, `Focal Length 0%` e conversão entre 7 FPS), Assistente PSA (busca binária matemática em 7 rodadas) e Laboratório `Raw Input` (Polling Rate Hz ao vivo + Calibrador de DPI Real em 10 cm, zero hook global).
- **`v2.3.0`** (2026-12-14): Auto-Stretch independente com seletor de jogo + botão `Ativar` direto na aba `⚡ Turbo`, validação real pós-troca + aliases de processo; aba `🎯 Mira` redesenhada em 3 sub-abas (`Achar Sens`, `Converter`, `Sensor`) com persistência, PSA com Empate/Desfazer, Mini Arena `AimArenaWindow` (Overshoot/Undershoot), conversão `cm/360°` vs `MDH 0%`, Polling Rate com Jitter P99 + Sparkline (zero alocação), DPI Real por tecla `Espaço` (10/20/30 cm), Ângulo da Pegada, Aceleração Oculta e Guardião `6/11`.
- **`v2.3.1`** (2026-12-14): Card de Auto-Stretch movido para o topo da aba `⚡ Turbo` com `ComboBox` escuros (`DarkComboBoxStyle`), Verificador de Prontidão Valorant/CS2 (detecta `bShouldLetterbox=True` e `FullscreenMode=0` em modo somente-leitura) e cache-buster no `UpdateService`.
- **`v2.4.0`** (2026-12-14): Simplicidade extrema — Calibração Automática de Sensibilidade (`AutoSensWizardWindow`, ~35s em 3 etapas sem sair do jogo nem mudar DPI), 4 Resoluções Pré-Definidas em 1 clique no topo do `⚡ Turbo` (`GetRecommendedPresets`, resposta de 2,5s) e aba `🎯 Mira` reorganizada em `✨ Fácil | 🔄 Outros Jogos | ⚙️ Avançado`.
- **`v2.5.0`** (2026-12-14): Troca Automática de Áudio (`AudioSwitchService` nativo via Core Audio COM `IPolicyConfig`): alterna automaticamente Headset ao abrir o jogo ↔ Caixa de Som ao fechar (+ microfone opcional), card na aba `⚡ Turbo`, atalho na bandeja e restauração automática ao encerrar.
- **`v2.6.0`** (2026-12-15): Detecção automática de chamada de voz do Discord (`IAudioSessionManager2` em `EDataFlow.Capture` + `CreateToolhelp32Snapshot`, sem usar `ConsentStore` do Registro) — muda para o Fone ao entrar em call no Discord, mantém o Fone enquanto jogo **ou** call estiver ativo, e aplica carência de ~5s para não piscar ao trocar de canal de voz.

## 5. Sessão Atual (2026-12-14)
- Módulo Auto-Stretch Real por Jogo implementado na `v2.1.0` sobre todas as correções de DWM/180Hz da `v2.0.2`.
