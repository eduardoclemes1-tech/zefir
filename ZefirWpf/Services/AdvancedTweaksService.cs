using System;
using System.Collections.Generic;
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

    private const int SystemMemoryListInformation = 80;
    private const int MemoryPurgeStandbyList = 4;
    private const uint TokenAdjustPrivileges = 0x0020;
    private const uint TokenQuery = 0x0008;
    private const uint SePrivilegeEnabled = 0x00000002;

    private static uint _activeTimerResolution;
    private static bool _timerBoostActive;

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

    [DllImport("kernel32.dll")]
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
                Drawbacks = "• Aumenta levemente o consumo elétrico e a temperatura da CPU em repouso.\n• Não recomendado se você usa notebook frequentemente fora da tomada (só altera o perfil AC/tomada).",
                IsApplied = IsCoreParkingDisabled()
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
                Id = "purge_standby",
                Title = "Purgar Memória Standby do Windows",
                ShortDescription = "Esvazia manualmente o cache de Standby preso na RAM (estilo RAMMap/ISLC)",
                ImpactTag = "AÇÃO RAM",
                RequiresAdmin = true,
                RequiresReboot = false,
                IsActionOnly = true,
                WhatItDoes = "Habilita SeProfileSingleProcessPrivilege e invoca NtSetSystemInformation(MemoryPurgeStandbyList) sob demanda para liberar páginas em espera presas na RAM.",
                Benefits = "• Resolve travamentos e quedas bruscas de FPS em PCs com 8–16 GB quando a lista de Standby do Windows não esvazia sozinha.\n• Executa apenas quando você clicar (nunca em loop automático durante partidas).",
                Drawbacks = "• Remove arquivos pré-carregados da RAM: programas reabertos logo em seguida podem levar alguns segundos extras para carregar do SSD/HD.\n• Evite executar no meio de uma partida aberta.",
                IsApplied = false
            }
        };
    }

    public static (bool Ok, string Message) ApplyAdvancedTweak(string id, bool enable, SettingsService settings, bool isGameModeActive)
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
                    return SetCoreParkingDisabled(enable);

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

                case "purge_standby":
                    return PurgeStandbyMemory();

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

    public static void EnableHighPrecisionTimer()
    {
        if (_timerBoostActive) return;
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

    public static (bool Ok, string Message) PurgeStandbyMemory()
    {
        if (!WindowsThemeService.IsRunningAsAdmin())
            return (false, "Requer Modo Administrador (clique no escudo no topo).");

        if (SystemHealthService.IsAnyFullscreenOrD3DGameActive())
            return (false, "Feche o jogo em tela cheia antes de purgar a memória Standby.");

        if (!EnablePrivilege("SeProfileSingleProcessPrivilege"))
            return (false, "Não foi possível obter privilégio SeProfileSingleProcessPrivilege.");

        try
        {
            int command = MemoryPurgeStandbyList;
            int status = NtSetSystemInformation(SystemMemoryListInformation, ref command, sizeof(int));
            if (status == 0)
                return (true, "Memória Standby do Windows limpa com sucesso!");

            return (false, $"Windows recusou a purga de Standby (status 0x{status:X8}).");
        }
        catch (Exception ex)
        {
            App.LogError("AdvancedTweaksService.PurgeStandbyMemory", ex);
            return (false, "Erro ao purgar memória Standby.");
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

    private static (bool Ok, string Message) SetCoreParkingDisabled(bool disableParking)
    {
        IntPtr ptr = IntPtr.Zero;
        try
        {
            if (PowerGetActiveScheme(IntPtr.Zero, out ptr) != 0 || ptr == IntPtr.Zero)
                return (false, "Não foi possível ler o plano de energia atual.");

            Guid activeScheme = Marshal.PtrToStructure<Guid>(ptr);
            Guid subProc = SubProcessorGuid;
            Guid cpMin = CoreParkingMinCoresGuid;

            // 100 = 100% dos núcleos ativos (desativa Core Parking); 0 = permite Core Parking padrão
            uint targetValue = disableParking ? 100u : 0u;
            uint writeRes = PowerWriteACValueIndex(IntPtr.Zero, ref activeScheme, ref subProc, ref cpMin, targetValue);
            if (writeRes != 0)
                return (false, "Sem permissão para alterar Core Parking (tente em Modo Admin).");

            PowerSetActiveScheme(IntPtr.Zero, ref activeScheme);
            return (true, disableParking
                ? "Core Parking desativado (100% dos núcleos ativos)"
                : "Core Parking padrão restaurado");
        }
        catch (Exception ex)
        {
            App.LogError("AdvancedTweaksService.SetCoreParkingDisabled", ex);
            return (false, "Erro ao ajustar Core Parking.");
        }
        finally
        {
            if (ptr != IntPtr.Zero) LocalFree(ptr);
        }
    }

    private static bool IsCoreParkingDisabled()
    {
        IntPtr ptr = IntPtr.Zero;
        try
        {
            if (PowerGetActiveScheme(IntPtr.Zero, out ptr) != 0 || ptr == IntPtr.Zero)
                return false;

            Guid activeScheme = Marshal.PtrToStructure<Guid>(ptr);
            Guid subProc = SubProcessorGuid;
            Guid cpMin = CoreParkingMinCoresGuid;
            if (PowerReadACValueIndex(IntPtr.Zero, ref activeScheme, ref subProc, ref cpMin, out uint val) == 0)
            {
                return val >= 100;
            }
        }
        catch { }
        finally
        {
            if (ptr != IntPtr.Zero) LocalFree(ptr);
        }
        return false;
    }

    private static bool IsHvciDisabled()
    {
        // Se a chave não existe, HVCI normalmente está desligado ou gerenciado pelo padrão; só marca ativo quando explicitamente 0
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

    private static int GetDword(RegistryKey root, string path, string name, int fallback)
    {
        try
        {
            using var key = root.OpenSubKey(path, false);
            object? val = key?.GetValue(name);
            return val != null ? Convert.ToInt32(val) : fallback;
        }
        catch { return fallback; }
    }

    private static void SetDword(RegistryKey root, string path, string name, int value)
    {
        using var key = root.CreateSubKey(path, true);
        key?.SetValue(name, value, RegistryValueKind.DWord);
    }
}
