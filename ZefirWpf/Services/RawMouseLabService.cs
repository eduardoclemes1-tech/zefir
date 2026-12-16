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

    // Medição de Polling Rate & Jitter real (ring buffer pré-alocado — zero LINQ por pacote em 4K/8K Hz)
    private readonly Queue<long> _packetTimestamps = new(2048);
    private readonly double[] _deltaRing = new double[160];
    private readonly double[] _deviationScratch = new double[160];
    private int _deltaWriteIdx;
    private int _deltaCount;
    private readonly List<double> _hzSamples = new(44);
    private long _lastPacketTs;
    private long _lastSparkSampleTs;
    private long _lastMetricsNotifyTs;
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
        _deltaWriteIdx = 0;
        _deltaCount = 0;
        _hzSamples.Clear();
        _lastPacketTs = 0;
        _lastSparkSampleTs = 0;
        _lastMetricsNotifyTs = 0;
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
                if (UpdatePollingMetrics())
                {
                    SampleUpdated?.Invoke();
                }
            }
            else if (IsCapturing)
            {
                _accumulatedDx += dx;
                _accumulatedDy += dy;

                long now = Stopwatch.GetTimestamp();
                if (_lastMetricsNotifyTs == 0 || (now - _lastMetricsNotifyTs) >= (Stopwatch.Frequency / 30))
                {
                    _lastMetricsNotifyTs = now;
                    SampleUpdated?.Invoke();
                }
            }
        }
        catch { }
    }

    private bool UpdatePollingMetrics()
    {
        long now = Stopwatch.GetTimestamp();
        long windowTicks = Stopwatch.Frequency;

        if (_lastPacketTs > 0)
        {
            double dtMs = (now - _lastPacketTs) * 1000.0 / Stopwatch.Frequency;
            if (dtMs > 0.05 && dtMs < 100.0)
            {
                _deltaRing[_deltaWriteIdx] = dtMs;
                _deltaWriteIdx = (_deltaWriteIdx + 1) % _deltaRing.Length;
                if (_deltaCount < _deltaRing.Length) _deltaCount++;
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

        // Amostra sparkline a cada ~125 ms
        if (_lastSparkSampleTs == 0 || (now - _lastSparkSampleTs) >= (Stopwatch.Frequency / 8))
        {
            _lastSparkSampleTs = now;
            _hzSamples.Add(CurrentHz);
            if (_hzSamples.Count > 40) _hzSamples.RemoveAt(0);
        }

        // Recalcula estatísticas (média, Jitter P99, estabilidade) e notifica a UI a ~20 Hz (50 ms)
        // para não sobrecarregar a UI thread nem contaminar a medição de jitter em mouses 4K–8K Hz.
        if (_lastMetricsNotifyTs != 0 && (now - _lastMetricsNotifyTs) < (Stopwatch.Frequency / 20))
        {
            return false;
        }
        _lastMetricsNotifyTs = now;

        if (_deltaCount >= 12)
        {
            double sumDt = 0;
            for (int i = 0; i < _deltaCount; i++) sumDt += _deltaRing[i];
            double avgDt = sumDt / _deltaCount;
            AverageHz = avgDt > 0 ? 1000.0 / avgDt : CurrentHz;

            int refTier = DetectNominalTier(_peakHz);
            NominalTierHz = refTier;
            double expectedDt = 1000.0 / refTier;
            double stableTol = Math.Max(0.25, expectedDt * 0.35);

            int stableCount = 0;
            for (int i = 0; i < _deltaCount; i++)
            {
                double dev = Math.Abs(_deltaRing[i] - expectedDt);
                _deviationScratch[i] = dev;
                if (dev <= stableTol) stableCount++;
            }

            Array.Sort(_deviationScratch, 0, _deltaCount);
            int p99Idx = Math.Clamp((int)Math.Floor(_deltaCount * 0.99), 0, _deltaCount - 1);
            JitterP99Ms = _deviationScratch[p99Idx];
            StabilityPercent = (stableCount * 100.0) / _deltaCount;
        }

        return true;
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
