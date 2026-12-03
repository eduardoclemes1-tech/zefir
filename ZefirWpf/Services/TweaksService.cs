using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Win32;
using Zefir.Models;

namespace Zefir.Services;

/// <summary>
/// Ajustes reais e 100% reversíveis do Windows para jogos, PCs antigos e rede.
/// Nenhum "limpador de registro" perigoso — apenas otimizações seguras e documentadas.
/// </summary>
public static class TweaksService
{
    private const uint SpiSetMouse = 0x0004;
    private const uint SpifSendChange = 0x0002;
    private const uint SpifUpdateIniFile = 0x0001;
    private const uint WmSettingChange = 0x001A;
    private const uint SmtoAbortIfHung = 0x0002;
    private static readonly IntPtr HwndBroadcast = new(0xFFFF);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, int[] pvParam, uint fWinIni);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(
        IntPtr hWnd, uint msg, UIntPtr wParam, string lParam, uint fuFlags, uint uTimeout, out UIntPtr lpdwResult);

    public static List<TweakItem> LoadTweaks()
    {
        return new List<TweakItem>
        {
            new()
            {
                Id = "disable_gamedvr",
                Title = "Desativar Xbox Game DVR",
                Description = "Remove gravação oculta em segundo plano que derruba FPS em PCs antigos",
                ImpactTag = "+FPS",
                IsApplied = IsGameDvrDisabled()
            },
            new()
            {
                Id = "enable_gamemode",
                Title = "Ativar Modo de Jogo do Windows",
                Description = "Prioriza CPU/GPU para jogos e reduz interrupções do Windows Update",
                ImpactTag = "JOGOS",
                IsApplied = IsWindowsGameModeEnabled()
            },
            new()
            {
                Id = "disable_mouse_accel",
                Title = "Desativar Aceleração do Mouse",
                Description = "Mira 1:1 consistente sem variação por velocidade (ideal para FPS)",
                ImpactTag = "MIRA",
                IsApplied = IsMouseAccelDisabled()
            },
            new()
            {
                Id = "tcp_nodelay",
                Title = "Otimizar Latência TCP (Nagle)",
                Description = "Envia pacotes de jogos online sem retenção extra (requer Modo Admin)",
                ImpactTag = "REDE",
                IsApplied = IsTcpNoDelayEnabled()
            },
            new()
            {
                Id = "disable_bg_apps",
                Title = "Reduzir Apps em Segundo Plano",
                Description = "Impede apps da Microsoft Store de consumir RAM e CPU ociosos",
                ImpactTag = "+RAM",
                IsApplied = IsBgAppsDisabled()
            },
            new()
            {
                Id = "light_visual_mode",
                Title = "Modo Visual Leve (Animações Rápidas)",
                Description = "Acelera menus e remove animações de janela mantendo vidro Acrylic intacto",
                ImpactTag = "PC ANTIGO",
                IsApplied = IsLightVisualModeEnabled()
            },
            new()
            {
                Id = "reduce_suggestions",
                Title = "Desativar Sugestões & Telemetria UI",
                Description = "Remove dicas automáticas, anúncios no menu Iniciar e bloat leve",
                ImpactTag = "LEVEZA",
                IsApplied = AreSuggestionsDisabled()
            }
        };
    }

    public static (bool Ok, string Message) SetTweak(string id, bool apply)
    {
        try
        {
            switch (id)
            {
                case "disable_gamedvr":
                    SetDword(Registry.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", apply ? 0 : 1);
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", apply ? 0 : 1);
                    return (true, apply ? "Xbox Game DVR desativado" : "Xbox Game DVR restaurado");

                case "enable_gamemode":
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", apply ? 1 : 0);
                    return (true, apply ? "Modo de Jogo do Windows ativado" : "Modo de Jogo desativado");

                case "disable_mouse_accel":
                    SetString(Registry.CurrentUser, @"Control Panel\Mouse", "MouseSpeed", apply ? "0" : "1");
                    SetString(Registry.CurrentUser, @"Control Panel\Mouse", "MouseThreshold1", apply ? "0" : "6");
                    SetString(Registry.CurrentUser, @"Control Panel\Mouse", "MouseThreshold2", apply ? "0" : "10");
                    int[] mouseParams = apply ? new[] { 0, 0, 0 } : new[] { 6, 10, 1 };
                    SystemParametersInfo(SpiSetMouse, 0, mouseParams, SpifUpdateIniFile | SpifSendChange);
                    return (true, apply ? "Aceleração do mouse desativada" : "Aceleração do mouse restaurada");

                case "tcp_nodelay":
                    return SetTcpNoDelay(apply);

                case "disable_bg_apps":
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", apply ? 1 : 0);
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Search", "BackgroundAppGlobalToggle", apply ? 0 : 1);
                    return (true, apply ? "Apps em segundo plano reduzidos" : "Apps em segundo plano restaurados");

                case "light_visual_mode":
                    // Nunca desliga EnableTransparency para preservar o efeito Acrylic do Zefir e do Windows
                    SetString(Registry.CurrentUser, @"Control Panel\Desktop", "MenuShowDelay", apply ? "40" : "400");
                    SetString(Registry.CurrentUser, @"Control Panel\Desktop\WindowMetrics", "MinAnimate", apply ? "0" : "1");
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarAnimations", apply ? 0 : 1);
                    BroadcastSettingChange();
                    return (true, apply ? "Modo Visual Leve ativado" : "Animações restauradas");

                case "reduce_suggestions":
                    const string cdm = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
                    int v = apply ? 0 : 1;
                    SetDword(Registry.CurrentUser, cdm, "SubscribedContent-338389Enabled", v);
                    SetDword(Registry.CurrentUser, cdm, "SystemPaneSuggestionsEnabled", v);
                    SetDword(Registry.CurrentUser, cdm, "SoftLandingEnabled", v);
                    SetDword(Registry.CurrentUser, cdm, "RotatingLockScreenOverlayEnabled", v);
                    return (true, apply ? "Sugestões e dicas desativadas" : "Sugestões restauradas");

                default:
                    return (false, "Ajuste desconhecido.");
            }
        }
        catch (Exception ex)
        {
            App.LogError($"TweaksService.SetTweak({id})", ex);
            return (false, "Erro ao aplicar ajuste.");
        }
    }

    public static void RestoreAllDefaults()
    {
        foreach (var t in LoadTweaks())
        {
            // No Windows 10/11 o padrão nativo do Modo de Jogo é ativado (1)
            bool defaultState = t.Id == "enable_gamemode";
            if (t.Id == "tcp_nodelay" && !WindowsThemeService.IsRunningAsAdmin())
                continue;
            SetTweak(t.Id, apply: defaultState);
        }

        // Restaura EnableTransparency caso tenha sido desativado por versões anteriores
        try
        {
            SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 1);
            BroadcastSettingChange();
        }
        catch { }
    }

    private static (bool Ok, string Message) SetTcpNoDelay(bool apply)
    {
        if (!WindowsThemeService.IsRunningAsAdmin())
            return (false, "Clique no escudo (Modo Admin) no topo para ajustar TCP.");

        var iface = GetPrimaryActiveInterface();
        if (iface == null)
            return (false, "Nenhuma interface de rede ativa encontrada.");

        string regPath = $@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{iface.Id}";
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(regPath, writable: true);
            if (key == null)
                return (false, "Chave de interface TCP/IP não encontrada.");

            if (apply)
            {
                key.SetValue("TcpAckFrequency", 1, RegistryValueKind.DWord);
                key.SetValue("TCPNoDelay", 1, RegistryValueKind.DWord);
                return (true, $"TCP NoDelay ativado em {iface.Name}");
            }
            else
            {
                key.DeleteValue("TcpAckFrequency", throwOnMissingValue: false);
                key.DeleteValue("TCPNoDelay", throwOnMissingValue: false);
                return (true, $"TCP padrão restaurado em {iface.Name}");
            }
        }
        catch (UnauthorizedAccessException)
        {
            return (false, "Requer Modo Administrador para otimizar TCP.");
        }
        catch (Exception ex)
        {
            App.LogError("TweaksService.SetTcpNoDelay", ex);
            return (false, "Não foi possível alterar otimização TCP.");
        }
    }

    private static bool IsTcpNoDelayEnabled()
    {
        var iface = GetPrimaryActiveInterface();
        if (iface == null) return false;
        string regPath = $@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{iface.Id}";
        return GetDword(Registry.LocalMachine, regPath, "TCPNoDelay", 0) == 1 &&
               GetDword(Registry.LocalMachine, regPath, "TcpAckFrequency", 0) == 1;
    }

    public static async Task<List<PingTestResult>> TestPingAsync()
    {
        var targets = new List<(string Label, string Host)>
        {
            ("Cloudflare", "1.1.1.1"),
            ("Google", "8.8.8.8")
        };

        string? gateway = GetPrimaryGatewayIp();
        if (!string.IsNullOrWhiteSpace(gateway))
        {
            targets.Insert(0, ("Roteador", gateway));
        }

        var tasks = targets.Select(async t =>
        {
            try
            {
                using var ping = new Ping();
                var reply = await ping.SendPingAsync(t.Host, 1500);
                return new PingTestResult
                {
                    Label = t.Label,
                    Host = t.Host,
                    RoundtripMs = reply.Status == IPStatus.Success ? reply.RoundtripTime : -1,
                    Success = reply.Status == IPStatus.Success
                };
            }
            catch
            {
                return new PingTestResult
                {
                    Label = t.Label,
                    Host = t.Host,
                    RoundtripMs = -1,
                    Success = false
                };
            }
        });

        var results = await Task.WhenAll(tasks);
        return results.ToList();
    }

    public static (bool Ok, string Message) FlushDns()
    {
        try
        {
            var psi = new ProcessStartInfo("ipconfig.exe", "/flushdns")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            p?.WaitForExit(4000);
            return (true, "Cache DNS limpo com sucesso!");
        }
        catch
        {
            return (false, "Não foi possível limpar o DNS.");
        }
    }

    public static (bool Ok, string Message) ApplyFastDns(string provider)
    {
        if (!WindowsThemeService.IsRunningAsAdmin())
            return (false, "Clique no escudo (Modo Admin) no topo para trocar o DNS.");

        string? ifaceName = GetPrimaryActiveInterface()?.Name;
        if (string.IsNullOrEmpty(ifaceName))
            return (false, "Nenhuma interface de rede ativa encontrada.");

        try
        {
            if (provider.Equals("auto", StringComparison.OrdinalIgnoreCase))
            {
                bool okDhcp = RunNetsh($"interface ip set dns name=\"{ifaceName}\" source=dhcp");
                if (!okDhcp) return (false, $"Não foi possível restaurar DNS em {ifaceName}.");
                FlushDns();
                return (true, $"DNS restaurado (DHCP) em {ifaceName}");
            }

            (string primary, string secondary, string label) = provider.ToLowerInvariant() switch
            {
                "cloudflare" => ("1.1.1.1", "1.0.0.1", "Cloudflare 1.1.1.1"),
                "google" => ("8.8.8.8", "8.8.4.4", "Google 8.8.8.8"),
                _ => ("1.1.1.1", "1.0.0.1", "Cloudflare 1.1.1.1")
            };

            bool okPrimary = RunNetsh($"interface ip set dns name=\"{ifaceName}\" static {primary}");
            if (!okPrimary) return (false, $"Falha ao aplicar DNS em {ifaceName}.");
            RunNetsh($"interface ip add dns name=\"{ifaceName}\" {secondary} index=2");
            FlushDns();
            return (true, $"DNS {label} aplicado em {ifaceName}");
        }
        catch (Exception ex)
        {
            App.LogError("TweaksService.ApplyFastDns", ex);
            return (false, "Falha ao alterar DNS.");
        }
    }

    private static readonly string[] VirtualAdapterKeywords =
    {
        "vEthernet", "WSL", "Hyper-V", "Radmin", "Hamachi", "ZeroTier", "Tailscale",
        "WireGuard", "TAP-", "Wintun", "VMware", "VirtualBox", "OpenVPN", "NordLynx",
        "Cloudflare", "Bluetooth", "Virtual", "Pseudo"
    };

    private static bool IsVirtualOrVpnAdapter(NetworkInterface n)
    {
        string info = $"{n.Name} {n.Description}";
        foreach (string kw in VirtualAdapterKeywords)
        {
            if (info.Contains(kw, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static NetworkInterface? GetPrimaryActiveInterface()
    {
        try
        {
            var candidates = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n =>
                    n.OperationalStatus == OperationalStatus.Up &&
                    (n.NetworkInterfaceType == NetworkInterfaceType.Ethernet ||
                     n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) &&
                    !IsVirtualOrVpnAdapter(n) &&
                    n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork))
                .ToList();

            return candidates.FirstOrDefault(n => n.NetworkInterfaceType == NetworkInterfaceType.Ethernet)
                   ?? candidates.FirstOrDefault();
        }
        catch
        {
            return null;
        }
    }

    private static string? GetPrimaryGatewayIp()
    {
        try
        {
            var iface = GetPrimaryActiveInterface();
            return iface?.GetIPProperties().GatewayAddresses
                .FirstOrDefault(g => g.Address.AddressFamily == AddressFamily.InterNetwork)?
                .Address.ToString();
        }
        catch
        {
            return null;
        }
    }

    private static void BroadcastSettingChange()
    {
        try
        {
            SendMessageTimeout(HwndBroadcast, WmSettingChange, UIntPtr.Zero, "Policy", SmtoAbortIfHung, 250, out _);
        }
        catch { }
    }

    private static bool RunNetsh(string args)
    {
        var psi = new ProcessStartInfo("netsh.exe", args)
        {
            UseShellExecute = false,
            CreateNoWindow = true
        };
        using var p = Process.Start(psi);
        if (p == null) return false;
        p.WaitForExit(4000);
        return p.ExitCode == 0;
    }

    private static bool IsGameDvrDisabled()
        => GetDword(Registry.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", 1) == 0 &&
           GetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 1) == 0;

    private static bool IsWindowsGameModeEnabled()
        => GetDword(Registry.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1) == 1;

    private static bool IsMouseAccelDisabled()
        => GetString(Registry.CurrentUser, @"Control Panel\Mouse", "MouseSpeed", "1") == "0";

    private static bool IsBgAppsDisabled()
        => GetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", 0) == 1;

    private static bool IsLightVisualModeEnabled()
        => GetString(Registry.CurrentUser, @"Control Panel\Desktop\WindowMetrics", "MinAnimate", "1") == "0" &&
           GetString(Registry.CurrentUser, @"Control Panel\Desktop", "MenuShowDelay", "400") != "400";

    private static bool AreSuggestionsDisabled()
        => GetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SystemPaneSuggestionsEnabled", 1) == 0;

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

    private static string GetString(RegistryKey root, string path, string name, string fallback)
    {
        try
        {
            using var key = root.OpenSubKey(path, false);
            return key?.GetValue(name)?.ToString() ?? fallback;
        }
        catch { return fallback; }
    }

    private static void SetDword(RegistryKey root, string path, string name, int value)
    {
        using var key = root.CreateSubKey(path, true);
        key?.SetValue(name, value, RegistryValueKind.DWord);
    }

    private static void SetString(RegistryKey root, string path, string name, string value)
    {
        using var key = root.CreateSubKey(path, true);
        key?.SetValue(name, value, RegistryValueKind.String);
    }
}
