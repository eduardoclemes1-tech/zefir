using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;
using Zefir.Models;
using Zefir.Services;

namespace Zefir.Tests;

public class SensitivityLabServiceTests
{
    [Fact]
    public void Analyze_ValorantStandardSetup_ComputesAccurateCm360AndConversions()
    {
        var result = SensitivityLabService.Analyze(
            gameId: "valorant",
            dpi: 800,
            sens: 0.35,
            screenWidthPx: 1920,
            stretchedAspectRatio: 16.0 / 9.0,
            customFov: 0,
            monitorAspectRatio: 16.0 / 9.0,
            conversionMode: "cm360");

        // 360 * 2.54 / (800 * 0.35 * 0.07) = 46.653 cm/360°
        Assert.InRange(result.CmPer360, 46.6, 46.7);
        Assert.Equal(280.0, result.Edpi, precision: 3);
        Assert.True(result.IsIdealBiomechanicalZone);
        Assert.False(result.HasPixelSkipping);

        var cs2 = result.Conversions.Single(c => c.GameId == "cs2");
        double expectedCs2 = 0.35 * (0.07 / 0.022);
        Assert.InRange(cs2.Sens, expectedCs2 - 0.001, expectedCs2 + 0.001);
        Assert.StartsWith("sensitivity ", cs2.CopyCommand);
    }

    [Fact]
    public void Analyze_Mdh0DiffersFromCm360WhenFovDiffers()
    {
        var cm360Res = SensitivityLabService.Analyze("valorant", 800, 0.35, 1920, 16.0 / 9.0, conversionMode: "cm360");
        var mdh0Res = SensitivityLabService.Analyze("valorant", 800, 0.35, 1920, 16.0 / 9.0, conversionMode: "mdh0");

        double fortCm = cm360Res.Conversions.Single(c => c.GameId == "fortnite").Sens;
        double fortMdh = mdh0Res.Conversions.Single(c => c.GameId == "fortnite").Sens;
        Assert.NotEqual(Math.Round(fortCm, 3), Math.Round(fortMdh, 3));
    }

    [Fact]
    public void Analyze_LowDpiHighSens_DetectsPixelSkippingAndKeeps1600DpiEquivalent()
    {
        var res = SensitivityLabService.Analyze("valorant", 200, 2.5, 1920, 16.0 / 9.0);
        Assert.True(res.HasPixelSkipping);
        Assert.Equal(2.5 * (200.0 / 1600.0), res.Suggested1600DpiSens, precision: 4);
    }

    [Fact]
    public void Analyze_Stretched4By3On16By9_ComputesExactStretchFactorAndMYaw()
    {
        var res = SensitivityLabService.Analyze("cs2", 800, 1.0, 1920, 4.0 / 3.0, monitorAspectRatio: 16.0 / 9.0);
        Assert.InRange(res.StretchFactorX, 1.33, 1.34);
        Assert.InRange(res.CompensatedCs2MYaw, 0.0164, 0.0166);
        Assert.InRange(res.Cs2FocalLengthZoom, 0.818, 0.820);
    }

    [Fact]
    public void PsaSession_SupportsTieUndoAndCompletesIn7Rounds()
    {
        var session = new SensitivityLabService.PsaSession("valorant", 800, 0.40);
        Assert.Equal(1, session.CurrentRound);

        session.Choose(choseHigh: true);
        Assert.Equal(2, session.CurrentRound);
        Assert.True(session.CanUndo);

        Assert.True(session.Undo());
        Assert.Equal(1, session.CurrentRound);

        for (int i = 0; i < 7; i++)
        {
            if (i % 2 == 0) session.ChooseTie();
            else session.Choose(choseHigh: false);
        }

        Assert.True(session.IsFinished);
        Assert.InRange(session.BaseSens, 0.10, 1.00);
    }
}

