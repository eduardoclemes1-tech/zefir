using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using Zefir.Models;

namespace Zefir.Services;

/// <summary>
/// Modo Game / Turbo reversível: alterna plano de energia para Alto Desempenho,
/// fecha apps pesados de fundo da lista segura, otimiza RAM e eleva prioridade de CPU do jogo ativo.
/// </summary>
public sealed class GameModeService
{
    public const string HighPerformanceGuid = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
    public const string UltimatePerformanceGuid = "e9a42b02-d5df-448d-aa00-03f14749eb61";
    public const string BalancedGuid = "381b4222-f694-41f0-9685-ff5bb260df2e";

    private static readonly Regex GuidRegex = new(
        @"([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})",
        RegexOptions.Compiled);

    private readonly SettingsService _settings;

    public bool IsActive { get; private set; }
    public bool ActivatedAutomatically { get; private set; }
    public string? ActiveGameProcessName { get; private set; }

    public GameModeService(SettingsService settings)
    {
        _settings = settings;
    }

    public string GetActivePowerPlanName()
    {
        string output = RunPowerCfg("/getactivescheme").Output;
        if (string.IsNullOrWhiteSpace(output)) return "Padrão";

        int parenStart = output.IndexOf('(');
        int parenEnd = output.LastIndexOf(')');
        if (parenStart >= 0 && parenEnd > parenStart)
        {
            return output[(parenStart + 1)..parenEnd].Trim();
        }
        return "Equilibrado";
    }

    public string GetActivePowerPlanGuid()
    {
        string output = RunPowerCfg("/getactivescheme").Output;
        var m = GuidRegex.Match(output);
        return m.Success ? m.Groups[1].Value : "";
    }

    public bool SetPowerPlan(string guid)
    {
        if (string.IsNullOrWhiteSpace(guid)) return false;
        var (exitCode, res) = RunPowerCfg($"/setactive {guid}");
        return exitCode == 0 &&
               !res.Contains("erro", StringComparison.OrdinalIgnoreCase) &&
               !res.Contains("invalid", StringComparison.OrdinalIgnoreCase);
    }

    public GameModeResult Activate(bool automatic = false, string? detectedGame = null)
    {
        string currentGuid = GetActivePowerPlanGuid();
        if (!string.IsNullOrEmpty(currentGuid) &&
            !currentGuid.Equals(HighPerformanceGuid, StringComparison.OrdinalIgnoreCase) &&
            !currentGuid.Equals(UltimatePerformanceGuid, StringComparison.OrdinalIgnoreCase))
        {
            _settings.Settings.SavedPreviousPowerPlanGuid = currentGuid;
            _settings.SaveSettings();
        }

        string planLabel = "Alto Desempenho";
        if (SetPowerPlan(UltimatePerformanceGuid))
        {
            planLabel = "Desempenho Máximo";
        }
        else if (!SetPowerPlan(HighPerformanceGuid))
        {
            planLabel = GetActivePowerPlanName();
        }

        int closedCount = 0;
        if (_settings.Settings.GameModeCloseBloatApps)
        {
            closedCount = CloseSafeBackgroundBloat();
        }

        string? boostedGame = detectedGame ?? FindRunningWatchedGame();
        if (_settings.Settings.GameModeBoostPriority && !string.IsNullOrEmpty(boostedGame))
        {
            TryBoostProcessPriority(boostedGame);
        }

        long freedRam = SystemHealthService.OptimizeRam(_settings.Settings.WatchedGameProcesses);

        IsActive = true;
        ActivatedAutomatically = automatic;
        ActiveGameProcessName = boostedGame;

        return new GameModeResult
        {
            Activated = true,
            PowerPlanLabel = planLabel,
            ClosedBackgroundApps = closedCount,
            RamFreedBytes = freedRam,
            BoostedGameName = boostedGame
        };
    }

