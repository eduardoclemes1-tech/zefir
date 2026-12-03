using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using Zefir.Models;

namespace Zefir.Services;

/// <summary>
/// Isolamento Inteligente de E-Cores / CCD Secundário ("Process Lasso Reverso" 100% seguro contra anti-cheat):
/// - Lê a topologia real da CPU via GetLogicalProcessorInformationEx (EfficiencyClass + L3 Cache Groups).
/// - NUNCA abre handle nem mexe na afinidade de jogos ou anti-cheats.
/// - Empurra APENAS processos da lista branca de fundo do usuário para E-Cores / CCD secundário durante o Modo Game,
///   deixando P-Cores / 3D V-Cache exclusivos para o jogo, e restaura a afinidade exata ao sair.
/// </summary>
public static class CpuTopologyService
{
    private const int RelationProcessorCore = 0;
    private const int RelationCache = 2;
    private const uint ProcessSetInformation = 0x0200;
    private const uint ProcessQueryLimitedInfo = 0x1000;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetLogicalProcessorInformationEx(
        int relationshipType,
        IntPtr buffer,
        ref uint returnedLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessAffinityMask(
        IntPtr hProcess,
        out UIntPtr lpProcessAffinityMask,
        out UIntPtr lpSystemAffinityMask);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessAffinityMask(
        IntPtr hProcess,
        UIntPtr dwProcessAffinityMask);

    private static readonly object Sync = new();
    private static readonly Dictionary<int, UIntPtr> OriginalAffinities = new();

    private static readonly HashSet<string> NeverIsolateProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "obs64", "obs32", "Discord", "DiscordPTB", "DiscordCanary",
        "TeamSpeak", "ts3client_win64", "Mixers", "Zefir", "RTSS", "MSIAfterburner"
    };

    private static CpuTopologyInfo? _cachedTopology;

    public static CpuTopologyInfo DetectTopology()
    {
        if (_cachedTopology != null) return _cachedTopology;

        int totalCores = Math.Clamp(Environment.ProcessorCount, 1, 64);

        // 1. Tenta detectar arquitetura híbrida (Intel P-Cores + E-Cores via EfficiencyClass)
        var coreMasks = ReadProcessorCoreEfficiencyMasks();
        if (coreMasks.Count > 0)
        {
            byte minEff = coreMasks.Min(c => c.EfficiencyClass);
            byte maxEff = coreMasks.Max(c => c.EfficiencyClass);

            if (maxEff > minEff)
            {
                ulong eCoreMask = 0;
                foreach (var c in coreMasks.Where(c => c.EfficiencyClass == minEff))
                {
                    eCoreMask |= c.Mask;
                }
                int eThreads = CountBits(eCoreMask);
                if (eThreads > 0 && eThreads < totalCores)
                {
                    _cachedTopology = new CpuTopologyInfo
                    {
                        TotalLogicalCores = totalCores,
                        HasHybridECores = true,
                        HasMultiL3Ccd = false,
                        BackgroundCoreMask = eCoreMask,
                        BackgroundCoreCount = eThreads,
                        SummaryLabel = $"CPU Híbrida detectada ({totalCores} threads • {eThreads} E-Cores para apps de fundo)"
                    };
                    return _cachedTopology;
                }
            }
        }

        // 2. Tenta detectar múltiplos blocos de Cache L3 (AMD Dual-CCD / 7900X3D / 7950X3D / 9950X3D)
        var l3Masks = ReadL3CacheMasks();
        if (l3Masks.Count >= 2)
        {
            // Usa o último bloco L3 (normalmente o CCD de frequência / secundário) para apps de fundo
            ulong secondaryCcdMask = l3Masks[^1];
            int secThreads = CountBits(secondaryCcdMask);
            if (secThreads > 0 && secThreads < totalCores)
            {
                _cachedTopology = new CpuTopologyInfo
                {
                    TotalLogicalCores = totalCores,
                    HasHybridECores = false,
                    HasMultiL3Ccd = true,
                    BackgroundCoreMask = secondaryCcdMask,
                    BackgroundCoreCount = secThreads,
                    SummaryLabel = $"CPU Multi-CCD detectada ({l3Masks.Count} caches L3 • {secThreads} threads no CCD secundário)"
                };
                return _cachedTopology;
            }
        }

        // 3. Fallback seguro para CPUs simétricas com >= 8 threads: reserva os últimos 25% de threads
        if (totalCores >= 8)
        {
            int bgThreads = Math.Clamp(totalCores / 4, 2, 8);
            int startBit = totalCores - bgThreads;
            ulong mask = 0;
            for (int bit = startBit; bit < totalCores; bit++)
            {
                mask |= (1UL << bit);
            }
            _cachedTopology = new CpuTopologyInfo
            {
                TotalLogicalCores = totalCores,
                HasHybridECores = false,
                HasMultiL3Ccd = false,
                BackgroundCoreMask = mask,
                BackgroundCoreCount = bgThreads,
                SummaryLabel = $"CPU {totalCores} threads (últimos {bgThreads} threads reservados para apps de fundo)"
            };
            return _cachedTopology;
        }

        _cachedTopology = new CpuTopologyInfo
        {
            TotalLogicalCores = totalCores,
            HasHybridECores = false,
            HasMultiL3Ccd = false,
            BackgroundCoreMask = 0,
            BackgroundCoreCount = 0,
            SummaryLabel = $"CPU {totalCores} threads (poucos núcleos — isolamento não recomendado)"
        };
        return _cachedTopology;
    }

