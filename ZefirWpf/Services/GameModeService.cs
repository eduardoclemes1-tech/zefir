using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Zefir.Models;

namespace Zefir.Services;

/// <summary>
/// Modo Game / Turbo 100% nativo e reversível:
/// alterna plano de energia via powrprof.dll (sem powercfg.exe), desbloqueia Desempenho Máximo se ausente,
/// fecha apps pesados de fundo com segurança e protege integralmente processos de jogos e anti-cheats.
/// </summary>
public sealed class GameModeService
{
    public const string HighPerformanceGuid = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
    public const string UltimatePerformanceGuid = "e9a42b02-d5df-448d-aa00-03f14749eb61";
    public const string BalancedGuid = "381b4222-f694-41f0-9685-ff5bb260df2e";
    public const string PowerSaverGuid = "a1841308-3541-4fab-bc81-f71556f20b4a";

    private static readonly Guid HighPerfGuidStruct = new(HighPerformanceGuid);
    private static readonly Guid UltimatePerfGuidStruct = new(UltimatePerformanceGuid);
    private static readonly Guid BalancedGuidStruct = new(BalancedGuid);
    private static readonly Guid PowerSaverGuidStruct = new(PowerSaverGuid);

    [DllImport("powrprof.dll")]
    private static extern uint PowerGetActiveScheme(IntPtr userRootPowerKey, out IntPtr activePolicyGuid);

    [DllImport("powrprof.dll")]
    private static extern uint PowerSetActiveScheme(IntPtr userRootPowerKey, ref Guid schemeGuid);

    [DllImport("powrprof.dll")]
    private static extern uint PowerReadFriendlyName(
        IntPtr rootPowerKey,
        ref Guid schemeGuid,
        IntPtr subGroupOfPowerSettingsGuid,
        IntPtr powerSettingGuid,
        IntPtr buffer,
        ref uint bufferSize);

