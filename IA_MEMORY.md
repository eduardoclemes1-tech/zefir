# IA_MEMORY — Zefir ⚡

> Arquivo de memória persistente para sessões de desenvolvimento com IA (sincronizado via GitHub entre máquinas).
> Sempre leia este arquivo no início da sessão e atualize o histórico ao encerrar mudanças relevantes.

## 1. Visão Geral do Projeto
- **Nome:** Zefir
- **Repositório:** `https://github.com/eduardoclemes1-tech/zefir`
- **Plataforma:** Windows 10 e Windows 11 (`win-x64`, 100% nativo)
- **Stack:** C# + WPF (`.NET 8`, `net8.0-windows10.0.19041.0`), zero dependências NuGet pesadas, single-file self-contained (`Zefir.exe`)
- **Identidade visual:** Vidro fosco DWM (`ACCENT_ENABLE_BLURBEHIND = 3` compatível com 144Hz–240Hz), cantos retos/clean, cor automática sincronizada com o Windows (`AccentColor`), atalho global (`Ctrl+Alt+Z`), System Tray e Auto-Update via GitHub Releases (com cache-buster).
- **Versão atual:** `v3.3.2`
- **Documentação organizada:** `README.md` (vitrine), `GUIA_COMPLETO.md` (manual prático + FAQ), `docs/ARQUITETURA_E_SEGURANCA.md` (arquitetura técnica, APIs e segurança) e `CHANGELOG.md` (histórico).

## 2. Arquitetura (`ZefirWpf/`)
- `App.xaml` / `App.xaml.cs` — Instância única (reabre janela existente no 2º clique), estilos Fluent/Dark (`DarkComboBoxStyle`), handler global de erros com rotação de `zefir.log` (512 KB) e `AppVersion`.
- `MainWindow.xaml` + **8 arquivos `partial class MainWindow`** — Interface modularizada por responsabilidade:
  - `MainWindow.xaml.cs` (núcleo, flyout, Plug & Play `WM_DEVICECHANGE`, monitor em segundo plano, navegação)
  - `MainWindow.Turbo.cs` (Turbo, Auto-Stretch, Perfis, Diagnóstico, Benchmarks, Forense)
  - `MainWindow.Audio.cs` (Troca Automática de Áudio, Calls de voz, alerta Bluetooth HFP)
  - `MainWindow.Aim.cs` (Laboratório de Mira, PSA, Arena, AutoSensWizard, Sensor Lab)
  - `MainWindow.Cleaner.cs` (Limpeza & Auto-Clean)
  - `MainWindow.Startup.cs` (Gerenciador de Boot)
  - `MainWindow.Tweaks.cs` (Ajustes Windows, Rede, Modo Avançado & Guardião)
  - `MainWindow.Settings.cs` (Configurações, 5 Atalhos Globais, Ecossistema, Backup & Updates)
- `Controls/`:
  - `OsdWindow.cs` — Aviso flutuante click-through (`WS_EX_NOACTIVATE`) com guarda para jogos em Fullscreen Exclusive (FSE).
  - `ThinSliderControl.cs` — Slider fino nativo GPU.
  - `AimArenaWindow.cs` — Mini Arena local de diagnóstico de mira (25s, Overshoot vs. Undershoot em Canvas WPF puro, zero hook global).
  - `AutoSensWizardWindow.cs` — Assistente Automático de Sensibilidade (~35s em 3 etapas: alvos médios, finos e tracking; mantém a DPI do usuário e usa `WM_INPUT` com `Flags = 0` restrito à janela).