    /// <summary>
    /// Isola APENAS apps explicitamente listados na lista branca de fundo do usuário (ex: OneDrive, Teams, Chrome).
    /// NUNCA toca em jogos, anti-cheats, OBS, Discord ou processos do sistema.
    /// </summary>
    public static int IsolateBackgroundApps(
        HashSet<string>? whitelistBackgroundApps,
        HashSet<string>? watchedGames)
    {
        if (whitelistBackgroundApps == null || whitelistBackgroundApps.Count == 0) return 0;

        var topo = DetectTopology();
        if (topo.BackgroundCoreMask == 0) return 0;

        int selfPid = Environment.ProcessId;
        int isolated = 0;

        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                if (proc.Id <= 4 || proc.Id == selfPid || proc.SessionId == 0) continue;
                string name = proc.ProcessName;

                // Regra de ferro anti-ban: só age na lista branca explícita e jamais toca em jogos/sistema/stream
                if (!whitelistBackgroundApps.Contains(name)) continue;
                if (NeverIsolateProcesses.Contains(name) ||
                    SystemHealthService.IsProtectedProcess(name) ||
                    (watchedGames != null && watchedGames.Contains(name)))
                {
                    continue;
                }

                IntPtr hProc = OpenProcess(ProcessSetInformation | ProcessQueryLimitedInfo, false, proc.Id);
                if (hProc == IntPtr.Zero) continue;

                try
                {
                    if (GetProcessAffinityMask(hProc, out UIntPtr curMask, out UIntPtr sysMask))
                    {
                        ulong target = topo.BackgroundCoreMask & sysMask.ToUInt64();
                        if (target != 0 && curMask.ToUInt64() != target)
                        {
                            if (SetProcessAffinityMask(hProc, new UIntPtr(target)))
                            {
                                lock (Sync)
                                {
                                    OriginalAffinities.TryAdd(proc.Id, curMask);
                                }
                                isolated++;
                            }
                        }
                    }
                }
                finally
                {
                    CloseHandle(hProc);
                }
            }
            catch { }
            finally
            {
                proc.Dispose();
            }
        }

        return isolated;
    }

    public static void RestoreAllAffinities()
    {
        List<KeyValuePair<int, UIntPtr>> snapshot;
        lock (Sync)
        {
            if (OriginalAffinities.Count == 0) return;
            snapshot = OriginalAffinities.ToList();
            OriginalAffinities.Clear();
        }

        foreach (var (pid, origMask) in snapshot)
        {
            IntPtr hProc = OpenProcess(ProcessSetInformation, false, pid);
            if (hProc == IntPtr.Zero) continue;
            try
            {
                SetProcessAffinityMask(hProc, origMask);
            }
            catch { }
            finally
            {
                CloseHandle(hProc);
            }
        }
    }

    private static List<(byte EfficiencyClass, ulong Mask)> ReadProcessorCoreEfficiencyMasks()
    {
        var result = new List<(byte, ulong)>();
        byte[]? buf = QueryTopologyBuffer(RelationProcessorCore);
        if (buf == null) return result;

        int offset = 0;
        while (offset + 40 <= buf.Length)
        {
            int rel = BitConverter.ToInt32(buf, offset);
            int size = BitConverter.ToInt32(buf, offset + 4);
            if (size < 40 || offset + size > buf.Length) break;

            if (rel == RelationProcessorCore)
            {
                byte effClass = buf[offset + 9];
                ushort groupCount = BitConverter.ToUInt16(buf, offset + 30);
                if (groupCount >= 1 && offset + 40 <= buf.Length)
                {
                    ulong mask = BitConverter.ToUInt64(buf, offset + 32);
                    ushort group = BitConverter.ToUInt16(buf, offset + 40);
                    if (group == 0 && mask != 0)
                    {
                        result.Add((effClass, mask));
                    }
                }
            }
            offset += size;
        }
        return result;
    }

    private static List<ulong> ReadL3CacheMasks()
    {
        var masks = new List<ulong>();
        byte[]? buf = QueryTopologyBuffer(RelationCache);
        if (buf == null) return masks;

        int offset = 0;
        while (offset + 48 <= buf.Length)
        {
            int rel = BitConverter.ToInt32(buf, offset);
            int size = BitConverter.ToInt32(buf, offset + 4);
            if (size < 48 || offset + size > buf.Length) break;

            if (rel == RelationCache)
            {
                byte level = buf[offset + 8];
                if (level == 3)
                {
                    ulong mask = BitConverter.ToUInt64(buf, offset + 40);
                    ushort group = BitConverter.ToUInt16(buf, offset + 48);
                    if (group == 0 && mask != 0 && !masks.Contains(mask))
                    {
                        masks.Add(mask);
                    }
                }
            }
            offset += size;
        }
        return masks;
    }

    private static byte[]? QueryTopologyBuffer(int relationship)
    {
        uint len = 0;
        GetLogicalProcessorInformationEx(relationship, IntPtr.Zero, ref len);
        if (len == 0 || len > 512 * 1024) return null;

        IntPtr ptr = Marshal.AllocHGlobal((int)len);
        try
        {
            if (!GetLogicalProcessorInformationEx(relationship, ptr, ref len))
                return null;
            byte[] data = new byte[len];
            Marshal.Copy(ptr, data, 0, (int)len);
            return data;
        }
        catch
        {
            return null;
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    private static int CountBits(ulong value)
    {
        int count = 0;
        while (value != 0)
        {
            value &= (value - 1);
            count++;
        }
        return count;
    }
}
