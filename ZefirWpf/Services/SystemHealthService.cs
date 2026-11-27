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
        catch
        {
        }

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
        catch
        {
        }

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

        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                if (proc.Id <= 4 || proc.Id == selfPid) continue;
                if (skipProcessNames != null && skipProcessNames.Contains(proc.ProcessName)) continue;

                IntPtr hProc = OpenProcess(ProcessSetQuota | ProcessQueryLimitedInfo, false, proc.Id);
                if (hProc != IntPtr.Zero)
                {
                    try { EmptyWorkingSet(hProc); }
                    finally { CloseHandle(hProc); }
                }
            }
            catch
            {
            }
            finally
            {
                proc.Dispose();
            }
        }

        ulong availAfter = GetAvailablePhysicalMemory();
        return availAfter > availBefore ? (long)(availAfter - availBefore) : 0L;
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