    [DllImport("powrprof.dll")]
    private static extern uint PowerDuplicateScheme(
        IntPtr rootPowerKey,
        ref Guid sourceSchemeGuid,
        out IntPtr destinationSchemeGuid);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr hMem);

    private readonly SettingsService _settings;
    private readonly List<int> _boostedProcessIds = new();

    public bool IsActive { get; private set; }
    public bool ActivatedAutomatically { get; private set; }
    public string? ActiveGameProcessName { get; private set; }
    public string ActiveScenario { get; private set; } = "normal";

    public GameModeService(SettingsService settings)
    {
        _settings = settings;
    }

    public string GetActivePowerPlanName()
    {
        if (!TryGetActivePowerPlanGuid(out Guid activeGuid))
            return "Padrão";

        string name = ReadPowerPlanFriendlyName(activeGuid);
        return string.IsNullOrWhiteSpace(name) ? "Equilibrado" : name;
    }

    public string GetActivePowerPlanGuid()
    {
        return TryGetActivePowerPlanGuid(out Guid activeGuid)
            ? activeGuid.ToString("D")
            : "";
    }

    private static bool TryGetActivePowerPlanGuid(out Guid activeGuid)
    {
        activeGuid = Guid.Empty;
        IntPtr ptr = IntPtr.Zero;
        try
        {
            if (PowerGetActiveScheme(IntPtr.Zero, out ptr) == 0 && ptr != IntPtr.Zero)
            {
                activeGuid = Marshal.PtrToStructure<Guid>(ptr);
                return activeGuid != Guid.Empty;
            }
        }
        catch { }
        finally
        {
            if (ptr != IntPtr.Zero) LocalFree(ptr);
        }
        return false;
    }

    private static string ReadPowerPlanFriendlyName(Guid schemeGuid)
    {
        uint size = 0;
        uint res = PowerReadFriendlyName(IntPtr.Zero, ref schemeGuid, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, ref size);
        if (res != 0 && res != 234) // 234 = ERROR_MORE_DATA
            return "";
        if (size == 0 || size > 4096)
            return "";

        IntPtr buf = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PowerReadFriendlyName(IntPtr.Zero, ref schemeGuid, IntPtr.Zero, IntPtr.Zero, buf, ref size) == 0)
            {
                return (Marshal.PtrToStringUni(buf) ?? "").Trim();
            }
        }
        catch { }
        finally
        {
            Marshal.FreeHGlobal(buf);
        }
        return "";
    }

    public bool SetPowerPlan(string guidText)
    {
        if (!Guid.TryParse(guidText, out Guid guid)) return false;
        return SetPowerPlan(guid);
    }

    private static bool SetPowerPlan(Guid guid)
    {
        try
        {
            return PowerSetActiveScheme(IntPtr.Zero, ref guid) == 0;
        }
        catch
        {
            return false;
        }
    }

    private bool TryActivateUltimatePerformance()
    {
        // 1. Tenta o GUID padrão ou um GUID já duplicado anteriormente pelo Zefir
        string savedUltimate = _settings.Settings.UltimatePerformancePlanGuid;
        if (!string.IsNullOrWhiteSpace(savedUltimate) && SetPowerPlan(savedUltimate))
            return true;

        if (SetPowerPlan(UltimatePerfGuidStruct))
            return true;

        // 2. Desbloqueia o plano "Desempenho Máximo" via PowerDuplicateScheme (nativo do Windows)
        IntPtr destPtr = IntPtr.Zero;
        try
        {
            Guid template = UltimatePerfGuidStruct;
            if (PowerDuplicateScheme(IntPtr.Zero, ref template, out destPtr) == 0 && destPtr != IntPtr.Zero)
            {
                Guid created = Marshal.PtrToStructure<Guid>(destPtr);
                if (created != Guid.Empty && SetPowerPlan(created))
                {
                    _settings.Settings.UltimatePerformancePlanGuid = created.ToString("D");
                    _settings.SaveSettings();
                    return true;
                }
            }
        }
        catch { }
        finally
        {
            if (destPtr != IntPtr.Zero) LocalFree(destPtr);
        }

        return false;
    }

    public GameModeResult Activate(bool automatic = false, string? detectedGame = null)
    {
        string currentGuid = GetActivePowerPlanGuid();
        string savedUltimate = _settings.Settings.UltimatePerformancePlanGuid;
        bool alreadyPerformancePlan =
            currentGuid.Equals(HighPerformanceGuid, StringComparison.OrdinalIgnoreCase) ||
            currentGuid.Equals(UltimatePerformanceGuid, StringComparison.OrdinalIgnoreCase) ||
            (!string.IsNullOrEmpty(savedUltimate) && currentGuid.Equals(savedUltimate, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrEmpty(currentGuid) && !alreadyPerformancePlan)
        {
            _settings.Settings.SavedPreviousPowerPlanGuid = currentGuid;
            _settings.SaveSettings();
        }

        string planLabel = "Alto Desempenho";
        if (TryActivateUltimatePerformance())
        {
            planLabel = "Desempenho Máximo";
        }
        else if (!SetPowerPlan(HighPerfGuidStruct))
        {
            planLabel = GetActivePowerPlanName();
        }

        var runningProcs = SystemHealthService.GetRunningProcessNamesFast();
        string? boostedGame = detectedGame ?? FindRunningWatchedGame(runningProcs);

        // Respeita perfil individual por jogo se o usuário configurou um; caso contrário usa as opções globais
        GameProfile? profile = null;
        if (!string.IsNullOrEmpty(boostedGame) &&
            _settings.Settings.GameProfiles.TryGetValue(boostedGame, out var customProfile))
        {
            profile = customProfile;
        }

        bool shouldCloseBloat = profile?.CloseBloatApps ?? _settings.Settings.GameModeCloseBloatApps;
        bool shouldBoostPriority = profile?.BoostPriority ?? _settings.Settings.GameModeBoostPriority;
        bool shouldUseHighResTimer = profile?.UseHighResTimer ?? _settings.Settings.AdvancedHighPrecisionTimer;

        int closedCount = 0;
        int ecoQosCount = 0;
        int isolatedCount = 0;
        if (_settings.Settings.GameModeEcoQosBloat)
        {
            // Modo Eficiência (EcoQoS / E-Cores): limita CPU dos apps de fundo sem fechá-los
            ecoQosCount = EcoQosService.ApplyEcoQosToBackgroundApps(
                _settings.Settings.BackgroundBloatProcesses,
                _settings.Settings.WatchedGameProcesses);
        }
        else if (shouldCloseBloat)
        {
            closedCount = CloseSafeBackgroundBloat();
        }

        if (_settings.Settings.GameModeIsolateECores)
        {
            // Isolamento seguro (Process Lasso Reverso): APENAS lista branca de fundo, NUNCA jogos/anti-cheats
            isolatedCount = CpuTopologyService.IsolateBackgroundApps(
                _settings.Settings.BackgroundBloatProcesses,
                _settings.Settings.WatchedGameProcesses);
        }

        if (_settings.Settings.GameModeKeepDisplayAwake)
        {
            EcoQosService.SetKeepDisplayAwake(true);
        }

        if (shouldBoostPriority && !string.IsNullOrEmpty(boostedGame))
        {
            TryBoostProcessPriority(boostedGame, runningProcs);
        }

        bool highResTimerActive = false;
        if (shouldUseHighResTimer)
        {
            highResTimerActive = AdvancedTweaksService.EnableHighPrecisionTimer();
        }

        // Auto-Stretch Real por Jogo: resolve perfil individual ou resolução padrão global
        string? stretchAppliedLabel = null;
        string? stretchError = null;
        var (_, stretchProfile, stretchKey) = ResolveStretchTarget(runningProcs, boostedGame);
        if (!string.IsNullOrWhiteSpace(stretchKey))
        {
            var (stretchOk, stretchMsg) = DisplayStretchService.ApplyStretchMode(stretchKey);
            if (stretchOk)
            {
                stretchAppliedLabel = DisplayStretchService.ActiveStretchLabel ?? stretchKey;
            }
            else
            {
                stretchError = stretchMsg;
                App.LogError("GameModeService.Activate.Stretch", new InvalidOperationException(stretchMsg));
            }
        }
        else if (stretchProfile != null && !string.IsNullOrWhiteSpace(stretchProfile.StretchResolution))
        {
            var (stretchOk, stretchMsg) = DisplayStretchService.ApplyStretchMode(stretchProfile.StretchResolution);
            if (stretchOk) stretchAppliedLabel = DisplayStretchService.ActiveStretchLabel;
            else stretchError = stretchMsg;
        }

        // Sincronizações opcionais com outros softwares (somente se o usuário ativou)
        if (_settings.Settings.SyncWithMixers)
        {
            EcosystemSyncService.NotifyMixersGameMode(true, boostedGame, _settings.Settings.MixersDuckPercent);
        }
        if (_settings.Settings.SyncWithAfterburner)
        {
            EcosystemSyncService.ApplyAfterburnerProfile(_settings.Settings.AfterburnerGameProfile);
        }
        if (_settings.Settings.SyncWithFanControl && !string.IsNullOrWhiteSpace(_settings.Settings.FanControlGameConfig))
        {
            EcosystemSyncService.ApplyFanControlConfig(_settings.Settings.FanControlPath, _settings.Settings.FanControlGameConfig);
        }

        // Nunca executa EmptyWorkingSet quando o Modo Game é ativado automaticamente ao abrir um jogo
        // (evita page-fault stutter no carregamento). No modo manual, só atua se a RAM >= 75% e sem jogo em tela cheia.
        long freedRam = 0;
        if (!automatic)
        {
            freedRam = SystemHealthService.OptimizeRam(
                _settings.Settings.WatchedGameProcesses,
                onlyIfHighMemory: true);
        }

        IsActive = true;
        ActivatedAutomatically = automatic;
        ActiveGameProcessName = boostedGame;
        ActiveScenario = "competitive";

        return new GameModeResult
        {
            Activated = true,
            PowerPlanLabel = planLabel,
            ClosedBackgroundApps = closedCount,
            EcoQosAppsCount = ecoQosCount,
            IsolatedCoreAppsCount = isolatedCount,
            HighResTimerEnabled = highResTimerActive,
            RamFreedBytes = freedRam,
            BoostedGameName = boostedGame,
            StretchAppliedLabel = stretchAppliedLabel,
            StretchErrorMessage = stretchError
        };
    }

    public GameModeResult Deactivate()
    {
        if (DisplayStretchService.IsStretched)
        {
            DisplayStretchService.RestoreNativeResolution();
        }
        AdvancedTweaksService.DisableHighPrecisionTimer();
        CpuTopologyService.RestoreAllAffinities();
        EcoQosService.RestoreAllEcoQos();
        EcoQosService.SetKeepDisplayAwake(false);
        RestoreBoostedPriorities();

        if (_settings.Settings.SyncWithMixers)
        {
            EcosystemSyncService.NotifyMixersGameMode(false, null, _settings.Settings.MixersDuckPercent);
        }
        if (_settings.Settings.SyncWithAfterburner)
        {
            EcosystemSyncService.ApplyAfterburnerProfile(_settings.Settings.AfterburnerIdleProfile);
        }
        if (_settings.Settings.SyncWithFanControl && !string.IsNullOrWhiteSpace(_settings.Settings.FanControlIdleConfig))
        {
            EcosystemSyncService.ApplyFanControlConfig(_settings.Settings.FanControlPath, _settings.Settings.FanControlIdleConfig);
        }

        string restoreGuid = _settings.Settings.SavedPreviousPowerPlanGuid;
        if (string.IsNullOrWhiteSpace(restoreGuid) || !SetPowerPlan(restoreGuid))
        {
            SetPowerPlan(BalancedGuidStruct);
        }

        string restoredName = GetActivePowerPlanName();

        IsActive = false;
        ActivatedAutomatically = false;
        ActiveGameProcessName = null;
        ActiveScenario = "normal";

        return new GameModeResult
        {
            Activated = false,
            PowerPlanLabel = restoredName
        };
    }

    private static readonly HashSet<string> FocusLauncherTargets = new(StringComparer.OrdinalIgnoreCase)
    {
        "steam", "steamwebhelper", "EpicGamesLauncher", "RiotClientServices", "Battle.net", "UbisoftConnect"
    };

    /// <summary>
    /// Orquestrador de 4 Cenários (Competitivo, Streamer, Foco, Silencioso) — 100% reversível.
    /// </summary>
    public (string Scenario, string Label, string Summary) ApplyScenario(string scenario)
    {
        if (string.Equals(ActiveScenario, scenario, StringComparison.OrdinalIgnoreCase) ||
            scenario.Equals("normal", StringComparison.OrdinalIgnoreCase))
        {
            var off = Deactivate();
            return ("normal", "Normal", $"Cenário Normal restaurado ({off.PowerPlanLabel}).");
        }

        // Limpa estado anterior antes de entrar no novo cenário
        if (IsActive || ActiveScenario != "normal")
        {
            Deactivate();
        }

        switch (scenario.ToLowerInvariant())
        {
            case "competitive":
                var res = Activate(automatic: false);
                ActiveScenario = "competitive";
                return ("competitive", "Competitivo", $"Modo Competitivo ativo ({res.PowerPlanLabel}).");

            case "streamer":
                SaveCurrentPlanIfNotPerformance();
                string streamPlan = TryActivateUltimatePerformance()
                    ? "Desempenho Máximo"
                    : (SetPowerPlan(HighPerfGuidStruct) ? "Alto Desempenho" : GetActivePowerPlanName());
                if (_settings.Settings.GameModeKeepDisplayAwake) EcoQosService.SetKeepDisplayAwake(true);
                if (_settings.Settings.SyncWithAfterburner)
                    EcosystemSyncService.ApplyAfterburnerProfile(_settings.Settings.AfterburnerGameProfile);
                IsActive = true;
                ActivatedAutomatically = false;
                ActiveScenario = "streamer";
                return ("streamer", "Streamer", $"Modo Streamer ativo ({streamPlan} • OBS/Discord blindados).");

            case "focus":
                SaveCurrentPlanIfNotPerformance();
                SetPowerPlan(BalancedGuidStruct);
                EcoQosService.ApplyEcoQosToBackgroundApps(FocusLauncherTargets, _settings.Settings.WatchedGameProcesses);
                if (_settings.Settings.SyncWithMixers)
                    EcosystemSyncService.NotifyMixersGameMode(true, "", 30);
                IsActive = false;
                ActiveScenario = "focus";
                return ("focus", "Foco / Trabalho", "Modo Foco ativo (Equilibrado + launchers em EcoQoS).");

            case "silent":
                SaveCurrentPlanIfNotPerformance();
                if (!SetPowerPlan(PowerSaverGuidStruct)) SetPowerPlan(BalancedGuidStruct);
                EcoQosService.ApplyEcoQosToBackgroundApps(_settings.Settings.BackgroundBloatProcesses, _settings.Settings.WatchedGameProcesses);
                if (_settings.Settings.SyncWithAfterburner)
                    EcosystemSyncService.ApplyAfterburnerProfile(_settings.Settings.AfterburnerIdleProfile);
                IsActive = false;
                ActiveScenario = "silent";
                return ("silent", "Silencioso", $"Modo Silencioso ativo ({GetActivePowerPlanName()} + EcoQoS).");

            default:
                return ("normal", "Normal", "Cenário padrão.");
        }
    }

    private void SaveCurrentPlanIfNotPerformance()
    {
        string currentGuid = GetActivePowerPlanGuid();
        string savedUltimate = _settings.Settings.UltimatePerformancePlanGuid;
        bool alreadyPerf =
            currentGuid.Equals(HighPerformanceGuid, StringComparison.OrdinalIgnoreCase) ||
            currentGuid.Equals(UltimatePerformanceGuid, StringComparison.OrdinalIgnoreCase) ||
            currentGuid.Equals(PowerSaverGuid, StringComparison.OrdinalIgnoreCase) ||
            (!string.IsNullOrEmpty(savedUltimate) && currentGuid.Equals(savedUltimate, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrEmpty(currentGuid) && !alreadyPerf)
        {
            _settings.Settings.SavedPreviousPowerPlanGuid = currentGuid;
            _settings.SaveSettings();
        }
    }

    /// <summary>
    /// Alterna automaticamente o plano de energia em notebooks (Tomada -> Alto Desempenho; Bateria -> Economia/Equilibrado)
    /// somente se o usuário ativou esta opção avançada e o Modo Game não estiver ativo.
    /// </summary>
    public string? ApplyAutoBatteryPowerPlan()
    {
        if (!_settings.Settings.AutoSwitchPowerOnBattery || IsActive || !SystemDiagnosticsService.HasBattery())
            return null;

        bool onBattery = SystemDiagnosticsService.IsRunningOnBattery();
        if (onBattery)
        {
            if (!SetPowerPlan(PowerSaverGuidStruct))
                SetPowerPlan(BalancedGuidStruct);
            return $"Bateria: {GetActivePowerPlanName()}";
        }
        else
        {
            if (!TryActivateUltimatePerformance())
                SetPowerPlan(HighPerfGuidStruct);
            return $"Tomada: {GetActivePowerPlanName()}";
        }
    }

    /// <summary>
    /// Detecção ultraleve de jogos: primeiro checa a lista monitorada via CreateToolhelp32Snapshot;
    /// se ativado, também detecta qualquer jogo Direct3D em tela cheia automaticamente.
    /// </summary>
    public string? FindRunningWatchedGame(HashSet<string>? preloadedRunning = null)
    {
        var watched = _settings.Settings.WatchedGameProcesses;
        if (watched != null && watched.Count > 0)
        {
            var running = preloadedRunning ?? SystemHealthService.GetRunningProcessNamesFast();
            foreach (string game in watched)
            {
                if (IsProcessOrAliasRunning(game, running))
                    return game;
            }
        }

        if (_settings.Settings.DetectFullscreenGamesAutomatically &&
            SystemHealthService.IsD3DFullscreenGameActive(out string? fgGame) &&
            !string.IsNullOrWhiteSpace(fgGame))
        {
            return fgGame;
        }

        return null;
    }

    private static readonly Dictionary<string, string[]> ProcessAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["VALORANT-Win64-Shipping"] = new[] { "VALORANT-Win64-Shipping", "VALORANT" },
        ["VALORANT"] = new[] { "VALORANT", "VALORANT-Win64-Shipping" },
        ["FortniteClient-Win64-Shipping"] = new[] { "FortniteClient-Win64-Shipping", "FortniteClient-Win64-Shipping_EAC_EOS", "FortniteClient-Win64-Shipping_BE" },
        ["Overwatch"] = new[] { "Overwatch", "Overwatch_loader" },
        ["RainbowSix"] = new[] { "RainbowSix", "RainbowSix_Vulkan", "RainbowSix_DX11", "RainbowSix_BE" },
        ["cod"] = new[] { "cod", "ModernWarfare", "BlackOps6" }
    };

    public static bool IsProcessOrAliasRunning(string configuredName, HashSet<string> runningProcesses)
    {
        if (string.IsNullOrWhiteSpace(configuredName) || runningProcesses.Count == 0) return false;
        if (runningProcesses.Contains(configuredName)) return true;
        if (ProcessAliases.TryGetValue(configuredName, out string[]? aliases))
        {
            foreach (string alias in aliases)
            {
                if (runningProcesses.Contains(alias)) return true;
            }
        }
        return false;
    }

    public (string? MatchedGame, GameProfile? Profile, string StretchKey) ResolveStretchTarget(
        HashSet<string> runningProcesses,
        string? preferredGame = null)
    {
        if (runningProcesses.Count == 0)
            return (null, null, "");

        // 1. Prioriza estritamente o jogo explicitamente detectado (ou alias correspondente), caso tenha perfil com Auto-Stretch
        if (!string.IsNullOrWhiteSpace(preferredGame))
        {
            foreach (var kv in _settings.Settings.GameProfiles)
            {
                if (!string.IsNullOrWhiteSpace(kv.Value.StretchResolution) &&
                    IsSameGameOrAlias(kv.Key, preferredGame))
                {
                    return (kv.Key, kv.Value, kv.Value.StretchResolution);
                }
            }
        }

        // 2. Procura qualquer perfil configurado com resolução esticada que esteja rodando agora
        foreach (var kv in _settings.Settings.GameProfiles)
        {
            if (!string.IsNullOrWhiteSpace(kv.Value.StretchResolution) &&
                IsProcessOrAliasRunning(kv.Key, runningProcesses))
            {
                return (kv.Key, kv.Value, kv.Value.StretchResolution);
            }
        }

        // 3. Fallback: resolução esticada global ("Todos os jogos FPS")
        string globalStretch = _settings.Settings.DefaultAutoStretchResolution;
        if (!string.IsNullOrWhiteSpace(globalStretch))
        {
            if (!string.IsNullOrWhiteSpace(preferredGame))
            {
                _settings.Settings.GameProfiles.TryGetValue(preferredGame, out var prefProf);
                return (preferredGame, prefProf, globalStretch);
            }

            foreach (string watched in _settings.Settings.WatchedGameProcesses)
            {
                if (IsProcessOrAliasRunning(watched, runningProcesses))
                {
                    _settings.Settings.GameProfiles.TryGetValue(watched, out var wProf);
                    return (watched, wProf, globalStretch);
                }
            }
        }

        return (null, null, "");
    }

    private static bool IsSameGameOrAlias(string configuredName, string candidateName)
    {
        if (configuredName.Equals(candidateName, StringComparison.OrdinalIgnoreCase))
            return true;

        if (ProcessAliases.TryGetValue(configuredName, out string[]? aliases))
        {
            foreach (string alias in aliases)
            {
                if (alias.Equals(candidateName, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }

        if (ProcessAliases.TryGetValue(candidateName, out string[]? revAliases))
        {
            foreach (string alias in revAliases)
            {
                if (alias.Equals(configuredName, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }

        return false;
    }

    private static readonly HashSet<string> NeverKillShellProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "GameBarPresenceWriter", "GameBar", "WidgetService", "Widgets",
        "PhoneExperienceHost", "YourPhone", "SearchHost", "SearchApp",
        "explorer", "dwm", "ShellExperienceHost", "StartMenuExperienceHost"
    };

    // Apps de sincronização em nuvem: tenta fechar educadamente, mas nunca força Kill() para não corromper sync
    private static readonly HashSet<string> GentleCloseOnlyProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "OneDrive", "Dropbox", "GoogleDriveFS"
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

                // Tenta fechamento educado com tempo confortável (3s) antes de encerrar
                try
                {
                    if (proc.CloseMainWindow() && proc.WaitForExit(3000))
                    {
                        closed++;
                        continue;
                    }
                }
                catch { }

                if (GentleCloseOnlyProcesses.Contains(name))
                    continue;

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

    // Anti-cheats de kernel (Vanguard, EAC, BattlEye, EA AntiCheat, FACEIT, Ricochet, mhyprot):
    // nunca alterar prioridade de jogos protegidos por anti-cheat de kernel.
    private static readonly HashSet<string> AntiCheatProtectedGames = new(StringComparer.OrdinalIgnoreCase)
    {
        "VALORANT",
        "VALORANT-Win64-Shipping",
        "FortniteClient-Win64-Shipping",
        "FortniteClient-Win64-Shipping_EAC_EOS",
        "League of Legends",
        "r5apex",
        "RainbowSix",
        "TslGame",
        "cod",
        "ModernWarfare",
        "FC24",
        "FC25",
        "BF2042",
        "EscapeFromTarkov",
        "RustClient",
        "helldivers2",
        "GenshinImpact",
        "StarRail",
        "eldenring"
    };

    private static readonly string[] KernelAntiCheatProcesses =
    {
        "vgc", "EasyAntiCheat", "EasyAntiCheat_EOS", "BEService", "BEDaisy",
        "EAAntiCheat.GameService", "FACEITService", "mhyprot2", "HoYoKProtect"
    };

    private static bool IsAnyKernelAntiCheatRunning(HashSet<string>? preloadedRunning = null)
    {
        var running = preloadedRunning ?? SystemHealthService.GetRunningProcessNamesFast();
        foreach (string ac in KernelAntiCheatProcesses)
        {
            if (running.Contains(ac)) return true;
        }
        return false;
    }

    private void TryBoostProcessPriority(string processName, HashSet<string>? preloadedRunning = null)
    {
        if (AntiCheatProtectedGames.Contains(processName) ||
            processName.StartsWith("VALORANT", StringComparison.OrdinalIgnoreCase) ||
            processName.StartsWith("Fortnite", StringComparison.OrdinalIgnoreCase) ||
            processName.StartsWith("Riot", StringComparison.OrdinalIgnoreCase) ||
            IsAnyKernelAntiCheatRunning(preloadedRunning))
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
                    _boostedProcessIds.Add(proc.Id);
                }
            }
            catch { }
            finally
            {
                proc.Dispose();
            }
        }
    }

    private void RestoreBoostedPriorities()
    {
        foreach (int pid in _boostedProcessIds)
        {
            try
            {
                using var proc = Process.GetProcessById(pid);
                if (!proc.HasExited && proc.PriorityClass == ProcessPriorityClass.AboveNormal)
                {
                    proc.PriorityClass = ProcessPriorityClass.Normal;
                }
            }
            catch { }
        }
        _boostedProcessIds.Clear();
    }
}
