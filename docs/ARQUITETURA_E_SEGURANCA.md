# Arquitetura Técnica & Matriz de Segurança — Zefir (`v3.1.0`) 🧱🛡️

Este documento descreve a organização interna do código-fonte, as APIs nativas Win32/COM utilizadas, o contrato de sincronização com o **Mixers** e os critérios de segurança anti-cheat do projeto.

---

## 1. Visão Geral da Stack

- **Linguagem / Runtime:** C# + WPF (`.NET 8`, `net8.0-windows10.0.19041.0`)
- **Empacotamento:** Single-File Self-Contained (`win-x64`, `Zefir.exe`)
- **Dependências NuGet externas:** **zero** — toda comunicação com sistema operacional, energia, vídeo, áudio e mouse é feita via P/Invoke Win32 e COM nativo do Windows.
- **Build & Release:** `.github/workflows/build-windows.yml` em `windows-latest` gera `Zefir.exe` e `Zefir-Windows.zip` automaticamente em tags `v*`.

---

## 2. Mapa de Arquivos (`ZefirWpf/`)

### Núcleo & Interface
| Arquivo | Responsabilidade |
|---|---|
| `App.xaml` / `App.xaml.cs` | Instância única (`Mutex` + `EventWaitHandle` para reabrir a janela no 2º clique), estilos Fluent/Dark (`DarkComboBoxStyle`, switches, pills), handler global de erros com rotação automática de `zefir.log` (512 KB) e constante `AppVersion`. |
| `MainWindow.xaml` + 8 `partial` classes | Janela flyout principal modularizada em `MainWindow.xaml.cs` (núcleo, flyout, `WM_DEVICECHANGE`, monitor em segundo plano), `MainWindow.Turbo.cs`, `MainWindow.Audio.cs`, `MainWindow.Aim.cs`, `MainWindow.Cleaner.cs`, `MainWindow.Startup.cs`, `MainWindow.Tweaks.cs` e `MainWindow.Settings.cs`. |
| `Models/OptimizerModels.cs` | Modelos tipados de categorias, saúde, boot, tweaks, diagnóstico, top processos, arquivos grandes, forense, snapshot do guardião, benchmarks, perfis por jogo e modos de vídeo. |

### Controles Customizados (`Controls/`)
| Arquivo | Responsabilidade |
|---|---|
| `OsdWindow.cs` | Toast flutuante click-through (`WS_EX_NOACTIVATE \| WS_EX_TRANSPARENT \| WS_EX_TOOLWINDOW`) com supressão automática em jogos Fullscreen Exclusive (FSE). |
| `ThinSliderControl.cs` | Slider fino acelerado por GPU. |
| `AutoSensWizardWindow.cs` | Assistente de Calibração Automática de Sensibilidade (~35s em 3 fases: alvos médios, ajuste fino e tracking) usando `WM_INPUT` com `Flags = 0` restrito à janela. |
| `AimArenaWindow.cs` | Mini Arena local em Canvas WPF (25s) que mede *Overshoot* vs. *Undershoot* e tempo médio de aquisição para sugerir ajuste objetivo de sensibilidade. |

