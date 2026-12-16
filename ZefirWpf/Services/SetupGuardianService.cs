using System;
using System.Collections.Generic;
using Microsoft.Win32;
using Zefir.Models;

namespace Zefir.Services;

/// <summary>
/// Guardião de Setup (Anti-Reset do Windows Update):
/// salva um snapshot das configurações ideais do usuário e detecta se alguma atualização
/// do Windows resetou monitor (Hz), Game DVR, Modo de Jogo, Fast Startup, GPOs ou aceleração do mouse.
/// 100% somente-leitura na checagem e só restaura quando o usuário clica explicitamente.
/// </summary>
public static class SetupGuardianService
{
    public static SetupSnapshot CaptureCurrentSnapshot()
    {
        return new SetupSnapshot
        {
            SavedAtUtc = DateTime.UtcNow,
            MonitorHz = SystemDiagnosticsService.GetCurrentMonitorHz(),
            GameDvrDisabled = GetDword(Registry.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", 1) == 0,
            WindowsGameModeOn = GetDword(Registry.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1) == 1,
            MouseAccelDisabled = GetString(Registry.CurrentUser, @"Control Panel\Mouse", "MouseSpeed", "1") == "0",
            FastStartupDisabled = GetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", 1) == 0,
            GpoExcludeDrivers = GetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate", 0) == 1,
            GpoDisableWidgets = HasDwordEqual(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", 0),
            TrimEnabled = GetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\FileSystem", "NtfsDisableDeleteNotify", 0) == 0,
            MousePointer1To1 = RawMouseLabService.AuditWindowsMouseSettings().PointerSpeed1To20 == 10
        };
    }

    public static List<SetupDriftItem> CheckForDrift(SetupSnapshot saved)
    {
        var drifts = new List<SetupDriftItem>();
        var current = CaptureCurrentSnapshot();

        if (saved.MonitorHz >= 90 && current.MonitorHz > 0 && current.MonitorHz < saved.MonitorHz - 5)
        {
            drifts.Add(new SetupDriftItem
            {
                Id = "monitor_hz",
                Title = "Taxa do Monitor (Hz) caiu!",
                Detail = $"Estava em {saved.MonitorHz} Hz e caiu para {current.MonitorHz} Hz. Restaure em Configurações > Tela > Exibição avançada.",
                CanAutoFix = false
            });
        }

        if (saved.GameDvrDisabled && !current.GameDvrDisabled)
        {
            drifts.Add(new SetupDriftItem
            {
                Id = "disable_gamedvr",
                Title = "Xbox Game DVR foi reativado",
                Detail = "O Windows reativou a gravação oculta em segundo plano.",
                CanAutoFix = true
            });
        }

        if (saved.WindowsGameModeOn && !current.WindowsGameModeOn)
        {
            drifts.Add(new SetupDriftItem
            {
                Id = "enable_gamemode",
                Title = "Modo de Jogo do Windows foi desligado",
                Detail = "O Modo de Jogo nativo foi desativado no sistema.",
                CanAutoFix = true
            });
        }

        if (saved.MouseAccelDisabled && !current.MouseAccelDisabled)
        {
            drifts.Add(new SetupDriftItem
            {
                Id = "disable_mouse_accel",
                Title = "Aceleração do Mouse foi reativada",
                Detail = "O Windows reativou o aprimoramento de precisão do ponteiro.",
                CanAutoFix = true
            });
        }

        if (saved.FastStartupDisabled && !current.FastStartupDisabled)
        {
            drifts.Add(new SetupDriftItem
            {
                Id = "disable_fast_startup",
                Title = "Inicialização Rápida foi reativada",
                Detail = "HiberbootEnabled voltou para 1 após atualização do Windows.",
                CanAutoFix = true
            });
        }

        if (saved.GpoExcludeDrivers && !current.GpoExcludeDrivers)
        {
            drifts.Add(new SetupDriftItem
            {
                Id = "gpo_exclude_wu_drivers",
                Title = "Política de Drivers do Windows Update resetada",
                Detail = "Windows Update voltou a poder sobrescrever seus drivers de GPU.",
                CanAutoFix = true
            });
        }

        if (saved.GpoDisableWidgets && !current.GpoDisableWidgets)
        {
            drifts.Add(new SetupDriftItem
            {
                Id = "gpo_disable_widgets",
                Title = "Widgets voltaram a ficar habilitados",
                Detail = "A política de desativação de Widgets foi revertida.",
                CanAutoFix = true
            });
        }

        if (saved.MousePointer1To1 && !current.MousePointer1To1)
        {
            drifts.Add(new SetupDriftItem
            {
                Id = "mouse_pointer_1to1",
                Title = "Velocidade do ponteiro do mouse saiu de 6/11",
                Detail = "O Windows alterou a escala do ponteiro para fora de 1:1 (6/11).",
                CanAutoFix = true
            });
        }

        if (saved.TrimEnabled && !current.TrimEnabled)
        {
            drifts.Add(new SetupDriftItem
            {
                Id = "ssd_trim",
                Title = "TRIM do SSD foi desativado",
                Detail = "NtfsDisableDeleteNotify foi alterado para 1, reduzindo desempenho e vida útil do SSD.",
                CanAutoFix = true
            });
        }

        return drifts;
    }

    public static (int FixedCount, int SkippedCount) RestoreAutoFixableDrifts(
        List<SetupDriftItem> drifts, SettingsService settings, bool isGameModeActive)
    {
        int fixedCount = 0;
        int skipped = 0;

        foreach (var d in drifts)
        {
            if (!d.CanAutoFix)
            {
                skipped++;
                continue;
            }

            bool ok = d.Id switch
            {
                "disable_gamedvr" or "enable_gamemode" or "disable_mouse_accel" => TweaksService.SetTweak(d.Id, true).Ok,
                "mouse_pointer_1to1" => RawMouseLabService.EnforceWindowsMouse1To1().Ok,
                "ssd_trim" => RestoreSsdTrim(),
                "disable_fast_startup" or "gpo_exclude_wu_drivers" or "gpo_disable_widgets" =>
                    AdvancedTweaksService.ApplyAdvancedTweak(d.Id, true, settings, isGameModeActive).Ok,
                _ => false
            };

            if (ok) fixedCount++;
            else skipped++;
        }

        return (fixedCount, skipped);
    }

    private static bool RestoreSsdTrim()
    {
        if (!WindowsThemeService.IsRunningAsAdmin()) return false;
        var run = NativeProcessRunner.Run("fsutil.exe", "behavior set DisableDeleteNotify 0", timeoutMs: 5000, captureOutput: false);
        return run.Started && !run.TimedOut && run.ExitCode == 0;
    }

    private static int GetDword(RegistryKey root, string path, string name, int fallback)
        => SystemHelpers.GetRegistryDword(root, path, name, fallback);

    private static bool HasDwordEqual(RegistryKey root, string path, string name, int expected)
        => SystemHelpers.HasRegistryDwordEqual(root, path, name, expected);

    private static string GetString(RegistryKey root, string path, string name, string fallback)
        => SystemHelpers.GetRegistryString(root, path, name, fallback);
}
