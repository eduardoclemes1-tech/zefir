using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Zefir.Models;

namespace Zefir.Services;

/// <summary>
/// Opções avançadas voltadas para usuários experientes.
/// Cada item é 100% opcional, reversível e só deve ser ativado após o usuário
/// confirmar o aviso transparente com descrição técnica, benefícios e malefícios.
/// Nunca toca em cache de jogos/GPU nem em arquivos pessoais.
/// </summary>
public static class AdvancedTweaksService
{
    private static readonly Guid SubProcessorGuid = new("54533251-82be-4824-96c1-47b60b740d00");
    private static readonly Guid CoreParkingMinCoresGuid = new("0cc5b647-c1df-4637-891a-dec35c318583");
    private static readonly Guid SubUsbGuid = new("2a737441-1930-4402-8d77-b2bebba308a3");
    private static readonly Guid UsbSelectiveSuspendGuid = new("48e6b7a6-50f5-4782-a5d4-53bb8f07e226");
    private static readonly Guid SubPciExpressGuid = new("501a4d13-42af-4429-9fd1-a8218c268e20");
    private static readonly Guid PcieAspmGuid = new("ee12f906-d277-404b-b6da-e5fa1a576df5");

    private const string DisplayAdapterClassGuid = "{4d36e968-e325-11ce-bfc1-08002be10318}";

    private const int SystemMemoryListInformation = 80;
    private const int MemoryPurgeStandbyList = 4;
    private const uint TokenAdjustPrivileges = 0x0020;
    private const uint TokenQuery = 0x0008;
    private const uint SePrivilegeEnabled = 0x00000002;

    private static uint _activeTimerResolution;
    private static bool _timerBoostActive;
    private static DateTime _lastAutoStandbyPurgeUtc = DateTime.MinValue;
    private static bool _standbyPrivilegeGranted;

    [StructLayout(LayoutKind.Sequential)]
    private struct Luid
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TokenPrivileges
    {
        public uint PrivilegeCount;
        public Luid Luid;
        public uint Attributes;
    }

    [DllImport("powrprof.dll")]
    private static extern uint PowerGetActiveScheme(IntPtr userRootPowerKey, out IntPtr activePolicyGuid);

    [DllImport("powrprof.dll")]
    private static extern uint PowerSetActiveScheme(IntPtr userRootPowerKey, ref Guid schemeGuid);

    [DllImport("powrprof.dll")]
    private static extern uint PowerReadACValueIndex(
        IntPtr rootPowerKey,
        ref Guid schemeGuid,
        ref Guid subGroupOfPowerSettingsGuid,
        ref Guid powerSettingGuid,
        out uint acValueIndex);

