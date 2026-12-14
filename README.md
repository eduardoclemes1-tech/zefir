# Zefir ⚡

<div align="center">

![License](https://img.shields.io/badge/license-MIT-green.svg)
![.NET 8](https://img.shields.io/badge/.NET_8-WPF_Native-512BD4?logo=dotnet&logoColor=white)
![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6?logo=windows&logoColor=white)
![Anti-Ban Safe](https://img.shields.io/badge/Anti--Cheat_Safe-Zero_Inje%C3%A7%C3%A3o-10B981)
![Reversible](https://img.shields.io/badge/100%25_Revers%C3%ADvel-Zero_Bloat-8B5CF6)

**Otimizador avançado, orquestrador de cenários, diagnóstico forense e limpador inteligente 100% nativo para Windows 10 e Windows 11, desenvolvido em C# + WPF (.NET 8) com vidro fosco Acrylic real, APIs nativas Win32 e foco absoluto em segurança para jogos.**

</div>

---

## ⬇️ Download para Windows

Escolha a opção que preferir (sempre baixa a versão mais recente):

- 👉 **[Baixar Zefir.exe (recomendado — 1 clique, sem instalar nada)](https://github.com/eduardoclemes1-tech/zefir/releases/latest/download/Zefir.exe)**
- 📦 **[Baixar Zefir-Windows.zip](https://github.com/eduardoclemes1-tech/zefir/releases/latest/download/Zefir-Windows.zip)**
- 📋 [Ver todas as versões (Releases)](https://github.com/eduardoclemes1-tech/zefir/releases)

---

## 🛡️ Regras de Ouro & Segurança Anti-Cheat

O **Zefir** foi projetado para **nunca comprometer sua conta, seus jogos nem a estabilidade do Windows**:
- **Zero injeção de DLL, zero driver de kernel, zero leitura/escrita na memória de jogos** (100% compatível com Vanguard, EasyAntiCheat, BattlEye, VAC, Ricochet, EA AntiCheat e FACEIT AC).
- **Nunca toca em caches de jogos nem de shaders de GPU** (`D3DSCache`, `DXCache`, `GLCache`) nem no `Windows\Prefetch`.
- **100% reversível e sob escolha do usuário:** toda opção avançada exige confirmação em um **modal educativo** explicando claramente *o que faz*, *benefícios reais* e *malefícios/riscos* antes de aplicar.
- **0% CPU ocioso:** polling ultraleve via `CreateToolhelp32Snapshot` e planos de energia nativos via `powrprof.dll` (zero processos `powercfg.exe`).

---

## ✨ O que o Zefir v2.0 faz

### ⚡ 1. Modo Game, 4 Cenários & Diagnóstico Inteligente
- **Orquestrador de 4 Cenários** (no painel ou direto pelo clique direito na bandeja): **Competitivo**, **Streamer** (OBS/Discord 100% blindados), **Foco / Trabalho** e **Silencioso / Economia**.
- **Desbloqueio automático do plano Desempenho Máximo** via `powrprof.dll` + detecção universal de jogos em Tela Cheia Direct3D (`SHQueryUserNotificationState`).
- **Modo Eficiência (EcoQoS / E-Cores)** e **Isolamento Inteligente de E-Cores / CCD Secundário** (*Process Lasso Reverso*): isola apenas apps comuns da sua lista branca de fundo nos núcleos secundários durante o jogo — **nunca toca no processo do jogo**.
- **🖥️ Auto-Stretch Real por Jogo (FPS):** troca temporariamente a resolução do Windows (`ChangeDisplaySettingsExW`) para resoluções esticadas reais do seu monitor (`4:3`, `5:4`, `1:1`, `16:10` no máximo de Hz) ao abrir o jogo e **restaura apenas ao fechar o jogo** (Alt+Tab instantâneo sem piscadas em Janela Sem Borda), com teste seguro de 10s (reversão automática) e guia de escala NVIDIA/AMD.
- **🕵️ Caixa-Preta Forense Pós-Partida:** monitora métricas globais do Windows durante o jogo (sem injeção/overlay) e gera ao final da partida um relatório apontando picos de CPU, RAM ou rede + botão 1 clique para mover o app culpado para EcoQoS.
- **🛡️ Guardião de Setup (Anti-Reset):** salva um snapshot do seu setup ideal (Hz do monitor, Game DVR, Modo de Jogo, Fast Startup, GPOs) e avisa se uma atualização do Windows resetar algo, restaurando em 1 clique.
- **Check-up Gamer do PC (somente leitura):** verifica Taxa do Monitor (Hz reais vs. máximos suportados), frequência da RAM via SMBIOS (alerta de XMP/EXPO), espaço do SSD, TRIM, Modo MSI da GPU, HAGS, HVCI, OBS/RTSS e Uptime real do Windows.
- **Top 5 Consumo de RAM:** lista apps consumindo memória agora com bloqueio total para processos do sistema e jogos.

### 🎯 2. Laboratório Matemático de Mira & Sensibilidade (Nova Aba `🎯 Mira`)
- **Calibração 1:1 do Windows:** verifica e corrige em 1 clique ponteiro `6/11` + aceleração `OFF`.
- **Calculadora Universal (`cm/360°`) & Anti Pixel-Skipping:** conversão exata entre **Valorant, CS2, Apex, Fortnite, CoD, Overwatch 2 e Rainbow Six**, detector de *pixel skipping*, sugestão de `1600 DPI` equivalente e matemática de tela esticada + zoom `Focal Length 0%`.
- **Assistente PSA (Busca Binária em 7 Rodadas):** converge matematicamente (±1%) para sua sensibilidade ideal com base no seu mousepad.
- **Laboratório `Raw Input` (apenas na janela do Zefir — zero hook global):** medidor de **Polling Rate (Hz)** ao vivo e **Calibrador de DPI Real (10 cm)** com correção de desvio do sensor.

### 🧹 3. Limpeza Inteligente & Arquivos Grandes
- Limpa `%TEMP%` (com proteção de 24h), `Windows\Temp`, cache de navegadores (**sem apagar logins ou cookies**), cache de apps Electron (Discord, Spotify, VS Code — pulando apps abertos), crash dumps, Lixeira e cache antigo do Windows Update.
- **Pausa automática total** sempre que houver qualquer jogo ou aplicativo em tela cheia rodando.
- **Analisador de Arquivos Grandes (> 250 MB):** encontra arquivos pesados em `Downloads`, `Vídeos`, `Documentos` e `Área de Trabalho` para você escolher abrir a pasta ou enviar com segurança para a Lixeira.

### 🚀 3. Gerenciador de Boot Protegido
- Usa o mecanismo oficial `StartupApproved` do Windows (igual ao Gerenciador de Tarefas), exibindo o ícone real de cada `.exe` e protegendo automaticamente Windows Defender, anti-cheats, drivers de vídeo/áudio e suítes de periféricos.

### 🛠️ 4. Windows, Políticas GPO, Rede & Benchmarks
- **Ajustes Seguros Reversíveis:** Xbox Game DVR, Modo de Jogo, aceleração do mouse (1:1), otimização TCP (Nagle), apps em segundo plano, Modo Visual Leve (preservando Acrylic) e sugestões da UI.
- **Ponto de Restauração do Windows em 1 clique** antes de testar ajustes avançados.
- **Modo Avançado (Power User & Políticas GPO)** com filtros rápidos (`Todos | Jogos & HW | Políticas GPO | Manutenção`) e modal obrigatório de benefícios/malefícios:
  - **Hardware & Desempenho:** HVCI/VBS, HAGS, Modo MSI da GPU, MPO, Core Parking (`CPMINCORES`), Suspensão Seletiva de USB, Economia PCIe (ASPM), Fast Startup, Timer 0,5 ms exclusivo do Modo Game, Energia Automática Tomada/Bateria, `WSearch` e `SysMain`.
  - **6 Políticas de Grupo Oficiais (`Policies`):** impedir Windows Update de sobrescrever drivers de GPU, bloquear reinício automático com usuário logado, desativar Widgets WebView2, desativar Copilot, bloquear bloatware automático e telemetria mínima segura.
  - **Manutenção Real:** Purga sob demanda de Memória Standby (`NtSetSystemInformation`), `ReTRIM` no SSD e reparo `DISM + SFC`.
- **🌐 Raio-X de Rede Gamer & DNS Rápido:** Flush DNS, Cloudflare `1.1.1.1`, Google `8.8.8.8`, detecção automática de **cabo Ethernet capado em 100 Mbps**, medição de Jitter + Perda de Pacotes (Roteador vs. Internet) e gráfico sparkline ao vivo.
- **📈 Termômetro de Fluidez (Jitter) & 🏆 Zefir Score:** mede o jitter real do agendador do Windows e compara sua pontuação **Antes vs. Depois** com números reais.
- **Atualizador de Apps & Runtimes (`winget`):** verifica e atualiza Visual C++, Discord, OBS e navegadores sob demanda.

### 🔗 5. Ecossistema Opcional (Sem Dependências)
- **Sincronização opcional `Zefir ↔ Mixers`:** integra-se ao [Mixers](https://github.com/eduardoclemes1-tech/mixers) (`v2.3.0+`) via ponte local para reduzir automaticamente o volume de navegadores/música no Modo Game e restaurar ao sair — **ambos os programas continuam 100% independentes**.
- **MSI Afterburner & FanControl:** troca automática opcional de perfis de GPU/ventoinha via CLI ao entrar e sair de jogos.
- **Perfis individuais por jogo**, **Backup Exportar/Importar `.json`** e **Histórico visual de ações**.

---

<details>
<summary>🛠️ Para desenvolvedores (compilar localmente com .NET 8)</summary>

```powershell
git clone https://github.com/eduardoclemes1-tech/zefir.git
cd zefir
dotnet build ZefirWpf/Zefir.csproj
```

Para gerar `dist\Zefir.exe`, execute `build_windows.bat`.

</details>

## 📄 Licença

Distribuído sob a licença **MIT**. Veja o arquivo [`LICENSE`](LICENSE) para mais detalhes.
