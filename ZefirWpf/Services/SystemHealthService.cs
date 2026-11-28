using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Zefir.Models;

namespace Zefir.Services;

public static class SystemHealthService
{
    private const uint ProcessSetQuota = 0x0100;
    private const uint ProcessQueryLimitedInfo = 0x1000;

    /// <summary>
    /// Lista blindada de processos que NUNCA sofrem EmptyWorkingSet:
    /// compositor de vídeo (dwm), shell do Windows, drivers de GPU, áudio e anti-cheats/jogos.
    /// Evita tela preta, travamento do DWM ou conflito com Vanguard/EAC/BattlEye.
    /// </summary>
    private static readonly HashSet<string> ProtectedProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        // Compositor de vídeo, shell e núcleo do Windows
        "dwm", "explorer", "csrss", "wininit", "winlogon", "services", "lsass", "smss",
        "svchost", "sihost", "fontdrvhost", "audiodg", "conhost", "RuntimeBroker",
        "ShellExperienceHost", "StartMenuExperienceHost", "TextInputHost", "ctfmon",
        "SearchHost", "SearchApp", "ApplicationFrameHost", "SystemSettings",
        "GameBar", "GameBarPresenceWriter", "WidgetService", "Widgets",
        "Taskmgr", "System", "Idle", "Registry", "Memory Compression", "SecurityHealthService",
        "SecurityHealthSystray", "MsMpEng", "NisSrv",

        // Drivers de GPU (NVIDIA / AMD / Intel)
        "NVDisplay.Container", "nvcontainer", "NVIDIA Web Helper", "NVIDIA Share", "nvsphelper64",
        "RadeonSoftware", "AMDRSServ", "AMDRSSrcExt", "atiesrxx", "atieclxx", "cncmd",
        "igfxEM", "igfxHK", "igfxTray", "IntelGraphicsSoftware",

        // Overlays, áudio/gravação e drivers de periféricos (evita crash/tela preta em jogos)
        "Discord", "DiscordPTB", "DiscordCanary", "obs64", "obs32", "MedalEncoder",
        "Overwolf", "OverwolfBrowser", "RTSS", "MSIAfterburner",
        "SteelSeriesGG", "RazerCentral", "lghub_agent", "iCUE",

        // Anti-cheats de kernel, launchers e jogos populares
        "vgc", "vgtray", "RiotClientServices", "RiotClientUx", "RiotClientCrashHandler",
        "VALORANT", "VALORANT-Win64-Shipping", "LeagueClient", "LeagueClientUx", "League of Legends",
        "EasyAntiCheat", "EasyAntiCheat_EOS", "BEService", "BEDaisy",
        "FortniteClient-Win64-Shipping", "FortniteClient-Win64-Shipping_EAC_EOS", "FortniteLauncher",
        "EpicGamesLauncher", "EpicWebHelper", "steam", "steamwebhelper", "steamservice",
        "cs2", "GTA5", "dota2", "Overwatch", "RocketLeague", "RobloxPlayerBeta",
        "javaw", "eldenring", "Cyberpunk2077", "r5apex", "RainbowSix", "TslGame",
        "UnrealCEFSubProcess", "CrashReportClient"
    };

    private static readonly string[] ProtectedPrefixes =
    {
        "VALORANT", "Fortnite", "Riot", "Epic", "EasyAntiCheat", "BattlEye",
        "NVIDIA", "nvcontainer", "NVDisplay", "nvsphelper",
        "AMDRS", "Radeon", "igfx", "IntelGraphics", "Discord"
    };

    public static bool IsProtectedProcess(string processName)
    {
        if (string.IsNullOrWhiteSpace(processName)) return true;
        if (ProtectedProcesses.Contains(processName)) return true;
        foreach (string prefix in ProtectedPrefixes)
        {
            if (processName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MemoryStatusEx
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx lpBuffer);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("psapi.dll", SetLastError = true)]
    private static extern bool EmptyWorkingSet(IntPtr hProcess);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    public static SystemHealthInfo GetHealthSnapshot()
    {
        double totalRamGb = 0, usedRamGb = 0;
        int ramPct = 0;

        try
        {
            var mem = new MemoryStatusEx { dwLength = (uint)Marshal.SizeOf<MemoryStatusEx>() };
            if (GlobalMemoryStatusEx(ref mem) && mem.ullTotalPhys > 0)
            {
                totalRamGb = mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
                double availGb = mem.ullAvailPhys / (1024.0 * 1024.0 * 1024.0);
                usedRamGb = Math.Max(0, totalRamGb - availGb);
                ramPct = (int)mem.dwMemoryLoad;
            }
        }
        catch { }

        double diskFreeGb = 0, diskTotalGb = 0;
        int diskUsedPct = 0;
        try
        {
            string sysRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
            var drive = new DriveInfo(sysRoot);
            if (drive.IsReady && drive.TotalSize > 0)
            {
                diskTotalGb = drive.TotalSize / (1024.0 * 1024.0 * 1024.0);
                diskFreeGb = drive.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);
                diskUsedPct = (int)Math.Round(((drive.TotalSize - drive.AvailableFreeSpace) / (double)drive.TotalSize) * 100.0);
            }
        }
        catch { }

        return new SystemHealthInfo
        {
            RamUsedPercent = ramPct,
            RamUsedGb = usedRamGb,
            RamTotalGb = totalRamGb,
            DiskFreeGb = diskFreeGb,
            DiskTotalGb = diskTotalGb,
            DiskUsedPercent = diskUsedPct
        };
    }

    public static long OptimizeRam(HashSet<string>? skipProcessNames = null)
    {
        ulong availBefore = GetAvailablePhysicalMemory();
        int selfPid = Environment.ProcessId;
        uint foregroundPid = GetForegroundPid();

        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                if (proc.Id <= 4 || proc.Id == selfPid || (uint)proc.Id == foregroundPid) continue;
                string name = proc.ProcessName;
                if (IsProtectedProcess(name)) continue;
                if (skipProcessNames != null && skipProcessNames.Contains(name)) continue;

                // Nunca mexe em processos sem sessão de usuário (Session 0 = serviços/drivers de sistema)
                if (proc.SessionId == 0) continue;

                IntPtr hProc = OpenProcess(ProcessSetQuota | ProcessQueryLimitedInfo, false, proc.Id);
                if (hProc != IntPtr.Zero)
                {
                    try { EmptyWorkingSet(hProc); }
                    finally { CloseHandle(hProc); }
                }
            }
            catch { }
            finally
            {
                proc.Dispose();
            }
        }

        ulong availAfter = GetAvailablePhysicalMemory();
        return availAfter > availBefore ? (long)(availAfter - availBefore) : 0L;
    }

    private static uint GetForegroundPid()
    {
        try
        {
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero) return 0;
            GetWindowThreadProcessId(fg, out uint pid);
            return pid;
        }
        catch { return 0; }
    }

    private static ulong GetAvailablePhysicalMemory()
    {
        try
        {
            var mem = new MemoryStatusEx { dwLength = (uint)Marshal.SizeOf<MemoryStatusEx>() };
            if (GlobalMemoryStatusEx(ref mem)) return mem.ullAvailPhys;
        }
        catch { }
        return 0;
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        double kb = bytes / 1024.0;
        if (kb < 1024) return $"{kb:0.#} KB";
        double mb = kb / 1024.0;
        if (mb < 1024) return $"{mb:0.#} MB";
        double gb = mb / 1024.0;
        return $"{gb:0.##} GB";
    }
}