- `Models/OptimizerModels.cs` — Modelos de dados dos módulos, perfis por jogo, modos de vídeo, forense, guardião e benchmarks.
- `Services/` (23 serviços nativos):
  - `GameModeService.cs` — Modo Game/Turbo via `powrprof.dll` (zero `powercfg.exe`), desbloqueio de Desempenho Máximo, Orquestrador de 4 Cenários (`Competitivo`, `Streamer`, `Foco`, `Silencioso`) e fechamento gentil de bloat.
  - `DisplayStretchService.cs` — Auto-Stretch Real por Jogo via `EnumDisplaySettingsW` + `ChangeDisplaySettingsExW` (`CDS_FULLSCREEN` temporário + `DMDFO_STRETCH`), 4 presets em 1 clique no topo do `Turbo`, teste seguro de 10s, aliases de processos e verificador somente-leitura Valorant/CS2. Restaura SOMENTE ao fechar o jogo (Alt+Tab instantâneo em Janela Sem Borda).
  - `AudioSwitchService.cs` — Troca Automática de Áudio **opcional** 100% nativa via Windows Core Audio COM (`IMMDeviceEnumerator` + `IPolicyConfig` + `IAudioSessionManager2`): alterna Headset ao jogar **ou entrar em call no Discord** ↔ Caixa de Som quando ambos encerram (carência ~5s ao trocar sala de voz, microfone opcional e atalho na bandeja); cede controle automaticamente caso o **Mixers** esteja ativo gerenciando troca automática (`EcosystemSyncService.IsMixersHandlingAutoAudio`).
  - `SensitivityLabService.cs` — Motor matemático de sensibilidade FPS: `cm/360°` vs `MDH 0%`, conversão entre 7 FPS, anti pixel-skipping + dica `1600 DPI`, tela esticada (`k`, `m_yaw`, `Focal Length 0%`) e PSA (7 rodadas com Empate/Desfazer).
  - `RawMouseLabService.cs` — Laboratório nativo via `WM_INPUT` (`Flags = 0`, zero hook global, buffer reutilizável para 4K/8K): Polling Rate + Jitter P99 + Sparkline, DPI Real por tecla `Espaço` (10/20/30 cm), Ângulo da Pegada, Aceleração Oculta e calibração `6/11`.
  - `CleanerService.cs` — Limpeza inteligente (`%TEMP%` 24h, `Windows\Temp`, cache de navegadores mantendo logins/cookies, cache de apps Electron pulando apps abertos, crash dumps, Lixeira e cache antigo do Windows Update). **Sem `gpu_shaders` e sem `Prefetch`**.
  - `StartupService.cs` — Gerenciador de inicialização nativo via `StartupApproved` com proteção de Defender, anti-cheats, drivers de vídeo/áudio/touchpad e periféricos.
  - `TweaksService.cs` — Ajustes reversíveis do Windows (Game DVR, Modo de Jogo, aceleração do mouse, `TCPNoDelay`, Modo Visual Leve preservando transparência, apps em fundo, sugestões) + DNS rápido (filtrando VPNs) + Teste de Ping.
  - `AdvancedTweaksService.cs` — Modo Avançado com **21 opções** filtráveis (`Todos | Jogos & HW | Políticas GPO | Manutenção`) e modal obrigatório de benefícios/malefícios: 12 Power User (HVCI/VBS, HAGS, GPU MSI Mode, MPO, Core Parking, USB Suspend, PCIe ASPM, Fast Startup, Timer 0,5 ms, Energia Tomada/Bateria, `WSearch`, `SysMain`) + 6 Políticas GPO oficiais + 3 ações de manutenção (Purga Standby, `ReTRIM` SSD, `DISM + SFC`).
  - `SystemDiagnosticsService.cs` — Check-up Gamer somente leitura (Monitor Hz, RAM SMBIOS Type 17/XMP, SSD, TRIM, GPU MSI, HAGS/HVCI, OBS+RTSS, Uptime), Top 5 RAM protegido, Arquivos Grandes (> 250 MB → Lixeira via `SHFileOperationW`) e Ponto de Restauração.
  - `EcoQosService.cs` — Modo Eficiência (`SetProcessInformation` `ProcessPowerThrottling` / E-Cores) para lista branca de fundo + `SetThreadExecutionState` (não apagar tela no controle).
  - `CpuTopologyService.cs` — Isolamento Inteligente de E-Cores / CCD Secundário via `GetLogicalProcessorInformationEx` (exclusivo para lista branca de fundo, zero toque em jogos/anti-cheats).
  - `ForensicBlackBoxService.cs` — Caixa-Preta pós-partida ultraleve (`GetSystemTimes` + `GetRamSnapshot` em 3s, sem `DriveInfo`, sem handles em jogos).
  - `SetupGuardianService.cs` — Guardião de Setup Anti-Reset (Hz, ponteiro `6/11`, Game DVR, Modo de Jogo, Fast Startup, GPOs, TRIM).
  - `BenchmarkAndXRayService.cs` — Termômetro de Fluidez (Jitter + sparkline), Raio-X de Rede Gamer (cabo `100 Mbps`, Jitter, Perda + sparkline) e Zefir Score (Antes vs. Depois).
  - `EcosystemSyncService.cs` — Ponte local opcional `Zefir ↔ Mixers` (JSON + `EventWaitHandle`, zero dependência), MSI Afterburner CLI, FanControl CLI, detector OBS+RTSS e atualizador sob demanda `winget`.
  - `SystemHealthService.cs` — `CreateToolhelp32Snapshot`, `QueryFullProcessImageName` zero-alocação, detecção D3D Fullscreen (`SHQueryUserNotificationState`), telemetria RAM/Disco e `EmptyWorkingSet` blindado.
  - `WindowsThemeService.cs`, `SettingsService.cs`, `ActivityLogService.cs`, `HotkeyService.cs`, `TrayService.cs`, `IconService.cs`, `UpdateService.cs`.