    public GameModeResult Deactivate()
    {
        string restoreGuid = _settings.Settings.SavedPreviousPowerPlanGuid;
        if (string.IsNullOrWhiteSpace(restoreGuid))
            restoreGuid = BalancedGuid;

        SetPowerPlan(restoreGuid);
        string restoredName = GetActivePowerPlanName();

        IsActive = false;
        ActivatedAutomatically = false;
        ActiveGameProcessName = null;

        return new GameModeResult
        {
            Activated = false,
            PowerPlanLabel = restoredName
        };
    }

    public string? FindRunningWatchedGame()
    {
        var watched = _settings.Settings.WatchedGameProcesses;
        if (watched == null || watched.Count == 0) return null;

        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                if (watched.Contains(proc.ProcessName))
                {
                    return proc.ProcessName;
                }
            }
            catch { }
            finally
            {
                proc.Dispose();
            }
        }
        return null;
    }

    private static readonly HashSet<string> NeverKillShellProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "GameBarPresenceWriter", "GameBar", "WidgetService", "Widgets",
        "PhoneExperienceHost", "YourPhone", "SearchHost", "SearchApp",
        "explorer", "dwm", "ShellExperienceHost", "StartMenuExperienceHost"
    };

    private int CloseSafeBackgroundBloat()
    {
        var bloat = _settings.Settings.BackgroundBloatProcesses;
        if (bloat == null || bloat.Count == 0) return 0;

        int closed = 0;
        int selfPid = Environment.ProcessId;

        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                if (proc.Id <= 4 || proc.Id == selfPid || proc.SessionId == 0) continue;
                string name = proc.ProcessName;
                if (!bloat.Contains(name)) continue;
                if (NeverKillShellProcesses.Contains(name) || SystemHealthService.IsProtectedProcess(name)) continue;

                // Tenta fechamento educado antes de encerrar o processo
                try
                {
                    if (proc.CloseMainWindow() && proc.WaitForExit(1200))
                    {
                        closed++;
                        continue;
                    }
                }
                catch { }

                if (!proc.HasExited)
                {
                    proc.Kill(entireProcessTree: false);
                    closed++;
                }
            }
            catch { }
            finally
            {
                proc.Dispose();
            }
        }
        return closed;
    }

    // Anti-cheats de kernel (Vanguard, EAC, BattlEye): nunca alterar prioridade do processo
    private static readonly HashSet<string> AntiCheatProtectedGames = new(StringComparer.OrdinalIgnoreCase)
    {
        "VALORANT",
        "VALORANT-Win64-Shipping",
        "FortniteClient-Win64-Shipping",
        "FortniteClient-Win64-Shipping_EAC_EOS",
        "League of Legends",
        "r5apex",
        "RainbowSix",
        "TslGame"
    };

    private static void TryBoostProcessPriority(string processName)
    {
        if (AntiCheatProtectedGames.Contains(processName) ||
            processName.StartsWith("VALORANT", StringComparison.OrdinalIgnoreCase) ||
            processName.StartsWith("Fortnite", StringComparison.OrdinalIgnoreCase) ||
            processName.StartsWith("Riot", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        foreach (var proc in Process.GetProcessesByName(processName))
        {
            try
            {
                if (proc.PriorityClass == ProcessPriorityClass.Normal ||
                    proc.PriorityClass == ProcessPriorityClass.BelowNormal)
                {
                    // AboveNormal (nunca High) para jamais sufocar o DWM (compositor de tela) ou drivers
                    proc.PriorityClass = ProcessPriorityClass.AboveNormal;
                }
            }
            catch { }
            finally
            {
                proc.Dispose();
            }
        }
    }

    private static (int ExitCode, string Output) RunPowerCfg(string args)
    {
        try
        {
            var psi = new ProcessStartInfo("powercfg.exe", args)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            if (p == null) return (-1, "");
            string output = p.StandardOutput.ReadToEnd();
            p.WaitForExit(3000);
            return (p.ExitCode, output);
        }
        catch
        {
            return (-1, "");
        }
    }
}
