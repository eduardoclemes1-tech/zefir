using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Zefir.Models;

namespace Zefir.Services;

/// <summary>
/// Caixa-Preta Forense Pós-Partida (ZERO injeção de DLL, ZERO handle em jogos ou anti-cheats):
/// grava um resumo leve de CPU global, RAM livre e ping externo durante o Modo Game.
/// Ao encerrar o jogo, gera um diagnóstico claro indicando o que causou possíveis travadas.
/// </summary>
public sealed class ForensicBlackBoxService
{
    private const uint ProcessQueryLimitedInfo = 0x1000;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out long idleTime, out long kernelTime, out long userTime);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessTimes(
        IntPtr hProcess,
        out long creationTime,
        out long exitTime,
        out long kernelTime,
        out long userTime);

    private CancellationTokenSource? _cts;
    private DateTime _startedUtc;
    private string _gameName = "Sessão de Jogo";
    private HashSet<string> _watchedGames = new(StringComparer.OrdinalIgnoreCase);

    private int _peakCpu;
    private double _minFreeRamGb = double.MaxValue;
    private long _pingSum;
    private int _pingCount;
    private long _maxPing;
    private readonly List<ForensicEvent> _events = new();
    private readonly object _sync = new();

    public PostMatchReport? LastReport { get; private set; }
    public bool IsRecording => _cts != null;

    public void StartSession(string? gameName, HashSet<string>? watchedGames)
    {
        StopSession(saveReport: false);

        lock (_sync)
        {
            _gameName = string.IsNullOrWhiteSpace(gameName) ? "Sessão de Jogo" : gameName;
            _watchedGames = watchedGames != null
                ? new HashSet<string>(watchedGames, StringComparer.OrdinalIgnoreCase)
                : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            _startedUtc = DateTime.UtcNow;
            _peakCpu = 0;
            _minFreeRamGb = double.MaxValue;
            _pingSum = 0;
            _pingCount = 0;
            _maxPing = 0;
            _events.Clear();
        }

        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        _ = Task.Run(() => RecordingLoopAsync(token), token);
    }

    public PostMatchReport? StopSession(bool saveReport = true)
    {
        var cts = _cts;
        _cts = null;
        if (cts == null) return null;

        try
        {
            cts.Cancel();
            cts.Dispose();
        }
        catch { }

        if (!saveReport) return null;

        lock (_sync)
        {
            TimeSpan dur = DateTime.UtcNow - _startedUtc;
            if (dur.TotalSeconds < 10) return null;

            var report = new PostMatchReport
            {
                GameName = _gameName,
                Duration = dur,
                PeakCpuPercent = _peakCpu,
                MinFreeRamGb = _minFreeRamGb == double.MaxValue ? 0 : _minFreeRamGb,
                AvgPingMs = _pingCount > 0 ? _pingSum / _pingCount : 0,
                MaxPingMs = _maxPing,
                Events = _events.Take(12).ToList()
            };
            LastReport = report;
            return report;
        }
    }

    private async Task RecordingLoopAsync(CancellationToken token)
    {
        GetSystemTimes(out long prevIdle, out long prevKernel, out long prevUser);
        int tick = 0;
        DateTime lastCpuEventUtc = DateTime.MinValue;
        DateTime lastRamEventUtc = DateTime.MinValue;
        DateTime lastNetEventUtc = DateTime.MinValue;

        while (!token.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(3000, token);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            tick++;

            // 1. CPU global via GetSystemTimes (zero handle em qualquer processo!)
            if (GetSystemTimes(out long idle, out long kernel, out long user))
            {
                long dIdle = idle - prevIdle;
                long dKernel = kernel - prevKernel;
                long dUser = user - prevUser;
                long dTotal = dKernel + dUser;
                prevIdle = idle;
                prevKernel = kernel;
                prevUser = user;

                if (dTotal > 0)
                {
                    int cpuPct = (int)Math.Clamp(Math.Round((1.0 - (double)dIdle / dTotal) * 100.0), 0, 100);
                    bool shouldRecordCpu = false;
                    lock (_sync)
                    {
                        if (cpuPct > _peakCpu) _peakCpu = cpuPct;
                        if (cpuPct >= 93 && (DateTime.UtcNow - lastCpuEventUtc).TotalSeconds >= 60 && _events.Count < 12)
                        {
                            lastCpuEventUtc = DateTime.UtcNow;
                            shouldRecordCpu = true;
                        }
                    }

                    if (shouldRecordCpu)
                    {
                        // Mede delta real de CPU (GetProcessTimes em 300ms) apenas em apps não-protegidos fora do lock
                        string? culprit = await FindTopNonGameCpuCulpritAsync(token);
                        lock (_sync)
                        {
                            if (_events.Count < 12)
                            {
                                _events.Add(new ForensicEvent
                                {
                                    TimeLabel = DateTime.Now.ToString("HH:mm:ss"),
                                    Kind = "CPU",
                                    Detail = string.IsNullOrEmpty(culprit)
                                        ? $"Pico de CPU global em {cpuPct}%."
                                        : $"CPU em {cpuPct}% — maior processo de fundo em CPU: {culprit}.",
                                    CulpritProcess = culprit
                                });
                            }
                        }
                    }
                }
            }

            // 2. RAM global livre (GlobalMemoryStatusEx — zero DriveInfo / zero I/O de disco!)
            var (ramUsedPct, ramUsedGb, ramTotalGb) = SystemHealthService.GetRamSnapshot();
            double freeRamGb = Math.Max(0, ramTotalGb - ramUsedGb);
            bool shouldRecordRam = false;
            lock (_sync)
            {
                if (ramTotalGb > 0 && freeRamGb < _minFreeRamGb) _minFreeRamGb = freeRamGb;
                if (ramUsedPct >= 90 && (DateTime.UtcNow - lastRamEventUtc).TotalSeconds >= 60 && _events.Count < 12)
                {
                    lastRamEventUtc = DateTime.UtcNow;
                    shouldRecordRam = true;
                }
            }

            if (shouldRecordRam)
            {
                string? culprit = FindTopNonGameRamCulprit();
                lock (_sync)
                {
                    if (_events.Count < 12)
                    {
                        _events.Add(new ForensicEvent
                        {
                            TimeLabel = DateTime.Now.ToString("HH:mm:ss"),
                            Kind = "RAM",
                            Detail = string.IsNullOrEmpty(culprit)
                                ? $"Memória crítica ({ramUsedPct}% usada • {freeRamGb:0.1} GB livres)."
                                : $"Memória crítica ({ramUsedPct}%) — maior app de fundo: {culprit}.",
                            CulpritProcess = culprit
                        });
                    }
                }
            }

            // 3. Ping externo leve a cada 6 segundos (1 pacote ICMP para 1.1.1.1)
            if (tick % 2 == 0)
            {
                try
                {
                    using var ping = new Ping();
                    var reply = await ping.SendPingAsync("1.1.1.1", 1000).WaitAsync(token);
                    lock (_sync)
                    {
                        if (reply.Status == IPStatus.Success)
                        {
                            long ms = reply.RoundtripTime;
                            _pingSum += ms;
                            _pingCount++;
                            if (ms > _maxPing) _maxPing = ms;

                            long avg = _pingCount > 0 ? _pingSum / _pingCount : ms;
                            if (ms >= Math.Max(85, avg * 2 + 25) &&
                                (DateTime.UtcNow - lastNetEventUtc).TotalSeconds >= 20 &&
                                _events.Count < 12)
                            {
                                lastNetEventUtc = DateTime.UtcNow;
                                _events.Add(new ForensicEvent
                                {
                                    TimeLabel = DateTime.Now.ToString("HH:mm:ss"),
                                    Kind = "REDE",
                                    Detail = $"Oscilação de ping para {ms} ms (média da sessão: {avg} ms)."
                                });
                            }
                        }
                        else if ((DateTime.UtcNow - lastNetEventUtc).TotalSeconds >= 20 && _events.Count < 12)
                        {
                            lastNetEventUtc = DateTime.UtcNow;
                            _events.Add(new ForensicEvent
                            {
                                TimeLabel = DateTime.Now.ToString("HH:mm:ss"),
                                Kind = "REDE",
                                Detail = "Perda de pacote / timeout detectado na conexão externa."
                            });
                        }
                    }
                }
                catch { }
            }
        }
    }

    /// <summary>
    /// Identifica o app de fundo (NUNCA jogo, NUNCA anti-cheat, NUNCA sistema) que realmente mais consumiu CPU
    /// medindo dois snapshots leves de GetProcessTimes separados por 300ms.
    /// </summary>
    private async Task<string?> FindTopNonGameCpuCulpritAsync(CancellationToken token)
    {
        try
        {
            int selfPid = Environment.ProcessId;
            var procMap = SystemHealthService.GetRunningProcessMapFast();
            var sample1 = new Dictionary<int, (string Name, long CpuTicks)>();

            foreach (var (pidUint, name) in procMap)
            {
                int pid = (int)pidUint;
                if (pid <= 4 || pid == selfPid) continue;
                if (name.Equals(_gameName, StringComparison.OrdinalIgnoreCase)) continue;
                if (_watchedGames.Contains(name) || SystemHealthService.IsProtectedProcess(name)) continue;

                long ticks = ReadProcessCpuTicks(pid);
                if (ticks >= 0) sample1[pid] = (name, ticks);
            }

            if (sample1.Count == 0) return null;
            await Task.Delay(300, token);

            var deltaByName = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            foreach (var (pid, info) in sample1)
            {
                long ticks2 = ReadProcessCpuTicks(pid);
                if (ticks2 <= info.CpuTicks) continue;
                long delta = ticks2 - info.CpuTicks;
                deltaByName[info.Name] = deltaByName.GetValueOrDefault(info.Name) + delta;
            }

            // Só aponta culpado se consumiu >= 15ms de tempo de CPU na janela de 300ms (>= 5% de 1 core)
            string? topName = null;
            long bestDelta = 150_000; // 15 ms em unidades de 100 ns
            foreach (var (name, delta) in deltaByName)
            {
                if (delta > bestDelta)
                {
                    bestDelta = delta;
                    topName = name;
                }
            }
            return topName;
        }
        catch
        {
            return null;
        }
    }

    private static long ReadProcessCpuTicks(int pid)
    {
        IntPtr hProc = OpenProcess(ProcessQueryLimitedInfo, false, pid);
        if (hProc == IntPtr.Zero) return -1;
        try
        {
            return GetProcessTimes(hProc, out _, out _, out long k, out long u) ? (k + u) : -1;
        }
        catch
        {
            return -1;
        }
        finally
        {
            CloseHandle(hProc);
        }
    }

    /// <summary>
    /// Identifica o app de fundo (NUNCA jogo, NUNCA anti-cheat, NUNCA sistema) com maior uso de RAM no momento.
    /// </summary>
    private string? FindTopNonGameRamCulprit()
    {
        try
        {
            string? topName = null;
            long topMem = 120L * 1024 * 1024; // Só aponta se passar de 120 MB
            int selfPid = Environment.ProcessId;

            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (p.Id <= 4 || p.Id == selfPid || p.SessionId == 0) continue;
                    string name = p.ProcessName;
                    if (name.Equals(_gameName, StringComparison.OrdinalIgnoreCase)) continue;
                    if (_watchedGames.Contains(name) || SystemHealthService.IsProtectedProcess(name)) continue;

                    long ws = p.WorkingSet64;
                    if (ws > topMem)
                    {
                        topMem = ws;
                        topName = name;
                    }
                }
                catch { }
                finally
                {
                    p.Dispose();
                }
            }
            return topName;
        }
        catch
        {
            return null;
        }
    }
}
