using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Zefir.Services;

/// <summary>
/// Controle nativo de EcoQoS (Modo Eficiência / E-Cores do Windows 11) via SetProcessInformation
/// e guarda de energia de monitor (SetThreadExecutionState) durante o Modo Game.
/// 100% reversível: restaura todos os processos ao desativar o Modo Game ou encerrar o Zefir.
/// </summary>
public static class EcoQosService
{
    private const int ProcessPowerThrottling = 4;
    private const uint ProcessPowerThrottlingCurrentVersion = 1;
    private const uint ProcessPowerThrottlingExecutionSpeed = 0x1;
    private const uint ProcessSetInformation = 0x0200;

    private const uint EsContinuous = 0x80000000;
    private const uint EsSystemRequired = 0x00000001;
    private const uint EsDisplayRequired = 0x00000002;

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessPowerThrottlingState
    {
        public uint Version;
        public uint ControlMask;
        public uint StateMask;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessInformation(
        IntPtr hProcess,
        int processInformationClass,
        ref ProcessPowerThrottlingState processInformation,
        uint processInformationSize);

    [DllImport("kernel32.dll")]
    private static extern uint SetThreadExecutionState(uint esFlags);

    private static readonly object Sync = new();
    private static readonly HashSet<int> ThrottledPids = new();
    private static bool _displayAwakeActive;

    // Apps de streaming, voz e sistema que NUNCA entram em EcoQoS
    private static readonly HashSet<string> NeverThrottleProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "obs64", "obs32", "Discord", "DiscordPTB", "DiscordCanary",
        "TeamSpeak", "ts3client_win64", "Mixers", "Zefir", "RTSS", "MSIAfterburner"
    };

    /// <summary>
    /// Coloca apps da lista de segundo plano (ex: navegadores, OneDrive, Teams, launchers secundários)
    /// em Modo Eficiência (EcoQoS / E-Cores) sem fechá-los, evitando competição de CPU com o jogo.
    /// </summary>
    public static int ApplyEcoQosToBackgroundApps(
        HashSet<string>? targetProcessNames,
        HashSet<string>? watchedGames)
    {
        if (targetProcessNames == null || targetProcessNames.Count == 0) return 0;

        int selfPid = Environment.ProcessId;
        int applied = 0;

        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                if (proc.Id <= 4 || proc.Id == selfPid || proc.SessionId == 0) continue;
                string name = proc.ProcessName;
                if (!targetProcessNames.Contains(name)) continue;
                if (NeverThrottleProcesses.Contains(name) ||
                    SystemHealthService.IsProtectedProcess(name) ||
                    (watchedGames != null && watchedGames.Contains(name)))
                {
                    continue;
                }

                if (SetProcessEcoQos(proc.Id, enable: true))
                {
                    lock (Sync) { ThrottledPids.Add(proc.Id); }
                    applied++;
                }
            }
            catch { }
            finally
            {
                proc.Dispose();
            }
        }

        return applied;
    }

    public static void RestoreAllEcoQos()
    {
        List<int> pids;
        lock (Sync)
        {
            if (ThrottledPids.Count == 0) return;
            pids = new List<int>(ThrottledPids);
            ThrottledPids.Clear();
        }

        foreach (int pid in pids)
        {
            try { SetProcessEcoQos(pid, enable: false); }
            catch { }
        }
    }

    private static bool SetProcessEcoQos(int pid, bool enable)
    {
        IntPtr hProc = OpenProcess(ProcessSetInformation, false, pid);
        if (hProc == IntPtr.Zero) return false;

        try
        {
            var state = new ProcessPowerThrottlingState
            {
                Version = ProcessPowerThrottlingCurrentVersion,
                ControlMask = ProcessPowerThrottlingExecutionSpeed,
                StateMask = enable ? ProcessPowerThrottlingExecutionSpeed : 0u
            };
            return SetProcessInformation(
                hProc,
                ProcessPowerThrottling,
                ref state,
                (uint)Marshal.SizeOf<ProcessPowerThrottlingState>());
        }
        finally
        {
            CloseHandle(hProc);
        }
    }

    /// <summary>
    /// Impede o monitor de escurecer ou entrar em suspensão enquanto o usuário joga
    /// (especialmente útil ao jogar com controle Xbox/PlayStation no PC).
    /// </summary>
    public static void SetKeepDisplayAwake(bool keepAwake)
    {
        try
        {
            if (keepAwake && !_displayAwakeActive)
            {
                SetThreadExecutionState(EsContinuous | EsDisplayRequired | EsSystemRequired);
                _displayAwakeActive = true;
            }
            else if (!keepAwake && _displayAwakeActive)
            {
                SetThreadExecutionState(EsContinuous);
                _displayAwakeActive = false;
            }
        }
        catch { }
    }
}
