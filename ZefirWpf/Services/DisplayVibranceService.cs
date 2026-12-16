using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace Zefir.Services;

public enum VibranceGpuBackend
{
    None,
    Nvidia,
    Amd
}

public sealed record VibranceProPreset(
    string Id,
    string Name,
    int Percent,
    string Description)
{
    public string DisplayLabel => $"{Name} ({Percent}%)";
}

/// <summary>
/// Auto-Vibrance / Saturação de Cores 100% nativo via driver oficial da GPU (0% risco anti-cheat):
/// - NVIDIA: nvapi64.dll (NvAPI_GetDVCInfoEx / NvAPI_SetDVCLevelEx — mesmo mecanismo do Painel NVIDIA e vibranceGUI).
/// - AMD Radeon: atiadlxx.dll (ADL_Display_Color_Get / ADL_Display_Color_Set com ADL_DISPLAY_COLOR_SATURATION).
/// - Zero injeção de DLL em jogos, zero overlay, zero toque em arquivos/memória de jogos.
/// - Salva a saturação original do desktop antes de aplicar e restaura ao fechar o jogo ou sair do Zefir.
/// </summary>
public static class DisplayVibranceService
{
    public static readonly List<VibranceProPreset> ProCatalog = new()
    {
        new("default_50", "🖥️ Padrão / Natural", 50, "aspas / s1mple / ZywOo (GPU padrão — cores naturais no Desktop)"),
        new("niko_60",    "🎯 NiKo — Controle Fino", 60, "Realce sutil usado por NiKo em CS2 — mais nitidez sem cansar a vista"),
        new("fallen_70",  "⚡ FalleN — Equilibrado Pro", 70, "Destaque limpo de inimigos em mapas cinzas (CS2 / Valorant) sem estourar o HUD"),
        new("comp_75",    "🔥 Competitivo (Recomendado)", 75, "Ponto ideal entre visibilidade máxima de inimigos e conforto visual"),
        new("shroud_85",  "💥 Shroud / ScreaM", 85, "Cores bem vivas para detectar cabeças e outlines rápido em Valorant & CS2"),
        new("tenz_100",   "🌟 TenZ — Máxima Saturação", 100, "Digital Vibrance no máximo (como o TenZ no Valorant) — contraste extremo")
    };

    // ==================== NVIDIA NVAPI (DINÂMICO VIA nvapi_QueryInterface) ====================
    private const uint NvApiIdInitialize = 0x0150E828;
    private const uint NvApiIdUnload = 0xD22BDD7E;
    private const uint NvApiIdEnumDisplayHandle = 0x9ABDD40D;
    private const uint NvApiIdGetDvcInfoEx = 0x0E45002D;
    private const uint NvApiIdSetDvcLevelEx = 0x4A82C2B1;

    [StructLayout(LayoutKind.Sequential)]
    private struct NvDisplayDvcInfoEx
    {
        public uint Version;
        public int CurrentLevel;
        public int MinLevel;
        public int MaxLevel;
        public int DefaultLevel;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr NvApiQueryInterfaceDelegate(uint id);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvApiSimpleDelegate();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvApiEnumDisplayHandleDelegate(int thisEnum, out IntPtr nvDisplayHandle);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvApiDvcInfoExDelegate(IntPtr nvDisplayHandle, uint outputId, ref NvDisplayDvcInfoEx dvcInfo);

    // ==================== AMD ADL (DINÂMICO VIA atiadlxx.dll) ====================
    private const int AdlDisplayColorSaturation = 1 << 2; // 4

