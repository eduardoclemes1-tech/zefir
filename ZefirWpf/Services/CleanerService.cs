using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Zefir.Models;

namespace Zefir.Services;

/// <summary>
/// Motor de análise e limpeza 100% seguro: nunca apaga arquivos pessoais, cookies ou senhas,
/// ignora arquivos em uso e protege arquivos temporários modificados nas últimas 24h.
/// </summary>
public sealed class CleanerService
{
    private const uint SherbNoConfirmation = 0x00000001;
    private const uint SherbNoProgressUi = 0x00000002;
    private const uint SherbNoSound = 0x00000004;

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct ShQueryRbInfo
    {
        public int cbSize;
        public long i64Size;
        public long i64NumItems;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBin(string? pszRootPath, ref ShQueryRbInfo pSHQueryRBInfo);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHEmptyRecycleBin(IntPtr hwnd, string? pszRootPath, uint dwFlags);

    public List<CleanupCategory> BuildCategories(HashSet<string> disabledIds)
    {
        string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string roamingApp = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string userTemp = Path.GetTempPath();

        var browserCaches = CollectBrowserCacheDirs(localApp, roamingApp);

        var appCaches = new List<string>
        {
            Path.Combine(roamingApp, "discord", "Cache", "Cache_Data"),
            Path.Combine(roamingApp, "discord", "Code Cache"),
            Path.Combine(roamingApp, "discord", "GPUCache"),
            Path.Combine(localApp, "Spotify", "Storage"),
            Path.Combine(roamingApp, "Code", "Cache", "Cache_Data"),
            Path.Combine(roamingApp, "Code", "CachedData"),
            Path.Combine(roamingApp, "Code", "GPUCache"),
            Path.Combine(localApp, "Microsoft", "Teams", "Cache")
        };

        var crashAndLogs = new List<string>
        {
            Path.Combine(localApp, "CrashDumps"),
            Path.Combine(localApp, "Microsoft", "Windows", "WER", "ReportArchive"),
            Path.Combine(localApp, "Microsoft", "Windows", "WER", "ReportQueue"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "Windows", "WER", "ReportArchive"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "Windows", "WER", "ReportQueue")
        };

        var list = new List<CleanupCategory>
        {
            new()
            {
                Id = "user_temp",
                Name = "Temporários do Usuário",
                Description = "%TEMP% — sobras de instaladores e apps",
                Glyph = "\uE74D",
                RespectRecentAgeGuard = true,
                TargetDirectories = new List<string> { userTemp }
            },
            new()
            {
                Id = "browser_cache",
                Name = "Cache de Navegadores",
                Description = "Chrome, Edge, Brave, Opera, Firefox (mantém logins)",
                Glyph = "\uE774",
                TargetDirectories = browserCaches
            },
            new()
            {
                Id = "app_caches",
                Name = "Cache de Apps (Discord/Spotify/VS Code)",
                Description = "Cache de mídia e código sem deslogar",
                Glyph = "\uE71D",
                TargetDirectories = appCaches
            },
            new()
            {
                Id = "logs_dumps",
                Name = "Relatórios de Erro & Crash Dumps",
                Description = "Despejos de travamento e logs antigos do Windows",
                Glyph = "\uE7BA",
                TargetDirectories = crashAndLogs
            },
            new()
            {
                Id = "recycle_bin",
                Name = "Lixeira do Windows",
                Description = "Esvazia itens descartados na Lixeira",
                Glyph = "\uE74D",
                IsRecycleBin = true
            },
            new()
            {
                Id = "win_temp",
                Name = "Temporários do Windows",
                Description = @"Windows\Temp (melhor em Modo Admin)",
                Glyph = "\uE770",
                RequiresAdmin = true,
                RespectRecentAgeGuard = true,
                TargetDirectories = new List<string> { Path.Combine(winDir, "Temp") }
            },
            new()
            {
                Id = "win_update_cache",
                Name = "Cache do Windows Update (opcional)",
                Description = "Downloads antigos (>24h) do Windows Update — preserva Prefetch",
                Glyph = "\uE895",
                RequiresAdmin = true,
                RespectRecentAgeGuard = true,
                TargetDirectories = new List<string>
                {
                    Path.Combine(winDir, "SoftwareDistribution", "Download"),
                    Path.Combine(winDir, "SoftwareDistribution", "DeliveryOptimization")
                }
            }
        };

        foreach (var cat in list)
        {
            cat.IsEnabled = !disabledIds.Contains(cat.Id);
        }

        return list;
    }

    public void ScanAll(List<CleanupCategory> categories, bool protectRecent24h)
    {
        DateTime cutoffUtc = DateTime.UtcNow.AddHours(-24);
        HashSet<string> runningProcs = SystemHealthService.GetRunningProcessNamesFast();

        foreach (var cat in categories)
        {
            cat.ScannedBytes = 0;
            cat.ScannedFiles = 0;

            if (cat.IsRecycleBin)
            {
                var info = new ShQueryRbInfo { cbSize = Marshal.SizeOf<ShQueryRbInfo>() };
                if (SHQueryRecycleBin(null, ref info) == 0)
                {
                    cat.ScannedBytes = Math.Max(0, info.i64Size);
                    cat.ScannedFiles = (int)Math.Clamp(info.i64NumItems, 0, int.MaxValue);
                }
                continue;
            }

            bool applyGuard = protectRecent24h && cat.RespectRecentAgeGuard;
            bool protectCriticalTemp = cat.Id is "user_temp" or "win_temp";
            bool checkAppRunning = cat.Id is "browser_cache" or "app_caches";

            foreach (string dir in cat.TargetDirectories)
            {
                if (!Directory.Exists(dir)) continue;
                if (checkAppRunning && IsTargetAppRunning(dir, runningProcs)) continue;
                var (bytes, count) = ScanDirectorySafe(dir, cat.FilePattern, applyGuard, cutoffUtc, protectCriticalTemp);
                cat.ScannedBytes += bytes;
                cat.ScannedFiles += count;
            }
        }
    }

    private static readonly string[] ProtectedTempKeywords =
    {
        "vanguard", "riot", "epic", "fortnite", "easyanticheat", "battleye",
        "eaanticheat", "faceit", "shader", "d3dscache", "dxcache", "glcache",
        "nvidia", "amd", "vulkan", "d3d", "directx"
    };

    public CleanResult CleanSelected(
        List<CleanupCategory> categories,
        bool protectRecent24h,
        Action<string>? onProgress = null,
        bool gameCurrentlyRunning = false)
    {
        var result = new CleanResult();
        DateTime cutoffUtc = DateTime.UtcNow.AddHours(-24);
        HashSet<string> runningProcs = SystemHealthService.GetRunningProcessNamesFast();

        foreach (var cat in categories.Where(c => c.IsEnabled))
        {
            // Se um jogo está rodando, pula categorias pesadas de disco (Windows Update / App caches)
            if (gameCurrentlyRunning && cat.Id is "win_update_cache" or "app_caches")
                continue;

            onProgress?.Invoke($"Limpando {cat.Name}...");
            bool touched = false;

            if (cat.IsRecycleBin)
            {
                var info = new ShQueryRbInfo { cbSize = Marshal.SizeOf<ShQueryRbInfo>() };
                long beforeBytes = 0;
                int beforeItems = 0;
                if (SHQueryRecycleBin(null, ref info) == 0)
                {
                    beforeBytes = Math.Max(0, info.i64Size);
                    beforeItems = (int)Math.Clamp(info.i64NumItems, 0, int.MaxValue);
                }

                if (beforeItems > 0 || beforeBytes > 0)
                {
                    int hr = SHEmptyRecycleBin(IntPtr.Zero, null, SherbNoConfirmation | SherbNoProgressUi | SherbNoSound);
                    if (hr == 0)
                    {
                        result.FreedBytes += beforeBytes;
                        result.DeletedFiles += beforeItems;
                        touched = true;
                    }
                }
            }
            else
            {
                bool applyGuard = protectRecent24h && cat.RespectRecentAgeGuard;
                bool protectCriticalTemp = cat.Id is "user_temp" or "win_temp";
                bool checkAppRunning = cat.Id is "browser_cache" or "app_caches";

                foreach (string dir in cat.TargetDirectories)
                {
                    if (!Directory.Exists(dir)) continue;

                    // Nunca limpa GPUCache/Cache de navegador ou Discord/Spotify/VS Code enquanto o app estiver aberto
                    if (checkAppRunning && IsTargetAppRunning(dir, runningProcs))
                    {
                        continue;
                    }

                    var (freed, deleted, skipped) = CleanDirectorySafe(
                        dir,
                        cat.FilePattern,
                        applyGuard,
                        cutoffUtc,
                        deleteRootDir: false,
                        protectCriticalTempNames: protectCriticalTemp);
                    result.FreedBytes += freed;
                    result.DeletedFiles += deleted;
                    result.SkippedFiles += skipped;
                    if (deleted > 0) touched = true;
                }
            }

            if (touched) result.CategoriesCleaned++;
        }

        return result;
    }

    private static bool IsTargetAppRunning(string dirPath, HashSet<string> running)
    {
        if (dirPath.Contains(@"\Google\Chrome\", StringComparison.OrdinalIgnoreCase))
            return running.Contains("chrome");
        if (dirPath.Contains(@"\Microsoft\Edge\", StringComparison.OrdinalIgnoreCase))
            return running.Contains("msedge");
        if (dirPath.Contains(@"\BraveSoftware\", StringComparison.OrdinalIgnoreCase))
            return running.Contains("brave");
        if (dirPath.Contains(@"\Opera Software\", StringComparison.OrdinalIgnoreCase))
            return running.Contains("opera");
        if (dirPath.Contains(@"\Mozilla\Firefox\", StringComparison.OrdinalIgnoreCase))
            return running.Contains("firefox");
        if (dirPath.Contains(@"\discord\", StringComparison.OrdinalIgnoreCase))
            return running.Contains("Discord") || running.Contains("DiscordPTB") || running.Contains("DiscordCanary");
        if (dirPath.Contains(@"\Spotify\", StringComparison.OrdinalIgnoreCase))
            return running.Contains("Spotify");
        if (dirPath.Contains(@"\Code\", StringComparison.OrdinalIgnoreCase))
            return running.Contains("Code");
        if (dirPath.Contains(@"\Microsoft\Teams\", StringComparison.OrdinalIgnoreCase))
            return running.Contains("Teams") || running.Contains("ms-teams");
        return false;
    }

    private static bool HasProtectedTempKeyword(string pathOrName)
    {
        foreach (string kw in ProtectedTempKeywords)
        {
            if (pathOrName.Contains(kw, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static (long Bytes, int Count) ScanDirectorySafe(
        string root, string pattern, bool applyGuard, DateTime cutoffUtc, bool protectCriticalTempNames = false)
    {
        long bytes = 0;
        int count = 0;
        var stack = new Stack<string>();
        stack.Push(root);

        while (stack.Count > 0)
        {
            string current = stack.Pop();
            try
            {
                foreach (string file in Directory.EnumerateFiles(current, pattern))
                {
                    try
                    {
                        if (protectCriticalTempNames && HasProtectedTempKeyword(Path.GetFileName(file)))
                            continue;
                        var fi = new FileInfo(file);
                        if (applyGuard && fi.LastWriteTimeUtc > cutoffUtc) continue;
                        bytes += fi.Length;
                        count++;
                    }
                    catch { }
                }

                foreach (string sub in Directory.EnumerateDirectories(current))
                {
                    try
                    {
                        var di = new DirectoryInfo(sub);
                        if (di.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                        if (protectCriticalTempNames && HasProtectedTempKeyword(di.Name)) continue;
                        stack.Push(sub);
                    }
                    catch { }
                }
            }
            catch { }
        }

        return (bytes, count);
    }

    private static (long Freed, int Deleted, int Skipped) CleanDirectorySafe(
        string rootDir, string pattern, bool applyGuard, DateTime cutoffUtc, bool deleteRootDir, bool protectCriticalTempNames = false)
    {
        long freed = 0;
        int deleted = 0;
        int skipped = 0;

        // Varredura iterativa com pilha (imune a stack overflow em pastas profundamente aninhadas)
        var toVisit = new Stack<string>();
        var dirsToPrune = new Stack<string>();
        toVisit.Push(rootDir);

        while (toVisit.Count > 0)
        {
            string current = toVisit.Pop();
            if (deleteRootDir || !string.Equals(current, rootDir, StringComparison.OrdinalIgnoreCase))
            {
                dirsToPrune.Push(current);
            }

            try
            {
                foreach (string file in Directory.EnumerateFiles(current, pattern))
                {
                    try
                    {
                        if (protectCriticalTempNames && HasProtectedTempKeyword(Path.GetFileName(file)))
                        {
                            skipped++;
                            continue;
                        }
                        var fi = new FileInfo(file);
                        if (applyGuard && fi.LastWriteTimeUtc > cutoffUtc)
                        {
                            skipped++;
                            continue;
                        }
                        long len = fi.Length;
                        if (fi.IsReadOnly) fi.IsReadOnly = false;
                        fi.Delete();
                        freed += len;
                        deleted++;
                    }
                    catch
                    {
                        skipped++;
                    }
                }

                foreach (string sub in Directory.EnumerateDirectories(current))
                {
                    try
                    {
                        var di = new DirectoryInfo(sub);
                        if (di.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                        if (protectCriticalTempNames && HasProtectedTempKeyword(di.Name)) continue;
                        toVisit.Push(sub);
                    }
                    catch { }
                }
            }
            catch { }
        }

        // Remove subpastas vazias de baixo para cima
        while (dirsToPrune.Count > 0)
        {
            string dir = dirsToPrune.Pop();
            try
            {
                if (!Directory.EnumerateFileSystemEntries(dir).Any())
                {
                    Directory.Delete(dir, false);
                }
            }
            catch { }
        }

        return (freed, deleted, skipped);
    }

    private static List<string> CollectBrowserCacheDirs(string localApp, string roamingApp)
    {
        var dirs = new List<string>();
        var chromiumRoots = new[]
        {
            Path.Combine(localApp, "Google", "Chrome", "User Data"),
            Path.Combine(localApp, "Microsoft", "Edge", "User Data"),
            Path.Combine(localApp, "BraveSoftware", "Brave-Browser", "User Data"),
            Path.Combine(roamingApp, "Opera Software", "Opera Stable"),
            Path.Combine(roamingApp, "Opera Software", "Opera GX Stable")
        };

        foreach (string root in chromiumRoots)
        {
            if (!Directory.Exists(root)) continue;

            // Suporte a Default e Profile 1, Profile 2...
            var profileDirs = new List<string> { root };
            try
            {
                foreach (string sub in Directory.EnumerateDirectories(root))
                {
                    string name = Path.GetFileName(sub);
                    if (name.Equals("Default", StringComparison.OrdinalIgnoreCase) ||
                        name.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase))
                    {
                        profileDirs.Add(sub);
                    }
                }
            }
            catch { }

            foreach (string p in profileDirs)
            {
                dirs.Add(Path.Combine(p, "Cache", "Cache_Data"));
                dirs.Add(Path.Combine(p, "Code Cache"));
                dirs.Add(Path.Combine(p, "GPUCache"));
            }
        }

        // Firefox cache2/entries (nunca mexe em logins.json ou cookies.sqlite)
        string ffProfiles = Path.Combine(localApp, "Mozilla", "Firefox", "Profiles");
        if (Directory.Exists(ffProfiles))
        {
            try
            {
                foreach (string prof in Directory.EnumerateDirectories(ffProfiles))
                {
                    dirs.Add(Path.Combine(prof, "cache2", "entries"));
                }
            }
            catch { }
        }

        return dirs.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
}
