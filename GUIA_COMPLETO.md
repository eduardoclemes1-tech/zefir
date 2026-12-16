# Guia Completo do Zefir `v3.0.0` (+ Mixers `v2.3.0`) ⚡🎯

> Manual prático e atualizado de todos os recursos do **Zefir `v3.0.0`** — do setup inicial em 5 minutos até os recursos avançados e solução rápida de dúvidas.

---

## 1. Downloads & Atualização

Os dois projetos ficam em repositórios **100% independentes** e possuem auto-update integrado:

- **Zefir `v3.0.0`** *(Otimizador, Auto-Stretch, Auto-Vibrance Pro, Auto-ISLC, Áudio Automático, Notificações OSD & Laboratório de Mira)*:
  - 👉 **[Baixar Zefir.exe (mais recente)](https://github.com/eduardoclemes1-tech/zefir/releases/latest/download/Zefir.exe)**
  - 📋 [Release v3.0.0](https://github.com/eduardoclemes1-tech/zefir/releases/tag/v3.0.0) *(ou clique em **Atualizações** nos Ajustes do Zefir)*
- **Mixers `v2.3.0`** *(Mixer de Áudio Acrylic — opcional e 100% independente)*:
  - 👉 **[Baixar Mixers.exe (mais recente)](https://github.com/eduardoclemes1-tech/mixers/releases/latest/download/Mixers.exe)**
  - 📋 [Release v2.3.0](https://github.com/eduardoclemes1-tech/mixers/releases/tag/v2.3.0)

---

## 2. Checklist Rápido de Configuração (5 Minutos) ✅

1. **Garanta a escala "Tela Inteira" no driver da GPU** *(só faz 1 vez)*:
   - **NVIDIA:** Painel de Controle NVIDIA → *Ajustar o tamanho e a posição da área de trabalho* → **Tela inteira** → *Executar escala em:* **GPU** → marque **Substituir o modo de escala definido por jogos e programas**.
   - **AMD:** AMD Adrenalin → *Jogos* → *Tela* → *Escala de GPU:* **Ativado** → *Modo de escala:* **Painel Completo**.
2. **Ative o Auto-Stretch em 1 clique** *(topo da aba `⚡ Turbo`)*:
   - Escolha o jogo em **`Para o jogo:`** (ex.: `Valorant`, `CS2`, `Fortnite` ou `Todos os jogos FPS`).
   - Clique em uma das **4 resoluções pré-definidas** (`🖥️ Nativa`, `🎯 4:3 Nítida`, `🔥 4:3 Clássica Pro`, `⚡ Ultra Esticada`).
   - Clique em **`Verificar`** para conferir se o Valorant/CS2 está pronto (sem barras pretas) e jogue em **Janela Sem Borda** — o **Alt+Tab fica instantâneo sem piscar** e a resolução nativa volta sozinha ao fechar o jogo!
3. **Configure a Troca Automática de Áudio (Jogos & Discord)** *(aba `⚡ Turbo`)*:
   - No card **🎧 Troca Automática de Áudio**, escolha seu **Fone/Headset (para jogos e calls)** e sua **Caixa de Som (para o desktop)** (+ microfone opcional).
   - Ative **"Trocar para o fone ao abrir jogo"** e **"Trocar para o fone em call do Discord"**.
   - **Importante no Discord:** vá em *Configurações → Voz e Vídeo* e deixe **Dispositivo de Entrada** e **Dispositivo de Saída** em **`Padrão`** para acompanhar as trocas do Zefir automaticamente!
4. **Calibre sua sensibilidade em ~35s** *(aba `🎯 Mira`)*:
   - Se a barra do topo estiver amarela, clique em **`Corrigir Mouse (1 clique)`** (`6/11` + aceleração OFF).
   - Em **`✨ Fácil`**, selecione seu jogo, informe a **DPI** que você já usa e clique em **`✨ Achar minha Sensibilidade Automaticamente (~35s)`** — o Zefir calibra em 3 etapas dentro da própria janela (sem alterar sua DPI!) e já copia o resultado pronto para colar no jogo.
5. **Ative a sincronia opcional `Zefir ↔ Mixers`** *(se usar os dois)*:
   - No Zefir → **Ajustes (engrenagem)** → marque **Sincronizar com Mixers** e escolha o volume de mídia de fundo no jogo (ex.: `20%`).
6. **Salve seu Setup Ideal no Guardião:**
   - Na aba `⚡ Turbo` → card **Guardião de Setup** → clique em **`Salvar Ideal`**. Se o Windows Update resetar Hz, ponteiro `6/11`, Game DVR ou GPOs, o Zefir te avisa e restaura em 1 clique.

---

## 3. O Que Cada Aba e Recurso Faz

### Aba 1 — `⚡ Turbo` (Modo Game, Auto-Stretch, Áudio Automático & Diagnóstico)

| Recurso | O que faz na prática |
|---|---|
| **Modo Game / Turbo** | Alterna via API nativa `powrprof.dll` (zero `powercfg.exe`) para **Desempenho Máximo** (desbloqueia automaticamente se oculto) e restaura o plano original ao desativar. |
| **Orquestrador de 4 Cenários** *(também na Bandeja)* | **🎮 Comp.:** Desempenho Máximo + EcoQoS/E-Cores + Timer + Afterburner + Mixers.<br>**🎙️ Stream:** Desempenho Máximo com OBS, Discord e áudio 100% blindados.<br>**💼 Foco:** Equilibrado + launchers em EcoQoS + mídia suave.<br>**🌙 Silêncio:** Economia de energia + perfil silencioso + EcoQoS geral. |
| **🖥️ Resolução Esticada (Auto-Stretch)** | Card no topo com dropdown de jogo, **4 presets em 1 clique** (`Nativa`, `4:3 Nítida`, `4:3 Clássica Pro`, `Ultra Esticada`), opção `Outra...`, **Teste Seguro de 10s** (reversão automática), **Verificador Valorant/CS2** (lê `GameUserSettings.ini` em modo somente-leitura para alertar sobre `bShouldLetterbox` / `FullscreenMode`), e restauração **somente ao fechar o jogo** (Alt+Tab sem piscar). |
| **🎧 Troca Automática de Áudio (Jogos & Discord)** | Alterna a saída padrão do Windows (`eConsole`, `eMultimedia` e `eCommunications`) + microfone opcional via Core Audio COM nativo.<br>• Vai para o **Fone** ao abrir jogo **ou** entrar em call no Discord (`Discord`, `DiscordPTB`, `DiscordCanary`).<br>• Mantém o **Fone** se você fechar o jogo mas continuar na call (e aplica carência de ~5s ao trocar de canal de voz para não piscar para a caixa de som).<br>• Inclui botão **Alternar agora**, proteção contra dispositivo desconectado e atalho no menu da bandeja. |
| **Relatório Pós-Partida (Caixa-Preta Forense)** | Monitora métricas globais do Windows durante a partida (**zero DLL, zero overlay, zero handle no jogo**). Ao fechar o jogo, mostra pico de CPU, menor RAM livre, ping e eventuais processos de fundo culpados — com botão **`+ EcoQoS`** em 1 clique. |
| **Automação do Modo Game** | • **Detecção automática de jogos** (lista monitorada + jogos Direct3D em tela cheia).<br>• **Fechar apps de fundo** *(educado, nunca dá `Kill()` em OneDrive)* **OU** **Modo Eficiência (EcoQoS)** *(reduz CPU dos apps de fundo sem fechar abas)*.<br>• **Isolamento de E-Cores / CCD Secundário:** move apenas apps da lista branca de fundo para núcleos secundários (**nunca toca no processo do jogo**).<br>• **Impedir tela de apagar no controle** (`SetThreadExecutionState`).<br>• **Elevar prioridade CPU:** desligado por padrão e bloqueado automaticamente quando qualquer anti-cheat de kernel estiver ativo. |
| **Guardião de Setup (Anti-Reset)** | Salva e vigia: Taxa de Hz do monitor, Ponteiro `6/11`, Xbox Game DVR, Modo de Jogo do Windows, Aceleração do Mouse, Fast Startup, GPOs e SSD TRIM. |
| **Check-up Gamer & Top 5 RAM** | Diagnóstico somente leitura (Monitor Hz, RAM SMBIOS/XMP, folga SSD, TRIM, GPU MSI, HAGS, HVCI, OBS+RTSS, Uptime) + Top 5 apps consumindo RAM (sistema/drivers/jogos sempre **`PROTEGIDO`**). |

---

### Aba 2 — `🎯 Mira` (Calibração Automática & Laboratório de Precisão)

| Área / Sub-Aba | O que faz na prática |
|---|---|
| **Barra do Topo (Mouse Windows)** | Audita e corrige em 1 clique o ponteiro para **`6/11` (escala 1:1)** e **Aceleração OFF**. |
| **`✨ Fácil`** | **Calibração Automática (~35s):** abre uma janela local (`AutoSensWizardWindow`) que usa `WM_INPUT` (`Flags = 0`, restrito à janela) em 3 etapas: **8 alvos médios → 8 alvos finos → 8s seguindo alvo em movimento**. Ajusta a sensibilidade automaticamente sem mexer na sua DPI, entrega o número pronto, salva no perfil do jogo e copia para o `Ctrl+V`. |
| **`🔄 Outros Jogos`** | Converte sua sensibilidade entre **Valorant, CS2, Apex Legends, Fortnite, CoD/Warzone, Overwatch 2 e Rainbow Six** com cópia em 1 clique por jogo, opção **Mesmo Giro (`cm/360°`) vs. Mesma Visão (`MDH 0%`)** e painel recolhível com FOV, tela esticada, anti *pixel skipping* e recomendações de ADS/Zoom. |
| **`⚙️ Avançado`** | Ferramentas técnicas sob demanda (`WM_INPUT` apenas na janela do Zefir, zero hook global):<br>• **Polling Rate (Hz)** com **Jitter P99**, **Estabilidade %** e **Sparkline ao vivo** (buffer zero-alocação para mouses 4K/8K).<br>• **DPI Real na Régua (10 / 20 / 30 cm):** acionado pela tecla **`Espaço`** (sem mexer o mouse ao clicar) com cálculo automático de correção de desvio.<br>• **Ângulo da Pegada (`Sensor Rotation`)** e **Detector de Aceleração Oculta**.<br>• **Assistente PSA (7 rodadas)** com **Empate** e **Desfazer**.<br>• **Mini Arena de Diagnóstico (25s):** mede *Overshoot* (passou do alvo) vs. *Undershoot* (parou antes) e sugere ajuste fino. |

---

### Aba 3 — `🧹 Limpar` (Limpeza Inteligente & Arquivos Grandes)

- **Categorias seguras:** `%TEMP%` (proteção 24h), `Windows\Temp`, Cache de Navegadores (**mantém logins e cookies**), Cache de Apps Electron (pula apps abertos), Crash Dumps/Logs, Lixeira e Cache antigo do Windows Update.
- **Blindagem permanente:** nunca toca em caches de GPU/shaders nem em `Windows\Prefetch`; pausa toda rotina automática se houver jogo ou tela cheia rodando.
- **Arquivos Grandes (> 250 MB):** lista arquivos pesados em `Downloads`, `Vídeos`, `Documentos` e `Área de Trabalho` com botões **`Pasta`** e **`Lixeira`** (com confirmação, sempre recuperável).

---

### Aba 4 — `🚀 Boot` (Gerenciador de Inicialização)

- Alterna entradas `HKCU/HKLM Run` via chave oficial `StartupApproved` do Windows (igual ao Gerenciador de Tarefas), protegendo automaticamente Windows Defender, anti-cheats, drivers essenciais de vídeo/áudio/touchpad e softwares de periféricos.

---

### Aba 5 — `🛠️ Win` (Ajustes, Rede, Benchmarks, Backup & Modo Avançado)

- **Ajustes Seguros Reversíveis:** Xbox Game DVR OFF, Modo de Jogo Windows ON, Aceleração do Mouse OFF, `TCPNoDelay` (Nagle), Apps em Segundo Plano, Modo Visual Leve *(preserva transparência)* e Desativar Sugestões/Anúncios.
- **Rede & DNS Rápido + Raio-X:** Flush DNS, Cloudflare `1.1.1.1`, Google `8.8.8.8`, Automático (ignora VPNs), **Ping Rápido** e **Raio-X (Jitter + Cabo)** (alerta se cabo Ethernet caiu para `100 Mbps`, mede Jitter e Perda de Pacotes com sparkline).
- **Termômetro de Fluidez & Zefir Score:** medição real do jitter do agendador do Windows (nota `S/A/B/C` + sparkline) e benchmark honesto **Antes vs. Depois**.
- **Ponto de Restauração do Windows:** cria backup nativo do sistema em 1 clique antes de testar ajustes avançados.
- **Modo Avançado (21 opções)** — filtros **`Todos | Jogos & HW | Políticas GPO | Manutenção`**, **todas com modal obrigatório de Benefícios vs. Malefícios**:
  - *Jogos & HW (12):* HVCI/VBS, HAGS, Modo MSI da GPU, MPO, Core Parking (`CPMINCORES`), Suspensão Seletiva de USB, Economia PCIe (ASPM), Fast Startup, Timer 0,5 ms no Modo Game, Energia Automática Tomada/Bateria, `WSearch` e `SysMain`.
  - *Políticas GPO Oficiais (6):* bloquear sobrescrita de drivers pelo Windows Update, bloquear reinício automático logado, desativar Widgets WebView2, desativar Copilot, bloquear bloatware automático e telemetria mínima segura.
  - *Manutenção (3):* Purga sob demanda de Memória Standby, `ReTRIM` no SSD e reparo `DISM + SFC`.
- **Atualizador `winget`:** verifica e instala updates oficiais de runtimes (Visual C++) e apps sob demanda.

---

### Tela de `Ajustes` & Menu da Bandeja (System Tray)

- **Ajustes:** Opacidade, Vidro transparente, Proteção 24h, Animações, Barra de Tarefas, Iniciar com o Windows, Fixar painel, 3 atalhos globais, **Jogos Monitorados + Perfis Individuais** (com Auto-Stretch por jogo), **Sincronização Opcional** (*Mixers*, *MSI Afterburner*, *FanControl*), **Backup `.json` (Exportar/Importar)** e **Histórico Visual de Ações**.
- **Clique direito na Bandeja:** Abrir/Ocultar, Modo Game, **Submenu Cenários do PC**, **Alternar Áudio (Headset ↔ Caixa)**, Limpeza rápida, Otimizar RAM, **Restaurar resolução nativa**, Autostart, Atualizações e Sair.

---

## 4. Perguntas Rápidas & Solução de Problemas (FAQ) ❓

- **O Auto-Stretch ficou com barras pretas laterais no Valorant — o que fazer?**
  1. Confira no Painel NVIDIA/AMD se a escala está em **Tela Inteira / Painel Completo** com *Substituir modo de escala* marcado.
  2. No Valorant, use **Modo de Exibição: Janela em Tela Cheia** e **Método de Proporção: Preencher** (use o botão **`Verificar`** no card de Auto-Stretch do Zefir para conferir automaticamente!).
- **Entrei em call no Discord, o Windows trocou para o Fone, mas o áudio do Discord continuou na Caixa de Som:**
  - Abra o Discord → *Configurações → Voz e Vídeo* → troque **Dispositivo de Saída** e **Dispositivo de Entrada** para **`Padrão`**.
- **Desativei o HVCI no Modo Avançado e o Valorant/FACEIT pediu para ligar novamente:**
  - É normal em algumas instalações do Windows 11 (não causa ban!). Basta desligar a opção *"Desativar Integridade de Memória (HVCI)"* no Modo Avançado do Zefir e reiniciar o PC.
- **Posso usar o Zefir sem instalar o Mixers (ou vice-versa)?**
  - **Sim!** Os dois programas são 100% independentes e ficam em repositórios separados. A ponte local só entra em ação se você ativar a opção nos Ajustes.

---

## 5. Garantia Anti-Cheat 🛡️

Para mais detalhes técnicos, consulte [**`docs/ARQUITETURA_E_SEGURANCA.md`**](docs/ARQUITETURA_E_SEGURANCA.md). Em resumo: o Zefir **nunca** injeta DLL, **nunca** lê/escreve memória de jogos, **nunca** usa driver de kernel, **nunca** instala hook global de input e **nunca** apaga cache de jogos/GPU.