### Serviços (`Services/`)
| Serviço | APIs Nativas / Mecanismo | Função |
|---|---|---|
| `GameModeService.cs` | `powrprof.dll` (`PowerGetActiveScheme`, `PowerSetActiveScheme`, `PowerReadFriendlyName`, `PowerDuplicateScheme`) | Modo Game reversível, desbloqueio de Desempenho Máximo, orquestrador de 4 cenários (`Competitivo`, `Streamer`, `Foco`, `Silencioso`) e fechamento gentil de bloat. |
| `DisplayStretchService.cs` | `user32.dll` (`EnumDisplaySettingsW`, `ChangeDisplaySettingsExW`, `CDS_TEST`, `CDS_FULLSCREEN`, `DMDFO_STRETCH`) | Auto-Stretch temporário (nunca grava no Registro), 4 presets recomendados, teste seguro de 10s, aliases de jogos e verificador somente-leitura para Valorant/CS2. |
| `AudioSwitchService.cs` | Core Audio COM (`IMMDeviceEnumerator`, `IPolicyConfig`, `IAudioSessionManager2`) | Troca automática de saída de áudio (Headset ↔ Caixa de Som) + microfone opcional ao abrir jogos ou entrar em calls de voz do Discord (`EDataFlow.Capture`), com carência de ~5s. |
| `SensitivityLabService.cs` | Matemática pura | `cm/360°`, `eDPI`, conversão `cm/360°` vs `MDH 0%` entre 7 FPS, detector de pixel skipping, fator esticado (`k`, `m_yaw`), `Focal Length 0%` (ADS) e motor PSA (7 rodadas). |
| `RawMouseLabService.cs` | `user32.dll` (`RegisterRawInputDevices`, `GetRawInputData`, `SystemParametersInfo`) | Leitura direta de hardware (`WM_INPUT`, `Flags = 0`, buffer reutilizável zero-alocação para 4K/8K): Polling Rate + Jitter P99 + Sparkline, DPI Real por tecla `Espaço`, Ângulo da Pegada, Aceleração Oculta e auditoria `6/11`. |
| `EcoQosService.cs` | `kernel32.dll` (`SetProcessInformation` `ProcessPowerThrottling`, `SetThreadExecutionState`) | Modo Eficiência (EcoQoS / E-Cores) em apps de fundo sem fechá-los e guarda de tela acordada jogando no controle. |
| `CpuTopologyService.cs` | `kernel32.dll` (`GetLogicalProcessorInformationEx`, `SetProcessAffinityMask`) | Detecta P-Cores/E-Cores e grupos L3 Multi-CCD; isola **exclusivamente** apps da lista branca de fundo nos núcleos secundários durante o Modo Game e restaura ao sair. |
| `ForensicBlackBoxService.cs` | `kernel32.dll` (`GetSystemTimes`), `GlobalMemoryStatusEx`, `Ping` | Caixa-Preta pós-partida ultraleve (intervalo de 3s, sem `DriveInfo`, sem handles em jogos) que registra picos de CPU, RAM e rede. |
| `SetupGuardianService.cs` | Registro + `EnumDisplaySettingsW` + `SystemParametersInfo` | Snapshot do Setup Ideal (Hz, ponteiro `6/11`, Game DVR, Modo de Jogo, Fast Startup, GPOs, TRIM) com detecção de resets do Windows Update e restauração em 1 clique. |
| `SystemDiagnosticsService.cs` | `EnumDisplaySettingsW`, `GetSystemFirmwareTable('RSMB')`, `SHFileOperationW`, `GetSystemPowerStatus` | Check-up Gamer somente leitura, Top 5 RAM, Arquivos Grandes (> 250 MB → Lixeira) e Ponto de Restauração (`Checkpoint-Computer`). |
| `BenchmarkAndXRayService.cs` | `Stopwatch.GetTimestamp`, `NetworkInterface`, `Ping` | Termômetro de Fluidez (Jitter), Raio-X de Rede (alerta cabo `100 Mbps`, Jitter, Perda) e Zefir Score (Antes vs. Depois). |
| `CleanerService.cs` | `shell32.dll` (`SHQueryRecycleBin`, `SHEmptyRecycleBin`) | Limpeza segura com proteção 24h, skip de apps abertos e exclusão permanente de caches de GPU/jogos e `Prefetch`. |
| `StartupService.cs` | Registro `StartupApproved\Run` | Gerenciador nativo de inicialização com proteção de Defender, anti-cheats, drivers e periféricos. |
| `TweaksService.cs` | Registro + `SystemParametersInfo` + `SendMessageTimeout` + `netsh`/`ipconfig` | Ajustes seguros reversíveis do Windows, `TCPNoDelay`, DNS rápido (filtrando VPNs) e Teste de Ping. |
| `AdvancedTweaksService.cs` | `powrprof.dll`, `ntdll.dll` (`NtSetSystemInformation`, `NtSetTimerResolution`), `advapi32.dll`, Registro `Policies` | 21 opções avançadas (12 Power User + 6 Políticas GPO + 3 Manutenção), todas sob modal obrigatório de benefícios e malefícios. |
| `EcosystemSyncService.cs` | `EventWaitHandle`, CLI (`MSIAfterburner.exe`, `FanControl.exe`, `winget.exe`) | Ponte opcional `Zefir ↔ Mixers`, troca de perfis Afterburner/FanControl, detector OBS+RTSS e atualizador sob demanda `winget`. |
| `SystemHealthService.cs` | `CreateToolhelp32Snapshot`, `QueryFullProcessImageName`, `SHQueryUserNotificationState`, `GlobalMemoryStatusEx`, `EmptyWorkingSet` | Polling ultraleve de processos, detecção universal de tela cheia D3D, telemetria RAM/Disco e trim de memória blindado. |
| `WindowsThemeService.cs` | `SetWindowCompositionAttribute` (`ACCENT_ENABLE_BLURBEHIND = 3`), DWM | Cor de destaque do Windows, blur compatível com 144Hz–240Hz sem stall do DWM, autostart e elevação Admin. |
| `SettingsService.cs`, `ActivityLogService.cs`, `HotkeyService.cs`, `TrayService.cs`, `IconService.cs`, `UpdateService.cs` | Win32 / JSON / GitHub Releases API | Persistência/migração/backup de configurações, histórico em `%APPDATA%\Zefir\history.json`, atalhos globais, bandeja, ícones e auto-update com cache-buster. |

