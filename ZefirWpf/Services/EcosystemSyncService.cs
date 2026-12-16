using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Zefir.Models;

namespace Zefir.Services;

/// <summary>
/// Ecossistema e sincronização opcional com outros softwares:
/// - Ponte local Zefir ↔ Mixers (100% independente, via JSON + EventWaitHandle)
/// - MSI Afterburner CLI (troca automática de perfil GPU/Ventoinha)
/// - FanControl CLI (troca automática de perfil de ventoinhas)
/// - Detecção de OBS Studio + RTSS (modo streamer seguro)
/// - Atualizador sob demanda de Runtimes & Apps via winget nativo do Windows
/// </summary>
public static class EcosystemSyncService
{
    public const string MixersBridgeEventName = "Zefir_Mixers_Bridge_Event_v1";

    private static readonly object MixersAutoAudioLock = new();
    private static DateTime _mixersSettingsLastWriteUtc = DateTime.MinValue;
    private static bool _cachedMixersAutoAudioEnabled;

    private static string MixersBridgePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Zefir",
        "mixers-bridge.json");

    private static string MixersSettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Mixers",
        "settings.json");

    internal static bool ParseMixersAutoAudioEnabled(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return false;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return false;

            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if ((prop.Name.Equals("AutoAudioSwitchOnGame", StringComparison.OrdinalIgnoreCase) ||
                     prop.Name.Equals("AutoAudioSwitchOnVoiceCall", StringComparison.OrdinalIgnoreCase)) &&
                    prop.Value.ValueKind == JsonValueKind.True)
                {
                    return true;
                }
            }
        }
        catch
        {
        }
        return false;
    }

    public static bool IsMixersHandlingAutoAudio(IReadOnlySet<string>? runningProcesses = null)
    {
        IReadOnlySet<string> procs = runningProcesses ?? SystemHealthService.GetRunningProcessNamesFast();
        if (!procs.Contains("Mixers"))
            return false;

        try
        {
            string path = MixersSettingsPath;
            if (!File.Exists(path))
                return false;

            DateTime lastWrite = File.GetLastWriteTimeUtc(path);
            lock (MixersAutoAudioLock)
            {
                if (lastWrite != _mixersSettingsLastWriteUtc)
                {
                    _cachedMixersAutoAudioEnabled = ParseMixersAutoAudioEnabled(File.ReadAllText(path));
                    _mixersSettingsLastWriteUtc = lastWrite;
                }
                return _cachedMixersAutoAudioEnabled;
            }
        }
        catch
        {
            return false;
        }
    }

    private sealed class MixersBridgePayload
    {
        public bool GameModeActive { get; set; }
        public string ActiveGameProcess { get; set; } = "";
        public int DuckBackgroundPercent { get; set; } = 20;
        public DateTime TimestampUtc { get; set; }
        public int SenderPid { get; set; }
    }

    public static void NotifyMixersGameMode(bool active, string? activeGameProcess, int duckPercent)
    {
        try
        {
            var payload = new MixersBridgePayload
            {
                GameModeActive = active,
                ActiveGameProcess = activeGameProcess ?? "",
                DuckBackgroundPercent = Math.Clamp(duckPercent, 0, 100),
                TimestampUtc = DateTime.UtcNow,
                SenderPid = Environment.ProcessId
            };

            string? dir = Path.GetDirectoryName(MixersBridgePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(MixersBridgePath, JsonSerializer.Serialize(payload));

            // Sinaliza o Mixers se ele estiver rodando (zero erro se não estiver instalado/aberto)
            try
            {
                using var evt = EventWaitHandle.OpenExisting(MixersBridgeEventName);
                evt.Set();
            }
            catch { }
        }
        catch { }
    }

    public static bool IsMixersRunning()
    {
        var procs = SystemHealthService.GetRunningProcessNamesFast();
        return procs.Contains("Mixers");
    }

    public static bool IsObsRunning()
    {
        var procs = SystemHealthService.GetRunningProcessNamesFast();
        return procs.Contains("obs64") || procs.Contains("obs32");
    }

    public static bool IsRtssRunning()
    {
        var procs = SystemHealthService.GetRunningProcessNamesFast();
        return procs.Contains("RTSS");
    }

    public static string? DetectAfterburnerPath()
    {
        string[] candidates =
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "MSI Afterburner", "MSIAfterburner.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "MSI Afterburner", "MSIAfterburner.exe"),
            @"C:\Program Files (x86)\MSI Afterburner\MSIAfterburner.exe"
        };

        foreach (string p in candidates)
        {
            if (File.Exists(p)) return p;
        }
        return null;
    }

    public static bool ApplyAfterburnerProfile(int profileIndex)
    {
        profileIndex = Math.Clamp(profileIndex, 1, 5);
        string? exe = DetectAfterburnerPath();
        if (string.IsNullOrEmpty(exe)) return false;

        try
        {
            Process.Start(new ProcessStartInfo(exe, $"-Profile{profileIndex}")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            });
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static string? DetectFanControlPath(string? customPath = null)
    {
        if (!string.IsNullOrWhiteSpace(customPath) && File.Exists(customPath))
            return customPath;

        string[] candidates =
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "FanControl", "FanControl.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "FanControl", "FanControl.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "FanControl", "FanControl.exe"),
            @"C:\FanControl\FanControl.exe"
        };

        foreach (string p in candidates)
        {
            if (File.Exists(p)) return p;
        }

        // Tenta descobrir se FanControl já está rodando
        try
        {
            foreach (var proc in Process.GetProcessesByName("FanControl"))
            {
                try
                {
                    string? path = proc.MainModule?.FileName;
                    if (!string.IsNullOrEmpty(path) && File.Exists(path)) return path;
                }
                catch { }
                finally { proc.Dispose(); }
            }
        }
        catch { }

        return null;
    }

    public static bool ApplyFanControlConfig(string? customExePath, string configFileName)
    {
        if (string.IsNullOrWhiteSpace(configFileName)) return false;
        string? exe = DetectFanControlPath(customExePath);
        if (string.IsNullOrEmpty(exe)) return false;

        try
        {
            Process.Start(new ProcessStartInfo(exe, $"-c \"{configFileName.Trim()}\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            });
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static readonly string[] GamingPackageKeywords =
    {
        "VCRedist", "DirectX", "Discord", "OBS", "Steam", "Epic", "NVIDIA", "AMD",
        "Chrome", "Edge", "Firefox", "Brave", "Opera", "Afterburner", "FanControl",
        "RivaTuner", "DotNet", "Runtime", "Vulkan", "7zip", "Spotify"
    };

    public static async Task<(bool Available, List<WingetUpgradeItem> Items, string Status)> CheckWingetUpgradesAsync()
    {
        var run = await NativeProcessRunner.RunAsync(
            "winget.exe",
            "upgrade --accept-source-agreements --disable-interactivity",
            timeoutMs: 25000,
            captureOutput: true);

        if (!run.Started)
            return (false, new List<WingetUpgradeItem>(), "winget (App Installer) não está disponível neste Windows.");

        if (run.TimedOut)
            return (true, new List<WingetUpgradeItem>(), "Tempo esgotado ao consultar winget (tente novamente).");

        var parsed = ParseWingetUpgradeOutput(run.StdOut);
        string status = parsed.Count > 0
            ? $"{parsed.Count} atualização(ões) disponível(is) via winget"
            : "Todos os apps e runtimes monitorados estão atualizados!";
        return (true, parsed, status);
    }

    public static async Task<(bool Ok, string Message)> UpgradeWingetPackageAsync(string packageId, string displayName)
    {
        var run = await NativeProcessRunner.RunAsync(
            "winget.exe",
            $"upgrade --id \"{packageId}\" --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity",
            timeoutMs: 120000,
            captureOutput: true);

        if (!run.Started)
            return (false, "Não foi possível iniciar o winget.");

        if (run.TimedOut)
            return (false, $"Tempo esgotado ao atualizar {displayName} via winget.");

        return run.ExitCode == 0
            ? (true, $"{displayName} atualizado com sucesso!")
            : (false, $"winget encerrou com código {run.ExitCode} para {displayName}.");
    }

    private static List<WingetUpgradeItem> ParseWingetUpgradeOutput(string output)
    {
        var items = new List<WingetUpgradeItem>();
        if (string.IsNullOrWhiteSpace(output)) return items;

        string[] lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        int sepIdx = -1;
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i].TrimStart().StartsWith("----"))
            {
                sepIdx = i;
                break;
            }
        }
        if (sepIdx < 0) return items;

        for (int i = sepIdx + 1; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (string.IsNullOrWhiteSpace(line)) continue;
            if (line.Contains("upgrades available", StringComparison.OrdinalIgnoreCase) ||
                line.Contains("atualizações disponíveis", StringComparison.OrdinalIgnoreCase) ||
                line.Contains("atualização disponível", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("The following", StringComparison.OrdinalIgnoreCase))
            {
                break;
            }

            // Divide por 2+ espaços (formato tabular padrão do winget)
            string[] cols = System.Text.RegularExpressions.Regex.Split(line, @"\s{2,}");
            if (cols.Length < 4) continue;

            string name = cols[0].Trim();
            string id = cols[1].Trim();
            string currentVer = cols[2].Trim();
            string availVer = cols[3].Trim();

            if (string.IsNullOrWhiteSpace(id) || id.Contains(' ')) continue;

            string combined = $"{name} {id}";
            bool isGaming = GamingPackageKeywords.Any(kw => combined.Contains(kw, StringComparison.OrdinalIgnoreCase));

            items.Add(new WingetUpgradeItem
            {
                Name = name,
                PackageId = id,
                CurrentVersion = currentVer,
                AvailableVersion = availVer,
                IsGamingRelevant = isGaming
            });
        }

        return items
            .OrderByDescending(x => x.IsGamingRelevant)
            .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .Take(12)
            .ToList();
    }
}