    [StructLayout(LayoutKind.Sequential)]
    private struct AdlDisplayId
    {
        public int DisplayLogicalIndex;
        public int DisplayPhysicalIndex;
        public int DisplayLogicalAdapterIndex;
        public int DisplayPhysicalAdapterIndex;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    private struct AdlDisplayInfo
    {
        public AdlDisplayId DisplayID;
        public int DisplayControllerIndex;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string DisplayManufacturerName;
        public int DisplayType;
        public int DisplayOutputType;
        public int DisplayConnector;
        public int DisplayInfoMask;
        public int DisplayInfoValue;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr AdlMemoryAllocDelegate(int size);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int AdlMainControlCreateDelegate(AdlMemoryAllocDelegate callback, int enumConnectedAdapters);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int AdlMainControlDestroyDelegate();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int AdlAdapterNumberOfAdaptersGetDelegate(out int numAdapters);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int AdlDisplayDisplayInfoGetDelegate(int adapterIndex, out int numDisplays, out IntPtr info, int forceDetect);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int AdlDisplayColorGetDelegate(
        int adapterIndex, int displayIndex, int colorType,
        out int currentValue, out int defaultValue, out int minValue, out int maxValue, out int stepValue);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int AdlDisplayColorSetDelegate(int adapterIndex, int displayIndex, int colorType, int currentValue);

    // Mantém o delegate fixo em memória estática para que o GC nunca o colete durante chamadas ADL
    private static readonly AdlMemoryAllocDelegate AdlAllocCallback = size => Marshal.AllocHGlobal(size);

    private static readonly object Sync = new();
    private static VibranceGpuBackend? _cachedBackend;
    private static int? _savedOriginalPercent;

    public static bool IsBoosted { get; private set; }
    public static int ActivePercent { get; private set; } = 50;

    public static VibranceGpuBackend DetectGpuBackend()
    {
        lock (Sync)
        {
            if (_cachedBackend.HasValue) return _cachedBackend.Value;

            if (TryProbeNvidia())
            {
                _cachedBackend = VibranceGpuBackend.Nvidia;
                return VibranceGpuBackend.Nvidia;
            }

            if (TryProbeAmd())
            {
                _cachedBackend = VibranceGpuBackend.Amd;
                return VibranceGpuBackend.Amd;
            }

            _cachedBackend = VibranceGpuBackend.None;
            return VibranceGpuBackend.None;
        }
    }

    public static string GetBackendLabel() => DetectGpuBackend() switch
    {
        VibranceGpuBackend.Nvidia => "NVIDIA Digital Vibrance",
        VibranceGpuBackend.Amd => "AMD Radeon Saturation",
        _ => "GPU NVIDIA/AMD não detectada"
    };

    public static VibranceProPreset? FindPresetByPercent(int percent)
        => ProCatalog.FirstOrDefault(p => p.Percent == percent);

    public static (bool Ok, string Message) ApplyVibrancePercent(int targetPercent, bool markAsBoosted = true)
    {
        int clamped = Math.Clamp(targetPercent, 50, 100);
        lock (Sync)
        {
            var backend = DetectGpuBackend();
            if (backend == VibranceGpuBackend.None)
                return (false, "Nenhuma GPU NVIDIA ou AMD compatível detectada neste monitor.");

            // Captura a saturação original do desktop antes da primeira alteração
            if (!_savedOriginalPercent.HasValue)
            {
                int? current = backend == VibranceGpuBackend.Nvidia
                    ? ReadNvidiaCurrentPercent()
                    : ReadAmdCurrentPercent();
                _savedOriginalPercent = Math.Clamp(current ?? 50, 50, 100);
            }

            bool ok = backend == VibranceGpuBackend.Nvidia
                ? SetNvidiaVibrancePercent(clamped)
                : SetAmdVibrancePercent(clamped);

            if (!ok)
                return (false, $"O driver ({GetBackendLabel()}) não aceitou alterar a saturação para {clamped}%.");

            ActivePercent = clamped;
            IsBoosted = markAsBoosted && clamped != (_savedOriginalPercent ?? 50);
            return (true, $"Saturação aplicada: {clamped}% ({GetBackendLabel()})");
        }
    }

    public static (bool Ok, string Message, int RestoredPercent) RestoreOriginalVibrance(int fallbackDesktopPercent = 50)
    {
        lock (Sync)
        {
            int target = Math.Clamp(_savedOriginalPercent ?? fallbackDesktopPercent, 50, 100);
            var backend = DetectGpuBackend();
            if (backend == VibranceGpuBackend.None)
            {
                IsBoosted = false;
                ActivePercent = target;
                return (false, "Driver de vídeo indisponível.", target);
            }

            bool ok = backend == VibranceGpuBackend.Nvidia
                ? SetNvidiaVibrancePercent(target)
                : SetAmdVibrancePercent(target);

            IsBoosted = false;
            ActivePercent = target;
            _savedOriginalPercent = null;

            return ok
                ? (true, $"Saturação restaurada para {target}%", target)
                : (false, "Não foi possível restaurar a saturação padrão.", target);
        }
    }

    // ==================== IMPLEMENTAÇÃO NVIDIA ====================

    private static bool TryProbeNvidia()
    {
        if (!NativeLibrary.TryLoad("nvapi64.dll", out IntPtr lib))
            return false;

        try
        {
            if (!TryResolveNvApi(lib, out var init, out var unload, out var enumDisp, out var getDvc, out _))
                return false;

            if (init() != 0) return false;
            try
            {
                if (enumDisp(0, out IntPtr hDisp) != 0 || hDisp == IntPtr.Zero)
                    return false;

                var info = CreateDvcStruct();
                return getDvc(hDisp, 0, ref info) == 0 && info.MaxLevel > info.DefaultLevel;
            }
            finally
            {
                try { unload?.Invoke(); } catch { }
            }
        }
        catch
        {
            return false;
        }
        finally
        {
            NativeLibrary.Free(lib);
        }
    }

    private static int? ReadNvidiaCurrentPercent()
    {
        if (!NativeLibrary.TryLoad("nvapi64.dll", out IntPtr lib))
            return null;

        try
        {
            if (!TryResolveNvApi(lib, out var init, out var unload, out var enumDisp, out var getDvc, out _))
                return null;

            if (init() != 0) return null;
            try
            {
                if (enumDisp(0, out IntPtr hDisp) != 0 || hDisp == IntPtr.Zero)
                    return null;

                var info = CreateDvcStruct();
                if (getDvc(hDisp, 0, ref info) != 0) return null;
                return RawToPercent(info.CurrentLevel, info.MinLevel, info.DefaultLevel, info.MaxLevel);
            }
            finally
            {
                try { unload?.Invoke(); } catch { }
            }
        }
        catch
        {
            return null;
        }
        finally
        {
            NativeLibrary.Free(lib);
        }
    }

    private static bool SetNvidiaVibrancePercent(int percent)
    {
        if (!NativeLibrary.TryLoad("nvapi64.dll", out IntPtr lib))
            return false;

        try
        {
            if (!TryResolveNvApi(lib, out var init, out var unload, out var enumDisp, out var getDvc, out var setDvc))
                return false;

            if (init() != 0) return false;
            try
            {
                bool anyApplied = false;
                for (int i = 0; i < 8; i++)
                {
                    if (enumDisp(i, out IntPtr hDisp) != 0 || hDisp == IntPtr.Zero)
                        break;

                    var info = CreateDvcStruct();
                    if (getDvc(hDisp, 0, ref info) != 0) continue;

                    info.CurrentLevel = PercentToRaw(percent, info.MinLevel, info.DefaultLevel, info.MaxLevel);
                    if (setDvc(hDisp, 0, ref info) == 0)
                    {
                        anyApplied = true;
                    }
                }
                return anyApplied;
            }
            finally
            {
                try { unload?.Invoke(); } catch { }
            }
        }
        catch (Exception ex)
        {
            App.LogError("DisplayVibranceService.SetNvidiaVibrancePercent", ex);
            return false;
        }
        finally
        {
            NativeLibrary.Free(lib);
        }
    }

    private static bool TryResolveNvApi(
        IntPtr lib,
        out NvApiSimpleDelegate init,
        out NvApiSimpleDelegate? unload,
        out NvApiEnumDisplayHandleDelegate enumDisp,
        out NvApiDvcInfoExDelegate getDvc,
        out NvApiDvcInfoExDelegate setDvc)
    {
        init = null!;
        unload = null;
        enumDisp = null!;
        getDvc = null!;
        setDvc = null!;

        if (!NativeLibrary.TryGetExport(lib, "nvapi_QueryInterface", out IntPtr qiPtr) || qiPtr == IntPtr.Zero)
            return false;

        var qi = Marshal.GetDelegateForFunctionPointer<NvApiQueryInterfaceDelegate>(qiPtr);

        IntPtr pInit = qi(NvApiIdInitialize);
        IntPtr pUnload = qi(NvApiIdUnload);
        IntPtr pEnum = qi(NvApiIdEnumDisplayHandle);
        IntPtr pGet = qi(NvApiIdGetDvcInfoEx);
        IntPtr pSet = qi(NvApiIdSetDvcLevelEx);

        if (pInit == IntPtr.Zero || pEnum == IntPtr.Zero || pGet == IntPtr.Zero || pSet == IntPtr.Zero)
            return false;

        init = Marshal.GetDelegateForFunctionPointer<NvApiSimpleDelegate>(pInit);
        if (pUnload != IntPtr.Zero)
            unload = Marshal.GetDelegateForFunctionPointer<NvApiSimpleDelegate>(pUnload);
        enumDisp = Marshal.GetDelegateForFunctionPointer<NvApiEnumDisplayHandleDelegate>(pEnum);
        getDvc = Marshal.GetDelegateForFunctionPointer<NvApiDvcInfoExDelegate>(pGet);
        setDvc = Marshal.GetDelegateForFunctionPointer<NvApiDvcInfoExDelegate>(pSet);
        return true;
    }

    private static NvDisplayDvcInfoEx CreateDvcStruct() => new()
    {
        Version = (1u << 16) | (uint)Marshal.SizeOf<NvDisplayDvcInfoEx>()
    };

    // ==================== IMPLEMENTAÇÃO AMD RADEON (ADL) ====================

    private static bool TryProbeAmd()
        => ReadAmdCurrentPercent().HasValue;

    private static int? ReadAmdCurrentPercent()
    {
        if (!NativeLibrary.TryLoad("atiadlxx.dll", out IntPtr lib))
            return null;

        try
        {
            if (!TryResolveAmdAdl(lib, out var create, out var destroy, out var numAdaptersFn, out var dispInfoFn, out var colorGetFn, out _))
                return null;

            if (create(AdlAllocCallback, 1) != 0) return null;
            try
            {
                if (numAdaptersFn(out int adapterCount) != 0 || adapterCount <= 0) return null;
                int structSize = Marshal.SizeOf<AdlDisplayInfo>();

                for (int a = 0; a < Math.Min(adapterCount, 8); a++)
                {
                    if (dispInfoFn(a, out int dispCount, out IntPtr infoPtr, 0) != 0 || infoPtr == IntPtr.Zero)
                        continue;

                    try
                    {
                        for (int d = 0; d < dispCount; d++)
                        {
                            var disp = Marshal.PtrToStructure<AdlDisplayInfo>(IntPtr.Add(infoPtr, d * structSize));
                            int idx = disp.DisplayID.DisplayLogicalIndex;
                            if (colorGetFn(a, idx, AdlDisplayColorSaturation, out int cur, out int defVal, out int minVal, out int maxVal, out _) == 0 &&
                                maxVal > defVal)
                            {
                                return RawToPercent(cur, minVal, defVal, maxVal);
                            }
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(infoPtr);
                    }
                }
                return null;
            }
            finally
            {
                try { destroy(); } catch { }
            }
        }
        catch
        {
            return null;
        }
        finally
        {
            NativeLibrary.Free(lib);
        }
    }

    private static bool SetAmdVibrancePercent(int percent)
    {
        if (!NativeLibrary.TryLoad("atiadlxx.dll", out IntPtr lib))
            return false;

        try
        {
            if (!TryResolveAmdAdl(lib, out var create, out var destroy, out var numAdaptersFn, out var dispInfoFn, out var colorGetFn, out var colorSetFn))
                return false;

            if (create(AdlAllocCallback, 1) != 0) return false;
            try
            {
                if (numAdaptersFn(out int adapterCount) != 0 || adapterCount <= 0) return false;
                int structSize = Marshal.SizeOf<AdlDisplayInfo>();
                bool anyApplied = false;

                for (int a = 0; a < Math.Min(adapterCount, 8); a++)
                {
                    if (dispInfoFn(a, out int dispCount, out IntPtr infoPtr, 0) != 0 || infoPtr == IntPtr.Zero)
                        continue;

                    try
                    {
                        for (int d = 0; d < dispCount; d++)
                        {
                            var disp = Marshal.PtrToStructure<AdlDisplayInfo>(IntPtr.Add(infoPtr, d * structSize));
                            int idx = disp.DisplayID.DisplayLogicalIndex;
                            if (colorGetFn(a, idx, AdlDisplayColorSaturation, out _, out int defVal, out int minVal, out int maxVal, out _) != 0)
                                continue;

                            int rawTarget = PercentToRaw(percent, minVal, defVal, maxVal);
                            if (colorSetFn(a, idx, AdlDisplayColorSaturation, rawTarget) == 0)
                            {
                                anyApplied = true;
                            }
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(infoPtr);
                    }
                }
                return anyApplied;
            }
            finally
            {
                try { destroy(); } catch { }
            }
        }
        catch (Exception ex)
        {
            App.LogError("DisplayVibranceService.SetAmdVibrancePercent", ex);
            return false;
        }
        finally
        {
            NativeLibrary.Free(lib);
        }
    }

    private static bool TryResolveAmdAdl(
        IntPtr lib,
        out AdlMainControlCreateDelegate create,
        out AdlMainControlDestroyDelegate destroy,
        out AdlAdapterNumberOfAdaptersGetDelegate numAdapters,
        out AdlDisplayDisplayInfoGetDelegate dispInfo,
        out AdlDisplayColorGetDelegate colorGet,
        out AdlDisplayColorSetDelegate colorSet)
    {
        create = null!;
        destroy = null!;
        numAdapters = null!;
        dispInfo = null!;
        colorGet = null!;
        colorSet = null!;

        if (!NativeLibrary.TryGetExport(lib, "ADL_Main_Control_Create", out IntPtr pCreate) ||
            !NativeLibrary.TryGetExport(lib, "ADL_Main_Control_Destroy", out IntPtr pDestroy) ||
            !NativeLibrary.TryGetExport(lib, "ADL_Adapter_NumberOfAdapters_Get", out IntPtr pNum) ||
            !NativeLibrary.TryGetExport(lib, "ADL_Display_DisplayInfo_Get", out IntPtr pInfo) ||
            !NativeLibrary.TryGetExport(lib, "ADL_Display_Color_Get", out IntPtr pGet) ||
            !NativeLibrary.TryGetExport(lib, "ADL_Display_Color_Set", out IntPtr pSet))
        {
            return false;
        }

        create = Marshal.GetDelegateForFunctionPointer<AdlMainControlCreateDelegate>(pCreate);
        destroy = Marshal.GetDelegateForFunctionPointer<AdlMainControlDestroyDelegate>(pDestroy);
        numAdapters = Marshal.GetDelegateForFunctionPointer<AdlAdapterNumberOfAdaptersGetDelegate>(pNum);
        dispInfo = Marshal.GetDelegateForFunctionPointer<AdlDisplayDisplayInfoGetDelegate>(pInfo);
        colorGet = Marshal.GetDelegateForFunctionPointer<AdlDisplayColorGetDelegate>(pGet);
        colorSet = Marshal.GetDelegateForFunctionPointer<AdlDisplayColorSetDelegate>(pSet);
        return true;
    }

    // ==================== CONVERSÃO % (50% PADRÃO -> 100% MÁXIMO) ====================

    internal static int PercentToRaw(int percent, int minVal, int defaultVal, int maxVal)
    {
        int clamped = Math.Clamp(percent, 0, 100);
        if (clamped >= 50)
        {
            double t = (clamped - 50) / 50.0;
            return (int)Math.Round(defaultVal + t * (maxVal - defaultVal));
        }
        else
        {
            double t = (50 - clamped) / 50.0;
            return (int)Math.Round(defaultVal - t * (defaultVal - minVal));
        }
    }

    internal static int RawToPercent(int raw, int minVal, int defaultVal, int maxVal)
    {
        if (raw >= defaultVal && maxVal > defaultVal)
        {
            double t = (double)(raw - defaultVal) / (maxVal - defaultVal);
            return Math.Clamp((int)Math.Round(50.0 + t * 50.0), 50, 100);
        }
        if (raw < defaultVal && defaultVal > minVal)
        {
            double t = (double)(defaultVal - raw) / (defaultVal - minVal);
            return Math.Clamp((int)Math.Round(50.0 - t * 50.0), 0, 50);
        }
        return 50;
    }
}
