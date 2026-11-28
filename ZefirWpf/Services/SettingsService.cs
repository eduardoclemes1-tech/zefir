using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Zefir.Services;

public class UserSettings
{
    public double Alpha { get; set; } = 0.94;
    public bool TransparentGlass { get; set; } = true;
    public bool Animations { get; set; } = true;
    public bool ShowInTaskbar { get; set; } = false;

    public string OpenHotkey { get; set; } = "Ctrl+Alt+Z";
    public string GameModeHotkey { get; set; } = "";
    public string QuickCleanHotkey { get; set; } = "";

    public bool ProtectRecentTemp24h { get; set; } = true;
    public string AutoCleanMode { get; set; } = "threshold"; // "off", "startup", "daily", "threshold"
    public int AutoCleanThresholdMb { get; set; } = 500;
    public DateTime LastAutoCleanUtc { get; set; } = DateTime.MinValue;
    public long TotalBytesFreed { get; set; } = 0;

    public bool AutoGameModeDetect { get; set; } = true;
    public bool GameModeCloseBloatApps { get; set; } = true;
    public bool GameModeBoostPriority { get; set; } = false;
    public string SavedPreviousPowerPlanGuid { get; set; } = "";

    public HashSet<string> DisabledCategories { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        "gpu_shaders" // Desativado por padrão: só deve ser limpo com todos os jogos fechados
    };

    public HashSet<string> WatchedGameProcesses { get; set; } = CreateDefaultGames();
    public HashSet<string> BackgroundBloatProcesses { get; set; } = CreateDefaultBloat();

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

    public static HashSet<string> CreateDefaultBloat() => new(StringComparer.OrdinalIgnoreCase)
    {
        "OneDrive",
        "Teams",
        "ms-teams",
        "AdobeUpdateService",
        "CCXProcess",
        "Creative Cloud",
        "YourPhone",
        "PhoneExperienceHost",
        "WidgetService",
        "Widgets",
        "GameBarPresenceWriter"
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
                    loaded.DisabledCategories ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    loaded.WatchedGameProcesses ??= UserSettings.CreateDefaultGames();
                    loaded.BackgroundBloatProcesses ??= UserSettings.CreateDefaultBloat();
                    loaded.AutoCleanThresholdMb = Math.Clamp(loaded.AutoCleanThresholdMb, 100, 10240);
                    Settings = loaded;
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
}
