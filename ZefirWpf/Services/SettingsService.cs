using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Zefir.Models;

namespace Zefir.Services;

public class UserSettings
{
    public int SettingsSchemaVersion { get; set; } = 4;

    public double Alpha { get; set; } = 0.94;
    public bool TransparentGlass { get; set; } = true;
    public bool Animations { get; set; } = true;
    public bool ShowInTaskbar { get; set; } = false;
    public bool ShowOsdNotifications { get; set; } = true;

    public string OpenHotkey { get; set; } = "Ctrl+Alt+Z";
    public string GameModeHotkey { get; set; } = "";
    public string QuickCleanHotkey { get; set; } = "";
    public string AudioToggleHotkey { get; set; } = "";
    public string StretchToggleHotkey { get; set; } = "";

    public bool ProtectRecentTemp24h { get; set; } = true;
    public string AutoCleanMode { get; set; } = "threshold"; // "off", "startup", "daily", "threshold"
    public int AutoCleanThresholdMb { get; set; } = 500;
    public DateTime LastAutoCleanUtc { get; set; } = DateTime.MinValue;
    public long TotalBytesFreed { get; set; } = 0;

    public bool AutoGameModeDetect { get; set; } = true;
    public bool DetectFullscreenGamesAutomatically { get; set; } = true;
    public bool GameModeCloseBloatApps { get; set; } = true;
    public bool GameModeEcoQosBloat { get; set; } = false;
    public bool GameModeIsolateECores { get; set; } = false;
    public bool GameModeKeepDisplayAwake { get; set; } = true;
    public bool EnableForensicBlackBox { get; set; } = true;
    public bool GameModeBoostPriority { get; set; } = false;
    public SetupSnapshot? SavedSetupSnapshot { get; set; }
    public bool AdvancedHighPrecisionTimer { get; set; } = false;
    public bool AutoSwitchPowerOnBattery { get; set; } = false;
    public bool AutoStandbyPurgeEnabled { get; set; } = false;
    public int AutoStandbyThresholdMb { get; set; } = 1536;
    public string DefaultAutoStretchResolution { get; set; } = "";

    // Auto-Vibrance (Saturação de Cores por Jogo — NVIDIA NVAPI / AMD ADL)
    public bool AutoVibranceEnabled { get; set; } = false;
    public int AutoVibrancePercent { get; set; } = 75;

    // Troca Automática de Áudio (Headset <-> Caixa de Som + Microfone opcional)
    public bool AutoAudioSwitchEnabled { get; set; } = false;
    public bool AutoAudioSwitchOnDiscordCall { get; set; } = false;
    public bool AutoAudioOnlyRestoreIfSwitched { get; set; } = true;
    public string GameAudioDeviceId { get; set; } = "";
    public string GameAudioDeviceName { get; set; } = "";
    public string DesktopAudioDeviceId { get; set; } = "";
    public string DesktopAudioDeviceName { get; set; } = "";
    public string GameMicDeviceId { get; set; } = "";
    public string GameMicDeviceName { get; set; } = "";
    public string DesktopMicDeviceId { get; set; } = "";
    public string DesktopMicDeviceName { get; set; } = "";

    // Preferências da aba Mira (Laboratório de Sensibilidade)
    public string AimGameId { get; set; } = "valorant";
    public double AimDpi { get; set; } = 800;
    public double AimMeasuredRealDpi { get; set; } = 0;
    public double AimSens { get; set; } = 0.35;
    public double AimFov { get; set; } = 0;
    public double AimMousepadCm { get; set; } = 40;
    public string AimConversionMode { get; set; } = "cm360";
    public int AimStretchIndex { get; set; } = 2;

    // Sincronização opcional com outros softwares (ecossistema)
    public bool SyncWithMixers { get; set; } = false;
    public int MixersDuckPercent { get; set; } = 20;
    public bool SyncWithAfterburner { get; set; } = false;
    public int AfterburnerGameProfile { get; set; } = 2;
    public int AfterburnerIdleProfile { get; set; } = 1;
    public bool SyncWithFanControl { get; set; } = false;
    public string FanControlPath { get; set; } = "";
    public string FanControlGameConfig { get; set; } = "";
    public string FanControlIdleConfig { get; set; } = "";

