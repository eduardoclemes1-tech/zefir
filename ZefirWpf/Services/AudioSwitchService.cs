using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace Zefir.Services;

public sealed class AudioEndpointItem
{
    public required string DeviceId { get; init; }
    public required string Name { get; init; }
    public bool IsDefault { get; init; }
    public bool IsCapture { get; init; }
    public bool IsDisconnectedPlaceholder { get; init; }

    public string DisplayLabel => IsDisconnectedPlaceholder
        ? $"{Name} (desconectado)"
        : (IsDefault ? $"✓ {Name}" : Name);
}

/// <summary>
/// Troca Automática de Áudio 100% nativa via Windows Core Audio COM (IMMDeviceEnumerator + IPolicyConfig):
/// - Zero dependência NuGet, zero processos-filho, zero toque em processos de jogos (0% risco anti-ban).
/// - Alterna dispositivo padrão de saída (Headset ↔ Caixa de Som) e microfone opcional em eConsole, eMultimedia e eCommunications.
/// </summary>
public static class AudioSwitchService
{
    private const uint DeviceStateActive = 0x00000001;
    private const uint ClsCtxAll = 23;
    private const int AudioSessionStateActive = 1;

    private static readonly Guid IidAudioSessionManager2 = new("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");
    private static readonly Dictionary<string, string> VoiceCallProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Discord"] = "Discord",
        ["DiscordPTB"] = "Discord PTB",
        ["DiscordCanary"] = "Discord Canary",
        ["Vesktop"] = "Vesktop",
        ["ArmCord"] = "ArmCord",
        ["ts3client_win64"] = "TeamSpeak",
        ["ts3client_win32"] = "TeamSpeak",
        ["ts5client_win64"] = "TeamSpeak",
        ["TeamSpeak"] = "TeamSpeak"
    };

    private enum EDataFlow
    {
        Render = 0,
        Capture = 1
    }

    private enum ERole
    {
        Console = 0,
        Multimedia = 1,
        Communications = 2
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey
    {
        public Guid fmtid;
        public uint pid;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct PropVariant
    {
        [FieldOffset(0)] public ushort vt;
        [FieldOffset(8)] public IntPtr pwszVal;
        [FieldOffset(16)] public ulong pad;
    }

    [ComImport]
    [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorCom { }

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(EDataFlow dataFlow, uint dwStateMask, out IMMDeviceCollection ppDevices);
        [PreserveSig] int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice ppEndpoint);
    }

    [ComImport]
    [Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint pcDevices);
        [PreserveSig] int Item(uint nDevice, out IMMDevice ppDevice);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, uint dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        [PreserveSig] int OpenPropertyStore(uint stgmAccess, out IPropertyStore ppProperties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
        [PreserveSig] int GetState(out uint pdwState);
    }

    [ComImport]
    [Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint cProps);
        [PreserveSig] int GetAt(uint iProp, out PropertyKey pkey);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant pv);
    }

    [ComImport]
    [Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        [PreserveSig] int GetAudioSessionControl(IntPtr audioSessionGuid, uint streamFlags, out IntPtr sessionControl);
        [PreserveSig] int GetSimpleAudioVolume(IntPtr audioSessionGuid, uint streamFlags, out IntPtr audioVolume);
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessionEnum);
    }

    [ComImport]
    [Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int sessionCount);
        [PreserveSig] int GetSession(int sessionIndex, [MarshalAs(UnmanagedType.IUnknown)] out object session);
    }

    [ComImport]
    [Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string displayName);
        [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string value, ref Guid eventContext);
        [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
        [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string value, ref Guid eventContext);
        [PreserveSig] int GetGroupingParam(out Guid groupingParam);
        [PreserveSig] int SetGroupingParam(ref Guid overrideValue, ref Guid eventContext);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr newNotifications);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr newNotifications);
        [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string retVal);
        [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string retVal);
        [PreserveSig] int GetProcessId(out uint retVal);
        [PreserveSig] int IsSystemSoundsSession();
        [PreserveSig] int SetDuckingPreference(bool optOut);
    }

    [ComImport]
    [Guid("f8679f50-850a-41cf-9c72-430f290290c8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat(string pszDeviceName, IntPtr ppFormat);
        [PreserveSig] int GetDeviceFormat(string pszDeviceName, bool bDefault, IntPtr ppFormat);
        [PreserveSig] int ResetDeviceFormat(string pszDeviceName);
        [PreserveSig] int SetDeviceFormat(string pszDeviceName, IntPtr pEndpointFormat, IntPtr mixFormat);
        [PreserveSig] int GetProcessingPeriod(string pszDeviceName, bool bDefault, IntPtr pmftDefaultPeriod, IntPtr pmftMinimumPeriod);
        [PreserveSig] int SetProcessingPeriod(string pszDeviceName, IntPtr pmftPeriod);
        [PreserveSig] int GetShareMode(string pszDeviceName, IntPtr pMode);
        [PreserveSig] int SetShareMode(string pszDeviceName, IntPtr mode);
        [PreserveSig] int GetPropertyValue(string pszDeviceName, bool bFxStore, IntPtr key, IntPtr pv);
        [PreserveSig] int SetPropertyValue(string pszDeviceName, bool bFxStore, IntPtr key, IntPtr pv);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceId, int role);
    }

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant pvar);

    private static readonly Guid PolicyConfigClsid = new("870af99c-171d-4f9e-af0d-e63df40c2bc9");
    private static readonly PropertyKey FriendlyNameKey = new()
    {
        fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"),
        pid = 14
    };

    public static List<AudioEndpointItem> GetPlaybackDevices()
        => EnumerateEndpoints(EDataFlow.Render, isCapture: false);

    public static List<AudioEndpointItem> GetCaptureDevices()
        => EnumerateEndpoints(EDataFlow.Capture, isCapture: true);

    public static AudioEndpointItem? GetDefaultPlaybackDevice()
        => GetPlaybackDevices().FirstOrDefault(d => d.IsDefault);

    public static AudioEndpointItem? GetDefaultCaptureDevice()
        => GetCaptureDevices().FirstOrDefault(d => d.IsDefault);

    public static (bool Ok, string Message, string? AppliedName) SetDefaultDevice(
        string? deviceId,
        string? fallbackName,
        bool isCapture)
    {
        if (string.IsNullOrWhiteSpace(deviceId) && string.IsNullOrWhiteSpace(fallbackName))
            return (false, "Nenhum dispositivo selecionado.", null);

        var activeDevices = isCapture ? GetCaptureDevices() : GetPlaybackDevices();
        AudioEndpointItem? match = null;

        if (!string.IsNullOrWhiteSpace(deviceId))
        {
            match = activeDevices.FirstOrDefault(d => d.DeviceId.Equals(deviceId, StringComparison.OrdinalIgnoreCase));
        }
        if (match == null && !string.IsNullOrWhiteSpace(fallbackName))
        {
            match = activeDevices.FirstOrDefault(d => d.Name.Equals(fallbackName, StringComparison.OrdinalIgnoreCase));
        }

        if (match == null)
        {
            string label = string.IsNullOrWhiteSpace(fallbackName) ? "Dispositivo" : fallbackName;
            return (false, $"{label} não está conectado no momento.", null);
        }

        // Evita re-aplicar COM se já for o dispositivo padrão (evita mini estalo/reinit de áudio)
        if (match.IsDefault)
        {
            return (true, $"Áudio já está em {match.Name}", match.Name);
        }

        object? policyObj = null;
        try
        {
            var type = Type.GetTypeFromCLSID(PolicyConfigClsid);
            if (type == null)
                return (false, "Controlador de áudio do Windows indisponível.", null);

            policyObj = Activator.CreateInstance(type);
            if (policyObj is not IPolicyConfig policy)
                return (false, "Interface IPolicyConfig não suportada nesta versão do Windows.", null);

            int hr0 = policy.SetDefaultEndpoint(match.DeviceId, (int)ERole.Console);
            int hr1 = policy.SetDefaultEndpoint(match.DeviceId, (int)ERole.Multimedia);
            int hr2 = policy.SetDefaultEndpoint(match.DeviceId, (int)ERole.Communications);

            if (hr0 != 0 && hr1 != 0 && hr2 != 0)
                return (false, $"Windows recusou trocar para {match.Name} (HRESULT 0x{hr1:X8}).", null);

            return (true, $"Áudio alterado para {match.Name}", match.Name);
        }
        catch (Exception ex)
        {
            App.LogError("AudioSwitchService.SetDefaultDevice", ex);
            return (false, $"Erro ao trocar áudio para {match.Name}.", null);
        }
        finally
        {
            if (policyObj != null && Marshal.IsComObject(policyObj))
                Marshal.ReleaseComObject(policyObj);
        }
    }

    public static bool IsDeviceCurrentlyDefault(string? deviceId, string? fallbackName, bool isCapture)
    {
        if (string.IsNullOrWhiteSpace(deviceId) && string.IsNullOrWhiteSpace(fallbackName))
            return false;

        var def = isCapture ? GetDefaultCaptureDevice() : GetDefaultPlaybackDevice();
        if (def == null) return false;

        if (!string.IsNullOrWhiteSpace(deviceId) &&
            def.DeviceId.Equals(deviceId, StringComparison.OrdinalIgnoreCase))
            return true;

        if (!string.IsNullOrWhiteSpace(fallbackName) &&
            def.Name.Equals(fallbackName, StringComparison.OrdinalIgnoreCase))
            return true;

        return false;
    }

    public static bool IsLikelyBluetoothHandsFree(string? deviceName)
    {
        if (string.IsNullOrWhiteSpace(deviceName)) return false;
        return deviceName.Contains("Hands-Free", StringComparison.OrdinalIgnoreCase) ||
               deviceName.Contains("AG Audio", StringComparison.OrdinalIgnoreCase) ||
               deviceName.Contains("Bluetooth", StringComparison.OrdinalIgnoreCase);
    }

    public static List<string> GetActiveCaptureProcessNames()
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        CollectActiveCaptureProcesses(stopOnVoiceMatch: false, result, out _);
        return result.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static bool IsDiscordInVoiceCall(HashSet<string>? runningProcesses = null)
        => IsVoiceCallActive(runningProcesses, out _);

    public static bool IsVoiceCallActive(HashSet<string>? runningProcesses, out string? voiceAppLabel)
    {
        voiceAppLabel = null;
        if (runningProcesses != null && !VoiceCallProcesses.Keys.Any(runningProcesses.Contains))
            return false;

        return CollectActiveCaptureProcesses(stopOnVoiceMatch: true, output: null, out voiceAppLabel);
    }

    private static bool CollectActiveCaptureProcesses(bool stopOnVoiceMatch, HashSet<string>? output, out string? matchedVoiceLabel)
    {
        matchedVoiceLabel = null;
        IMMDeviceEnumerator? enumerator = null;
        IMMDeviceCollection? collection = null;
        Dictionary<uint, string>? pidMap = null;

        try
        {
            enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            if (enumerator.EnumAudioEndpoints(EDataFlow.Capture, DeviceStateActive, out collection) != 0 || collection == null)
                return false;

            if (collection.GetCount(out uint count) != 0 || count == 0)
                return false;

            for (uint i = 0; i < count; i++)
            {
                if (collection.Item(i, out var dev) != 0 || dev == null) continue;
                object? mgrObj = null;
                IAudioSessionEnumerator? sesEnum = null;
                try
                {
                    Guid iid = IidAudioSessionManager2;
                    if (dev.Activate(ref iid, ClsCtxAll, IntPtr.Zero, out mgrObj) != 0 || mgrObj is not IAudioSessionManager2 mgr)
                        continue;

                    if (mgr.GetSessionEnumerator(out sesEnum) != 0 || sesEnum == null)
                        continue;

                    if (sesEnum.GetCount(out int sessionCount) != 0 || sessionCount <= 0)
                        continue;

                    for (int s = 0; s < sessionCount; s++)
                    {
                        if (sesEnum.GetSession(s, out var sessionObj) != 0 || sessionObj == null) continue;
                        try
                        {
                            if (sessionObj is not IAudioSessionControl2 ctl)
                                continue;

                            if (ctl.GetState(out int state) != 0 || state != AudioSessionStateActive)
                                continue;

                            if (ctl.GetProcessId(out uint pid) != 0 || pid == 0)
                                continue;

                            pidMap ??= SystemHealthService.GetRunningProcessMapFast();
                            if (!pidMap.TryGetValue(pid, out string? procName) || string.IsNullOrWhiteSpace(procName))
                                continue;

                            output?.Add(procName);
                            if (stopOnVoiceMatch && VoiceCallProcesses.TryGetValue(procName, out string? label))
                            {
                                matchedVoiceLabel = label;
                                return true;
                            }
                        }
                        finally
                        {
                            if (Marshal.IsComObject(sessionObj)) Marshal.ReleaseComObject(sessionObj);
                        }
                    }
                }
                finally
                {
                    if (sesEnum != null && Marshal.IsComObject(sesEnum)) Marshal.ReleaseComObject(sesEnum);
                    if (mgrObj != null && Marshal.IsComObject(mgrObj)) Marshal.ReleaseComObject(mgrObj);
                    if (Marshal.IsComObject(dev)) Marshal.ReleaseComObject(dev);
                }
            }
        }
        catch (Exception ex)
        {
            App.LogError("AudioSwitchService.CollectActiveCaptureProcesses", ex);
        }
        finally
        {
            if (collection != null && Marshal.IsComObject(collection)) Marshal.ReleaseComObject(collection);
            if (enumerator != null && Marshal.IsComObject(enumerator)) Marshal.ReleaseComObject(enumerator);
        }

        return false;
    }

    private static List<AudioEndpointItem> EnumerateEndpoints(EDataFlow flow, bool isCapture)
    {
        var list = new List<AudioEndpointItem>();
        IMMDeviceEnumerator? enumerator = null;
        IMMDeviceCollection? collection = null;
        IMMDevice? defaultDev = null;

        try
        {
            enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            string defaultId = "";

            if (enumerator.GetDefaultAudioEndpoint(flow, ERole.Multimedia, out defaultDev) == 0 && defaultDev != null)
            {
                if (defaultDev.GetId(out string id) == 0 && !string.IsNullOrWhiteSpace(id))
                    defaultId = id;
                Marshal.ReleaseComObject(defaultDev);
                defaultDev = null;
            }

            if (enumerator.EnumAudioEndpoints(flow, DeviceStateActive, out collection) == 0 && collection != null)
            {
                if (collection.GetCount(out uint count) == 0)
                {
                    for (uint i = 0; i < count; i++)
                    {
                        if (collection.Item(i, out var dev) != 0 || dev == null) continue;
                        try
                        {
                            if (dev.GetId(out string id) != 0 || string.IsNullOrWhiteSpace(id)) continue;
                            string name = ReadFriendlyName(dev) ?? id;
                            list.Add(new AudioEndpointItem
                            {
                                DeviceId = id,
                                Name = name,
                                IsDefault = id.Equals(defaultId, StringComparison.OrdinalIgnoreCase),
                                IsCapture = isCapture
                            });
                        }
                        finally
                        {
                            Marshal.ReleaseComObject(dev);
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            App.LogError("AudioSwitchService.EnumerateEndpoints", ex);
        }
        finally
        {
            if (defaultDev != null && Marshal.IsComObject(defaultDev)) Marshal.ReleaseComObject(defaultDev);
            if (collection != null && Marshal.IsComObject(collection)) Marshal.ReleaseComObject(collection);
            if (enumerator != null && Marshal.IsComObject(enumerator)) Marshal.ReleaseComObject(enumerator);
        }

        return list
            .OrderByDescending(d => d.IsDefault)
            .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string? ReadFriendlyName(IMMDevice dev)
    {
        IPropertyStore? store = null;
        try
        {
            if (dev.OpenPropertyStore(0, out store) != 0 || store == null)
                return null;

            var key = FriendlyNameKey;
            if (store.GetValue(ref key, out var pv) == 0)
            {
                try
                {
                    if (pv.vt == 31 && pv.pwszVal != IntPtr.Zero) // VT_LPWSTR = 31
                        return Marshal.PtrToStringUni(pv.pwszVal)?.Trim();
                }
                finally
                {
                    PropVariantClear(ref pv);
                }
            }
        }
        catch { }
        finally
        {
            if (store != null && Marshal.IsComObject(store))
                Marshal.ReleaseComObject(store);
        }
        return null;
    }
}