public class HotkeyServiceTests
{
    [Theory]
    [InlineData("Ctrl+Alt+Z", "Ctrl+Alt+Z")]
    [InlineData("shift+f1", "Shift+F1")]
    [InlineData("Win+A", "Win+A")]
    [InlineData("ctrl+shift+1", "Ctrl+Shift+1")]
    public void TryParseHotkey_ValidCombos_ParseAndNormalize(string input, string expectedLabel)
    {
        bool ok = HotkeyService.TryParseHotkey(input, out uint mods, out uint vk, out string normalized);
        Assert.True(ok);
        Assert.True(mods > 0);
        Assert.True(vk > 0);
        Assert.Equal(expectedLabel, normalized);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Ctrl+Alt")]
    [InlineData("InvalidKeyNameXYZ")]
    public void TryParseHotkey_InvalidCombos_ReturnFalse(string input)
    {
        bool ok = HotkeyService.TryParseHotkey(input, out _, out _, out _);
        Assert.False(ok);
    }
}

public class DisplayStretchAndVibranceTests
{
    [Theory]
    [InlineData("1440x1080@144", 1.3333)]
    [InlineData("1280x960", 1.3333)]
    [InlineData("1080x1080@240", 1.0)]
    [InlineData("1280x1024@144", 1.25)]
    public void TryGetModeAspectRatio_ValidKeys_ReturnExpectedRatio(string key, double expected)
    {
        double? ratio = DisplayStretchService.TryGetModeAspectRatio(key);
        Assert.NotNull(ratio);
        Assert.InRange(ratio!.Value, expected - 0.01, expected + 0.01);
    }

    [Fact]
    public void TryGetModeAspectRatio_InvalidKey_ReturnsNull()
    {
        Assert.Null(DisplayStretchService.TryGetModeAspectRatio("invalid"));
        Assert.Null(DisplayStretchService.TryGetModeAspectRatio(""));
    }

    [Fact]
    public void GetRecommendedPresets_AlwaysIncludesNativeFirstWithoutDuplicates()
    {
        var modes = new List<DisplayModeOption>
        {
            new() { Width = 1440, Height = 1080, RefreshHz = 144, AspectLabel = "4:3", IsPopularStretched = true },
            new() { Width = 1280, Height = 960, RefreshHz = 144, AspectLabel = "4:3", IsPopularStretched = true },
            new() { Width = 1280, Height = 1024, RefreshHz = 144, AspectLabel = "5:4", IsPopularStretched = true }
        };

        var presets = DisplayStretchService.GetRecommendedPresets(modes);
        Assert.NotEmpty(presets);
        Assert.True(presets[0].IsNative);
        Assert.Equal(presets.Count, presets.Select(p => p.Id).Distinct().Count());
    }

    [Fact]
    public void DisplayVibrance_ProCatalog_IsValidAndComplete()
    {
        var catalog = DisplayVibranceService.ProCatalog;
        Assert.True(catalog.Count >= 6);
        Assert.Equal(catalog.Count, catalog.Select(p => p.Id).Distinct().Count());
        Assert.All(catalog, p => Assert.InRange(p.Percent, 50, 100));
        Assert.NotNull(DisplayVibranceService.FindPresetByPercent(50));
        Assert.NotNull(DisplayVibranceService.FindPresetByPercent(75));
        Assert.NotNull(DisplayVibranceService.FindPresetByPercent(100));
    }

