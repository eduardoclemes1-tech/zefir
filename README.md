# Zefir ⚡

<div align="center">

![License](https://img.shields.io/badge/license-MIT-green.svg)
![.NET 8](https://img.shields.io/badge/.NET_8-WPF_Native-512BD4?logo=dotnet&logoColor=white)
![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6?logo=windows&logoColor=white)
![Zero Bloat](https://img.shields.io/badge/100%25_Revers%C3%ADvel-Zero_Bloat-10B981)

**Otimizador completo, Modo Game e limpador inteligente 100% nativo para Windows 10 e Windows 11, desenvolvido em C# + WPF (.NET 8) com vidro fosco Acrylic real, aceleração por GPU e ajustes reais que fazem diferença em PCs antigos e jogos.**

</div>

## ⬇️ Download para Windows

Escolha a opção que preferir (sempre baixa a versão mais recente):

- 👉 **[Baixar Zefir.exe (recomendado — 1 clique, sem instalar nada)](https://github.com/eduardoclemes1-tech/zefir/releases/latest/download/Zefir.exe)**
- 📦 **[Baixar Zefir-Windows.zip](https://github.com/eduardoclemes1-tech/zefir/releases/latest/download/Zefir-Windows.zip)**
- 📋 [Ver todas as versões (Releases)](https://github.com/eduardoclemes1-tech/zefir/releases)

## ✨ Os 4 Módulos do Zefir

- **⚡ 1. Modo Game / Turbo (1 clique ou automático ao abrir jogos):**
  - Alterna automaticamente para o plano de energia **Alto Desempenho / Desempenho Máximo** e restaura seu plano original ao desativar.
  - Encerra com segurança apps comedores de RAM em segundo plano e otimiza memória ociosa (`EmptyWorkingSet`).
  - Eleva a prioridade de CPU do jogo detectado automaticamente e mostra saúde de **RAM** e **Disco C:\** ao vivo.
- **🧹 2. Limpeza Inteligente & Automática:**
  - Temporários do usuário (`%TEMP%` com proteção de 24h), `Windows\Temp`, **Cache de Shaders de GPU** (DirectX, NVIDIA, AMD), cache de navegadores (**sem apagar senhas ou cookies**), cache de apps Electron (Discord, Spotify, VS Code), logs/crash dumps, Windows Update e Lixeira nativa.
  - **Agendamento automático em segundo plano** (ao ligar, diariamente ou quando o lixo passar do limite) com aviso discreto no OSD.
- **🚀 3. Gerenciador de Inicialização (Boot mais rápido):**
  - Lista programas que abrem com o Windows (com o ícone real de cada `.exe`) e permite **ativar/desativar em 1 clique** usando o mecanismo nativo `StartupApproved` do Windows, sem desinstalar nada.
- **🛠️ 4. Ajustes Reais do Windows & Rede (100% reversíveis):**
  - Desativar **Xbox Game DVR** (gravação em segundo plano que derruba FPS), ativar **Modo de Jogo**, desativar **aceleração do mouse**, ativar **Modo Visual Leve**, reduzir **apps em segundo plano e telemetria**.
  - **Flush DNS em 1 clique** e troca rápida para DNS **Cloudflare (`1.1.1.1`)**, **Google (`8.8.8.8`)** ou **Automático**, além de botão **"Restaurar padrão do Windows"**.
- **🎨 Visual Nativo Acrylic + Auto-Update:** mesmo padrão limpo do [Mixers](https://github.com/eduardoclemes1-tech/mixers) e do [Clips](https://github.com/eduardoclemes1-tech/clips), com atalho global (`Ctrl + Alt + Z`), Modo Administrador em 1 clique e auto-update via GitHub Releases.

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
