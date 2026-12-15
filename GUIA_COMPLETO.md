# Guia Completo do Zefir `v2.6.0` (+ Mixers `v2.3.0`) ⚡🎯

> Documento de referência rápida para você continuar exatamente de onde paramos assim que chegar em casa!

---

## 1. Onde Paramos Hoje (Links Diretos)

Ambos os projetos estão **compilados, testados no GitHub Actions e publicados** (em repositórios **100% independentes**):

- **Zefir `v2.2.0`** (Otimizador, Modo Game, Auto-Stretch FPS & Laboratório de Mira):
  - 👉 [Baixar Zefir.exe (v2.2.0)](https://github.com/eduardoclemes1-tech/zefir/releases/tag/v2.2.0) *(ou clique em **Atualizações** dentro do próprio Zefir)*
- **Mixers `v2.3.0`** (Mixer de Áudio Acrylic — funciona 100% sozinho, com ponte opcional para o Zefir):
  - 👉 [Baixar Mixers.exe (v2.3.0)](https://github.com/eduardoclemes1-tech/mixers/releases/tag/v2.3.0) *(ou clique em **Atualizações** dentro do Mixers)*

---

## 2. Checklist de 5 Minutos ao Chegar em Casa ✅

Siga esta ordem rápida na primeira vez que abrir no seu PC:

1. **Atualize** o **Zefir** para `v2.2.0` e o **Mixers** para `v2.3.0`.
2. **Garanta a escala "Tela Inteira" no driver da GPU** (só faz 1 vez na vida):
   - **NVIDIA:** Painel de Controle NVIDIA → *Ajustar o tamanho e a posição da área de trabalho* → **Tela inteira** → *Executar escala em:* **GPU** → marque **Substituir o modo de escala definido por jogos e programas**.
   - **AMD:** AMD Adrenalin → *Jogos* → *Tela* → *Escala de GPU:* **Ativado** → *Modo de escala:* **Painel Completo**.
3. **Configure seu Auto-Stretch em 1 clique:**
   - Logo no topo da aba **`⚡ Turbo`** → card **🖥️ Resolução Esticada (Auto-Stretch)**:
     1. Escolha o jogo em **`Para o jogo:`** (ex.: `Valorant`, `CS2`, `Fortnite` ou `Todos os jogos FPS`).
     2. Clique direto em uma das **4 resoluções pré-definidas** (`🖥️ Nativa`, `🎯 4:3 Nítida`, `🔥 4:3 Clássica Pro`, `⚡ Ultra Esticada`) — ele já salva, ativa e aplica sozinho quando o jogo abrir!
   - Deixe o jogo em **Janela Sem Borda** *(no Valorant: modo Janela em Tela Cheia + Preencher; o botão **`Verificar`** checa isso sozinho para você!)*.
4. **Ache sua sensibilidade ideal em ~35s na aba `🎯 Mira`:**
   - Na barra superior, clique em **`Corrigir Mouse (1 clique)`** se aparecer em amarelo.
   - Na sub-aba **`✨ Fácil`**: escolha o jogo, deixe a **DPI** que você já usa no mouse e clique em **`✨ Achar minha Sensibilidade Automaticamente (~35s)`** — o Zefir calibra em 3 etapas aqui dentro (sem sair do jogo nem mexer na DPI!) e já copia o número pronto para colar no jogo.
   - Na sub-aba **`🔄 Outros Jogos`**: copie sua mira exata para outros 7 FPS com 1 clique.
   - Na sub-aba **`⚙️ Avançado`**: ficam as ferramentas técnicas opcionais (Polling Rate + Sparkline, DPI Real com tecla `Espaço`, Ângulo da Pegada, Aceleração Oculta, PSA manual e Arena livre).
5. **Ative a sincronia opcional Zefir ↔ Mixers** *(se quiser)*:
   - No Zefir → **Ajustes** → marque **Sincronizar com Mixers** e escolha o volume de mídia de fundo no jogo (ex.: `20%`).
6. **Salve seu Setup Ideal no Guardião:**
   - Na aba `⚡ Turbo` → card **Guardião de Setup** → clique em **`Salvar Ideal`** (a partir daí o Zefir te avisa se o Windows Update resetar Hz, Game DVR ou GPOs!).

---

## 3. Guia Completo: O Que Cada Aba e Opção Faz

### Aba 1 — `⚡ Turbo` (Modo Game, Cenários, Auto-Stretch & Diagnóstico)

| Recurso | O que faz na prática |
|---|---|
| **Modo Game / Turbo** | Alterna via API nativa `powrprof.dll` (zero `powercfg.exe`) para **Desempenho Máximo** (desbloqueia o plano automaticamente se não existir) e restaura seu plano original ao desativar. |
| **Orquestrador de 4 Cenários** *(também no clique direito da Bandeja!)* | **🎮 Comp.:** Desempenho Máximo + EcoQoS/E-Cores + Timer + Afterburner + Mixers.<br>**🎙️ Stream:** Desempenho Máximo mantendo OBS, Discord e áudio 100% blindados.<br>**💼 Foco:** Equilibrado + launchers de jogos em EcoQoS + mídia suave.<br>**🌙 Silêncio:** Economia de energia + perfil silencioso + EcoQoS geral. |
| **Relatório Pós-Partida (Caixa-Preta Forense)** | Grava métricas globais do Windows durante o jogo (**sem injeção de DLL, sem overlay, sem abrir handle no jogo**). Ao fechar o jogo, mostra pico de CPU, menor RAM livre, ping e qualquer processo de fundo que deu pico — com botão **`+ EcoQoS`** em 1 clique. |
| **Auto-Stretch Real (FPS)** | Mostra sua resolução/Hz atuais, **4 botões pré-definidos** em 1 clique (`Nativa`, `4:3 Nítida`, `4:3 Clássica`, `Ultra Esticada`), teste seguro de **10 segundos**, verificador para Valorant/CS2 e atalho na bandeja. |
| **🎧 Troca Automática de Áudio** | Muda sozinho a saída padrão do Windows para o seu **Headset ao abrir o jogo ou entrar em call no Discord**, e só volta para a **Caixa de Som** quando os dois terminarem (com carência de ~5s para trocar de sala no Discord sem piscar, microfone automático opcional, botão **Alternar agora** e atalho na bandeja). *Dica:* no Discord (*Voz e Vídeo*), deixe Saída e Entrada em **"Padrão"**. |
| **Automação do Modo Game** | • **Ativar automaticamente ao abrir jogo** + **Detectar qualquer jogo em Tela Cheia (Direct3D)**.<br>• **Fechar apps de fundo** *(fechamento educado; nunca dá `Kill()` forçado em OneDrive)* **OU** **Modo Eficiência (EcoQoS / E-Cores)** *(limita CPU dos apps de fundo sem fechar suas abas!)*.<br>• **Isolar apps de fundo nos E-Cores / CCD secundário:** lê a topologia da CPU e empurra **apenas** a lista branca de fundo para os E-Cores/CCD secundário, deixando P-Cores/3D V-Cache livres pro jogo (**nunca toca no processo do jogo**).<br>• **Impedir tela de apagar jogando no controle:** evita o monitor escurecer em cutscenes.<br>• **Elevar prioridade CPU:** vem desligado por padrão e é bloqueado automaticamente se qualquer anti-cheat de kernel estiver ativo. |
| **Guardião de Setup (Anti-Reset)** | Compara seu Windows atual com o snapshot salvo (Hz do monitor, Game DVR, Modo de Jogo, aceleração do mouse, Fast Startup, GPOs e TRIM). Se o Windows Update resetar algo, mostra um banner âmbar para restaurar em 1 clique. |
| **Check-up Gamer do PC** *(somente leitura)* | Verifica: **Taxa do Monitor (Hz reais vs. máximos)**, **Velocidade da RAM via SMBIOS** (avisa se XMP/EXPO parece desligado), **Folga do SSD (< 15%)**, **SSD TRIM**, **Modo MSI da GPU**, **HAGS**, **HVCI**, **Modo Streamer (OBS + RTSS/HAGS)** e **Uptime real**. |
| **Top 5 Consumo de RAM** | Lista os 5 maiores consumidores de RAM do momento. Processos do Windows, drivers, anti-cheats e jogos ficam sempre como **`PROTEGIDO`**; apps comuns têm botão **`Encerrar`** com confirmação. |

---

### Aba 2 — `🎯 Mira` (Calibração Automática & Simples em 3 Sub-Abas)

| Sub-Aba | O que faz na prática |
|---|---|
| **Mouse do Windows** | Verifica e corrige em 1 clique o ponteiro para **`6/11` (1:1)** e **Aceleração OFF** (vigiado pelo Guardião de Setup). |
| **`✨ Fácil`** | **Calibração Automática (~35s):** escolhe seu ritmo inicial, testa 8 alvos médios + 8 alvos finos + 8s seguindo alvo em movimento dentro do próprio Zefir (mantendo sua DPI atual!) e entrega a sensibilidade pronta e copiada, além de mostrar a resolução configurada para o jogo. |
| **`🔄 Outros Jogos`** | Converte sua mira entre **Valorant, CS2, Apex, Fortnite, CoD, OW2 e R6** com botão `📋` de 1 clique por jogo (e opções avançadas de FOV / Esticado / Zoom recolhidas). |
| **`⚙️ Avançado`** | Ferramentas técnicas opcionais (`WM_INPUT` apenas nesta janela, zero hook global): Polling Rate + Jitter P99 + Sparkline, DPI Real na régua (tecla `Espaço`), Ângulo da Pegada, Aceleração Oculta, Assistente PSA manual (7 rodadas) e Arena livre (25s). |

---

### Aba 3 — `🧹 Limpar` (Limpeza Inteligente & Arquivos Grandes)

- **Categorias seguras:** Temporários do Usuário (`%TEMP%` com guarda de 24h), Cache de Navegadores (**mantém logins e cookies**), Cache de Apps Electron (Discord/Spotify/VS Code — pula apps abertos), Crash Dumps/Logs, Lixeira, `Windows\Temp` e Cache antigo do Windows Update.
- **Blindagem fixa:** **nunca** mexe em cache de shaders de GPU/jogos nem em `Windows\Prefetch`, e **pausa automaticamente** qualquer scan/limpeza se houver jogo ou app em tela cheia ativo.
- **Arquivos Grandes (> 250 MB):** varre `Downloads`, `Vídeos`, `Documentos` e `Área de Trabalho` sob demanda. Nada é apagado sozinho — você escolhe **`Pasta`** (abre no Explorer) ou **`Lixeira`** (com confirmação, sempre recuperável).

---

### Aba 4 — `🚀 Boot` (Gerenciador de Inicialização)

- Lê e alterna itens de inicialização usando a chave oficial `StartupApproved` do Windows (igual ao Gerenciador de Tarefas, sem desinstalar nada).
- Protege automaticamente contra desativação acidental: **Windows Defender**, **anti-cheats** (Vanguard, FACEIT, EAC, BattlEye, EA AntiCheat), **drivers de vídeo/áudio/touchpad** e **suítes de periféricos** (Logitech, Razer, SteelSeries, Corsair).

---

### Aba 5 — `🛠️ Win` (Ajustes, Rede, Benchmarks, Ponto de Restauração & Modo Avançado)

- **Ajustes Seguros Reversíveis:** Xbox Game DVR OFF, Modo de Jogo Windows ON, Aceleração do Mouse OFF, Otimização TCP (Nagle / `TCPNoDelay`), Apps em Segundo Plano, Modo Visual Leve *(sem quebrar o vidro Acrylic!)* e Desativar Sugestões/Anúncios.
- **Rede & DNS Rápido + Raio-X de Rede:**
  - Flush DNS + Cloudflare (`1.1.1.1`) / Google (`8.8.8.8`) / Automático (ignorando adaptadores VPN/virtuais).
  - **Ping Rápido** (Roteador, Cloudflare e Google).
  - **Raio-X (Jitter + Cabo):** alerta se seu cabo Ethernet caiu para **`100 Mbps`** em vez de `1 Gbps`, mede Ping médio, **Jitter** e **Perda de Pacotes** (Roteador vs. Internet) com **gráfico sparkline ao vivo**.
- **Termômetro de Fluidez & Zefir Score:**
  - **Medir Fluidez (Jitter):** mede o desvio real do agendador do Windows (estilo LatencyMon-Lite) com nota **S/A/B/C** e sparkline.
  - **Rodar Zefir Score:** benchmark honesto (Jitter SO + Disco 1MB + Ping + RAM livre) com comparação **`Antes → Depois (+/- pts)`**.
- **Ponto de Restauração do Windows:** cria um backup nativo do sistema em 1 clique antes de testar ajustes avançados.
- **Modo Avançado (Power User & Políticas GPO)** — com filtros **`Todos | Jogos & HW | Políticas GPO | Manutenção`** e **modal obrigatório de Benefícios vs. Malefícios** antes de ativar qualquer item:
  - *Jogos & HW:* **HVCI/VBS** (+3% a 10% FPS; atenção a regras de Vanguard/FACEIT), **HAGS**, **Modo MSI na GPU**, **Desativar MPO** (fix de flicker/Alt+Tab), **Desativar Core Parking** (`CPMINCORES = 100`), **Desativar Suspensão USB**, **Desativar Economia PCIe (ASPM)**, **Desativar Fast Startup**, **Timer 0,5 ms exclusivo do Modo Game**, **Energia Automática Tomada/Bateria**, **Desativar `WSearch`** e **Desativar `SysMain`**.
  - *Políticas GPO Oficiais:* **Impedir Windows Update de sobrescrever Drivers**, **Bloquear Reinício Automático logado**, **Desativar Widgets WebView2**, **Desativar Copilot**, **Bloquear Bloatware Microsoft** e **Telemetria Mínima Segura**.
  - *Manutenção:* **Purgar Memória Standby** (estilo RAMMap/ISLC, bloqueado durante jogos), **Executar ReTRIM no SSD** e **Reparar Integridade (`DISM + SFC`)**.
- **Atualizador `winget`:** verifica e atualiza sob demanda Visual C++, Discord, OBS, navegadores e apps.

---

### Tela de `Ajustes` (Engrenagem no Topo)

- **Visual & Atalhos:** Opacidade, Vidro transparente, Proteção 24h de temporários, Animações, Mostrar na Barra de Tarefas, Iniciar com o Windows, Fixar painel e 3 atalhos globais (`Abrir`, `Modo Game`, `Limpeza Rápida`).
- **Jogos Monitorados + Perfis Individuais por Jogo:** adicione/remova `.exe` e **clique em qualquer jogo** para personalizar só para ele: fechar apps de fundo, prioridade, Timer 0,5 ms e **Resolução Esticada (Auto-Stretch)**.
- **Sincronização com Outros Softwares (100% Opcional):**
  - **Mixers:** reduz volume de navegadores/Spotify ao jogar e restaura ao sair (cada programa continua 100% independente).
  - **MSI Afterburner:** alterna `-ProfileN` entre Jogo e Desktop.
  - **FanControl:** alterna configs `.json` entre Jogo e Desktop.
- **Backup `.json` (Exportar/Importar)** e **Histórico Visual de Ações**.

---

## 4. Garantia Anti-Cheat (Para Jogar 100% Tranquilo) 🛡️

- **NUNCA** injeta DLL, **NUNCA** lê/escreve memória de jogos, **NUNCA** usa driver de kernel, **NUNCA** toca em caches de jogos/GPU e **NUNCA** instala hook global de mouse/teclado.
- Todo recurso de EcoQoS / Isolamento de E-Cores age **exclusivamente** na sua lista branca de apps comuns de fundo (`Chrome`, `OneDrive`, `Teams`, etc.).
- O `Raw Input` da aba `🎯 Mira` só roda dentro da própria janela do Zefir enquanto você clica em testar, desligando sozinho ao sair.

---

## 5. Sugestão para Continuar na Próxima Sessão 🚀

Quando testar em casa, anote se notar qualquer detalhe em:
1. Qual resolução esticada ficou mais confortável no seu monitor com **Auto-Stretch**;
2. O resultado do seu **Check-up Gamer**, **Raio-X de Rede** e **DPI Real (10 cm)**;
3. Se a ponte **Zefir `v2.2.0` ↔ Mixers `v2.3.0`** abaixou e restaurou o áudio perfeitamente;
4. Se quiser alguma melhoria extra na aba `🎯 Mira` (por exemplo: uma mini arena de aquecimento de 60 segundos antes da fila ou perfis salvos de sensibilidade por jogo)!
