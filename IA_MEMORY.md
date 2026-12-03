# IA_MEMORY — Zefir ⚡

> Arquivo de memória persistente para sessões de desenvolvimento com IA (sincronizado via GitHub entre máquinas).
> Sempre leia este arquivo no início da sessão e atualize o histórico ao encerrar mudanças relevantes.

## 1. Visão Geral do Projeto
- **Nome:** Zefir
- **Repositório:** `https://github.com/eduardoclemes1-tech/zefir`
- **Plataforma:** Windows 10 e Windows 11 (`win-x64`, 100% nativo)
- **Stack:** C# + WPF (`.NET 8`, `net8.0-windows10.0.19041.0`), zero dependências NuGet pesadas, single-file self-contained (`Zefir.exe`)
- **Identidade visual:** Vidro fosco Acrylic real (`SetWindowCompositionAttribute`), cantos retos/clean, cor automática sincronizada com o Windows (`AccentColor`), atalho global (`Ctrl+Alt+Z`), System Tray e Auto-Update via GitHub Releases.
- **Versão atual:** `v1.1.1` (tag `v1.1.1`, commit `a49753c`)

## 2. Arquitetura (`ZefirWpf/`)
- `App.xaml` / `App.xaml.cs` — Instância única (reabre janela existente no 2º clique), handler global de erros, versão do app (`AppVersion`).
- `MainWindow.xaml` / `MainWindow.xaml.cs` — Interface principal com os 4 módulos + aba de Ajustes + integração com OSD, Tray e Hotkey.
- `Controls/OsdWindow.cs` — Aviso flutuante click-through com guarda para jogos em Fullscreen Exclusive (FSE).
- `Controls/ThinSliderControl.cs` — Slider fino nativo GPU.
- `Models/OptimizerModels.cs` — Modelos de dados dos módulos.
- `Services/`:
  - `GameModeService.cs` — Modo Game/Turbo (plano de energia Alto Desempenho reversível, prioridade `AboveNormal` segura para jogos, encerramento seguro de apps em segundo plano).
  - `CleanerService.cs` — Limpeza inteligente (`%TEMP%` com proteção 24h, `Windows\Temp`, Shaders de GPU, cache de navegadores/Electron sem apagar senhas/cookies, logs, Windows Update, Lixeira) com agendamento automático.
  - `StartupService.cs` — Gerenciador de inicialização nativo via `StartupApproved` com proteção de itens críticos de boot.
  - `TweaksService.cs` — Ajustes reversíveis do Windows (Xbox Game DVR, Modo de Jogo, aceleração do mouse, Modo Visual Leve, telemetria/background apps) + Flush DNS / Cloudflare / Google / Automático com filtro de VPN.
  - `SystemHealthService.cs` — Telemetria de RAM/Disco e `EmptyWorkingSet` protegido.
  - `SettingsService.cs` — Persistência e migração de configurações em `%APPDATA%\Zefir`.
  - `WindowsThemeService.cs` — Cor de destaque do Windows, Acrylic, autostart e área útil.
  - `HotkeyService.cs`, `TrayService.cs`, `IconService.cs`, `UpdateService.cs`.

## 3. Regras de Ouro & Hardening (NUNCA regredir!)
1. **100% reversível e zero risco ao sistema:** todo tweak/plano de energia deve restaurar o estado original.
2. **Proteção de processos críticos:** `EmptyWorkingSet` nunca pode tocar em DWM, drivers de GPU ou processos anti-cheat.
3. **Proteção durante jogos:** não limpar cache de shaders de GPU enquanto houver jogo ativo; guardar OSD em Fullscreen Exclusive (FSE); usar prioridade `AboveNormal` (evitar `High`/`Realtime`).
4. **Proteção de apps ativos na limpeza:** pular caches de navegadores/apps Electron em uso para evitar corrupção ou falhas.
5. **Proteção de rede e boot:** filtrar interfaces de VPN ao alterar DNS; proteger entradas críticas de boot no `StartupService`.
6. **Build & Release:** `.github/workflows/build-windows.yml` compila automaticamente `Zefir.exe` e `Zefir-Windows.zip` em `windows-latest` e publica Release ao subir tags `v*`.

## 4. Histórico de Versões
- **`v1.0.0`** (2026-11-27): Release inicial — Modo Game, Smart Cleaner, Startup Manager, Windows Tweaks, Acrylic UI e Auto-Update.
- **`v1.0.1`** (2026-11-28): Inicialização do `TrayService` antes do `ApplyTheme` e reabertura da janela ao abrir uma segunda instância.
- **`v1.1.0`** (2026-11-28): Proteção de DWM/GPU/anti-cheat no `EmptyWorkingSet`, bloqueio de limpeza de shaders durante jogos e prioridade segura `AboveNormal`.
- **`v1.1.1`** (2026-11-28): Deep system hardening (migração de settings, guarda FSE no OSD, skip de cache de apps ativos, filtro de VPN no DNS, proteção de boot).

## 5. Sessão Atual (2026-12-03)
- Repositório clonado e verificado em `main` (`v1.1.1`), `IA_MEMORY.md` criado e sincronizado no GitHub.
- Aguardando próximas tarefas da sessão.
