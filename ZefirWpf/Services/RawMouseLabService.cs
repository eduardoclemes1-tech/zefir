using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Zefir.Services;

/// <summary>
/// Laboratório Nativo de Mouse via WM_INPUT (Raw Input — ZERO hook global, ZERO anti-cheat risk):
/// - Só recebe eventos enquanto a janela do próprio Zefir está em foco e o teste está ativo.
/// - Mede Polling Rate real (Hz) + estabilidade da porta USB.
/// - Mede DPI Real do sensor (teste de 10 cm no mousepad via counts brutos de hardware).
/// - Audita e corrige Velocidade do Ponteiro do Windows para 6/11 (escala exata 1:1) + Aceleração OFF.
/// </summary>
public sealed class RawMouseLabService : IDisposable
{
    private const int WmInput = 0x00FF;
    private const uint RidInput = 0x10000003;
    private const ushort HidUsagePageGeneric = 0x01;
    private const ushort HidUsageGenericMouse = 0x02;
    private const uint RidevRemove = 0x00000001;
    private const uint RimTypeMouse = 0;

    private const uint SpiGetMouseSpeed = 0x0070;
    private const uint SpiSetMouseSpeed = 0x0071;
    private const uint SpiGetMouse = 0x0003;
    private const uint SpiSetMouse = 0x0004;
    private const uint SpifUpdateIniFile = 0x0001;
    private const uint SpifSendChange = 0x0002;

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputDevice
    {
        public ushort UsagePage;
        public ushort Usage;
        public uint Flags;
        public IntPtr Target;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputHeader
    {
        public uint dwType;
        public uint dwSize;
        public IntPtr hDevice;
        public IntPtr wParam;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterRawInputDevices(RawInputDevice[] pRawInputDevices, uint uiNumDevices, uint cbSize);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputData(IntPtr hRawInput, uint uiCommand, IntPtr pData, ref uint pcbSize, uint cbSizeHeader);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, ref int pvParam, uint fWinIni);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, IntPtr pvParam, uint fWinIni);

    [DllImport("user32.dll", SetLastError = true, EntryPoint = "SystemParametersInfo")]
    private static extern bool SystemParametersInfoArr(uint uiAction, uint uiParam, int[] pvParam, uint fWinIni);

    private HwndSource? _source;
    private IntPtr _hwnd;
    private bool _registered;

    // Medição de Polling Rate
    private readonly Queue<long> _packetTimestamps = new();
    private int _peakHz;

    // Medição de DPI Real (counts brutos)
    private bool _measuringDpi;
    private long _accumulatedDx;
    private long _accumulatedDy;

    public bool IsActive => _registered;
    public bool IsMeasuringDpi => _measuringDpi;
    public int CurrentHz { get; private set; }
    public int PeakHz => _peakHz;
    public double TotalRawCounts => Math.Sqrt((double)_accumulatedDx * _accumulatedDx + (double)_accumulatedDy * _accumulatedDy);
    public long HorizontalRawCounts => Math.Abs(_accumulatedDx);

    public event Action? SampleUpdated;

    public static (int PointerSpeed1To20, bool AccelEnabled) AuditWindowsMouseSettings()
    {
        int speed = 10;
        bool accel = false;
        try
        {
            SystemParametersInfo(SpiGetMouseSpeed, 0, ref speed, 0);
            int[] mouseParams = new int[3];
            if (SystemParametersInfoArr(SpiGetMouse, 0, mouseParams, 0))
            {
                accel = mouseParams[2] != 0;
            }
        }
        catch { }
        return (speed, accel);
    }

    public static (bool Ok, string Message) EnforceWindowsMouse1To1()
    {
        try
        {
            // 10 = exatamente 6/11 (escala 1:1 sem pular nem interpolar pixels)
            SystemParametersInfo(SpiSetMouseSpeed, 0, new IntPtr(10), SpifUpdateIniFile | SpifSendChange);
            int[] noAccel = { 0, 0, 0 };
            SystemParametersInfoArr(SpiSetMouse, 0, noAccel, SpifUpdateIniFile | SpifSendChange);
            TweaksService.SetTweak("disable_mouse_accel", true);
            return (true, "Mouse do Windows calibrado em 6/11 (1:1) + Aceleração OFF!");
        }
        catch (Exception ex)
        {
            App.LogError("RawMouseLabService.EnforceWindowsMouse1To1", ex);
            return (false, "Não foi possível calibrar o mouse do Windows.");
        }
    }