    [DllImport("powrprof.dll")]
    private static extern uint PowerWriteACValueIndex(
        IntPtr rootPowerKey,
        ref Guid schemeGuid,
        ref Guid subGroupOfPowerSettingsGuid,
        ref Guid powerSettingGuid,
        uint acValueIndex);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr hMem);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr processHandle, uint desiredAccess, out IntPtr tokenHandle);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool LookupPrivilegeValue(string? lpSystemName, string lpName, out Luid lpLuid);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool AdjustTokenPrivileges(
        IntPtr tokenHandle,
        bool disableAllPrivileges,
        ref TokenPrivileges newState,
        uint bufferLength,
        IntPtr previousState,
        IntPtr returnLength);

    [DllImport("ntdll.dll")]
    private static extern int NtSetSystemInformation(int systemInformationClass, ref int systemInformation, int systemInformationLength);

    [DllImport("ntdll.dll")]
    private static extern int NtQueryTimerResolution(out uint minimumResolution, out uint maximumResolution, out uint currentResolution);

    [DllImport("ntdll.dll")]
    private static extern int NtSetTimerResolution(uint desiredResolution, bool setResolution, out uint currentResolution);

    public static List<AdvancedTweakItem> LoadAdvancedTweaks(SettingsService settings)
    {
        var (gpuMsiOn, gpuName) = GetPrimaryGpuMsiStatus();

        return new List<AdvancedTweakItem>
        {
            new()
            {
                Id = "disable_hvci",
                Title = "Desativar Integridade de Memória (HVCI / VBS)",
                ShortDescription = "Remove camada de virtualização de kernel que consome 3% a 10% de FPS",
                ImpactTag = "+FPS REAL",
                RequiresAdmin = true,
                RequiresReboot = true,
                WhatItDoes = "Desativa o HVCI (Hypervisor-Protected Code Integrity) na chave DeviceGuard do Windows. Recomendado pela própria Microsoft quando o foco máximo é desempenho em jogos.",
                Benefits = "• Recupera entre 3% e 10% de FPS em jogos limitados por CPU e melhora 1% lows.\n• Reduz latência de entrada (input lag) causada pela camada de virtualização.\n• Resolve incompatibilidades com ferramentas antigas de overclock/monitoramento.",
                Drawbacks = "• Reduz uma camada avançada de defesa do Windows contra drivers maliciosos/rootkits.\n• Alguns torneios/anti-cheats específicos (ex: regras rígidas FACEIT/Vanguard) podem pedir HVCI ligado.\n• Exige reiniciar o PC para entrar em vigor.",
                IsApplied = IsHvciDisabled()
            },
            new()
            {
                Id = "enable_hags",
                Title = "Agendamento de GPU por Hardware (HAGS)",
                ShortDescription = "Delega a fila de memória de vídeo diretamente para a placa de vídeo",
                ImpactTag = "GPU",
                RequiresAdmin = true,
                RequiresReboot = true,
                WhatItDoes = "Ativa o Hardware-Accelerated GPU Scheduling (HwSchMode = 2), permitindo que a própria GPU gerencie sua fila de frames em vez de depender totalmente da CPU.",
                Benefits = "• Melhora consistência de frame pacing (1% lows) em GPUs modernas (RTX 20/30/40/50 e RX 6000/7000).\n• Reduz carga da CPU em jogos pesados e libera recursos como DLSS Frame Generation.",
                Drawbacks = "• Em GPUs mais antigas ou ao gravar/transmitir no OBS com GPU em 99%, pode causar micro-stutters.\n• Exige reiniciar o PC para aplicar ou reverter.",
                IsApplied = IsHagsEnabled()
            },
            new()
            {
                Id = "enable_gpu_msi_mode",
                Title = "Modo MSI na Placa de Vídeo (Interrupções)",
                ShortDescription = string.IsNullOrEmpty(gpuName)
                    ? "Ativa Message Signaled Interrupts (MSI) na GPU para menor latência DPC"
                    : $"GPU detectada: {gpuName} — usa interrupções MSI modernas de baixa latência",
                ImpactTag = "GPU DPC",
                RequiresAdmin = true,
                RequiresReboot = true,
                WhatItDoes = "Ativa MSISupported = 1 nas propriedades PCI da placa de vídeo principal, substituindo interrupções legadas (IRQ) por Message Signaled Interrupts modernos.",
                Benefits = "• Reduz latência DPC e evita conflitos de interrupção entre placa de vídeo e áudio/USB.\n• Melhora responsividade em placas que vieram configuradas em modo IRQ legado.",
                Drawbacks = "• Em placas muito antigas (pré-2013) sem suporte real a MSI, pode causar instabilidade no driver.\n• A maioria das GPUs modernas já vem com MSI ativo de fábrica.\n• Exige reiniciar o PC para entrar em vigor.",
                IsApplied = gpuMsiOn
            },
            new()
            {
                Id = "disable_mpo",
                Title = "Desativar Multiplane Overlay (MPO)",
                ShortDescription = "Correção técnica para flicker, stutter no Alt+Tab e tela preta em vídeos",
                ImpactTag = "FIX VÍDEO",
                RequiresAdmin = true,
                RequiresReboot = true,
                WhatItDoes = "Define OverlayTestMode = 5 no compositor DWM do Windows, desativando planos de sobreposição de hardware da GPU (técnica usada inclusive em notas de suporte da NVIDIA).",
                Benefits = "• Corrige travamentos no Alt+Tab, piscadas (flicker) em monitores múltiplos e tela preta em vídeos acelerados por hardware.\n• Estabiliza alternância entre jogos em janela sem borda e navegador/Discord.",
                Drawbacks = "• Não aumenta FPS bruto (é uma correção de estabilidade, não um acelerador).\n• Pode aumentar levemente o uso do compositor DWM durante reprodução de vídeos.\n• Exige reiniciar o PC para aplicar ou reverter.",
                IsApplied = IsMpoDisabled()
            },
            new()
            {
                Id = "disable_core_parking",
                Title = "Desativar Core Parking da CPU (Plano Atual)",
                ShortDescription = "Mantém 100% dos núcleos do processador acordados no plano de energia ativo",
                ImpactTag = "CPU 1% LOW",
                RequiresAdmin = false,
                RequiresReboot = false,
                WhatItDoes = "Ajusta o parâmetro nativo CPMINCORES (0cc5b647) do plano de energia atual (AC/tomada) para 100%, impedindo o Windows de estacionar núcleos ociosos.",
                Benefits = "• Elimina micro-travadinhas no instante em que um núcleo precisa 'acordar' sob pico repentino no jogo.\n• Melhora estabilidade de 1% lows em jogos competitivos e edição de áudio/vídeo.\n• Efeito imediato sem reiniciar.",
                Drawbacks = "• Aumenta levemente o consumo elétrico e a temperatura da CPU em repouso.\n• Não recomendado se você usa notebook frequentemente fora da tomada (altera apenas o perfil AC/tomada).",
                IsApplied = IsCoreParkingDisabled()
            },
            new()
            {
                Id = "disable_usb_suspend",
                Title = "Desativar Suspensão Seletiva de USB",
                ShortDescription = "Impede o Windows de desligar energia de portas USB de mouse/headset/controle",
                ImpactTag = "USB / INPUT",
                RequiresAdmin = false,
                RequiresReboot = false,
                WhatItDoes = "Define USB Selective Suspend = 0 no plano de energia atual (AC/tomada) via powrprof.dll, mantendo todas as portas USB sempre energizadas.",
                Benefits = "• Evita micro-desconexões, estalos em headsets USB e atraso ao mexer mouses gamer (1000Hz–8000Hz) após pausas.\n• Melhora estabilidade de controles, microfones e placas de som USB.",
                Drawbacks = "• Consumo elétrico levemente maior em dispositivos USB conectados ociosos.\n• Em notebooks, pode reduzir levemente a autonomia se estendido à bateria (aqui atua no perfil AC/tomada).",
                IsApplied = IsUsbSuspendDisabled()
            },
            new()
            {
                Id = "disable_pcie_aspm",
                Title = "Desativar Economia PCIe (ASPM)",
                ShortDescription = "Desativa gerenciamento de energia do barramento PCI Express (GPU e SSD NVMe)",
                ImpactTag = "PCIe",
                RequiresAdmin = false,
                RequiresReboot = false,
                WhatItDoes = "Define Link State Power Management (ASPM) = Desligado (0) no plano de energia atual (AC/tomada) via powrprof.dll.",
                Benefits = "• Evita latência de saída de modo econômico na GPU, placa de rede PCIe e SSD NVMe.\n• Ajuda a eliminar micro-stutters intermitentes em cargas rápidas.",
                Drawbacks = "• Aumenta levemente o consumo em repouso da placa de vídeo e do SSD.\n• Pode impedir estados mais profundos de economia de energia em notebooks.",
                IsApplied = IsPcieAspmDisabled()
            },
            new()
            {
                Id = "disable_fast_startup",
                Title = "Desativar Inicialização Rápida (Fast Startup)",
                ShortDescription = "Faz o 'Desligar' limpar kernel, drivers e Uptime de verdade",
                ImpactTag = "ESTABILIDADE",
                RequiresAdmin = true,
                RequiresReboot = false,
                WhatItDoes = "Define HiberbootEnabled = 0, impedindo que o Windows salve o estado do kernel em hibernação parcial ao desligar o PC.",
                Benefits = "• Garante que desligar o PC limpe de fato memória do kernel, drivers de GPU/áudio travados e zere o Uptime.\n• Evita degradação progressiva de desempenho após vários dias de uso.",
                Drawbacks = "• O tempo para ligar o PC pode aumentar em cerca de 2 a 5 segundos (quase imperceptível em SSD NVMe).",
                IsApplied = IsFastStartupDisabled()
            },
            new()
            {
                Id = "high_res_timer",
                Title = "Timer de Alta Precisão (0,5 ms no Modo Game)",
                ShortDescription = "Aumenta precisão do relógio do agendador somente enquanto o Modo Game estiver ativo",
                ImpactTag = "LATÊNCIA",
                RequiresAdmin = false,
                RequiresReboot = false,
                WhatItDoes = "Usa a API nativa NtSetTimerResolution para solicitar precisão de ~0,5 ms apenas enquanto o Modo Game está ativo, devolvendo automaticamente ao padrão ao desativar.",
                Benefits = "• Pode reduzir micro-jitter de frametime e latência de entrada em jogos competitivos (FPS).\n• Ativo apenas durante o Modo Game — volta ao normal automaticamente quando o jogo fecha.",
                Drawbacks = "• Não aumenta FPS médio.\n• Aumenta levemente o consumo de energia da CPU durante o jogo (evite em notebooks na bateria).",
                IsApplied = settings.Settings.AdvancedHighPrecisionTimer
            },
            new()
            {
                Id = "auto_ac_dc_power",
                Title = "Energia Automática Tomada vs. Bateria (Notebooks)",
                ShortDescription = "Alterna automaticamente para Alto Desempenho na tomada e Economia na bateria",
                ImpactTag = "NOTEBOOK",
                RequiresAdmin = false,
                RequiresReboot = false,
                WhatItDoes = "Monitora eventos nativos de energia do Windows: quando você conecta o carregador, ativa Alto Desempenho/Máximo; ao tirar da tomada, alterna para Economia/Equilibrado (sem interferir se o Modo Game estiver ativo).",
                Benefits = "• Máxima performance automaticamente ao plugar na tomada e maior duração de bateria fora dela.\n• 100% automático e silencioso, sem consumo extra de CPU.",
                Drawbacks = "• Útil apenas para notebooks com bateria (em desktops não faz alteração).\n• Pode sobrescrever trocas manuais de plano de energia toda vez que você conectar/desconectar o cabo.",
                IsApplied = settings.Settings.AutoSwitchPowerOnBattery
            },
            new()
            {
                Id = "disable_wsearch",
                Title = "Desativar Indexação do Windows Search (WSearch)",
                ShortDescription = "Interrompe indexação contínua de disco — ideal para HD mecânico ou PCs antigos",
                ImpactTag = "DISCO / PC ANTIGO",
                RequiresAdmin = true,
                RequiresReboot = false,
                WhatItDoes = "Para e desativa o serviço Windows Search (WSearch). Ao desativar esta opção no Zefir, o serviço volta automaticamente para 'Início Atrasado' e é reiniciado.",
                Benefits = "• Reduz picos de 100% de uso de disco em HDs mecânicos e economiza CPU/I/O em segundo plano.\n• Melhora responsividade geral em PCs antigos ou com armazenamento limitado.",
                Drawbacks = "• A busca de arquivos no Explorador do Windows e no Menu Iniciar ficará mais lenta.\n• Recursos que dependem do índice do Windows (como busca no Outlook clássico) podem perder velocidade.",
                IsApplied = IsServiceDisabled("WSearch")
            },
            new()
            {
                Id = "disable_sysmain",
                Title = "Desativar Serviço SysMain / Superfetch",
                ShortDescription = "Evita pré-carregamento constante de disco em segundo plano (bom para HD 100%)",
                ImpactTag = "DISCO / RAM",
                RequiresAdmin = true,
                RequiresReboot = false,
                WhatItDoes = "Para e desativa o serviço SysMain (antigo Superfetch). Ao reverter no Zefir, o serviço volta para início Automático e é iniciado novamente.",
                Benefits = "• Elimina leituras contínuas em segundo plano que causam 100% de disco em HDs mecânicos.\n• Libera memória usada por pré-carregamentos automáticos de apps que você raramente abre.",
                Drawbacks = "• Aplicativos usados com frequência podem abrir 1 a 2 segundos mais devagar (especialmente em HD).\n• Em PCs modernos com SSD NVMe e 16 GB+ de RAM, o ganho costuma ser mínimo.",
                IsApplied = IsServiceDisabled("SysMain")
            },
            new()
            {
                Id = "auto_standby_guard",
                Title = "Auto-ISLC: Guardião Automático de RAM Standby",
                ShortDescription = "Purga automaticamente o cache Standby do Windows quando a RAM livre cai durante jogos (0% toque no jogo)",
                ImpactTag = "AUTO RAM",
                RequiresAdmin = true,
                RequiresReboot = false,
                IsActionOnly = false,
                WhatItDoes = "Monitora a RAM física livre durante jogos/Modo Game. Quando a memória livre cair abaixo do limite (padrão 1,5 GB), invoca NtSetSystemInformation(MemoryPurgeStandbyList) automaticamente com intervalo mínimo de 2 min.",
                Benefits = "• Elimina micro-travadas (1% lows) em partidas longas sem precisar clicar em nada manualmente.\n• 0% risco anti-ban: atua apenas na lista Standby ociosa do Windows, sem jamais abrir handle nem tocar na memória do jogo.",
                Drawbacks = "• Requer Modo Administrador (privilégio SeProfileSingleProcessPrivilege).\n• Arquivos em cache ocioso fora do jogo são limpos (apps abertos depois podem levar 1–2s extras do SSD).",
                IsApplied = settings.Settings.AutoStandbyPurgeEnabled
            },
            // ==================== POLÍTICAS DE GRUPO OFICIAIS (GPO VIA REGISTRO) ====================
            new()
            {
                Id = "gpo_exclude_wu_drivers",
                Title = "GPO: Impedir Windows Update de sobrescrever Drivers",
                ShortDescription = "Evita que o Windows instale driver de vídeo antigo por cima do seu driver NVIDIA/AMD",
                ImpactTag = "POLÍTICA GPO",
                RequiresAdmin = true,
                RequiresReboot = false,
                WhatItDoes = "Aplica a Política de Grupo oficial ExcludeWUDriversInQualityUpdate = 1 em HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate.",
                Benefits = "• Evita o clássico problema do Windows Update substituir seu driver NVIDIA/AMD/Intel recente por uma versão antiga e causar tela preta ou queda de FPS.\n• Continua recebendo normalmente todas as atualizações de segurança do Windows.",
                Drawbacks = "• Você precisará atualizar drivers de vídeo/chipset manualmente pelo site/app da fabricante (NVIDIA App, AMD Adrenalin, etc.).",
                IsApplied = GetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate", 0) == 1
            },
            new()
            {
                Id = "gpo_no_auto_reboot",
                Title = "GPO: Bloquear Reinício Automático com Usuário Logado",
                ShortDescription = "Garante que o Windows Update nunca reinicie o PC sozinho durante jogos ou trabalho",
                ImpactTag = "POLÍTICA GPO",
                RequiresAdmin = true,
                RequiresReboot = false,
                WhatItDoes = "Aplica a Política de Grupo oficial NoAutoRebootWithLoggedOnUsers = 1 em HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate\\AU.",
                Benefits = "• Impede reinicializações surpresa no meio de uma partida, renderização ou download longo.\n• As atualizações de segurança continuam baixando normalmente sem quebrar o Windows Update.",
                Drawbacks = "• Você precisa clicar em 'Reiniciar' manualmente quando terminar de usar o PC para concluir atualizações pendentes.",
                IsApplied = GetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoRebootWithLoggedOnUsers", 0) == 1
            },
            new()
            {
                Id = "gpo_disable_widgets",
                Title = "GPO: Desativar Widgets & Feed WebView2",
                ShortDescription = "Encerra processos WebView2 (Chromium) dos Widgets que ficam usando RAM ociosa",
                ImpactTag = "POLÍTICA GPO",
                RequiresAdmin = true,
                RequiresReboot = true,
                WhatItDoes = "Aplica a Política de Grupo oficial AllowNewsAndInterests = 0 em HKLM\\SOFTWARE\\Policies\\Microsoft\\Dsh.",
                Benefits = "• Economiza entre 150 MB e 400 MB de RAM ociosa (especialmente notável em PCs com 8–16 GB).\n• Reduz processos WebView2 e tráfego de rede em segundo plano.",
                Drawbacks = "• Remove o botão de clima/notícias (Widgets) da barra de tarefas.\n• Pode exigir reiniciar o Explorer ou o PC para desaparecer completamente.",
                IsApplied = HasDwordEqual(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", 0)
            },
            new()
            {
                Id = "gpo_disable_copilot",
                Title = "GPO: Desativar Windows Copilot",
                ShortDescription = "Impede o carregamento da interface web do Copilot nativo do Windows",
                ImpactTag = "POLÍTICA GPO",
                RequiresAdmin = true,
                RequiresReboot = false,
                WhatItDoes = "Aplica a Política de Grupo oficial TurnOffWindowsCopilot = 1 em HKLM/HKCU\\SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsCopilot.",
                Benefits = "• Evita processos e barra lateral do Copilot consumindo memória e recursos visuais.\n• Deixa a barra de tarefas mais limpa.",
                Drawbacks = "• Desativa o assistente Copilot integrado ao Windows (basta desligar esta opção se quiser usá-lo novamente).",
                IsApplied = GetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 0) == 1
            },
            new()
            {
                Id = "gpo_disable_consumer_apps",
                Title = "GPO: Bloquear Bloatware Automático da Microsoft",
                ShortDescription = "Impede o Windows de baixar apps/jogos promocionais sozinho em segundo plano",
                ImpactTag = "POLÍTICA GPO",
                RequiresAdmin = true,
                RequiresReboot = false,
                WhatItDoes = "Aplica a Política de Grupo oficial DisableWindowsConsumerFeatures = 1 em HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\CloudContent.",
                Benefits = "• Evita downloads silenciosos de apps promocionais consumindo internet, disco e menu Iniciar.\n• Mantém a Microsoft Store funcionando normalmente para o que você escolher instalar.",
                Drawbacks = "• Sem efeitos colaterais negativos relevantes para o usuário doméstico.",
                IsApplied = GetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsConsumerFeatures", 0) == 1
            },
            new()
            {
                Id = "gpo_min_telemetry",
                Title = "GPO: Reduzir Telemetria ao Mínimo Seguro",
                ShortDescription = "Reduz envios de diagnóstico em segundo plano sem quebrar updates do Windows",
                ImpactTag = "POLÍTICA GPO",
                RequiresAdmin = true,
                RequiresReboot = false,
                WhatItDoes = "Aplica AllowTelemetry = 1 (Nível Básico/Obrigatório) em HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DataCollection.",
                Benefits = "• Diminui coleta e envio de logs em segundo plano (melhor privacidade e menos I/O ocioso em HD/SSD).\n• Usa nível 1 (compatível com Windows Home/Pro) para nunca quebrar atualizações ou apps da Microsoft.",
                Drawbacks = "• Relatórios automáticos de diagnóstico opcionais para a Microsoft ficam desativados.\n• Ganho direto em FPS é mínimo (foco em privacidade e limpeza de fundo).",
                IsApplied = HasDwordEqual(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", 1)
            },
            // ==================== MANUTENÇÃO REAL SOB DEMANDA ====================
            new()
            {
                Id = "ssd_retrim",
                Title = "Executar ReTRIM no SSD (Disco C:\\)",
                ShortDescription = "Envia comando TRIM nativo ao SSD para manter velocidade máxima de escrita",
                ImpactTag = "MANUTENÇÃO",
                RequiresAdmin = true,
                RequiresReboot = false,
                IsActionOnly = true,
                WhatItDoes = "Executa 'Optimize-Volume -DriveLetter C -ReTrim' nativo do Windows para liberar blocos órfãos no controlador do SSD (nunca desfragmenta SSD).",
                Benefits = "• Restaura a velocidade de escrita e coleta de lixo (Garbage Collection) do SSD/NVMe após apagar jogos pesados.\n• Seguro para SSDs — leva apenas alguns segundos.",
                Drawbacks = "• Gera atividade temporária de disco durante ~5 a 15 segundos (não execute durante uma partida).",
                IsApplied = false
            },
            new()
            {
                Id = "system_repair_sfc_dism",
                Title = "Reparar Integridade do Windows (DISM + SFC)",
                ShortDescription = "Verifica e corrige arquivos corrompidos do Windows que causam crashes e BSOD",
                ImpactTag = "MANUTENÇÃO",
                RequiresAdmin = true,
                RequiresReboot = false,
                IsActionOnly = true,
                WhatItDoes = "Executa 'DISM /Online /Cleanup-Image /RestoreHealth' seguido de 'sfc /scannow' em segundo plano para verificar e reparar arquivos corrompidos do sistema.",
                Benefits = "• Corrige DLLs e componentes do Windows danificados que causam fechamentos inesperados, travamentos e telas azuis em jogos.\n• 100% oficial da Microsoft e preserva todos os seus arquivos e programas.",
                Drawbacks = "• Processo demorado (pode levar de 3 a 10 minutos com uso moderado de disco/CPU).\n• Não execute enquanto estiver jogando.",
                IsApplied = false
            }
        };
    }

    public static (bool Ok, string Message) ApplyAdvancedTweak(
        string id, bool enable, SettingsService settings, bool isGameModeActive, GameModeService? gameMode = null)
    {
        try
        {
            switch (id)
            {
                case "disable_hvci":
                    if (!WindowsThemeService.IsRunningAsAdmin())
                        return (false, "Requer Modo Administrador (clique no escudo no topo).");
                    SetDword(
                        Registry.LocalMachine,
                        @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity",
                        "Enabled",
                        enable ? 0 : 1);
                    return (true, enable
                        ? "HVCI desativado — reinicie o PC para aplicar"
                        : "HVCI reativado — reinicie o PC para aplicar");

                case "enable_hags":
                    if (!WindowsThemeService.IsRunningAsAdmin())
                        return (false, "Requer Modo Administrador (clique no escudo no topo).");
                    SetDword(
                        Registry.LocalMachine,
                        @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers",
                        "HwSchMode",
                        enable ? 2 : 1);
                    return (true, enable
                        ? "HAGS ativado — reinicie o PC para aplicar"
                        : "HAGS desativado — reinicie o PC para aplicar");

                case "enable_gpu_msi_mode":
                    return SetPrimaryGpuMsiMode(enable);

                case "disable_mpo":
                    if (!WindowsThemeService.IsRunningAsAdmin())
                        return (false, "Requer Modo Administrador (clique no escudo no topo).");
                    using (var key = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Microsoft\Windows\Dwm", true))
                    {
                        if (key == null) return (false, "Sem permissão para alterar chave DWM.");
                        if (enable) key.SetValue("OverlayTestMode", 5, RegistryValueKind.DWord);
                        else key.DeleteValue("OverlayTestMode", throwOnMissingValue: false);
                    }
                    return (true, enable
                        ? "MPO desativado — reinicie o PC para aplicar"
                        : "MPO restaurado — reinicie o PC para aplicar");

                case "disable_core_parking":
                    return SetActivePowerSettingAC(
                        SubProcessorGuid, CoreParkingMinCoresGuid,
                        enable ? 100u : 0u,
                        enable ? "Core Parking desativado (100% dos núcleos ativos)" : "Core Parking padrão restaurado");

                case "disable_usb_suspend":
                    return SetActivePowerSettingAC(
                        SubUsbGuid, UsbSelectiveSuspendGuid,
                        enable ? 0u : 1u,
                        enable ? "Suspensão Seletiva de USB desativada" : "Suspensão Seletiva de USB restaurada");

                case "disable_pcie_aspm":
                    return SetActivePowerSettingAC(
                        SubPciExpressGuid, PcieAspmGuid,
                        enable ? 0u : 1u,
                        enable ? "Economia PCIe (ASPM) desativada" : "Economia PCIe (ASPM) restaurada");

                case "disable_fast_startup":
                    if (!WindowsThemeService.IsRunningAsAdmin())
                        return (false, "Requer Modo Administrador (clique no escudo no topo).");
                    SetDword(
                        Registry.LocalMachine,
                        @"SYSTEM\CurrentControlSet\Control\Session Manager\Power",
                        "HiberbootEnabled",
                        enable ? 0 : 1);
                    return (true, enable
                        ? "Inicialização Rápida desativada"
                        : "Inicialização Rápida restaurada");

                case "high_res_timer":
                    settings.Settings.AdvancedHighPrecisionTimer = enable;
                    settings.SaveSettings();
                    if (enable && isGameModeActive) EnableHighPrecisionTimer();
                    else if (!enable) DisableHighPrecisionTimer();
                    return (true, enable
                        ? "Timer 0,5 ms ativado para o Modo Game"
                        : "Timer de alta precisão desativado");

                case "auto_ac_dc_power":
                    settings.Settings.AutoSwitchPowerOnBattery = enable;
                    settings.SaveSettings();
                    if (enable && gameMode != null && !isGameModeActive)
                    {
                        gameMode.ApplyAutoBatteryPowerPlan();
                    }
                    return (true, enable
                        ? "Energia automática Tomada/Bateria ativada"
                        : "Energia automática Tomada/Bateria desativada");

                case "disable_wsearch":
                    return SetWindowsServiceState("WSearch", disable: enable, restoreStartMode: "delayed-auto", displayName: "Windows Search");

                case "disable_sysmain":
                    return SetWindowsServiceState("SysMain", disable: enable, restoreStartMode: "auto", displayName: "SysMain");

                case "auto_standby_guard":
                    if (enable && !WindowsThemeService.IsRunningAsAdmin())
                        return (false, "Requer Modo Administrador (clique no escudo no topo) para ativar o Auto-ISLC.");
                    settings.Settings.AutoStandbyPurgeEnabled = enable;
                    settings.SaveSettings();
                    return (true, enable
                        ? $"Auto-ISLC (Standby Guard) ATIVADO (< {settings.Settings.AutoStandbyThresholdMb / 1024.0:0.#} GB livres)"
                        : "Auto-ISLC (Standby Guard) DESATIVADO");

                case "gpo_exclude_wu_drivers":
                    return SetPolicyDword(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate", enable, 1,
                        "Windows Update bloqueado de sobrescrever drivers", "Drivers via Windows Update restaurados");

                case "gpo_no_auto_reboot":
                    return SetPolicyDword(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoRebootWithLoggedOnUsers", enable, 1,
                        "Reinício automático bloqueado enquanto logado", "Política de reinício restaurada");

                case "gpo_disable_widgets":
                    return SetPolicyDword(@"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", enable, 0,
                        "Widgets desativados via Política de Grupo (reinicie o PC)", "Widgets restaurados");

                case "gpo_disable_copilot":
                    if (!WindowsThemeService.IsRunningAsAdmin())
                        return (false, "Requer Modo Administrador (clique no escudo no topo).");
                    SetOrDeleteDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", enable, 1);
                    SetOrDeleteDword(Registry.CurrentUser, @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", enable, 1);
                    return (true, enable ? "Windows Copilot desativado via Política de Grupo" : "Windows Copilot restaurado");

                case "gpo_disable_consumer_apps":
                    return SetPolicyDword(@"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsConsumerFeatures", enable, 1,
                        "Instalação automática de bloatware bloqueada", "Política de apps promocionais restaurada");

                case "gpo_min_telemetry":
                    return SetPolicyDword(@"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", enable, 1,
                        "Telemetria limitada ao nível mínimo seguro", "Política de telemetria restaurada");

                case "ssd_retrim":
                    return RunSsdReTrim();

                case "system_repair_sfc_dism":
                    return RunSystemRepairDismSfc();

                default:
                    return (false, "Opção avançada desconhecida.");
            }
        }
        catch (UnauthorizedAccessException)
        {
            return (false, "Requer Modo Administrador (clique no escudo no topo).");
        }
        catch (Exception ex)
        {
            App.LogError($"AdvancedTweaksService.ApplyAdvancedTweak({id})", ex);
            return (false, "Não foi possível aplicar a opção avançada.");
        }
    }

    public static (bool IsEnabled, string GpuName) GetPrimaryGpuMsiStatus()
    {
        var info = FindPrimaryGpuRegistryPath();
        if (info == null) return (false, "");

        string msiPath = $@"{info.Value.SubKeyPath}\Device Parameters\Interrupt Management\MessageSignaledInterruptProperties";
        int val = GetDword(Registry.LocalMachine, msiPath, "MSISupported", 0);
        return (val == 1, info.Value.FriendlyName);
    }

    private static (bool Ok, string Message) SetPrimaryGpuMsiMode(bool enable)
    {
        if (!WindowsThemeService.IsRunningAsAdmin())
            return (false, "Requer Modo Administrador (clique no escudo no topo).");

        var info = FindPrimaryGpuRegistryPath();
        if (info == null)
            return (false, "Placa de vídeo PCI não encontrada no registro.");

        try
        {
            string msiPath = $@"{info.Value.SubKeyPath}\Device Parameters\Interrupt Management\MessageSignaledInterruptProperties";
            SetDword(Registry.LocalMachine, msiPath, "MSISupported", enable ? 1 : 0);
            return (true, enable
                ? $"Modo MSI ativado em {info.Value.FriendlyName} — reinicie o PC"
                : $"Modo MSI desativado em {info.Value.FriendlyName} — reinicie o PC");
        }
        catch (UnauthorizedAccessException)
        {
            return (false, "Requer Modo Administrador para alterar propriedades da GPU.");
        }
        catch (Exception ex)
        {
            App.LogError("AdvancedTweaksService.SetPrimaryGpuMsiMode", ex);
            return (false, "Não foi possível alterar o Modo MSI da GPU.");
        }
    }

    private static (string SubKeyPath, string FriendlyName)? _cachedPrimaryGpu;
    private static bool _primaryGpuResolved;

    private static (string SubKeyPath, string FriendlyName)? FindPrimaryGpuRegistryPath()
    {
        if (_primaryGpuResolved) return _cachedPrimaryGpu;
        _primaryGpuResolved = true;

        try
        {
            using var pciRoot = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\PCI", false);
            if (pciRoot == null) return null;

            (string SubKeyPath, string FriendlyName)? fallback = null;

            foreach (string deviceId in pciRoot.GetSubKeyNames())
            {
                using var devKey = pciRoot.OpenSubKey(deviceId, false);
                if (devKey == null) continue;

                foreach (string instanceId in devKey.GetSubKeyNames())
                {
                    using var instKey = devKey.OpenSubKey(instanceId, false);
                    if (instKey == null) continue;

                    string? classGuid = instKey.GetValue("ClassGUID")?.ToString();
                    if (!DisplayAdapterClassGuid.Equals(classGuid, StringComparison.OrdinalIgnoreCase))
                        continue;

                    string name = instKey.GetValue("DeviceDesc")?.ToString() ?? "Placa de Vídeo";
                    int semi = name.LastIndexOf(';');
                    if (semi >= 0 && semi + 1 < name.Length) name = name[(semi + 1)..].Trim();

                    string subPath = $@"SYSTEM\CurrentControlSet\Enum\PCI\{deviceId}\{instanceId}";
                    bool isDedicated = name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ||
                                       name.Contains("Radeon", StringComparison.OrdinalIgnoreCase) ||
                                       name.Contains("GeForce", StringComparison.OrdinalIgnoreCase) ||
                                       name.Contains("RTX", StringComparison.OrdinalIgnoreCase) ||
                                       name.Contains("GTX", StringComparison.OrdinalIgnoreCase) ||
                                       name.Contains("Arc", StringComparison.OrdinalIgnoreCase);

                    if (isDedicated)
                    {
                        _cachedPrimaryGpu = (subPath, name);
                        return _cachedPrimaryGpu;
                    }

                    fallback ??= (subPath, name);
                }
            }

            _cachedPrimaryGpu = fallback;
            return _cachedPrimaryGpu;
        }
        catch
        {
            return null;
        }
    }

    private static (bool Ok, string Message) SetWindowsServiceState(
        string serviceName, bool disable, string restoreStartMode, string displayName)
    {
        if (!WindowsThemeService.IsRunningAsAdmin())
            return (false, "Requer Modo Administrador (clique no escudo no topo).");

        try
        {
            if (disable)
            {
                RunSc($"config \"{serviceName}\" start= disabled");
                RunSc($"stop \"{serviceName}\"");
                return (true, $"{displayName} pausado e desativado");
            }
            else
            {
                RunSc($"config \"{serviceName}\" start= {restoreStartMode}");
                RunSc($"start \"{serviceName}\"");
                return (true, $"{displayName} restaurado e iniciado");
            }
        }
        catch (Exception ex)
        {
            App.LogError($"AdvancedTweaksService.SetWindowsServiceState({serviceName})", ex);
            return (false, $"Não foi possível alterar o serviço {displayName}.");
        }
    }

    private static bool IsServiceDisabled(string serviceName)
        => GetDword(Registry.LocalMachine, $@"SYSTEM\CurrentControlSet\Services\{serviceName}", "Start", 2) == 4;

    private static void RunSc(string args)
    {
        var psi = new ProcessStartInfo("sc.exe", args)
        {
            UseShellExecute = false,
            CreateNoWindow = true
        };
        using var p = Process.Start(psi);
        p?.WaitForExit(4000);
    }

    public static bool EnableHighPrecisionTimer()
    {
        if (_timerBoostActive) return true;
        try
        {
            if (NtQueryTimerResolution(out _, out uint maxRes, out _) == 0)
            {
                uint desired = Math.Clamp(maxRes, 5000u, 10000u);
                if (NtSetTimerResolution(desired, true, out _) == 0)
                {
                    _activeTimerResolution = desired;
                    _timerBoostActive = true;
                }
            }
        }
        catch { }
        return _timerBoostActive;
    }

    public static void DisableHighPrecisionTimer()
    {
        if (!_timerBoostActive) return;
        try
        {
            NtSetTimerResolution(_activeTimerResolution, false, out _);
        }
        catch { }
        finally
        {
            _timerBoostActive = false;
            _activeTimerResolution = 0;
        }
    }

    /// <summary>
    /// Auto-ISLC (Standby Guard): purga automaticamente a lista de Standby ociosa do Windows
    /// SOMENTE quando a RAM física livre cair abaixo do limiar configurado, com cooldown rígido de 2 minutos.
    /// Zero handle em processos de jogo — 0% risco anti-cheat.
    /// </summary>
    public static (bool Purged, long FreedBytes, double FreeRamAfterGb) TryAutoPurgeStandbyIfNeeded(int thresholdMb)
    {
        if (!WindowsThemeService.IsRunningAsAdmin())
            return (false, 0, 0);

        if ((DateTime.UtcNow - _lastAutoStandbyPurgeUtc).TotalSeconds < 120)
            return (false, 0, 0);

        var (_, usedBeforeGb, totalGb) = SystemHealthService.GetRamSnapshot();
        if (totalGb <= 0) return (false, 0, 0);

        double freeBeforeGb = Math.Max(0, totalGb - usedBeforeGb);
        double thresholdGb = Math.Clamp(thresholdMb, 512, 8192) / 1024.0;
        if (freeBeforeGb >= thresholdGb)
            return (false, 0, freeBeforeGb);

        if (!_standbyPrivilegeGranted)
        {
            _standbyPrivilegeGranted = EnablePrivilege("SeProfileSingleProcessPrivilege");
            if (!_standbyPrivilegeGranted) return (false, 0, freeBeforeGb);
        }

        try
        {
            _lastAutoStandbyPurgeUtc = DateTime.UtcNow;
            int command = MemoryPurgeStandbyList;
            int status = NtSetSystemInformation(SystemMemoryListInformation, ref command, sizeof(int));
            if (status != 0)
                return (false, 0, freeBeforeGb);

            var (_, usedAfterGb, _) = SystemHealthService.GetRamSnapshot();
            double freeAfterGb = Math.Max(0, totalGb - usedAfterGb);
            long freedBytes = (long)Math.Max(0, (freeAfterGb - freeBeforeGb) * 1024.0 * 1024.0 * 1024.0);
            return (true, freedBytes, freeAfterGb);
        }
        catch (Exception ex)
        {
            App.LogError("AdvancedTweaksService.TryAutoPurgeStandbyIfNeeded", ex);
            return (false, 0, freeBeforeGb);
        }
    }

    private static bool EnablePrivilege(string privilegeName)
    {
        IntPtr tokenHandle = IntPtr.Zero;
        try
        {
            if (!OpenProcessToken(GetCurrentProcess(), TokenAdjustPrivileges | TokenQuery, out tokenHandle))
                return false;

            if (!LookupPrivilegeValue(null, privilegeName, out Luid luid))
                return false;

            var tp = new TokenPrivileges
            {
                PrivilegeCount = 1,
                Luid = luid,
                Attributes = SePrivilegeEnabled
            };

            return AdjustTokenPrivileges(tokenHandle, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero) &&
                   Marshal.GetLastWin32Error() == 0;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (tokenHandle != IntPtr.Zero) CloseHandle(tokenHandle);
        }
    }

    private static (bool Ok, string Message) SetActivePowerSettingAC(
        Guid subGroupGuid, Guid settingGuid, uint targetValue, string successMessage)
    {
        IntPtr ptr = IntPtr.Zero;
        try
        {
            if (PowerGetActiveScheme(IntPtr.Zero, out ptr) != 0 || ptr == IntPtr.Zero)
                return (false, "Não foi possível ler o plano de energia atual.");

            Guid activeScheme = Marshal.PtrToStructure<Guid>(ptr);
            Guid sub = subGroupGuid;
            Guid set = settingGuid;

            uint writeRes = PowerWriteACValueIndex(IntPtr.Zero, ref activeScheme, ref sub, ref set, targetValue);
            if (writeRes != 0)
                return (false, "Sem permissão para alterar este ajuste de energia (tente em Modo Admin).");

            PowerSetActiveScheme(IntPtr.Zero, ref activeScheme);
            return (true, successMessage);
        }
        catch (Exception ex)
        {
            App.LogError("AdvancedTweaksService.SetActivePowerSettingAC", ex);
            return (false, "Erro ao ajustar parâmetro de energia.");
        }
        finally
        {
            if (ptr != IntPtr.Zero) LocalFree(ptr);
        }
    }

    private static uint? ReadActivePowerSettingAC(Guid subGroupGuid, Guid settingGuid)
    {
        IntPtr ptr = IntPtr.Zero;
        try
        {
            if (PowerGetActiveScheme(IntPtr.Zero, out ptr) != 0 || ptr == IntPtr.Zero)
                return null;

            Guid activeScheme = Marshal.PtrToStructure<Guid>(ptr);
            Guid sub = subGroupGuid;
            Guid set = settingGuid;
            if (PowerReadACValueIndex(IntPtr.Zero, ref activeScheme, ref sub, ref set, out uint val) == 0)
                return val;
        }
        catch { }
        finally
        {
            if (ptr != IntPtr.Zero) LocalFree(ptr);
        }
        return null;
    }

    private static bool IsCoreParkingDisabled()
        => (ReadActivePowerSettingAC(SubProcessorGuid, CoreParkingMinCoresGuid) ?? 0) >= 100;

    private static bool IsUsbSuspendDisabled()
        => ReadActivePowerSettingAC(SubUsbGuid, UsbSelectiveSuspendGuid) == 0;

    private static bool IsPcieAspmDisabled()
        => ReadActivePowerSettingAC(SubPciExpressGuid, PcieAspmGuid) == 0;

    private static bool IsHvciDisabled()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", false);
            object? val = key?.GetValue("Enabled");
            return val != null && Convert.ToInt32(val) == 0;
        }
        catch { return false; }
    }

    private static bool IsHagsEnabled()
        => GetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 1) == 2;

    private static bool IsMpoDisabled()
        => GetDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode", 0) == 5;

    private static bool IsFastStartupDisabled()
        => GetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", 1) == 0;

    private static (bool Ok, string Message) SetPolicyDword(
        string path, string name, bool enable, int enabledValue, string onMsg, string offMsg)
    {
        if (!WindowsThemeService.IsRunningAsAdmin())
            return (false, "Requer Modo Administrador (clique no escudo no topo).");

        SetOrDeleteDword(Registry.LocalMachine, path, name, enable, enabledValue);
        return (true, enable ? onMsg : offMsg);
    }

    private static void SetOrDeleteDword(RegistryKey root, string path, string name, bool enable, int value)
    {
        using var key = root.CreateSubKey(path, true);
        if (key == null) return;
        if (enable) key.SetValue(name, value, RegistryValueKind.DWord);
        else key.DeleteValue(name, throwOnMissingValue: false);
    }

    private static bool HasDwordEqual(RegistryKey root, string path, string name, int expected)
    {
        try
        {
            using var key = root.OpenSubKey(path, false);
            object? val = key?.GetValue(name);
            return val != null && Convert.ToInt32(val) == expected;
        }
        catch { return false; }
    }

    private static (bool Ok, string Message) RunSsdReTrim()
    {
        if (!WindowsThemeService.IsRunningAsAdmin())
            return (false, "Requer Modo Administrador (clique no escudo no topo).");
        if (SystemHealthService.IsAnyFullscreenOrD3DGameActive())
            return (false, "Feche o jogo em tela cheia antes de otimizar o SSD.");

        var run = NativeProcessRunner.Run(
            "powershell.exe",
            "-NoProfile -ExecutionPolicy Bypass -Command \"Optimize-Volume -DriveLetter C -ReTrim\"",
            timeoutMs: 60000,
            captureOutput: true);

        if (!run.Started)
            return (false, "Não foi possível iniciar o PowerShell.");
        if (run.TimedOut)
            return (false, "Tempo esgotado ao executar ReTRIM no SSD.");

        return run.ExitCode == 0
            ? (true, "ReTRIM executado com sucesso no SSD (C:\\)!")
            : (false, "Não foi possível executar ReTRIM (verifique se C:\\ é um SSD).");
    }

    private static (bool Ok, string Message) RunSystemRepairDismSfc()
    {
        if (!WindowsThemeService.IsRunningAsAdmin())
            return (false, "Requer Modo Administrador (clique no escudo no topo).");
        if (SystemHealthService.IsAnyFullscreenOrD3DGameActive())
            return (false, "Feche o jogo em tela cheia antes de rodar DISM + SFC.");

        var dism = NativeProcessRunner.Run(
            "dism.exe",
            "/Online /Cleanup-Image /RestoreHealth",
            timeoutMs: 600000,
            captureOutput: false);

        var sfc = NativeProcessRunner.Run(
            "sfc.exe",
            "/scannow",
            timeoutMs: 600000,
            captureOutput: false);

        if (!dism.Started && !sfc.Started)
            return (false, "Erro ao executar verificação DISM/SFC.");
        if (dism.TimedOut || sfc.TimedOut)
            return (false, "DISM/SFC atingiu o tempo limite de 10 minutos.");

        bool ok = dism.ExitCode == 0 && sfc.ExitCode == 0;
        return ok
            ? (true, "DISM + SFC concluídos: integridade do Windows verificada!")
            : (true, "DISM + SFC finalizados (reinicie o PC se algum reparo foi aplicado).");
    }

    private static int GetDword(RegistryKey root, string path, string name, int fallback)
        => SystemHelpers.GetRegistryDword(root, path, name, fallback);

    private static void SetDword(RegistryKey root, string path, string name, int value)
        => SystemHelpers.SetRegistryDword(root, path, name, value);
}