    [Theory]
    [InlineData(50, -63, 0, 63, 0)]
    [InlineData(100, -63, 0, 63, 63)]
    [InlineData(75, -63, 0, 63, 32)]
    [InlineData(50, 0, 100, 200, 100)]
    [InlineData(75, 0, 100, 200, 150)]
    [InlineData(100, 0, 100, 200, 200)]
    public void DisplayVibrance_PercentToRawAndBack_IsAccurate(int pct, int min, int defVal, int max, int expectedRaw)
    {
        int raw = DisplayVibranceService.PercentToRaw(pct, min, defVal, max);
        Assert.Equal(expectedRaw, raw);

        int back = DisplayVibranceService.RawToPercent(raw, min, defVal, max);
        Assert.InRange(back, pct - 1, pct + 1);
    }
}

public class SettingsAndGameModeTests
{
    [Fact]
    public void SettingsService_ImportFromFile_PreservesOrdinalIgnoreCaseAndSchemaVersion4()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"zefir_test_{Guid.NewGuid():N}.json");
        try
        {
            string sampleJson = """
            {
              "SettingsSchemaVersion": 4,
              "AutoVibrancePercent": 999,
              "AutoStandbyThresholdMb": 50,
              "AimDpi": 999999,
              "WatchedGameProcesses": ["VALORANT-Win64-Shipping", "cs2"],
              "BackgroundBloatProcesses": ["OneDrive"],
              "DisabledCategories": ["win_update_cache"],
              "GameProfiles": {
                "cs2": { "StretchResolution": "1280x960@144" }
              }
            }
            """;
            File.WriteAllText(tempFile, sampleJson);

            var svc = new SettingsService();
            var (ok, _) = svc.ImportFromFile(tempFile);
            Assert.True(ok);
            Assert.Equal(4, svc.Settings.SettingsSchemaVersion);
            Assert.Equal(100, svc.Settings.AutoVibrancePercent);
            Assert.Equal(512, svc.Settings.AutoStandbyThresholdMb);
            Assert.Equal(32000, svc.Settings.AimDpi);

            // Case-insensitive lookup preserved after JSON deserialization
            Assert.Contains("valorant-win64-shipping", svc.Settings.WatchedGameProcesses);
            Assert.Contains("CS2", svc.Settings.WatchedGameProcesses);
            Assert.Contains("onedrive", svc.Settings.BackgroundBloatProcesses);
            Assert.Contains("WIN_UPDATE_CACHE", svc.Settings.DisabledCategories);
            Assert.True(svc.Settings.GameProfiles.ContainsKey("CS2"));
        }
        finally
        {
            try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
        }
    }

    [Fact]
    public void GameModeService_ResolveStretchTarget_PrioritizesPreferredGameOverOtherProfiles()
    {
        var settings = new SettingsService();
        settings.Settings.GameProfiles["cs2"] = new GameProfile { StretchResolution = "1280x960@144" };
        settings.Settings.GameProfiles["VALORANT-Win64-Shipping"] = new GameProfile { StretchResolution = "1440x1080@144" };

        var gm = new GameModeService(settings);
        var running = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "cs2", "VALORANT" };

        Assert.True(GameModeService.IsProcessOrAliasRunning("VALORANT-Win64-Shipping", running));

        var (matched, _, key) = gm.ResolveStretchTarget(running, preferredGame: "VALORANT");
        Assert.Equal("VALORANT-Win64-Shipping", matched, ignoreCase: true);
        Assert.Equal("1440x1080@144", key);
    }

    [Theory]
    [InlineData("vgc", true)]
    [InlineData("EasyAntiCheat", true)]
    [InlineData("dwm", true)]
    [InlineData("NVDisplay.Container", true)]
    [InlineData("Discord", true)]
    [InlineData("Vesktop", true)]
    [InlineData("ts5client_win64", true)]
    [InlineData("notepad", false)]
    public void SystemHealthService_IsProtectedProcess_ProtectsCriticalAndVoiceApps(string procName, bool expected)
    {
        Assert.Equal(expected, SystemHealthService.IsProtectedProcess(procName));
    }

    [Theory]
    [InlineData("Headset (WH-1000XM4 Hands-Free AG Audio)", true)]
    [InlineData("JBL Tune Bluetooth Hands-Free", true)]
    [InlineData("HyperX Cloud II Wireless", false)]
    [InlineData("Realtek High Definition Audio", false)]
    public void AudioSwitchService_IsLikelyBluetoothHandsFree_DetectsCorrectly(string deviceName, bool expected)
    {
        Assert.Equal(expected, AudioSwitchService.IsLikelyBluetoothHandsFree(deviceName));
    }

    [Fact]
    public void SystemHealthService_FormatHelpers_ReturnReadableStrings()
    {
        Assert.Equal("512 B", SystemHealthService.FormatBytes(512));
        Assert.Contains("GB", SystemHealthService.FormatBytes(2L * 1024 * 1024 * 1024));
        Assert.Equal("2d 3h", SystemHealthService.FormatUptime(new TimeSpan(2, 3, 15, 0)));
        Assert.Equal("45m", SystemHealthService.FormatUptime(TimeSpan.FromMinutes(45)));
    }

    [Fact]
    public void WindowsThemeService_BuildPalette_AdaptsContrastAndGlassAlphaToSystemAccent()
    {
        // Cor escura (Windows 11 Blue) -> texto branco sobre accent
        var darkAccent = System.Windows.Media.Color.FromRgb(0, 120, 212);
        var glassPalette = WindowsThemeService.BuildPalette(darkAccent, transparentGlass: true);
        var opaquePalette = WindowsThemeService.BuildPalette(darkAccent, transparentGlass: false);

        Assert.Equal(System.Windows.Media.Colors.White, glassPalette.AccentOnFill);
        Assert.True(opaquePalette.HeaderBand.A > glassPalette.HeaderBand.A);
        Assert.True(opaquePalette.CardBg.A > glassPalette.CardBg.A);

        // Cor clara (Amarelo / Ciano claro no Windows) -> texto escuro legível sobre accent
        var brightAccent = System.Windows.Media.Color.FromRgb(250, 220, 60);
        var brightPalette = WindowsThemeService.BuildPalette(brightAccent, transparentGlass: true);
        Assert.True(brightPalette.AccentOnFill.R < 40 && brightPalette.AccentOnFill.G < 40);
    }

    [Fact]
    public void InstallationService_BuildUninstallEntryValues_ProducesValidControlPanelMetadata()
    {
        string fakeExe = @"C:\Users\Player\AppData\Local\Programs\Zefir\Zefir.exe";
        var vals = InstallationService.BuildUninstallEntryValues(
            fakeExe,
            version: "3.3.0",
            exeSizeBytes: 64L * 1024 * 1024,
            installDateLocal: new DateTime(2026, 12, 16));

        Assert.Equal("Zefir", vals["DisplayName"]);
        Assert.Equal("3.3.0", vals["DisplayVersion"]);
        Assert.Equal($"{fakeExe},0", vals["DisplayIcon"]);
        Assert.Equal($"\"{fakeExe}\" --uninstall", vals["UninstallString"]);
        Assert.Equal($"\"{fakeExe}\" --uninstall --quiet", vals["QuietUninstallString"]);
        Assert.Equal("20261216", vals["InstallDate"]);
        Assert.Equal(65536, vals["EstimatedSize"]);
        Assert.Equal(1, vals["NoModify"]);
        Assert.Equal(1, vals["NoRepair"]);

        Assert.True(InstallationService.IsPathInsideDir(fakeExe, @"C:\Users\Player\AppData\Local\Programs\Zefir"));
        Assert.False(InstallationService.IsPathInsideDir(@"C:\Users\Player\Downloads\Zefir.exe", @"C:\Users\Player\AppData\Local\Programs\Zefir"));
    }

    [Theory]
    [InlineData("""{"AutoAudioSwitchOnGame":true,"AutoAudioSwitchOnVoiceCall":false}""", true)]
    [InlineData("""{"autoaudioswitchonvoicecall":true}""", true)]
    [InlineData("""{"AutoAudioSwitchOnGame":false,"AutoAudioSwitchOnVoiceCall":false}""", false)]
    [InlineData("""{"Alpha":0.94,"ShowOsdNotifications":true}""", false)]
    [InlineData("{json_invalido", false)]
    [InlineData("", false)]
    public void EcosystemSyncService_ParseMixersAutoAudioEnabled_DetectsActiveAndHandlesInvalidJson(string json, bool expected)
    {
        Assert.Equal(expected, EcosystemSyncService.ParseMixersAutoAudioEnabled(json));
    }
}
