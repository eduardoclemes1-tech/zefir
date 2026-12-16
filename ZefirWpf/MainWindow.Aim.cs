using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using Zefir.Controls;
using Zefir.Models;
using Zefir.Services;


namespace Zefir;

public partial class MainWindow
{
    // ==================== TAB 2: LABORATÓRIO GUIADO DE MIRA ====================

    private void LoadAimSettingsToUi()
    {
        _suppressAimSave = true;
        try
        {
            var s = _settings.Settings;
            int gIdx = SensitivityLabService.Games.FindIndex(g => g.Id.Equals(s.AimGameId, StringComparison.OrdinalIgnoreCase));
            _aimGameIndex = gIdx >= 0 ? gIdx : 0;
            _aimStretchIndex = Math.Clamp(s.AimStretchIndex, 0, SensitivityLabService.StretchRatios.Count - 1);
            _aimConversionMode = string.Equals(s.AimConversionMode, "mdh0", StringComparison.OrdinalIgnoreCase) ? "mdh0" : "cm360";

            AimDpiInput.Text = s.AimDpi.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
            AimSensInput.Text = s.AimSens.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            AimFovInput.Text = s.AimFov >= 40 ? s.AimFov.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) : "";
            PsaMousepadInput.Text = s.AimMousepadCm.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
        }
        finally
        {
            _suppressAimSave = false;
        }
    }

    private void SaveAimInputsToSettings()
    {
        if (_suppressAimSave) return;
        var s = _settings.Settings;
        var game = SensitivityLabService.Games[Math.Clamp(_aimGameIndex, 0, SensitivityLabService.Games.Count - 1)];
        s.AimGameId = game.Id;
        if (TryParseInvariantDouble(AimDpiInput.Text, out double dpi) && dpi >= 100)
            s.AimDpi = Math.Clamp(dpi, 100, 32000);
        if (TryParseInvariantDouble(AimSensInput.Text, out double sens) && sens > 0)
            s.AimSens = Math.Clamp(sens, 0.001, 500);
        if (TryParseInvariantDouble(AimFovInput.Text, out double fov) && fov >= 40 && fov <= 160)
            s.AimFov = fov;
        else if (string.IsNullOrWhiteSpace(AimFovInput.Text))
            s.AimFov = 0;
        if (TryParseInvariantDouble(PsaMousepadInput.Text, out double pad) && pad >= 10)
            s.AimMousepadCm = Math.Clamp(pad, 10, 120);
        s.AimConversionMode = _aimConversionMode;
        s.AimStretchIndex = _aimStretchIndex;
        _settings.SaveSettings();
    }

    private void AimSubTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string sub) return;
        if (_aimSubTab == "advanced" && sub != "advanced")
        {
            StopRawMouseTest();
        }
        _aimSubTab = sub;
        UpdateAimSubTabUi();
        if (sub is "easy" or "convert") RecalculateSensitivityUi();
    }

    private void UpdateAimSubTabUi()
    {
        AimSubEasyPanel.Visibility = _aimSubTab == "easy" ? Visibility.Visible : Visibility.Collapsed;
        AimSubConvertPanel.Visibility = _aimSubTab == "convert" ? Visibility.Visible : Visibility.Collapsed;
        AimSubAdvancedPanel.Visibility = _aimSubTab == "advanced" ? Visibility.Visible : Visibility.Collapsed;

        var activeBg = CreateFrozenBrush(_theme.Accent);
        var activeFg = AccentForegroundBrush();
        var inactiveBg = BadgeBgBrush;
        AimSubEasyBtn.Background = _aimSubTab == "easy" ? activeBg : inactiveBg;
        AimSubEasyBtn.Foreground = _aimSubTab == "easy" ? activeFg : PrimaryTextBrush;
        AimSubConvertBtn.Background = _aimSubTab == "convert" ? activeBg : inactiveBg;
        AimSubConvertBtn.Foreground = _aimSubTab == "convert" ? activeFg : PrimaryTextBrush;
        AimSubAdvancedBtn.Background = _aimSubTab == "advanced" ? activeBg : inactiveBg;
        AimSubAdvancedBtn.Foreground = _aimSubTab == "advanced" ? activeFg : PrimaryTextBrush;

        var modeActiveBg = CreateFrozenBrush(_theme.Accent);
        PsaModeCurrentSensBtn.Background = _psaStartFromCurrentSens ? modeActiveBg : inactiveBg;
        PsaModeCurrentSensBtn.Foreground = _psaStartFromCurrentSens ? activeFg : PrimaryTextBrush;
        PsaModeMousepadBtn.Background = !_psaStartFromCurrentSens ? modeActiveBg : inactiveBg;
        PsaModeMousepadBtn.Foreground = !_psaStartFromCurrentSens ? activeFg : PrimaryTextBrush;
        PsaMousepadRow.Visibility = _psaStartFromCurrentSens ? Visibility.Collapsed : Visibility.Visible;

        AimModeCm360Btn.Background = _aimConversionMode == "cm360" ? modeActiveBg : inactiveBg;
        AimModeCm360Btn.Foreground = _aimConversionMode == "cm360" ? activeFg : PrimaryTextBrush;
        AimModeMdh0Btn.Background = _aimConversionMode == "mdh0" ? modeActiveBg : inactiveBg;
        AimModeMdh0Btn.Foreground = _aimConversionMode == "mdh0" ? activeFg : PrimaryTextBrush;
    }

    private void RefreshMouseAuditUi()
    {
        var (speed, accel) = RawMouseLabService.AuditWindowsMouseSettings();
        bool isPerfect = speed == 10 && !accel;
        MouseAuditStatusText.Text = isPerfect
            ? "✓ Mouse do Windows sem aceleração (pronto!)"
            : "⚠️ O Windows está acelerando seu mouse — clique ao lado para corrigir.";
        MouseAuditStatusText.Foreground = isPerfect ? EmeraldBrush : AmberBrush;
        FixMouse1To1Btn.Visibility = isPerfect ? Visibility.Collapsed : Visibility.Visible;
    }

    private void FixMouse1To1Btn_Click(object sender, RoutedEventArgs e)
    {
        var (ok, msg) = RawMouseLabService.EnforceWindowsMouse1To1();
        RefreshMouseAuditUi();
        if (ok) ActivityLogService.Record("Mira", msg);
        _osd.ShowMessage(ok ? "\uE73E" : "\uE7BA", msg);
    }

    private void AimGameCycleBtn_Click(object sender, RoutedEventArgs e)
    {
        _aimGameIndex = (_aimGameIndex + 1) % SensitivityLabService.Games.Count;
        var game = SensitivityLabService.Games[_aimGameIndex];

        // Se existir perfil salvo com mira/stretch para esse jogo, carrega automaticamente
        if (_settings.Settings.GameProfiles.TryGetValue(game.ProcessName, out var prof))
        {
            _suppressAimSave = true;
            try
            {
                if (prof.AimDpi is >= 100) AimDpiInput.Text = prof.AimDpi.Value.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
                if (prof.AimSens is > 0) AimSensInput.Text = prof.AimSens.Value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
                if (prof.AimFov is >= 40) AimFovInput.Text = prof.AimFov.Value.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
            }
            finally { _suppressAimSave = false; }
        }

        SaveAimInputsToSettings();
        RecalculateSensitivityUi();
    }

    private void AimInput_LostFocus(object sender, RoutedEventArgs e)
    {
        SaveAimInputsToSettings();
        RecalculateSensitivityUi();
    }

    private void AimInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            SaveAimInputsToSettings();
            RecalculateSensitivityUi();
            Keyboard.ClearFocus();
            e.Handled = true;
        }
    }

    private void AimUse1600DpiBtn_Click(object sender, RoutedEventArgs e)
    {
        if (!TryParseInvariantDouble(AimDpiInput.Text, out double dpi) || dpi < 100) dpi = 800;
        if (!TryParseInvariantDouble(AimSensInput.Text, out double sens) || sens <= 0) sens = 0.35;

        double newSens = sens * (dpi / 1600.0);
        AimDpiInput.Text = "1600";
        AimSensInput.Text = newSens.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
        SaveAimInputsToSettings();
        RecalculateSensitivityUi();
        _osd.ShowMessage("\uE73E", $"Convertido para 1600 DPI × {newSens:0.000} (mesmo cm/360°!)");
    }

    private void AimSaveProfileBtn_Click(object sender, RoutedEventArgs e)
    {
        var game = SensitivityLabService.Games[Math.Clamp(_aimGameIndex, 0, SensitivityLabService.Games.Count - 1)];
        if (!TryParseInvariantDouble(AimDpiInput.Text, out double dpi) || dpi < 100) dpi = 800;
        if (!TryParseInvariantDouble(AimSensInput.Text, out double sens) || sens <= 0) sens = 0.35;
        TryParseInvariantDouble(AimFovInput.Text, out double fov);

        _settings.Settings.WatchedGameProcesses.Add(game.ProcessName);
        if (!_settings.Settings.GameProfiles.TryGetValue(game.ProcessName, out var prof))
        {
            prof = new GameProfile
            {
                CloseBloatApps = _settings.Settings.GameModeCloseBloatApps,
                BoostPriority = _settings.Settings.GameModeBoostPriority,
                UseHighResTimer = _settings.Settings.AdvancedHighPrecisionTimer
            };
        }
        prof.AimDpi = dpi;
        prof.AimSens = sens;
        prof.AimFov = fov >= 40 ? fov : null;
        _settings.Settings.GameProfiles[game.ProcessName] = prof;
        _settings.SaveSettings();
        RenderProcessTagLists();
        ActivityLogService.Record("Mira", $"Perfil salvo para {game.Name}: {sens:0.000} @ {dpi:0} DPI");
        _osd.ShowMessage("\uE73E", $"Mira salva no perfil de {game.Name}!");
    }

    private void AimModeCm360Btn_Click(object sender, RoutedEventArgs e)
    {
        _aimConversionMode = "cm360";
        UpdateAimSubTabUi();
        SaveAimInputsToSettings();
        RecalculateSensitivityUi();
    }

    private void AimModeMdh0Btn_Click(object sender, RoutedEventArgs e)
    {
        _aimConversionMode = "mdh0";
        UpdateAimSubTabUi();
        SaveAimInputsToSettings();
        RecalculateSensitivityUi();
    }

    private void AimStretchCycleBtn_Click(object sender, RoutedEventArgs e)
    {
        _aimStretchIndex = (_aimStretchIndex + 1) % SensitivityLabService.StretchRatios.Count;
        SaveAimInputsToSettings();
        RecalculateSensitivityUi();
    }

    private void AimSyncStretchBtn_Click(object sender, RoutedEventArgs e)
    {
        var game = SensitivityLabService.Games[Math.Clamp(_aimGameIndex, 0, SensitivityLabService.Games.Count - 1)];
        string stretchKey = "";
        if (_settings.Settings.GameProfiles.TryGetValue(game.ProcessName, out var prof) && !string.IsNullOrWhiteSpace(prof.StretchResolution))
            stretchKey = prof.StretchResolution;
        else if (!string.IsNullOrWhiteSpace(_settings.Settings.DefaultAutoStretchResolution))
            stretchKey = _settings.Settings.DefaultAutoStretchResolution;

        double? aspect = DisplayStretchService.TryGetModeAspectRatio(stretchKey);
        if (aspect == null)
        {
            _osd.ShowMessage("\uE7BA", $"Nenhum Auto-Stretch configurado para {game.Name}.");
            return;
        }

        int bestIdx = 0;
        double bestDiff = double.MaxValue;
        for (int i = 0; i < SensitivityLabService.StretchRatios.Count; i++)
        {
            double diff = Math.Abs(SensitivityLabService.StretchRatios[i].Ratio - aspect.Value);
            if (diff < bestDiff)
            {
                bestDiff = diff;
                bestIdx = i;
            }
        }
        _aimStretchIndex = bestIdx;
        SaveAimInputsToSettings();
        RecalculateSensitivityUi();
        _osd.ShowMessage("\uE73E", $"Proporção sincronizada: {SensitivityLabService.StretchRatios[bestIdx].Label}");
    }

    private void CopyAllConversionsBtn_Click(object sender, RoutedEventArgs e)
    {
        var res = ComputeCurrentSensitivityAnalysis();
        var game = SensitivityLabService.Games[Math.Clamp(_aimGameIndex, 0, SensitivityLabService.Games.Count - 1)];
        string summary =
            $"Zefir Mira ({game.Name} • {AimDpiInput.Text} DPI • {res.CmPer360:0.1} cm/360° • eDPI {res.Edpi:0})\n" +
            string.Join("\n", res.Conversions.Select(c => $"{c.GameName,-14}: {c.CopyCommand}"));
        Clipboard.SetText(summary);
        _osd.ShowMessage("\uE8C8", "Conversões copiadas para a área de transferência!");
    }

    private SensitivityAnalysisResult ComputeCurrentSensitivityAnalysis()
    {
        var game = SensitivityLabService.Games[Math.Clamp(_aimGameIndex, 0, SensitivityLabService.Games.Count - 1)];
        var stretch = SensitivityLabService.StretchRatios[Math.Clamp(_aimStretchIndex, 0, SensitivityLabService.StretchRatios.Count - 1)];

        if (!TryParseInvariantDouble(AimDpiInput.Text, out double dpi) || dpi < 100) dpi = 800;
        if (!TryParseInvariantDouble(AimSensInput.Text, out double sens) || sens <= 0) sens = 0.35;
        TryParseInvariantDouble(AimFovInput.Text, out double customFov);

        var (curW, _, _) = DisplayStretchService.GetCurrentDisplayMode();
        double nativeAspect = DisplayStretchService.GetNativeAspectRatio();
        return SensitivityLabService.Analyze(
            game.Id, dpi, sens,
            curW > 0 ? curW : 1920,
            stretch.Ratio,
            customFov,
            nativeAspect,
            _aimConversionMode);
    }

    private void RecalculateSensitivityUi()
    {
        var game = SensitivityLabService.Games[Math.Clamp(_aimGameIndex, 0, SensitivityLabService.Games.Count - 1)];
        var stretch = SensitivityLabService.StretchRatios[Math.Clamp(_aimStretchIndex, 0, SensitivityLabService.StretchRatios.Count - 1)];

        AimGameCycleBtn.Content = game.Name;
        AimStretchCycleBtn.Content = $"Proporção: {stretch.Label}";
        AimFovHintText.Text = game.UsesVerticalFov
            ? $"Padrão: {game.DefaultHFov:0}° (VFOV)"
            : $"Padrão: {game.DefaultHFov:0}°";

        if (!TryParseInvariantDouble(AimDpiInput.Text, out double dpi) || dpi < 100) dpi = 800;
        if (!TryParseInvariantDouble(AimSensInput.Text, out double sens) || sens <= 0) sens = 0.35;
        var res = ComputeCurrentSensitivityAnalysis();

        string paceLabel = res.CmPer360 switch
        {
            > 58.0 => "Muito lenta (braço completo)",
            >= 35.0 => "Precisa / Tática (ideal p/ headshot)",
            >= 24.0 => "Equilibrada (boa p/ mirar e girar)",
            _ => "Ágil / Rápida (pulso)"
        };
        AimFriendlySummaryText.Text = $"Sens {sens.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)} @ {dpi:0} DPI • {paceLabel}";
        AimFriendlySummaryText.Foreground = res.IsIdealBiomechanicalZone ? EmeraldBrush : AmberBrush;

        if (res.HasPixelSkipping)
        {
            AimPixelTipText.Visibility = Visibility.Visible;
            AimPixelTipText.Text = $"💡 Dica opcional: com 1600 DPI e sens {res.Suggested1600DpiSens:0.000}, a mira fica ainda mais lisinha sem mudar sua velocidade.";
        }
        else
        {
            AimPixelTipText.Visibility = Visibility.Collapsed;
        }
        AimUse1600DpiBtn.Visibility = (res.HasPixelSkipping && Math.Abs(dpi - 1600) > 10) ? Visibility.Visible : Visibility.Collapsed;

        // Resumo de resolução configurada para o jogo atual
        string stretchBound = "";
        if (_settings.Settings.GameProfiles.TryGetValue(game.ProcessName, out var gProf) && !string.IsNullOrWhiteSpace(gProf.StretchResolution))
            stretchBound = gProf.StretchResolution;
        else if (!string.IsNullOrWhiteSpace(_settings.Settings.DefaultAutoStretchResolution))
            stretchBound = _settings.Settings.DefaultAutoStretchResolution;

        if (!string.IsNullOrWhiteSpace(stretchBound))
        {
            var matchedPreset = _stretchPresets.FirstOrDefault(p => p.ModeKey.Equals(stretchBound, StringComparison.OrdinalIgnoreCase));
            string presetText = matchedPreset != null ? $"{matchedPreset.Title} ({matchedPreset.Width}×{matchedPreset.Height})" : stretchBound;
            AimStretchSummaryText.Text = $"Ao abrir {game.Name}: {presetText}";
            AimStretchSummaryText.Foreground = EmeraldBrush;
        }
        else
        {
            AimStretchSummaryText.Text = $"Ao abrir {game.Name}: Nativa (padrão do monitor)";
            AimStretchSummaryText.Foreground = SecondaryTextBrush;
        }

        // Detalhes avançados (sub-aba Outros Jogos)
        AimCm360Text.Text = $"{res.CmPer360:0.0} cm/360°  •  eDPI: {res.Edpi:0}";
        AimZoneText.Text = res.BiomechanicalZone;
        AimZoneText.Foreground = res.IsIdealBiomechanicalZone ? EmeraldBrush : AmberBrush;

        AimStretchMathText.Text = res.StretchVisualSpeedPct > 0.5
            ? $"Esticado ({stretch.Label}): eixo X parece +{res.StretchVisualSpeedPct:0.0}% mais rápido (m_yaw 1:1 CS2: {res.CompensatedCs2MYaw:0.0000})."
            : $"Tela nativa (X e Y 1:1 • HFOV efetivo: {res.EffectiveHFov:0.0}°).";
        AimAdsText.Text = $"ADS/Zoom: {res.AdsRecommendation}";

        AimConversionsPanel.Children.Clear();
        foreach (var entry in res.Conversions)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            bool isCurrent = entry.GameId.Equals(game.Id, StringComparison.OrdinalIgnoreCase);
            var nameTb = new TextBlock
            {
                Text = isCurrent ? $"{entry.GameName} (atual)" : entry.GameName,
                Foreground = isCurrent ? EmeraldBrush : SecondaryTextBrush,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 9.6,
                FontWeight = isCurrent ? FontWeights.SemiBold : FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(nameTb, 0);
            row.Children.Add(nameTb);

            var valTb = new TextBlock
            {
                Text = entry.Sens.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture),
                Foreground = PrimaryTextBrush,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 6, 0)
            };
            Grid.SetColumn(valTb, 1);
            row.Children.Add(valTb);

            var copyBtn = new Button
            {
                Content = "📋",
                Style = (Style)FindResource("PillButtonStyle"),
                FontSize = 9,
                Padding = new Thickness(5, 1, 5, 1),
                ToolTip = $"Copiar '{entry.CopyCommand}'"
            };
            copyBtn.Click += (_, _) =>
            {
                Clipboard.SetText(entry.CopyCommand);
                _osd.ShowMessage("\uE8C8", $"{entry.GameName}: '{entry.CopyCommand}' copiado!");
            };
            Grid.SetColumn(copyBtn, 2);
            row.Children.Add(copyBtn);

            AimConversionsPanel.Children.Add(row);
        }
    }

    private void PsaModeCurrentSensBtn_Click(object sender, RoutedEventArgs e)
    {
        _psaStartFromCurrentSens = true;
        UpdateAimSubTabUi();
    }

    private void PsaModeMousepadBtn_Click(object sender, RoutedEventArgs e)
    {
        _psaStartFromCurrentSens = false;
        UpdateAimSubTabUi();
    }

    private void PsaStartBtn_Click(object sender, RoutedEventArgs e)
    {
        var game = SensitivityLabService.Games[Math.Clamp(_aimGameIndex, 0, SensitivityLabService.Games.Count - 1)];
        if (!TryParseInvariantDouble(AimDpiInput.Text, out double dpi) || dpi < 100) dpi = 800;

        double baseSens;
        if (_psaStartFromCurrentSens && TryParseInvariantDouble(AimSensInput.Text, out double curSens) && curSens > 0.005)
        {
            baseSens = curSens;
        }
        else
        {
            if (!TryParseInvariantDouble(PsaMousepadInput.Text, out double padCm) || padCm < 12) padCm = 40;
            baseSens = SensitivityLabService.ComputeBaseSensFromMousepad(game.Id, dpi, padCm);
        }

        _psaSession = new SensitivityLabService.PsaSession(game.Id, dpi, baseSens);
        PsaActiveBox.Visibility = Visibility.Visible;
        PsaChoiceGrid.Visibility = Visibility.Visible;
        PsaAuxGrid.Visibility = Visibility.Visible;
        UpdatePsaUi();
    }

    private void PsaChooseLowBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_psaSession == null) return;
        _psaSession.Choose(choseHigh: false);
        UpdatePsaUi();
    }

    private void PsaChooseHighBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_psaSession == null) return;
        _psaSession.Choose(choseHigh: true);
        UpdatePsaUi();
    }

    private void PsaTieBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_psaSession == null) return;
        _psaSession.ChooseTie();
        UpdatePsaUi();
    }

    private void PsaUndoBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_psaSession == null) return;
        if (_psaSession.Undo())
        {
            PsaChoiceGrid.Visibility = Visibility.Visible;
            PsaAuxGrid.Visibility = Visibility.Visible;
            UpdatePsaUi();
        }
    }

    private void PsaCopyLowBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_psaSession == null) return;
        string val = _psaSession.LowSens.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
        Clipboard.SetText(val);
        _osd.ShowMessage("\uE8C8", $"Sens lenta copiada: {val}");
    }

    private void PsaCopyHighBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_psaSession == null) return;
        string val = _psaSession.HighSens.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
        Clipboard.SetText(val);
        _osd.ShowMessage("\uE8C8", $"Sens rápida copiada: {val}");
    }

    private void UpdatePsaUi()
    {
        if (_psaSession == null) return;
        var game = SensitivityLabService.GetGame(_psaSession.GameId);
        PsaUndoBtn.IsEnabled = _psaSession.CanUndo;

        if (_psaSession.IsFinished)
        {
            double finalSens = _psaSession.BaseSens;
            double finalCm = (360.0 * 2.54) / (_psaSession.Dpi * finalSens * game.Yaw);
            PsaRoundText.Text = $"✓ PSA Concluído ({game.Name})!";
            PsaInstructionText.Text =
                $"Sensibilidade ideal convergida (±1%): {finalSens:0.000} @ {_psaSession.Dpi:0} DPI ({finalCm:0.1} cm/360°). Já aplicada acima — agora valide na Arena abaixo!";
            PsaChoiceGrid.Visibility = Visibility.Collapsed;
            PsaAuxGrid.Visibility = Visibility.Collapsed;

            AimSensInput.Text = finalSens.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
            SaveAimInputsToSettings();
            RecalculateSensitivityUi();
            ActivityLogService.Record("Mira PSA", $"{game.Name}: {finalSens:0.000} ({finalCm:0.1} cm/360°)");
            _osd.ShowMessage("\uE73E", $"PSA concluído: {finalSens:0.000} ({finalCm:0.1} cm/360°)");
            return;
        }

        double lowCm = (360.0 * 2.54) / (_psaSession.Dpi * _psaSession.LowSens * game.Yaw);
        double highCm = (360.0 * 2.54) / (_psaSession.Dpi * _psaSession.HighSens * game.Yaw);

        PsaRoundText.Text = $"Rodada {_psaSession.CurrentRound} de {_psaSession.TotalRounds}  •  Centro: {_psaSession.BaseSens:0.000}";
        PsaInstructionText.Text =
            "Teste as duas no campo de treino (andando A/D mirando num ponto fixo) e escolha a que grudou melhor:";
        PsaChooseLowBtn.Content = $"Lenta: {_psaSession.LowSens:0.000} ({lowCm:0}cm)";
        PsaChooseHighBtn.Content = $"Rápida: {_psaSession.HighSens:0.000} ({highCm:0}cm)";
    }

    private void OpenAutoSensWizardBtn_Click(object sender, RoutedEventArgs e)
    {
        var game = SensitivityLabService.Games[Math.Clamp(_aimGameIndex, 0, SensitivityLabService.Games.Count - 1)];
        if (!TryParseInvariantDouble(AimDpiInput.Text, out double dpi) || dpi < 100) dpi = 800;
        if (!TryParseInvariantDouble(AimSensInput.Text, out double sens) || sens <= 0) sens = 0.35;

        StopRawMouseTest();
        _dialogOpen = true;
        try
        {
            var wizard = new AutoSensWizardWindow(game, dpi, sens);
            if (wizard.ShowDialog() == true && wizard.AppliedSens is double finalSens && finalSens > 0)
            {
                string sensText = finalSens.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
                AimSensInput.Text = sensText;
                SaveAimInputsToSettings();

                // Também salva no perfil do jogo e copia para o clipboard
                _settings.Settings.WatchedGameProcesses.Add(game.ProcessName);
                if (!_settings.Settings.GameProfiles.TryGetValue(game.ProcessName, out var prof))
                {
                    prof = new GameProfile
                    {
                        CloseBloatApps = _settings.Settings.GameModeCloseBloatApps,
                        BoostPriority = _settings.Settings.GameModeBoostPriority,
                        UseHighResTimer = _settings.Settings.AdvancedHighPrecisionTimer
                    };
                }
                prof.AimDpi = dpi;
                prof.AimSens = finalSens;
                _settings.Settings.GameProfiles[game.ProcessName] = prof;
                _settings.SaveSettings();
                RenderProcessTagLists();

                Clipboard.SetText(sensText);
                RecalculateSensitivityUi();

                AimAutoResultText.Text = $"✅ Calibrada e copiada ({game.Name}): {sensText} — já pode colar no jogo!";
                AimAutoResultText.Visibility = Visibility.Visible;
                ActivityLogService.Record("Mira Auto", $"{game.Name}: {wizard.ResultSummary}");
                _osd.ShowMessage("\uE73E", $"Sens ideal ({game.Name}): {sensText} (copiada!)");
            }
        }
        finally
        {
            _dialogOpen = false;
        }
    }

    private void AimCopySensBtn_Click(object sender, RoutedEventArgs e)
    {
        if (!TryParseInvariantDouble(AimSensInput.Text, out double sens) || sens <= 0) sens = 0.35;
        string val = sens.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
        Clipboard.SetText(val);
        _osd.ShowMessage("\uE8C8", $"Sensibilidade copiada: {val}");
    }

    private void AimGoToStretchBtn_Click(object sender, RoutedEventArgs e)
    {
        var game = SensitivityLabService.Games[Math.Clamp(_aimGameIndex, 0, SensitivityLabService.Games.Count - 1)];
        _selectedQuickStretchGameKey = game.ProcessName;
        PopulateStretchCombos();
        UpdateQuickStretchButtonUi();
        SetStretchAccordionExpanded(true);
        SwitchTab("turbo");
    }

    private void ToggleConvertAdvancedBtn_Click(object sender, RoutedEventArgs e)
    {
        bool show = ConvertAdvancedBox.Visibility != Visibility.Visible;
        ConvertAdvancedBox.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        ToggleConvertAdvancedBtn.Content = show
            ? "Ocultar opções avançadas (FOV / Esticado / Zoom)"
            : "Opções avançadas (FOV / Tela Esticada / Zoom)";
    }

    private void OpenReactionTestBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_rawMouse.IsActive) StopRawMouseTest();
        _dialogOpen = true;
        try
        {
            var win = new ReactionTestWindow { Owner = this };
            win.ShowDialog();
            if (win.LastAverageMs.HasValue)
            {
                AimArenaLastResultText.Text = $"⚡ Último Teste de Reação: média de {win.LastAverageMs.Value:0} ms";
                AimArenaLastResultText.Visibility = Visibility.Visible;
                ActivityLogService.Record("Mira", $"Tempo de reação: média {win.LastAverageMs.Value:0} ms");
                _osd.ShowNotification("\uE945", $"Tempo de Reação: {win.LastAverageMs.Value:0} ms", "Média registrada em 5 rodadas", OsdTone.Success);
            }
        }
        finally
        {
            _dialogOpen = false;
        }
    }

    private void OpenAimArenaBtn_Click(object sender, RoutedEventArgs e)
    {
        var game = SensitivityLabService.Games[Math.Clamp(_aimGameIndex, 0, SensitivityLabService.Games.Count - 1)];
        if (!TryParseInvariantDouble(AimDpiInput.Text, out double dpi) || dpi < 100) dpi = 800;
        if (!TryParseInvariantDouble(AimSensInput.Text, out double sens) || sens <= 0) sens = 0.35;

        _dialogOpen = true;
        try
        {
            var arena = new AimArenaWindow(game.Name, sens, dpi);
            if (arena.ShowDialog() == true && arena.SuggestedSensToApply is double suggested && suggested > 0)
            {
                AimSensInput.Text = suggested.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
                SaveAimInputsToSettings();
                RecalculateSensitivityUi();
                AimArenaLastResultText.Text = $"✓ Sugestão da Arena aplicada: {suggested:0.000} ({game.Name}).";
                AimArenaLastResultText.Visibility = Visibility.Visible;
                ActivityLogService.Record("Mira Arena", $"Sensibilidade ajustada para {suggested:0.000} ({game.Name})");
                _osd.ShowMessage("\uE73E", $"Sensibilidade ajustada para {suggested:0.000}!");
            }
        }
        finally
        {
            _dialogOpen = false;
        }
    }

    private void PollingTestBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_rawMouse.IsActive && _rawMouse.ActiveMode == RawLabMode.PollingRate)
        {
            StopRawMouseTest();
            return;
        }

        if (_rawMouse.Start(this, RawLabMode.PollingRate))
        {
            ResetSensorButtonLabels();
            PollingTestBtn.Content = "Parar Polling";
            RawPollingBox.Visibility = Visibility.Visible;
            PollingPrimaryText.Text = "Mova o mouse em círculos contínuos sobre esta janela...";
            PollingDetailText.Text = "Medindo pacotes reais da porta USB + Jitter P99 via Raw Input.";
            PollingSparkline.Points.Clear();
        }
    }

    private void DpiDistanceCycleBtn_Click(object sender, RoutedEventArgs e)
    {
        _dpiDistanceCm = _dpiDistanceCm switch
        {
            10 => 20,
            20 => 30,
            _ => 10
        };
        DpiDistanceCycleBtn.Content = $"Distância: {_dpiDistanceCm} cm";
    }

    private void DpiCalibrateBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_rawMouse.IsActive && _rawMouse.ActiveMode == RawLabMode.DpiRuler)
        {
            StopRawMouseTest();
            return;
        }

        if (_rawMouse.Start(this, RawLabMode.DpiRuler))
        {
            ResetSensorButtonLabels();
            DpiCalibrateBtn.Content = "Cancelar Medição";
            ApplyRealDpiBtn.Visibility = Visibility.Collapsed;
            RawDpiBox.Visibility = Visibility.Visible;
            DpiPrimaryText.Text = $"ARMADO ({_dpiDistanceCm} cm) — Aguardando tecla ESPAÇO";
            DpiDetailText.Text =
                $"1. Encoste o mouse no 0 cm da régua.\n" +
                $"2. Aperte ESPAÇO para iniciar e deslize reto até {_dpiDistanceCm} cm.\n" +
                $"3. Aperte ESPAÇO novamente para finalizar (sem mover até botões!).";
        }
    }

    private void ApplyRealDpiBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_lastMeasuredRealDpi < 100) return;
        AimDpiInput.Text = Math.Round(_lastMeasuredRealDpi).ToString("0", System.Globalization.CultureInfo.InvariantCulture);
        _settings.Settings.AimMeasuredRealDpi = Math.Round(_lastMeasuredRealDpi);
        SaveAimInputsToSettings();
        RecalculateSensitivityUi();
        _osd.ShowMessage("\uE73E", $"DPI Real ({Math.Round(_lastMeasuredRealDpi):0}) aplicado na calculadora!");
    }

    private void GripAngleBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_rawMouse.IsActive && _rawMouse.ActiveMode == RawLabMode.SensorRotation)
        {
            StopRawMouseTest();
            return;
        }

        if (_rawMouse.Start(this, RawLabMode.SensorRotation))
        {
            ResetSensorButtonLabels();
            GripAngleBtn.Content = "Cancelar Ângulo";
            RawExtraBox.Visibility = Visibility.Visible;
            ExtraPrimaryText.Text = "Ângulo da Pegada — 0/5 swipes (Aguardando ESPAÇO)";
            ExtraDetailText.Text =
                "Faça 5 swipes horizontais naturais: aperte ESPAÇO, deslize reto de um lado ao outro com sua pegada normal e aperte ESPAÇO ao parar.";
        }
    }

    private void HiddenAccelBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_rawMouse.IsActive && _rawMouse.ActiveMode == RawLabMode.HiddenAccel)
        {
            StopRawMouseTest();
            return;
        }

        if (_rawMouse.Start(this, RawLabMode.HiddenAccel))
        {
            ResetSensorButtonLabels();
            HiddenAccelBtn.Content = "Cancelar Acel.";
            RawExtraBox.Visibility = Visibility.Visible;
            ExtraPrimaryText.Text = "Passo 1/2: Arrasto DEVAGAR (Aguardando ESPAÇO)";
            ExtraDetailText.Text =
                $"Encoste em uma marca fixa (ex: 15 cm), aperte ESPAÇO, arraste BEM DEVAGAR até a marca final e aperte ESPAÇO.";
        }
    }

    private void HandleSensorLabSpaceKey()
    {
        if (!_rawMouse.IsActive || _rawMouse.ActiveMode == RawLabMode.PollingRate) return;

        if (!_rawMouse.IsCapturing)
        {
            _rawMouse.StartCaptureSegment();
            switch (_rawMouse.ActiveMode)
            {
                case RawLabMode.DpiRuler:
                    DpiPrimaryText.Text = $"CAPTURANDO ({_dpiDistanceCm} cm)... deslize reto!";
                    DpiDetailText.Text = "Quando chegar na marca final da régua, aperte ESPAÇO novamente.";
                    break;
                case RawLabMode.SensorRotation:
                    ExtraPrimaryText.Text = $"Capturando swipe {_rawMouse.SwipeCount + 1}/5...";
                    ExtraDetailText.Text = "Deslize naturalmente na horizontal e aperte ESPAÇO ao terminar o swipe.";
                    break;
                case RawLabMode.HiddenAccel:
                    string pace = _rawMouse.AccelStep == 0 ? "DEVAGAR (Passo 1/2)" : "RÁPIDO (Passo 2/2)";
                    ExtraPrimaryText.Text = $"Capturando arrasto {pace}...";
                    ExtraDetailText.Text = "Chegue na mesma marca final e aperte ESPAÇO.";
                    break;
            }
            return;
        }

        _rawMouse.EndCaptureSegment();
        switch (_rawMouse.ActiveMode)
        {
            case RawLabMode.DpiRuler:
                FinalizeDpiRulerMeasurement();
                break;
            case RawLabMode.SensorRotation:
                UpdateGripAngleResult();
                break;
            case RawLabMode.HiddenAccel:
                UpdateHiddenAccelResult();
                break;
        }
    }

    private void FinalizeDpiRulerMeasurement()
    {
        double counts = _rawMouse.EuclideanCounts;
        double angleDeg = _rawMouse.VerticalDeviationDeg;
        StopRawMouseTest();

        if (counts < 80)
        {
            DpiPrimaryText.Text = "Movimento insuficiente para medir DPI.";
            DpiDetailText.Text = "Clique em Preparar Medição, aperte ESPAÇO no 0 cm e deslize até a marca escolhida.";
            ApplyRealDpiBtn.Visibility = Visibility.Collapsed;
            return;
        }

        double realDpi = counts / (_dpiDistanceCm / 2.54);
        _lastMeasuredRealDpi = realDpi;
        if (!TryParseInvariantDouble(AimDpiInput.Text, out double nomDpi) || nomDpi < 100) nomDpi = 800;
        if (!TryParseInvariantDouble(AimSensInput.Text, out double sens) || sens <= 0) sens = 0.35;

        double devPct = ((realDpi - nomDpi) / nomDpi) * 100.0;
        double correctedSens = sens * (nomDpi / realDpi);
        string sign = devPct >= 0 ? "+" : "";
        string angleWarn = angleDeg > 5.0
            ? $"\n⚠️ Desvio vertical de {angleDeg:0.1}° — tente deslizar paralelo à borda da régua."
            : "";

        DpiPrimaryText.Text = $"DPI Real medido: {realDpi:0} DPI (desvio {sign}{devPct:0.1}%)";
        DpiDetailText.Text =
            $"Counts em {_dpiDistanceCm} cm: {counts:0} • Para compensar ({nomDpi:0} → {realDpi:0}), use sens {correctedSens:0.000}.{angleWarn}";
        ApplyRealDpiBtn.Visibility = Visibility.Visible;
        ActivityLogService.Record("Mira DPI", $"DPI real medido ({_dpiDistanceCm}cm): {realDpi:0} ({sign}{devPct:0.1}%)");
    }

    private void UpdateGripAngleResult()
    {
        int count = _rawMouse.SwipeCount;
        double angle = _rawMouse.MedianGripAngleDeg;
        if (count < 5)
        {
            ExtraPrimaryText.Text = $"Ângulo da Pegada — {count}/5 swipes (parcial: {angle:+0.0;-0.0;0.0}°)";
            ExtraDetailText.Text = "Aperte ESPAÇO para iniciar o próximo swipe horizontal natural.";
            return;
        }

        StopRawMouseTest();
        string hint = Math.Abs(angle) < 1.5
            ? "Pegada praticamente reta (0° de rotação necessária)."
            : $"No software do mouse (Razer/Logitech/Pulsar/RawAccel), teste Sensor Rotation em {(-angle):+0.0;-0.0;0.0}° para compensar a inclinação da mão.";
        ExtraPrimaryText.Text = $"Inclinação natural da sua pegada: {angle:+0.0;-0.0;0.0}°";
        ExtraDetailText.Text = hint;
        ActivityLogService.Record("Mira Sensor", $"Ângulo da pegada medido: {angle:+0.0;-0.0;0.0}°");
    }

    private void UpdateHiddenAccelResult()
    {
        if (_rawMouse.AccelStep == 1)
        {
            ExtraPrimaryText.Text = $"Passo 1 OK ({_rawMouse.SlowPassCounts:0} counts) • Passo 2/2: Arrasto RÁPIDO";
            ExtraDetailText.Text =
                "Volte o mouse exatamente à marca inicial, aperte ESPAÇO, dê um flick RÁPIDO até a mesma marca final e aperte ESPAÇO.";
            return;
        }

        if (_rawMouse.AccelStep >= 2)
        {
            double slow = _rawMouse.SlowPassCounts;
            double fast = _rawMouse.FastPassCounts;
            double diff = _rawMouse.AccelDiffPercent;
            StopRawMouseTest();

            string verdict = Math.Abs(diff) <= 5.0
                ? "✓ Zero aceleração oculta! Sensor 100% consistente entre devagar e rápido."
                : diff > 5.0
                    ? $"⚠️ Possível aceleração positiva (+{diff:0.1}% mais counts no rápido). Verifique 'Corrigir 1:1' e driver do mouse."
                    : $"⚠️ Menos counts no arrasto rápido ({diff:0.1}%). Possível perda de tracking no mousepad ou ângulo irregular.";

            ExtraPrimaryText.Text = $"Devagar: {slow:0} vs. Rápido: {fast:0} counts ({diff:+0.0;-0.0;0.0}%)";
            ExtraDetailText.Text = verdict;
            ActivityLogService.Record("Mira Sensor", $"Teste Aceleração Oculta: {diff:+0.0;-0.0;0.0}%");
        }
    }

    private void OnRawMouseSampleUpdated()
    {
        if ((DateTime.UtcNow - _lastRawMouseUiUpdateUtc).TotalMilliseconds < 90) return;
        _lastRawMouseUiUpdateUtc = DateTime.UtcNow;

        Dispatcher.BeginInvoke(() =>
        {
            if (!_rawMouse.IsActive) return;

            if (_rawMouse.ActiveMode == RawLabMode.PollingRate)
            {
                string tierLabel = _rawMouse.NominalTierHz > 0 ? $"~{_rawMouse.NominalTierHz} Hz" : "Detectando...";
                string stabilityText = _rawMouse.StabilityPercent >= 88
                    ? "Estável"
                    : _rawMouse.StabilityPercent >= 65 ? "Oscilando" : "Instável (cheque porta USB)";

                PollingPrimaryText.Text = $"{_rawMouse.CurrentHz} Hz  •  Média: {_rawMouse.AverageHz:0} Hz  •  Pico: {_rawMouse.PeakHz} Hz";
                PollingDetailText.Text =
                    $"Porta USB ({tierLabel}): {_rawMouse.StabilityPercent:0}% estável ({stabilityText}) • Jitter P99: {_rawMouse.JitterP99Ms:0.00} ms";

                if (_rawMouse.RecentHzSamples.Count >= 2)
                {
                    DrawSparkline(PollingSparkline, PollingSparklineCanvas, _rawMouse.RecentHzSamples.ToList());
                }
            }
            else if (_rawMouse.IsCapturing && _rawMouse.ActiveMode == RawLabMode.DpiRuler)
            {
                double estDpi = _rawMouse.EuclideanCounts / (_dpiDistanceCm / 2.54);
                DpiPrimaryText.Text = $"Capturando... {_rawMouse.EuclideanCounts:0} counts (est. {estDpi:0} DPI)";
            }
        });
    }

    private void ResetSensorButtonLabels()
    {
        PollingTestBtn.Content = "Testar Polling";
        DpiCalibrateBtn.Content = "Preparar Medição (Espaço)";
        GripAngleBtn.Content = "Ângulo da Pegada";
        HiddenAccelBtn.Content = "Aceleração Oculta";
    }

    private void StopRawMouseTest()
    {
        if (!_rawMouse.IsActive) return;
        _rawMouse.Stop();
        ResetSensorButtonLabels();
    }

    private static bool TryParseInvariantDouble(string? text, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string normalized = text.Trim().Replace(',', '.');
        return double.TryParse(normalized, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value);
    }

}