## 3. Regras de Ouro & Hardening (NUNCA regredir!)
1. **100% reversível e zero risco ao sistema:** todo tweak, plano de energia, resolução (`CDS_FULLSCREEN`) e dispositivo de áudio deve restaurar o estado original.
2. **Zero risco anti-cheat (regra absoluta):** nunca injetar DLL, nunca usar driver de kernel, nunca usar hook global de mouse/teclado (`WM_INPUT` sempre com `Flags = 0` restrito à janela do Zefir) e nunca abrir handle invasivo ou alterar afinidade/EcoQoS de jogos ou anti-cheats.
3. **NUNCA mexer em cache de jogos/GPU nem Prefetch:** `gpu_shaders` (D3DSCache/DXCache/GLCache) e `Windows\Prefetch` removidos definitivamente (histórico de tela preta e degradação de boot).
4. **Fluidez DWM em 144Hz–240Hz (v2.0.2):** manter `ACCENT_ENABLE_BLURBEHIND (3)` (nunca voltar para `ACCENT_ENABLE_ACRYLICBLURBEHIND (4)`) e trava de reentrância no `_bgMonitorTimer`.
5. **Proteção durante jogos:** pausar auto-clean/scans e `EmptyWorkingSet` sempre que houver jogo ou tela cheia D3D ativo; guardar OSD em Fullscreen Exclusive (FSE); Auto-Stretch restaura **somente ao fechar o jogo** (nunca piscar no Alt+Tab em Janela Sem Borda).
6. **Zero processos-filho desnecessários:** usar `powrprof.dll`, Core Audio COM (`IAudioSessionManager2`/`IPolicyConfig`), `CreateToolhelp32Snapshot` e `QueryFullProcessImageName` nativos (sem `powercfg.exe` em loop e sem depender de `ConsentStore` do Registro para detectar calls do Discord).
7. **Independência de repositórios:** `zefir` e `mixers` permanecem 100% independentes (sincronização sempre opcional).
8. **Build & Release:** `.github/workflows/build-windows.yml` compila automaticamente `Zefir.exe` e `Zefir-Windows.zip` em `windows-latest` e publica Release ao subir tags `v*`.

