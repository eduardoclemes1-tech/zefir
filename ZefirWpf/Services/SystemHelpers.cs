using System;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Microsoft.Win32;

namespace Zefir.Services;

/// <summary>
/// Utilitários compartilhados de Registro do Windows e detecção de adaptador de rede físico
/// (evita duplicação entre TweaksService, AdvancedTweaksService, SetupGuardianService e BenchmarkAndXRayService).
/// </summary>
public static class SystemHelpers
{
    private static readonly string[] VirtualAdapterKeywords =
    {
        "vEthernet", "WSL", "Hyper-V", "Radmin", "Hamachi", "ZeroTier", "Tailscale",
        "WireGuard", "TAP-", "Wintun", "VMware", "VirtualBox", "OpenVPN", "NordLynx",
        "Cloudflare", "Bluetooth", "Virtual", "Pseudo"
    };

    public static bool IsVirtualOrVpnAdapter(NetworkInterface n)
    {
        string info = $"{n.Name} {n.Description}";
        foreach (string kw in VirtualAdapterKeywords)
        {
            if (info.Contains(kw, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    public static NetworkInterface? GetPrimaryPhysicalNetworkInterface()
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

    public static int GetRegistryDword(RegistryKey root, string path, string name, int fallback)
    {
        try
        {
            using var key = root.OpenSubKey(path, false);
            object? val = key?.GetValue(name);
            return val != null ? Convert.ToInt32(val) : fallback;
        }
        catch
        {
            return fallback;
        }
    }

    public static bool HasRegistryDwordEqual(RegistryKey root, string path, string name, int expected)
    {
        try
        {
            using var key = root.OpenSubKey(path, false);
            object? val = key?.GetValue(name);
            return val != null && Convert.ToInt32(val) == expected;
        }
        catch
        {
            return false;
        }
    }

    public static string GetRegistryString(RegistryKey root, string path, string name, string fallback)
    {
        try
        {
            using var key = root.OpenSubKey(path, false);
            return key?.GetValue(name)?.ToString() ?? fallback;
        }
        catch
        {
            return fallback;
        }
    }

    public static void SetRegistryDword(RegistryKey root, string path, string name, int value)
    {
        using var key = root.CreateSubKey(path, true);
        key?.SetValue(name, value, RegistryValueKind.DWord);
    }

    public static void SetRegistryString(RegistryKey root, string path, string name, string value)
    {
        using var key = root.CreateSubKey(path, true);
        key?.SetValue(name, value, RegistryValueKind.String);
    }
}