---

## 3. Contrato de Sincronização Opcional `Zefir ↔ Mixers`

Para manter o **Zefir** e o **[Mixers](https://github.com/eduardoclemes1-tech/mixers)** em repositórios **100% independentes**:

- **Arquivo de estado:** `%APPDATA%\Zefir\mixers-bridge.json`
- **Sinal Win32 (0% CPU polling):** `EventWaitHandle` nomeado `Zefir_Mixers_Bridge_Event_v1`
- **Payload JSON:**
  ```json
  {
    "GameModeActive": true,
    "ActiveGameProcess": "cs2",
    "DuckBackgroundPercent": 20,
    "TimestampUtc": "2026-12-16T12:00:00Z",
    "SenderPid": 12345
  }
  ```
- **Resiliência:** se o Mixers não estiver instalado, o Zefir apenas escreve o JSON pequeno sem erro; se o Zefir não estiver instalado, o Mixers aguarda em repouso absoluto (`0% CPU`); se o Zefir encerrar inesperadamente durante o Modo Game, o Mixers verifica `SenderPid` e restaura os volumes originais automaticamente.

---

## 4. Matriz de Segurança Anti-Cheat & Hardening

| Regra de Blindagem | Como é Garantida no Código |
|---|---|
| **Zero injeção / memória / kernel** | Nenhuma DLL injetada, nenhum `ReadProcessMemory`/`WriteProcessMemory`, nenhum driver `.sys`. |
| **Zero hook global de input** | `RawMouseLabService` e `AutoSensWizardWindow` usam `WM_INPUT` com `Flags = 0` (exclusivo da janela em foco) e removem o registro (`RIDEV_REMOVE`) ao sair. |
| **Zero toque em processos de jogos/anti-cheat** | `EcoQosService` e `CpuTopologyService` operam estritamente na lista branca de apps de fundo (`BackgroundBloatProcesses`) e bloqueiam `ProtectedProcesses`, `WatchedGameProcesses`, OBS, Discord e Session 0. |
| **Zero manipulação de caches de jogos/GPU** | Categorias `gpu_shaders` e `Windows\Prefetch` removidas permanentemente do `CleanerService`. |
| **Proteção de tela cheia & DWM** | `SHQueryUserNotificationState` pausa scans/auto-clean/Standby purge durante jogos; `OsdWindow` usa `WS_EX_NOACTIVATE` e suprime em FSE; `WindowsThemeService` usa `ACCENT_ENABLE_BLURBEHIND (3)` para fluidez em monitores 144Hz–240Hz. |
| **Detecção de Discord sem Registro sensível** | `AudioSwitchService` usa sessões de captura ativas do Core Audio (`IAudioSessionManager2`) + `CreateToolhelp32Snapshot`, sem tocar na memória do Discord nem no `ConsentStore`. |