    public string SavedPreviousPowerPlanGuid { get; set; } = "";
    public string UltimatePerformancePlanGuid { get; set; } = "";

    public HashSet<string> DisabledCategories { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        "win_update_cache" // Desativado por padrão: opcional (requer Admin)
    };

    public HashSet<string> WatchedGameProcesses { get; set; } = CreateDefaultGames();
    public HashSet<string> BackgroundBloatProcesses { get; set; } = CreateDefaultBloat();
    public Dictionary<string, GameProfile> GameProfiles { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public static HashSet<string> CreateDefaultGames() => new(StringComparer.OrdinalIgnoreCase)
    {
        "League of Legends",
        "VALORANT-Win64-Shipping",
        "cs2",
        "GTA5",
        "FortniteClient-Win64-Shipping",
        "javaw",
        "r5apex",
        "RocketLeague",
        "eldenring",
        "Cyberpunk2077",
        "Overwatch",
        "dota2",
        "RainbowSix",
        "TslGame",
        "RobloxPlayerBeta"
    };

    // Apenas apps independentes do usuário — nunca inclui processos do shell/GameBar do Windows
    public static HashSet<string> CreateDefaultBloat() => new(StringComparer.OrdinalIgnoreCase)
    {
        "OneDrive",
        "Teams",
        "ms-teams",
        "AdobeUpdateService",
        "CCXProcess",
        "Creative Cloud"
    };
}

public class SettingsService
{
    private readonly string _baseDir;
    private readonly string _settingsPath;

    public UserSettings Settings { get; private set; } = new();

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public SettingsService()
    {
        _baseDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Zefir");
        _settingsPath = Path.Combine(_baseDir, "settings.json");
        Load();
    }

    public void Load()
    {
        try
        {
            if (File.Exists(_settingsPath))
            {
                string json = File.ReadAllText(_settingsPath);
                var loaded = JsonSerializer.Deserialize<UserSettings>(json, JsonOpts);
                if (loaded != null)
                {
                    NormalizeCollections(loaded);
                    loaded.AutoCleanThresholdMb = Math.Clamp(loaded.AutoCleanThresholdMb, 100, 10240);
                    SanitizeAimSettings(loaded);

                    bool migrated = false;
                    if (loaded.SettingsSchemaVersion < 2)
                    {
                        // Migração automática de segurança para quem atualizou da v1.0.x / v1.1.0:
                        // desativa limpeza automática de shaders/prefetch, desativa boost de prioridade
                        // e remove processos do shell do Windows da lista de encerramento do Modo Game.
                        loaded.DisabledCategories.Add("gpu_shaders");
                        loaded.DisabledCategories.Add("win_update_prefetch");
                        loaded.GameModeBoostPriority = false;

                        string[] unsafeShellTargets =
                        {
                            "GameBarPresenceWriter", "GameBar", "WidgetService", "Widgets",
                            "PhoneExperienceHost", "YourPhone", "SearchApp", "SearchHost"
                        };
                        foreach (string s in unsafeShellTargets)
                        {
                            loaded.BackgroundBloatProcesses.Remove(s);
                        }

                        loaded.SettingsSchemaVersion = 2;
                        migrated = true;
                    }

                    if (loaded.SettingsSchemaVersion < 3)
                    {
                        // Migração v1.2.0: remove categorias antigas (gpu_shaders / prefetch)
                        // e garante win_update_cache desativada por padrão + detecção D3D ativa.
                        loaded.DisabledCategories.Remove("gpu_shaders");
                        loaded.DisabledCategories.Remove("win_update_prefetch");
                        loaded.DisabledCategories.Add("win_update_cache");
                        loaded.DetectFullscreenGamesAutomatically = true;
                        loaded.SettingsSchemaVersion = 3;
                        migrated = true;
                    }

                    if (loaded.SettingsSchemaVersion < 4)
                    {
                        if (loaded.AutoAudioSwitchEnabled)
                            loaded.AutoAudioSwitchOnDiscordCall = true;
                        loaded.SettingsSchemaVersion = 4;
                        migrated = true;
                    }

                    Settings = loaded;
                    if (migrated) SaveSettings();
                }
            }
        }
        catch
        {
            Settings = new UserSettings();
        }
    }

