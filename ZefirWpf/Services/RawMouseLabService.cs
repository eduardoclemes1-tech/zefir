using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Zefir.Services;

public enum RawLabMode
{
    PollingRate,
    DpiRuler,
    SensorRotation,
    HiddenAccel
}

/// <summary>
/// Laboratório Nativo de Mouse via WM_INPUT (Raw Input — ZERO hook global, ZERO risco anti-cheat):
/// - Flags = 0: só recebe pacotes enquanto a janela do próprio Zefir está em foco e o teste está ativo.
/// - Buffer nativo pré-alocado (zero AllocHGlobal por pacote em mouses 4000–8000 Hz).
/// - Mede Polling Rate real (Hz médio, Pico, Jitter P99 em ms, % de estabilidade e sparkline).
/// - Mede DPI Real na régua com gatilho por teclado (sem contaminar counts ao clicar em botões).
/// - Mede Ângulo Natural da Pegada (Sensor Rotation) e detecta Aceleração Oculta (devagar vs rápido).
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
    private IntPtr _rawBuffer = IntPtr.Zero;
    private int _rawBufferSize;
    private bool _registered;

    // Medição de Polling Rate & Jitter real
    private readonly Queue<long> _packetTimestamps = new();
    private readonly Queue<double> _recentDeltaMs = new();
    private readonly List<double> _hzSamples = new();
    private long _lastPacketTs;
    private long _lastSparkSampleTs;
    private int _peakHz;

    // Medição por segmento (DPI / Rotação / Aceleração Oculta)
    private long _accumulatedDx;
    private long _accumulatedDy;
    private readonly List<double> _swipeAnglesDeg = new();

    public bool IsActive => _registered;
    public RawLabMode ActiveMode { get; private set; }
    public bool IsCapturing { get; private set; }

    // Polling metrics
    public int CurrentHz { get; private set; }
    public int PeakHz => _peakHz;
    public double AverageHz { get; private set; }
    public double JitterP99Ms { get; private set; }
    public double StabilityPercent { get; private set; }
    public int NominalTierHz { get; private set; }
    public IReadOnlyList<double> RecentHzSamples => _hzSamples;

    // DPI / Counts metrics
    public long RawDx => _accumulatedDx;
    public long RawDy => _accumulatedDy;
    public double EuclideanCounts => Math.Sqrt((double)_accumulatedDx * _accumulatedDx + (double)_accumulatedDy * _accumulatedDy);
    public double VerticalDeviationDeg =>
        Math.Abs(_accumulatedDx) + Math.Abs(_accumulatedDy) < 10
            ? 0
            : Math.Atan2(Math.Abs(_accumulatedDy), Math.Max(1.0, Math.Abs(_accumulatedDx))) * (180.0 / Math.PI);

    // Sensor Rotation (Grip Angle)
    public int SwipeCount => _swipeAnglesDeg.Count;
    public double MedianGripAngleDeg
    {
        get
        {
            if (_swipeAnglesDeg.Count == 0) return 0;
            var sorted = _swipeAnglesDeg.OrderBy(a => a).ToList();
            int mid = sorted.Count / 2;
            return sorted.Count % 2 == 0
                ? (sorted[mid - 1] + sorted[mid]) / 2.0
                : sorted[mid];
        }
    }

    // Hidden Acceleration (arrasto lento vs rápido)
    public int AccelStep { get; private set; } // 0 = aguardando lento, 1 = aguardando rápido, 2 = pronto
    public double SlowPassCounts { get; private set; }
    public double FastPassCounts { get; private set; }
    public double AccelDiffPercent => SlowPassCounts > 50
        ? ((FastPassCounts - SlowPassCounts) / SlowPassCounts) * 100.0
        : 0;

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
            return (true, "Mouse calibrado em 6/11 (1:1) + Aceleração OFF!");
        }
        catch (Exception ex)
        {
            App.LogError("RawMouseLabService.EnforceWindowsMouse1To1", ex);
            return (false, "Não foi possível calibrar o mouse do Windows.");
        }
    }

    public bool Start(Window hostWindow, RawLabMode mode)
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

        EnsureBuffer(256);

        ActiveMode = mode;
        IsCapturing = mode == RawLabMode.PollingRate;

        _packetTimestamps.Clear();
        _recentDeltaMs.Clear();
        _hzSamples.Clear();
        _lastPacketTs = 0;
        _lastSparkSampleTs = 0;
        _peakHz = 0;
        CurrentHz = 0;
        AverageHz = 0;
        JitterP99Ms = 0;
        StabilityPercent = 0;
        NominalTierHz = 0;

        _accumulatedDx = 0;
        _accumulatedDy = 0;
        _swipeAnglesDeg.Clear();
        AccelStep = 0;
        SlowPassCounts = 0;
        FastPassCounts = 0;

        _registered = true;
        _source.AddHook(WndProc);
        return true;
    }

    public void StartCaptureSegment()
    {
        _accumulatedDx = 0;
        _accumulatedDy = 0;
        IsCapturing = true;
        SampleUpdated?.Invoke();
    }

    public void EndCaptureSegment()
    {
        if (!IsCapturing) return;
        IsCapturing = false;

        if (ActiveMode == RawLabMode.SensorRotation && EuclideanCounts >= 80)
        {
            double dx = _accumulatedDx;
            double dy = _accumulatedDy;
            if (dx < 0)
            {
                dx = -dx;
                dy = -dy;
            }
            if (Math.Abs(dx) > 20)
            {
                double angle = Math.Atan2(dy, dx) * (180.0 / Math.PI);
                _swipeAnglesDeg.Add(angle);
            }
        }
        else if (ActiveMode == RawLabMode.HiddenAccel && EuclideanCounts >= 50)
        {
            if (AccelStep == 0)
            {
                SlowPassCounts = EuclideanCounts;
                AccelStep = 1;
            }
            else if (AccelStep == 1)
            {
                FastPassCounts = EuclideanCounts;
                AccelStep = 2;
            }
        }

        SampleUpdated?.Invoke();
    }

    public void Stop()
    {
        if (_registered)
        {
            _registered = false;
            IsCapturing = false;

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

        FreeBuffer();
    }

    private void EnsureBuffer(int requiredSize)
    {
        if (_rawBuffer != IntPtr.Zero && _rawBufferSize >= requiredSize) return;
        FreeBuffer();
        int allocSize = Math.Max(256, requiredSize);
        _rawBuffer = Marshal.AllocHGlobal(allocSize);
        _rawBufferSize = allocSize;
    }

    private void FreeBuffer()
    {
        if (_rawBuffer != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_rawBuffer);
            _rawBuffer = IntPtr.Zero;
            _rawBufferSize = 0;
        }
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
        if (size < headerSize + 20 || size > 4096) return;

        EnsureBuffer((int)size);
        if (_rawBuffer == IntPtr.Zero) return;

        try
        {
            if (GetRawInputData(hRawInput, RidInput, _rawBuffer, ref size, headerSize) != size)
                return;

            uint dwType = (uint)Marshal.ReadInt32(_rawBuffer, 0);
            if (dwType != RimTypeMouse) return;

            int mouseOffset = (int)headerSize;
            ushort usFlags = (ushort)Marshal.ReadInt16(_rawBuffer, mouseOffset);
            if ((usFlags & 0x01) != 0) return; // Apenas movimento relativo

            int dx = Marshal.ReadInt32(_rawBuffer, mouseOffset + 12);
            int dy = Marshal.ReadInt32(_rawBuffer, mouseOffset + 16);
            if (dx == 0 && dy == 0) return;

            if (ActiveMode == RawLabMode.PollingRate)
            {
                UpdatePollingMetrics();
            }
            else if (IsCapturing)
            {
                _accumulatedDx += dx;
                _accumulatedDy += dy;
            }

            SampleUpdated?.Invoke();
        }
        catch { }
    }

    private void UpdatePollingMetrics()
    {
        long now = Stopwatch.GetTimestamp();
        long windowTicks = Stopwatch.Frequency;

        if (_lastPacketTs > 0)
        {
            double dtMs = (now - _lastPacketTs) * 1000.0 / Stopwatch.Frequency;
            if (dtMs > 0.05 && dtMs < 100.0)
            {
                _recentDeltaMs.Enqueue(dtMs);
                while (_recentDeltaMs.Count > 160)
                    _recentDeltaMs.Dequeue();
            }
        }
        _lastPacketTs = now;

        _packetTimestamps.Enqueue(now);
        while (_packetTimestamps.Count > 0 && (now - _packetTimestamps.Peek()) > windowTicks)
        {
            _packetTimestamps.Dequeue();
        }

        CurrentHz = _packetTimestamps.Count;
        if (CurrentHz > _peakHz) _peakHz = CurrentHz;

        // Amostra sparkline a cada ~120 ms
        if (_lastSparkSampleTs == 0 || (now - _lastSparkSampleTs) >= (Stopwatch.Frequency / 8))
        {
            _lastSparkSampleTs = now;
            _hzSamples.Add(CurrentHz);
            if (_hzSamples.Count > 40) _hzSamples.RemoveAt(0);
        }

        if (_recentDeltaMs.Count >= 12)
        {
            double avgDt = _recentDeltaMs.Average();
            AverageHz = avgDt > 0 ? 1000.0 / avgDt : CurrentHz;

            int refTier = DetectNominalTier(_peakHz);
            NominalTierHz = refTier;
            double expectedDt = 1000.0 / refTier;

            var deviations = _recentDeltaMs
                .Select(dt => Math.Abs(dt - expectedDt))
                .OrderBy(d => d)
                .ToList();

            int p99Idx = Math.Clamp((int)Math.Floor(deviations.Count * 0.99), 0, deviations.Count - 1);
            JitterP99Ms = deviations[p99Idx];

            int stableCount = _recentDeltaMs.Count(dt => Math.Abs(dt - expectedDt) <= Math.Max(0.25, expectedDt * 0.35));
            StabilityPercent = (stableCount * 100.0) / _recentDeltaMs.Count;
        }
    }

    private static int DetectNominalTier(int peakHz)
    {
        int[] tiers = { 125, 250, 500, 1000, 2000, 4000, 8000 };
        int best = 1000;
        int bestDiff = int.MaxValue;
        foreach (int t in tiers)
        {
            int diff = Math.Abs(peakHz - t);
            if (diff < bestDiff)
            {
                bestDiff = diff;
                best = t;
            }
        }
        return best;
    }

    public void Dispose() => Stop();
}
