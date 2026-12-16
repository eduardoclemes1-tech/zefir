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
    private const uint Th32CsSnapProcess = 0x00000002;
    private const uint MonitorDefaultToNearest = 0x00000002;
    private const int QunsBusy = 2;
    private const int QunsRunningD3DFullScreen = 3;

    /// <summary>
    /// Lista blindada de processos que NUNCA sofrem EmptyWorkingSet:
    /// compositor de vídeo (dwm), shell do Windows, drivers de GPU, áudio e anti-cheats/jogos.
    /// Evita tela preta, travamento do DWM ou conflito com Vanguard/EAC/BattlEye/EA/FACEIT.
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

        // Drivers de GPU (NVIDIA / AMD / Intel) e áudio
        "NVDisplay.Container", "nvcontainer", "NVIDIA Web Helper", "NVIDIA Share", "nvsphelper64",
        "RadeonSoftware", "AMDRSServ", "AMDRSSrcExt", "atiesrxx", "atieclxx", "cncmd",
        "igfxEM", "igfxHK", "igfxTray", "IntelGraphicsSoftware",
        "NahimicService", "NahimicSvc64", "DolbyDAX2API", "RtkAudUService64",

        // Overlays, áudio/gravação e drivers de periféricos (evita crash/tela preta em jogos)
        "Discord", "DiscordPTB", "DiscordCanary", "Vesktop", "ArmCord",
        "TeamSpeak", "ts3client_win64", "ts3client_win32", "ts5client_win64",
        "obs64", "obs32", "MedalEncoder",
        "Overwolf", "OverwolfBrowser", "RTSS", "MSIAfterburner",
        "SteelSeriesGG", "RazerCentral", "lghub_agent", "iCUE", "Mixers",

        // Anti-cheats de kernel, launchers e jogos populares
        "vgc", "vgtray", "RiotClientServices", "RiotClientUx", "RiotClientCrashHandler",
        "VALORANT", "VALORANT-Win64-Shipping", "LeagueClient", "LeagueClientUx", "League of Legends",
        "EasyAntiCheat", "EasyAntiCheat_EOS", "BEService", "BEDaisy",
        "EAAntiCheat.GameService", "EAAntiCheat.GameServiceLauncher",
        "FACEITService", "faceitclient", "mhyprot2", "HoYoKProtect",
        "FortniteClient-Win64-Shipping", "FortniteClient-Win64-Shipping_EAC_EOS", "FortniteLauncher",
        "EpicGamesLauncher", "EpicWebHelper", "steam", "steamwebhelper", "steamservice",
        "EADesktop", "Battle.net", "upc", "UbisoftConnect", "GalaxyClient",
        "cs2", "GTA5", "dota2", "Overwatch", "RocketLeague", "RobloxPlayerBeta",
        "javaw", "eldenring", "Cyberpunk2077", "r5apex", "RainbowSix", "TslGame",
        "cod", "ModernWarfare", "FC24", "FC25", "BF2042", "EscapeFromTarkov",
        "RustClient", "helldivers2", "Marvel-Win64-Shipping", "bg3", "bg3_dx11", "Palworld-Win64-Shipping",
        "UnrealCEFSubProcess", "CrashReportClient"
    };

    private static readonly string[] ProtectedPrefixes =
    {
        "VALORANT", "Fortnite", "Riot", "Epic", "EasyAntiCheat", "BattlEye",
        "EAAntiCheat", "FACEIT", "mhyprot", "HoYo",
        "NVIDIA", "nvcontainer", "NVDisplay", "nvsphelper",
        "AMDRS", "Radeon", "igfx", "IntelGraphics", "Discord", "Dolby", "Nahimic"
    };

    private static readonly HashSet<string> NonGameFullscreenProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "dwm", "ShellExperienceHost", "StartMenuExperienceHost", "LockApp", "SearchHost",
        "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "arc",
        "vlc", "mpv", "wmplayer", "Video.UI", "PotPlayerMini64",
        "mstsc", "TeamViewer", "AnyDesk", "parsec", "Zoom", "Teams", "ms-teams",
        "POWERPNT", "WINWORD", "EXCEL", "Code", "devenv", "Zefir", "Mixers",
        "ApplicationFrameHost", "SystemSettings", "Taskmgr"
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

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry32W
    {
        public uint dwSize;
        public uint cntUsage;
        public uint th32ProcessID;
        public IntPtr th32DefaultHeapID;
        public uint th32ModuleID;
        public uint cntThreads;
        public uint th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szExeFile;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int cbSize;
        public NativeRect rcMonitor;
        public NativeRect rcWork;
        public uint dwFlags;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx lpBuffer);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(
        IntPtr hProcess, uint dwFlags, System.Text.StringBuilder lpExeName, ref uint lpdwSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool Process32FirstW(IntPtr hSnapshot, ref ProcessEntry32W lppe);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool Process32NextW(IntPtr hSnapshot, ref ProcessEntry32W lppe);

    [DllImport("psapi.dll", SetLastError = true)]
    private static extern bool EmptyWorkingSet(IntPtr hProcess);

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int pquns);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect lpRect);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfo lpmi);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDesktopWindow();

    [DllImport("user32.dll")]
    private static extern IntPtr GetShellWindow();

    /// <summary>
    /// Lista ultraleve de nomes de processos ativos via CreateToolhelp32Snapshot (Win32),
    /// sem alocar centenas de objetos System.Diagnostics.Process em segundo plano.
    /// </summary>
    public static HashSet<string> GetRunningProcessNamesFast()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        IntPtr snap = CreateToolhelp32Snapshot(Th32CsSnapProcess, 0);
        if (snap == IntPtr.Zero || snap == new IntPtr(-1))
        {
            return names;
        }

        try
        {
            var entry = new ProcessEntry32W { dwSize = (uint)Marshal.SizeOf<ProcessEntry32W>() };
            if (Process32FirstW(snap, ref entry))
            {
                do
                {
                    if (!string.IsNullOrWhiteSpace(entry.szExeFile))
                    {
                        string procName = entry.szExeFile.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                            ? entry.szExeFile[..^4]
                            : entry.szExeFile;
                        names.Add(procName);
                    }
                } while (Process32NextW(snap, ref entry));
            }
        }
        catch { }
        finally
        {
            CloseHandle(snap);
        }

        return names;
    }

    /// <summary>
    /// Mapeia PID -> nome do processo ativo via CreateToolhelp32Snapshot (zero OpenProcess),
    /// usado para identificar sessões de áudio sem tocar em processos protegidos.
    /// </summary>
    public static Dictionary<uint, string> GetRunningProcessMapFast()
    {
        var map = new Dictionary<uint, string>();
        IntPtr snap = CreateToolhelp32Snapshot(Th32CsSnapProcess, 0);
        if (snap == IntPtr.Zero || snap == new IntPtr(-1))
        {
            return map;
        }

        try
        {
            var entry = new ProcessEntry32W { dwSize = (uint)Marshal.SizeOf<ProcessEntry32W>() };
            if (Process32FirstW(snap, ref entry))
            {
                do
                {
                    if (entry.th32ProcessID != 0 && !string.IsNullOrWhiteSpace(entry.szExeFile))
                    {
                        string procName = entry.szExeFile.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                            ? entry.szExeFile[..^4]
                            : entry.szExeFile;
                        map[entry.th32ProcessID] = procName;
                    }
                } while (Process32NextW(snap, ref entry));
            }
        }
        catch { }
        finally
        {
            CloseHandle(snap);
        }

        return map;
    }

    /// <summary>
    /// Detecta se há um jogo Direct3D em tela cheia rodando (mesmo fora da lista fixa de jogos).
    /// Ignora navegadores, reprodutores de vídeo e ferramentas de escritório.
    /// </summary>
    public static bool IsD3DFullscreenGameActive(out string? foregroundProcessName)
    {
        foregroundProcessName = null;
        try
        {
            int hr = SHQueryUserNotificationState(out int state);
            bool isD3d = hr == 0 && state == QunsRunningD3DFullScreen;
            if (!isD3d) return false;

            string? fgName = GetForegroundProcessName();
            if (string.IsNullOrWhiteSpace(fgName) || NonGameFullscreenProcesses.Contains(fgName))
                return false;

            foregroundProcessName = fgName;
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Retorna true se houver qualquer app em tela cheia (D3D ou janela ocupando o monitor inteiro),
    /// usado para pausar varreduras de disco, auto-clean e trim de RAM durante jogos.
    /// </summary>
    public static bool IsAnyFullscreenOrD3DGameActive()
    {
        try
        {
            if (SHQueryUserNotificationState(out int state) == 0 &&
                (state == QunsRunningD3DFullScreen || state == QunsBusy))
            {
                return true;
            }

            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == GetDesktopWindow() || fg == GetShellWindow())
                return false;

            if (!GetWindowRect(fg, out NativeRect rect)) return false;
            IntPtr mon = MonitorFromWindow(fg, MonitorDefaultToNearest);
            if (mon == IntPtr.Zero) return false;

            var mi = new MonitorInfo { cbSize = Marshal.SizeOf<MonitorInfo>() };
            if (!GetMonitorInfo(mon, ref mi)) return false;

            bool coversMonitor = rect.Left <= mi.rcMonitor.Left &&
                                 rect.Top <= mi.rcMonitor.Top &&
                                 rect.Right >= mi.rcMonitor.Right &&
                                 rect.Bottom >= mi.rcMonitor.Bottom;
            if (!coversMonitor) return false;

            string? fgName = GetForegroundProcessName();
            return !string.IsNullOrWhiteSpace(fgName) &&
                   !fgName.Equals("explorer", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public static string? GetForegroundProcessName()
    {
        try
        {
            uint pid = GetForegroundPid();
            if (pid <= 4) return null;

            // Fast-path leve via PROCESS_QUERY_LIMITED_INFORMATION (sem alocar System.Diagnostics.Process)
            IntPtr hProc = OpenProcess(ProcessQueryLimitedInfo, false, (int)pid);
            if (hProc != IntPtr.Zero)
            {
                try
                {
                    var sb = new System.Text.StringBuilder(512);
                    uint size = (uint)sb.Capacity;
                    if (QueryFullProcessImageName(hProc, 0, sb, ref size) && size > 0)
                    {
                        return Path.GetFileNameWithoutExtension(sb.ToString());
                    }
                }
                finally
                {
                    CloseHandle(hProc);
                }
            }

            // Fallback zero-handle via CreateToolhelp32Snapshot para processos protegidos por anti-cheat (Vanguard/EAC)
            IntPtr snap = CreateToolhelp32Snapshot(Th32CsSnapProcess, 0);
            if (snap != IntPtr.Zero && snap != new IntPtr(-1))
            {
                try
                {
                    var entry = new ProcessEntry32W { dwSize = (uint)Marshal.SizeOf<ProcessEntry32W>() };
                    if (Process32FirstW(snap, ref entry))
                    {
                        do
                        {
                            if (entry.th32ProcessID == pid && !string.IsNullOrWhiteSpace(entry.szExeFile))
                            {
                                return entry.szExeFile.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                                    ? entry.szExeFile[..^4]
                                    : entry.szExeFile;
                            }
                        } while (Process32NextW(snap, ref entry));
                    }
                }
                finally
                {
                    CloseHandle(snap);
                }
            }

            return null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Leitura instantânea apenas de RAM (GlobalMemoryStatusEx — zero acesso a disco / DriveInfo).
    /// Ideal para telemetria contínua durante partidas (Caixa-Preta Forense).
    /// </summary>
    public static (int RamUsedPercent, double RamUsedGb, double RamTotalGb) GetRamSnapshot()
    {
        try
        {
            var mem = new MemoryStatusEx { dwLength = (uint)Marshal.SizeOf<MemoryStatusEx>() };
            if (GlobalMemoryStatusEx(ref mem) && mem.ullTotalPhys > 0)
            {
                double totalGb = mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
                double availGb = mem.ullAvailPhys / (1024.0 * 1024.0 * 1024.0);
                double usedGb = Math.Max(0, totalGb - availGb);
                return ((int)mem.dwMemoryLoad, usedGb, totalGb);
            }
        }
        catch { }
        return (0, 0, 0);
    }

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
            DiskUsedPercent = diskUsedPct,
            Uptime = TimeSpan.FromMilliseconds(Environment.TickCount64)
        };
    }

    public static int GetMemoryLoadPercent()
    {
        try
        {
            var mem = new MemoryStatusEx { dwLength = (uint)Marshal.SizeOf<MemoryStatusEx>() };
            if (GlobalMemoryStatusEx(ref mem)) return (int)mem.dwMemoryLoad;
        }
        catch { }
        return 0;
    }

    /// <summary>
    /// Libera working set ocioso com blindagem total para jogos:
    /// quando onlyIfHighMemory = true, só atua acima de 75% de uso e nunca durante tela cheia/D3D.
    /// </summary>
    public static long OptimizeRam(HashSet<string>? skipProcessNames = null, bool onlyIfHighMemory = false)
    {
        if (onlyIfHighMemory)
        {
            if (GetMemoryLoadPercent() < 75) return 0L;
            if (IsAnyFullscreenOrD3DGameActive()) return 0L;
        }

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

                // Proteção extra: nunca toca em janelas em tela cheia (ex: jogo minimizado/outro monitor fora da lista)
                if (IsProcessWindowFullscreen(proc.MainWindowHandle)) continue;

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

    private static bool IsProcessWindowFullscreen(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;
        try
        {
            if (!GetWindowRect(hwnd, out NativeRect rect)) return false;
            IntPtr mon = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
            if (mon == IntPtr.Zero) return false;

            var mi = new MonitorInfo { cbSize = Marshal.SizeOf<MonitorInfo>() };
            if (!GetMonitorInfo(mon, ref mi)) return false;

            return rect.Left <= mi.rcMonitor.Left &&
                   rect.Top <= mi.rcMonitor.Top &&
                   rect.Right >= mi.rcMonitor.Right &&
                   rect.Bottom >= mi.rcMonitor.Bottom;
        }
        catch
        {
            return false;
        }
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

    public static string FormatUptime(TimeSpan uptime)
    {
        if (uptime.TotalDays >= 1)
            return $"{(int)uptime.TotalDays}d {uptime.Hours}h";
        if (uptime.TotalHours >= 1)
            return $"{(int)uptime.TotalHours}h {uptime.Minutes}m";
        return $"{Math.Max(1, uptime.Minutes)}m";
    }
}