    public void SaveSettings()
    {
        try
        {
            Directory.CreateDirectory(_baseDir);
            File.WriteAllText(_settingsPath, JsonSerializer.Serialize(Settings, JsonOpts));
        }
        catch
        {
        }
    }

    public (bool Ok, string Message) ExportToFile(string destinationPath)
    {
        try
        {
            File.WriteAllText(destinationPath, JsonSerializer.Serialize(Settings, JsonOpts));
            return (true, "Configurações exportadas com sucesso!");
        }
        catch (Exception ex)
        {
            App.LogError("SettingsService.ExportToFile", ex);
            return (false, "Não foi possível exportar as configurações.");
        }
    }

    public (bool Ok, string Message) ImportFromFile(string sourcePath)
    {
        try
        {
            string json = File.ReadAllText(sourcePath);
            var loaded = JsonSerializer.Deserialize<UserSettings>(json, JsonOpts);
            if (loaded == null) return (false, "Arquivo de configuração inválido.");

            NormalizeCollections(loaded);
            loaded.DisabledCategories.Remove("gpu_shaders");
            loaded.DisabledCategories.Remove("win_update_prefetch");
            loaded.AutoCleanThresholdMb = Math.Clamp(loaded.AutoCleanThresholdMb, 100, 10240);
            loaded.SettingsSchemaVersion = 4;
            SanitizeAimSettings(loaded);

            Settings = loaded;
            SaveSettings();
            return (true, "Configurações importadas e aplicadas!");
        }
        catch (Exception ex)
        {
            App.LogError("SettingsService.ImportFromFile", ex);
            return (false, "Arquivo JSON inválido ou corrompido.");
        }
    }

    /// <summary>
    /// Garante que todos os HashSets e Dictionaries desserializados do JSON mantenham comparação case-insensitive.
    /// </summary>
    private static void NormalizeCollections(UserSettings s)
    {
        s.DisabledCategories = s.DisabledCategories != null
            ? new HashSet<string>(s.DisabledCategories, StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        s.WatchedGameProcesses = s.WatchedGameProcesses != null
            ? new HashSet<string>(s.WatchedGameProcesses, StringComparer.OrdinalIgnoreCase)
            : UserSettings.CreateDefaultGames();

        s.BackgroundBloatProcesses = s.BackgroundBloatProcesses != null
            ? new HashSet<string>(s.BackgroundBloatProcesses, StringComparer.OrdinalIgnoreCase)
            : UserSettings.CreateDefaultBloat();

        s.GameProfiles = s.GameProfiles != null
            ? new Dictionary<string, GameProfile>(s.GameProfiles, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, GameProfile>(StringComparer.OrdinalIgnoreCase);
    }

    private static void SanitizeAimSettings(UserSettings s)
    {
        if (string.IsNullOrWhiteSpace(s.AimGameId)) s.AimGameId = "valorant";
        s.AimDpi = double.IsFinite(s.AimDpi) ? Math.Clamp(s.AimDpi, 100, 32000) : 800;
        s.AimMeasuredRealDpi = double.IsFinite(s.AimMeasuredRealDpi) && s.AimMeasuredRealDpi >= 100
            ? Math.Clamp(s.AimMeasuredRealDpi, 100, 32000)
            : 0;
        s.AimSens = double.IsFinite(s.AimSens) ? Math.Clamp(s.AimSens, 0.001, 500) : 0.35;
        s.AimFov = double.IsFinite(s.AimFov) && s.AimFov >= 40
            ? Math.Clamp(s.AimFov, 40, 160)
            : 0;
        s.AimMousepadCm = double.IsFinite(s.AimMousepadCm) ? Math.Clamp(s.AimMousepadCm, 10, 120) : 40;
        if (!string.Equals(s.AimConversionMode, "mdh0", StringComparison.OrdinalIgnoreCase))
            s.AimConversionMode = "cm360";
        else
            s.AimConversionMode = "mdh0";
        s.AutoStandbyThresholdMb = Math.Clamp(s.AutoStandbyThresholdMb, 512, 8192);
        s.AutoVibrancePercent = Math.Clamp(s.AutoVibrancePercent, 50, 100);
        s.AimStretchIndex = Math.Clamp(s.AimStretchIndex, 0, 4);
    }
}