## 4. Histórico de Versões
- **`v1.0.0`** (2026-11-27): Release inicial — Modo Game, Smart Cleaner, Startup Manager, Windows Tweaks, Acrylic UI e Auto-Update.
- **`v1.0.1`** (2026-11-28): Inicialização do `TrayService` antes do `ApplyTheme` e reabertura da janela ao abrir uma segunda instância.
- **`v1.1.0`** (2026-11-28): Proteção de DWM/GPU/anti-cheat no `EmptyWorkingSet`, bloqueio de limpeza de shaders durante jogos e prioridade segura `AboveNormal`.
- **`v1.1.1`** (2026-11-28): Deep system hardening (migração de settings, guarda FSE no OSD, skip de cache de apps ativos, filtro de VPN no DNS, proteção de boot).
- **`v1.2.0`** (2026-12-03): Blindagem total para jogos — remoção definitiva de `gpu_shaders` e `Prefetch`; API nativa `powrprof.dll` (zero `powercfg.exe`); `CreateToolhelp32Snapshot`; detecção D3D fullscreen; `OptimizeRam` seguro; `TCPNoDelay` + teste de ping; Uptime; listas editáveis na UI.
- **`v1.3.0`** (2026-12-03): Modo Avançado (Power User) com modal obrigatório de benefícios e malefícios (HVCI/VBS, HAGS, MPO, Core Parking, Fast Startup, Timer 0,5 ms, Purga Standby).
- **`v1.4.0`** (2026-12-03): Check-up Gamer (Hz, RAM SMBIOS/XMP, SSD, GPU MSI), Top 5 RAM, Arquivos Grandes (> 250 MB → Lixeira), Ponto de Restauração, +6 opções avançadas (USB Suspend, PCIe ASPM, GPU MSI, `WSearch`, `SysMain`, Energia Tomada/Bateria), Perfis por jogo, Backup `.json` e Histórico visual.
- **`v1.5.0`** (2026-12-03): EcoQoS (`SetProcessInformation`), 6 Políticas GPO oficiais, `ReTRIM` SSD + `DISM/SFC`, detector OBS+RTSS, atualizador `winget` e sincronização opcional com **Mixers**, **MSI Afterburner** e **FanControl**.
- **`v2.0.0`** (2026-12-03): Caixa-Preta Forense pós-partida, Isolamento E-Cores/CCD anti-ban, Guardião de Setup Anti-Reset, Termômetro de Fluidez (Jitter), Raio-X de Rede Gamer (cabo 100 Mbps + sparklines), 4 Cenários e Zefir Score.
- **`v2.0.1`** (2026-12-03): Filtros rápidos no Modo Avançado, submenu de Cenários na bandeja, `README.md` v2.0 e `CHANGELOG.md`.
- **`v2.0.2`** (2026-12-03): Fix DWM 144Hz–240Hz (`BLURBEHIND`), trava de reentrância no `_bgMonitorTimer`, `GetForegroundProcessName` zero-alocação, Forensics sem `DriveInfo` e cache PCI.
- **`v2.1.0`** (2026-12-14): Auto-Stretch Real por Jogo (`DisplayStretchService`) com `CDS_FULLSCREEN`, teste seguro 10s, restauração apenas ao fechar o jogo e guia NVIDIA/AMD.
- **`v2.2.0`** (2026-12-14): Nova 5ª aba **`🎯 Mira`** (Calibração `6/11`, Calculadora `cm/360°`, Anti Pixel-Skipping, PSA 7 rodadas e Laboratório `Raw Input`).
- **`v2.3.0`** (2026-12-14): Auto-Stretch direto no painel + aliases; aba `🎯 Mira` em 3 sub-abas; Mini Arena `AimArenaWindow` (25s); `cm/360°` vs `MDH 0%`; Polling Rate Jitter P99 + Sparkline (4K/8K zero alocação); DPI Real via `Espaço`; Ângulo da Pegada; Aceleração Oculta; Guardião `6/11`.
- **`v2.3.1`** (2026-12-14): Auto-Stretch no topo do `Turbo` com dropdowns escuros, Verificador Valorant/CS2 e cache-buster no `UpdateService`.
- **`v2.4.0`** (2026-12-14): Calibração Automática de Sensibilidade (`AutoSensWizardWindow`, ~35s sem mudar DPI), 4 Resoluções Pré-Definidas em 1 clique e aba `🎯 Mira` simplificada (`✨ Fácil | 🔄 Outros Jogos | ⚙️ Avançado`).
- **`v2.5.0`** (2026-12-14): Troca Automática de Áudio (`AudioSwitchService` via Core Audio COM `IPolicyConfig`: Headset ↔ Caixa + Microfone opcional + atalho na bandeja).
- **`v2.6.0`** (2026-12-15): Detecção automática de call no Discord (`IAudioSessionManager2` em `EDataFlow.Capture`), mantendo Fone enquanto jogo ou call estiver ativo com carência de ~5s.
- **`v2.7.0`** (2026-12-16): Calibração Automática 1:1 Real (Tela Cheia + `ClipCursor` DPI-safe + tracking por tempo real + diagnóstico), Polling Rate 4K/8K zero-alloc (~20 Hz stats), Áudio inteligente (Discord/Vesktop/ArmCord/TeamSpeak, guarda "só voltar à caixa se o Zefir tiver trocado", Plug & Play `WM_DEVICECHANGE`, alerta Bluetooth Hands-Free, sem troca redundante), 2 novos atalhos globais (Áudio e Stretch), verificador `cs2_video.txt`, fix `HashSet` case-insensitive no `SettingsService`, fix `HICON` leak em `TrayService`, validação PE em `UpdateService`, rotação de `zefir.log` e modularização de `MainWindow` em 8 `partial` classes.
- **`v2.8.0`** (2026-12-16): Sistema de Notificações Flutuantes Empilhadas (OSD estilo Mixers — até 4 cartões com barra lateral colorida por categoria, título+subtítulo, visível em Janela Sem Borda sem roubar foco, toggle em Ajustes, cobertura de todos os serviços/opções); novos helpers `NativeProcessRunner.cs` (zero deadlock de pipe em winget/PowerShell/DISM/SFC) e `SystemHelpers.cs`; fix race condition `--elevate` no Mutex Admin; medição real de CPU via `GetProcessTimes` na Caixa-Preta; fix TRIM no Guardião; fix off-by-2 em `CpuTopologyService`; snapshot Win32 rápido em `EcoQosService`/`CpuTopologyService`; `CleanDirectorySafe` iterativo; suporte `WOW6432Node` no `StartupService`.
- **`v3.0.0`** (2026-12-16): **Auto-Vibrance + Catálogo Pro Players (`DisplayVibranceService`)** 100% nativo via NVIDIA NVAPI (`nvapi64.dll`) / AMD ADL (`atiadlxx.dll`) com restauração automática ao fechar o jogo + **Auto-ISLC (Guardião Automático de RAM Standby)** substituindo os botões manuais redundantes de RAM (0% toque em jogos, cooldown 2 min, notificação OSD).
- **`v3.1.0`** (2026-12-16): Suite de testes automatizados **`Zefir.Tests`** (xUnit) + **Teste de Tempo de Reação (ms)** (`ReactionTestWindow`) na aba Mira + botão **Copiar Diagnóstico Completo** (1 clique) no Check-up Gamer.
- **`v3.2.0`** (2026-12-16): **Novo visual Windows 11 Fluent Grafite 100% dinâmico pela cor do SO** (`WindowsThemeService.BuildPalette` com `AccentColor`/`ColorizationColor` + contraste automático `AccentOnFill` em tempo real, zero roxo hardcoded), ícones vetoriais `Segoe MDL2 Assets` + abas com indicador underline, **3 Cards Retráteis (Accordion)** com status ao vivo na aba `Turbo` (Auto-Stretch, Áudio Automático, Auto-Vibrance), OSD grafite refinado e **`dotnet test` xUnit ativado no `.github/workflows/build-windows.yml`**.
- **`v3.3.0`** (2026-12-16): **Instalador Oficial do Windows (`Zefir-Setup.exe` via Inno Setup em Português)** + **Ícone oficial multi-resolução embutido (`ZefirWpf/Assets/Zefir.ico`)** + **`InstallationService.cs`** (instalação per-user em `%LOCALAPPDATA%\Programs\Zefir`, atalhos `.lnk` nativos via COM `IShellLinkW` no Menu Iniciar/Área de Trabalho, registro oficial no Painel de Controle / Aplicativos Instalados com `--uninstall` / `--uninstall --quiet`, card "Instalação no Windows" nos Ajustes e sincronização automática de versão após Auto-Update).
- **`v3.3.1`** (2026-12-16): **Troca Automática de Áudio explícita como Opcional + Anti-Conflito Automático com o Mixers (`EcosystemSyncService.IsMixersHandlingAutoAudio`)** — quando o **Mixers** estiver rodando com troca automática ativada (`%APPDATA%\Mixers\settings.json`), o Zefir cede o controle automaticamente com banner informativo e só assume como fallback se o Mixers for fechado ou tiver a opção desativada.
- **`v3.3.2`** (2026-12-16): Card **Troca Automática de Áudio (Opcional)** movido da aba `Turbo` exclusivamente para **Ajustes (`SettingsView`)** para zero poluição visual na aba principal.

## 5. Sessão Atual (2026-12-16)
- Release **`v3.3.2`** publicada: aba `Turbo` limpa (somente `Auto-Stretch` e `Auto-Vibrance`), com a Troca Automática de Áudio disponível opcionalmente apenas em **Ajustes** e com anti-conflito automático quando o **Mixers** estiver ativo.
