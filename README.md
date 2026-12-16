# Zefir ⚡

<div align="center">

![Version](https://img.shields.io/badge/version-v3.3.0-0078D4)
![License](https://img.shields.io/badge/license-MIT-green.svg)
![.NET 8](https://img.shields.io/badge/.NET_8-WPF_Native-512BD4?logo=dotnet&logoColor=white)
![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6?logo=windows&logoColor=white)
![Anti-Ban Safe](https://img.shields.io/badge/Anti--Cheat_Safe-Zero_Inje%C3%A7%C3%A3o-10B981)
![Reversible](https://img.shields.io/badge/100%25_Revers%C3%ADvel-Zero_Bloat-0EA5E9)

**Suite nativa tudo-em-um para jogadores e usuários exigentes no Windows 10 e Windows 11: Modo Game, Auto-Stretch real por jogo, Troca Automática de Áudio (Jogos & Discord), Calibração Automática de Sensibilidade, Diagnóstico Forense e Limpador Inteligente — em um único `.exe` C# + WPF (`.NET 8`) sem dependências pesadas.**

[⬇️ Download](#-download-para-windows) • [📘 Guia Completo](GUIA_COMPLETO.md) • [🧱 Arquitetura & Segurança](docs/ARQUITETURA_E_SEGURANCA.md) • [📋 Changelog](CHANGELOG.md)

</div>

---

## ⬇️ Download para Windows

Escolha a opção que preferir (sempre baixa a versão mais recente):

- 🚀 **[Baixar Zefir-Setup.exe (Recomendado — Instalador oficial Windows)](https://github.com/eduardoclemes1-tech/zefir/releases/latest/download/Zefir-Setup.exe)** — instala sem pedir Admin, cria atalho no **Menu Iniciar** e **Área de Trabalho** e aparece no **Painel de Controle / Aplicativos Instalados** para desinstalação limpa.
- ⚡ **[Baixar Zefir.exe (Portátil — 1 clique, sem instalar)](https://github.com/eduardoclemes1-tech/zefir/releases/latest/download/Zefir.exe)**
- 📦 **[Baixar Zefir-Windows.zip](https://github.com/eduardoclemes1-tech/zefir/releases/latest/download/Zefir-Windows.zip)**
- 📋 [Ver todas as versões (Releases)](https://github.com/eduardoclemes1-tech/zefir/releases)

---

## 📚 Documentação do Projeto

| Documento | Para quem é | Conteúdo |
|---|---|---|
| [**`GUIA_COMPLETO.md`**](GUIA_COMPLETO.md) | Usuários | Checklist de 5 minutos, explicação de cada aba/botão e FAQ de solução rápida |
| [**`docs/ARQUITETURA_E_SEGURANCA.md`**](docs/ARQUITETURA_E_SEGURANCA.md) | Desenvolvedores & Curiosos | Mapa de todos os serviços, APIs Win32/COM, ponte `Zefir ↔ Mixers` e matriz anti-cheat |
| [**`CHANGELOG.md`**](CHANGELOG.md) | Todos | Histórico detalhado de cada versão (`v1.0.0` até `v3.3.0`) |
| [**`IA_MEMORY.md`**](IA_MEMORY.md) | Manutenção & IA | Memória técnica, regras de ouro e histórico consolidado do projeto |

---

## 🛡️ Regras de Ouro & Segurança Anti-Cheat

O **Zefir** foi construído para **nunca comprometer sua conta, seus jogos nem a estabilidade do Windows**:
- **Zero injeção de DLL, zero driver de kernel, zero hook global de mouse/teclado e zero leitura/escrita em memória de jogos** (100% compatível com Vanguard, EasyAntiCheat, BattlEye, VAC, Ricochet, EA AntiCheat e FACEIT AC).
- **Nunca toca em caches de jogos nem de shaders de GPU** (`D3DSCache`, `DXCache`, `GLCache`) nem no `Windows\Prefetch`.
- **100% reversível e sob escolha do usuário:** toda opção avançada exige confirmação em um **modal educativo** detalhando *o que faz*, *benefícios reais* e *malefícios/riscos* antes de aplicar.
- **0% CPU ocioso e DWM liso em 144Hz–240Hz:** polling ultraleve via `CreateToolhelp32Snapshot`, planos de energia nativos via `powrprof.dll` (zero `powercfg.exe`), blur DWM otimizado (`ACCENT_ENABLE_BLURBEHIND`) e pausa total de rotinas pesadas durante jogos/tela cheia.

---

## ✨ Os 5 Módulos do Zefir (`v3.3.0`)

### ⚡ 1. Turbo, Auto-Stretch, Áudio Automático, Auto-Vibrance & Auto-ISLC
- **🖥️ Auto-Stretch Real por Jogo (FPS):** no topo da aba Turbo, com **4 resoluções pré-definidas em 1 clique** (`Nativa`, `4:3 Nítida`, `4:3 Clássica Pro`, `Ultra Esticada`), seletor de jogo, teste seguro de **10 segundos** (reversão automática), **Atalho Global (Esticada ↔ Nativa)**, **Verificador de Prontidão Valorant (`GameUserSettings.ini`) & CS2 (`cs2_video.txt`)** (somente leitura) e restauração **somente ao fechar o jogo** (Alt+Tab instantâneo sem piscar em Janela Sem Borda).
- **🎧 Troca Automática de Áudio (Jogos & Calls de Voz):** alterna automaticamente entre **Headset** e **Caixa de Som** (+ microfone opcional) via Windows Core Audio COM (`IPolicyConfig` + `IAudioSessionManager2`). Muda para o Fone ao abrir um jogo **ou entrar em call no Discord / PTB / Canary / Vesktop / ArmCord / TeamSpeak**, mantém o Fone enquanto qualquer um dos dois estiver ativo (carência de ~5s), respeita se você já estava no fone manualmente, atualiza Plug & Play automaticamente (`WM_DEVICECHANGE`), alerta sobre microfones **Bluetooth Hands-Free** e tem **Atalho Global** dedicado.
- **🎨 Saturação de Cores / Auto-Vibrance + Catálogo Pro Players:** aplica Digital Vibrance nativamente via **NVIDIA NVAPI (`nvapi64.dll`)** ou **AMD ADL (`atiadlxx.dll`)** ao abrir jogos e restaura ao fechar — com catálogo pronto de **Pro Players** (`Padrão 50%`, `NiKo 60%`, `FalleN 70%`, `Competitivo 75%`, `Shroud/ScreaM 85%`, `TenZ 100%`), ajuste fino e preview ao vivo.
- **🧠 Auto-ISLC (Guardião Automático de RAM Standby):** purga automaticamente o cache Standby ocioso do Windows durante partidas longas sempre que a RAM livre cair abaixo de `1,5 GB` (cooldown de 2 min, zero toque em processos de jogos — sem botões manuais poluindo a interface).
- **🔔 Notificações Flutuantes Empilhadas (OSD estilo Mixers):** até 4 avisos simultâneos com barra lateral colorida por categoria, visíveis em jogos Janela Sem Borda sem roubar foco (`WS_EX_NOACTIVATE`).
- **🎭 Orquestrador de 4 Cenários** *(no painel ou clique direito na bandeja)*: **Competitivo**, **Streamer** (OBS/Discord 100% blindados), **Foco / Trabalho** e **Silencioso / Economia**.
- **🧠 EcoQoS & Isolamento de E-Cores / CCD Secundário** (*Process Lasso Reverso*): direciona apenas apps comuns da sua lista branca de fundo para E-Cores/CCD secundário sem fechar suas abas — **nunca toca no processo do jogo**.
- **🕵️ Caixa-Preta Forense Pós-Partida:** registra métricas globais do Windows durante a partida (zero DLL/handles em jogos) e exibe ao sair um relatório de gargalos de CPU, RAM e rede com botão `+ EcoQoS` em 1 clique.
- **🛡️ Guardião de Setup (Anti-Reset):** salva um snapshot do seu setup ideal (Hz do monitor, ponteiro `6/11`, Game DVR, Modo de Jogo, Fast Startup, GPOs e TRIM) e alerta se uma atualização do Windows resetar algo.
- **🩺 Check-up Gamer & Top 5 RAM:** diagnóstico somente leitura (Monitor Hz, RAM SMBIOS/XMP, SSD, TRIM, GPU MSI, HAGS, HVCI, OBS/RTSS, Uptime) + listagem dos 5 maiores consumidores de RAM com processos críticos protegidos.

### 🎯 2. Mira & Calibração de Sensibilidade (3 Sub-Abas)
- **Guardião 1:1 do Mouse no Windows:** verifica e corrige em 1 clique o ponteiro para `6/11` e aceleração `OFF`.
- **✨ Fácil — Calibração Automática 1:1 (~35s, Tela Cheia):** assistente interativo dentro do próprio Zefir (`AutoSensWizardWindow`) com **escala angular 1:1 real do monitor** e confinamento seguro de cursor (`ClipCursor`), testando alvos médios, ajuste fino e tracking determinístico **sem mexer na DPI do mouse**, com diagnóstico completo de *overshoot/undershoot*.
- **🔄 Outros Jogos:** conversão exata entre **Valorant, CS2, Apex Legends, Fortnite, CoD/Warzone, Overwatch 2 e Rainbow Six** (`cm/360°` ou `MDH 0%`) com cópia em 1 clique + matemática de tela esticada, anti *pixel skipping* e ADS/Zoom.
- **⚙️ Avançado (`WM_INPUT` restrito à janela — zero hook global):** Medidor de Polling Rate **4K/8K zero-alloc (Jitter P99 + Estabilidade % + Sparkline)**, Calibrador de **DPI Real** acionado por tecla `Espaço` (10/20/30 cm), **Ângulo da Pegada**, **Detector de Aceleração Oculta**, **Assistente PSA** (7 rodadas com Empate/Desfazer) e **Mini Arena de Diagnóstico (25s)** (mede *Overshoot* vs. *Undershoot*).

### 🧹 3. Limpeza Inteligente & Arquivos Grandes
- Limpa `%TEMP%` (proteção de 24h), `Windows\Temp`, cache de navegadores (**mantém logins e cookies**), cache de apps Electron (pulando apps abertos), crash dumps, Lixeira e cache antigo do Windows Update — **pausado automaticamente durante jogos/tela cheia**.
- **Analisador de Arquivos Grandes (> 250 MB):** encontra arquivos pesados em `Downloads`, `Vídeos`, `Documentos` e `Área de Trabalho` para abrir a pasta ou enviar com segurança para a Lixeira.

### 🚀 4. Gerenciador de Boot Protegido
- Alterna programas de inicialização usando o mecanismo oficial `StartupApproved` do Windows (exibindo o ícone real de cada `.exe`) e bloqueando desativação acidental de Windows Defender, anti-cheats, drivers de vídeo/áudio e suítes de periféricos.

### 🛠️ 5. Windows, Políticas GPO, Rede & Benchmarks
- **Ajustes Reversíveis + Ponto de Restauração em 1 clique:** Xbox Game DVR, Modo de Jogo, aceleração do mouse, `TCPNoDelay` (Nagle), apps em segundo plano, Modo Visual Leve e sugestões da UI.
- **Modo Avançado (21 opções com filtros `Todos | Jogos & HW | Políticas GPO | Manutenção`):**
  - *Jogos & HW:* HVCI/VBS, HAGS, Modo MSI da GPU, MPO, Core Parking (`CPMINCORES`), Suspensão USB, Economia PCIe (ASPM), Fast Startup, Timer 0,5 ms no Modo Game, Energia Automática Tomada/Bateria, `WSearch` e `SysMain`.
  - *6 Políticas de Grupo Oficiais (`Policies`):* bloquear sobrescrita de drivers pelo Windows Update, bloquear reinício automático logado, desativar Widgets WebView2, desativar Copilot, bloquear bloatware promocional e telemetria mínima segura.
  - *Manutenção Real:* Purga sob demanda de Memória Standby, `ReTRIM` no SSD e reparo `DISM + SFC`.
- **🌐 Rede, Fluidez & Zefir Score:** Flush DNS, Cloudflare `1.1.1.1`, Google `8.8.8.8`, **Raio-X de Rede** (alerta de cabo capado em `100 Mbps`, Jitter, Perda de Pacotes e sparkline), **Termômetro de Fluidez**, **Zefir Score (Antes vs. Depois)** e **Atualizador `winget`** sob demanda.

### 🔗 Ecossistema Opcional (Sem Dependências)
- **Ponte local `Zefir ↔ Mixers`:** integra-se opcionalmente ao [Mixers](https://github.com/eduardoclemes1-tech/mixers) (`v2.3.0+`) para reduzir mídia de fundo no Modo Game e restaurar ao sair — ambos continuam **100% independentes**.
- **MSI Afterburner & FanControl:** troca automática opcional de perfis via CLI ao entrar/sair de jogos.
- **Perfis individuais por jogo**, **Backup Exportar/Importar `.json`**, **Histórico visual** e **Auto-Update** via GitHub Releases.

---

<details>
<summary>🛠️ Para desenvolvedores (compilar localmente com .NET 8)</summary>

```powershell
git clone https://github.com/eduardoclemes1-tech/zefir.git
cd zefir
dotnet build ZefirWpf/Zefir.csproj
```

Para gerar `dist\Zefir.exe` (single-file `win-x64`), execute `build_windows.bat`.

</details>

## 📄 Licença

Distribuído sob a licença **MIT**. Veja o arquivo [`LICENSE`](LICENSE) para mais detalhes.