    public bool Start(Window hostWindow, bool dpiCalibrationMode)
    {
        Stop();

        _hwnd = new WindowInteropHelper(hostWindow).Handle;
        if (_hwnd == IntPtr.Zero) return false;

        _source = HwndSource.FromHwnd(_hwnd);
        if (_source == null) return false;

        var devices = new[]
        {
            new RawInputDevice
            {
                UsagePage = HidUsagePageGeneric,
                Usage = HidUsageGenericMouse,
                Flags = 0, // Apenas enquanto a janela do Zefir está em foco (zero hook global!)
                Target = _hwnd
            }
        };

        if (!RegisterRawInputDevices(devices, 1, (uint)Marshal.SizeOf<RawInputDevice>()))
            return false;

        _packetTimestamps.Clear();
        _peakHz = 0;
        CurrentHz = 0;
        _accumulatedDx = 0;
        _accumulatedDy = 0;
        _measuringDpi = dpiCalibrationMode;
        _registered = true;
        _source.AddHook(WndProc);
        return true;
    }

    public void Stop()
    {
        if (!_registered) return;
        _registered = false;
        _measuringDpi = false;

        try { _source?.RemoveHook(WndProc); } catch { }
        try
        {
            var remove = new[]
            {
                new RawInputDevice
                {
                    UsagePage = HidUsagePageGeneric,
                    Usage = HidUsageGenericMouse,
                    Flags = RidevRemove,
                    Target = IntPtr.Zero
                }
            };
            RegisterRawInputDevices(remove, 1, (uint)Marshal.SizeOf<RawInputDevice>());
        }
        catch { }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmInput && _registered)
        {
            ProcessRawInput(lParam);
        }
        return IntPtr.Zero;
    }

    private void ProcessRawInput(IntPtr hRawInput)
    {
        uint headerSize = (uint)Marshal.SizeOf<RawInputHeader>();
        uint size = 0;
        GetRawInputData(hRawInput, RidInput, IntPtr.Zero, ref size, headerSize);
        if (size < headerSize + 20 || size > 1024) return;

        IntPtr buf = Marshal.AllocHGlobal((int)size);
        try
        {
            if (GetRawInputData(hRawInput, RidInput, buf, ref size, headerSize) != size)
                return;

            uint dwType = (uint)Marshal.ReadInt32(buf, 0);
            if (dwType != RimTypeMouse) return;

            int mouseOffset = (int)headerSize;
            ushort usFlags = (ushort)Marshal.ReadInt16(buf, mouseOffset);
            // Apenas movimento relativo (mouse padrão)
            if ((usFlags & 0x01) != 0) return;

            int dx = Marshal.ReadInt32(buf, mouseOffset + 12);
            int dy = Marshal.ReadInt32(buf, mouseOffset + 16);
            if (dx == 0 && dy == 0) return;

            long now = Stopwatch.GetTimestamp();
            long windowTicks = Stopwatch.Frequency; // 1 segundo

            _packetTimestamps.Enqueue(now);
            while (_packetTimestamps.Count > 0 && (now - _packetTimestamps.Peek()) > windowTicks)
            {
                _packetTimestamps.Dequeue();
            }

            CurrentHz = _packetTimestamps.Count;
            if (CurrentHz > _peakHz) _peakHz = CurrentHz;

            if (_measuringDpi)
            {
                _accumulatedDx += dx;
                _accumulatedDy += dy;
            }

            SampleUpdated?.Invoke();
        }
        catch { }
        finally
        {
            Marshal.FreeHGlobal(buf);
        }
    }

    public void Dispose() => Stop();
}
