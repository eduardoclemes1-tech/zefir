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
    // ==================== TAB 1: TURBO & SAÚDE ====================

    private void UpdateHealthUi()
    {
        var h = SystemHealthService.GetHealthSnapshot();
        RamPercentText.Text = $"{h.RamUsedPercent}%";
        RamDetailText.Text = $"{h.RamUsedGb:0.0} / {h.RamTotalGb:0.0} GB";
        RamBarFill.Width = Math.Clamp(h.RamUsedPercent * 1.56, 4, 156);

        DiskPercentText.Text = $"{h.DiskUsedPercent}%";
        DiskDetailText.Text = $"{h.DiskFreeGb:0.0} GB livres";
        DiskBarFill.Width = Math.Clamp(h.DiskUsedPercent * 1.56, 4, 156);

        UptimeText.Text = $"Uptime do Windows: {SystemHealthService.FormatUptime(h.Uptime)}";
        if (h.Uptime.TotalDays >= 3)
        {
            UptimeHintText.Text = "Recomendado reiniciar";
            UptimeHintText.Foreground = AmberBrush;
        }
        else
        {
            UptimeHintText.Text = "Saudável";
            UptimeHintText.Foreground = EmeraldBrush;
        }

        if (!_gameMode.IsActive)
        {
            PowerPlanText.Text = $"Plano atual: {_gameMode.GetActivePowerPlanName()}";
        }
        CurrentDisplayModeText.Text = $"Tela atual: {DisplayStretchService.GetCurrentModeLabel()}";
        UpdateScenarioButtons();
    }

    private void UpdateGameModeUi()
    {
        bool active = _gameMode.IsActive;
        GameModeBadge.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        _tray?.UpdateIconState(active);

        if (active)
        {
            ToggleGameModeBtn.Content = "Modo Game ATIVO — Desativar e Restaurar";
            ToggleGameModeBtn.Background = EmeraldBrush;
            ToggleGameModeBtn.Foreground = Brushes.White;
            GameStatusGlyph.Foreground = EmeraldBrush;
            GameModeCard.BorderBrush = EmeraldBrush;
            PowerPlanText.Text = !string.IsNullOrEmpty(_gameMode.ActiveGameProcessName)
                ? $"Otimizando: {_gameMode.ActiveGameProcessName}"
                : "Plano: Alto Desempenho ativo";
        }
        else
        {
            ToggleGameModeBtn.Content = "Ativar Modo Game";
            ToggleGameModeBtn.Background = CreateFrozenBrush(_theme.Accent);
            ToggleGameModeBtn.Foreground = AccentForegroundBrush();
            GameStatusGlyph.Foreground = MutedTextBrush;
            GameModeCard.BorderBrush = CreateFrozenBrush(_theme.CardBorder);
            PowerPlanText.Text = $"Plano atual: {_gameMode.GetActivePowerPlanName()}";
        }
        UpdateScenarioButtons();
    }

    private void UpdateScenarioButtons()
    {
        var buttons = new[] { ScenarioCompetitiveBtn, ScenarioStreamerBtn, ScenarioFocusBtn, ScenarioSilentBtn };
        var activeBg = CreateFrozenBrush(_theme.Accent);
        var activeFg = AccentForegroundBrush();
        var inactiveBg = BadgeBgBrush;
        string cur = _gameMode.ActiveScenario;

        foreach (var b in buttons)
        {
            bool active = string.Equals(b.Tag as string, cur, StringComparison.OrdinalIgnoreCase);
            b.Background = active ? activeBg : inactiveBg;
            b.Foreground = active ? activeFg : PrimaryTextBrush;
        }
    }

    // ==================== CARDS RETRÁTEIS (ACCORDIONS DA ABA TURBO) ====================

    private void StretchAccordionBtn_Click(object sender, RoutedEventArgs e)
        => SetStretchAccordionExpanded(StretchAccordionBody.Visibility != Visibility.Visible);

    private void SetStretchAccordionExpanded(bool expanded)
    {
        StretchAccordionBody.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        StretchAccordionChevron.Text = expanded ? "\uE70E" : "\uE70D";
    }

    private void AudioAccordionBtn_Click(object sender, RoutedEventArgs e)
        => SetAudioAccordionExpanded(AudioAccordionBody.Visibility != Visibility.Visible);

    private void SetAudioAccordionExpanded(bool expanded)
    {
        AudioAccordionBody.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        AudioAccordionChevron.Text = expanded ? "\uE70E" : "\uE70D";
    }

    private void VibranceAccordionBtn_Click(object sender, RoutedEventArgs e)
        => SetVibranceAccordionExpanded(VibranceAccordionBody.Visibility != Visibility.Visible);

    private void SetVibranceAccordionExpanded(bool expanded)
    {
        VibranceAccordionBody.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        VibranceAccordionChevron.Text = expanded ? "\uE70E" : "\uE70D";
    }

    private async void ScenarioBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string scenario) return;
        btn.IsEnabled = false;
        try
        {
            await ApplyScenarioByNameAsync(scenario);
        }
        finally
        {
            btn.IsEnabled = true;
        }
    }

    private async Task ApplyScenarioByNameAsync(string scenario)
    {
        bool wasRecording = _forensics.IsRecording;
        var (newScenario, label, summary) = await Task.Run(() => _gameMode.ApplyScenario(scenario));

        if (newScenario is "competitive" or "streamer")
        {
            if (_settings.Settings.EnableForensicBlackBox && !_forensics.IsRecording)
                _forensics.StartSession($"Cenário {label}", _settings.Settings.WatchedGameProcesses);
        }
        else if (wasRecording)
        {
            var report = _forensics.StopSession(saveReport: true);
            if (report != null) ShowPostMatchReport(report);
        }

        UpdateGameModeUi();
        UpdateHealthUi();
        GameModeSummaryText.Text = summary;
        ActivityLogService.Record("Cenário", summary);
        _osd.ShowNotification(
            "\uE7FC",
            $"Cenário: {label}",
            summary,
            newScenario == "normal" ? OsdTone.Warning : OsdTone.Success);
    }

    private static string BuildGameModeServicesSubtitle(GameModeResult res)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(res.PowerPlanLabel)) parts.Add(res.PowerPlanLabel);
        if (!string.IsNullOrWhiteSpace(res.StretchAppliedLabel)) parts.Add($"Stretch {res.StretchAppliedLabel}");
        if (res.EcoQosAppsCount > 0) parts.Add($"EcoQoS ({res.EcoQosAppsCount})");
        if (res.IsolatedCoreAppsCount > 0) parts.Add($"E-Cores ({res.IsolatedCoreAppsCount})");
        if (res.HighResTimerEnabled) parts.Add("Timer 0,5 ms");
        if (res.ClosedBackgroundApps > 0) parts.Add($"{res.ClosedBackgroundApps} app(s) fechados");
        if (res.RamFreedBytes > 5 * 1024 * 1024) parts.Add($"+{SystemHealthService.FormatBytes(res.RamFreedBytes)} RAM");
        return string.Join(" • ", parts);
    }

    private void ShowPostMatchReport(PostMatchReport report)
    {
        PostMatchTitleText.Text = $"Caixa-Preta: {report.GameName} ({(int)Math.Max(1, report.Duration.TotalMinutes)} min)";
        string pingPart = report.AvgPingMs > 0 ? $" • Ping: {report.AvgPingMs} ms (máx {report.MaxPingMs} ms)" : "";
        PostMatchSummaryText.Text = $"Pico CPU: {report.PeakCpuPercent}% • Menor RAM livre: {report.MinFreeRamGb:0.1} GB{pingPart}";

        PostMatchEventsPanel.Children.Clear();
        if (report.Events.Count == 0)
        {
            PostMatchEventsPanel.Children.Add(new TextBlock
            {
                Text = "✓ Nenhum gargalo relevante de CPU, RAM ou rede detectado durante a sessão!",
                Foreground = EmeraldBrush,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 9.8,
                TextWrapping = TextWrapping.Wrap
            });
        }
        else
        {
            foreach (var ev in report.Events.Take(6))
            {
                var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                row.Children.Add(new TextBlock
                {
                    Text = $"[{ev.TimeLabel}] {ev.Kind}: {ev.Detail}",
                    Foreground = ev.Kind == "REDE" ? AmberBrush : SecondaryTextBrush,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 9.5,
                    TextWrapping = TextWrapping.Wrap,
                    VerticalAlignment = VerticalAlignment.Center
                });

                if (!string.IsNullOrWhiteSpace(ev.CulpritProcess) &&
                    !_settings.Settings.BackgroundBloatProcesses.Contains(ev.CulpritProcess))
                {
                    string culprit = ev.CulpritProcess;
                    var addBtn = new Button
                    {
                        Content = "+ EcoQoS",
                        Style = (Style)FindResource("PillButtonStyle"),
                        FontSize = 9,
                        Padding = new Thickness(6, 1, 6, 1),
                        Margin = new Thickness(6, 0, 0, 0),
                        ToolTip = $"Adicionar '{culprit}' à lista de apps de fundo para limitar no Modo Game"
                    };
                    addBtn.Click += (_, _) =>
                    {
                        if (_settings.Settings.BackgroundBloatProcesses.Add(culprit))
                        {
                            _settings.SaveSettings();
                            RenderProcessTagLists();
                            addBtn.IsEnabled = false;
                            addBtn.Content = "Adicionado";
                            _osd.ShowMessage("\uE73E", $"{culprit} adicionado à lista de fundo");
                        }
                    };
                    Grid.SetColumn(addBtn, 1);
                    row.Children.Add(addBtn);
                }

                PostMatchEventsPanel.Children.Add(row);
            }
        }

        PostMatchReportCard.Visibility = Visibility.Visible;
    }

    private void DismissPostMatchBtn_Click(object sender, RoutedEventArgs e)
    {
        PostMatchReportCard.Visibility = Visibility.Collapsed;
    }

    private void ToggleStretchGuideBtn_Click(object sender, RoutedEventArgs e)
    {
        bool show = StretchGuideBox.Visibility != Visibility.Visible;
        StretchGuideBox.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        ToggleStretchGuideBtn.Content = show ? "Ocultar Guia" : "Guia NVIDIA/AMD";
    }

    private List<StretchGameOption> GetStretchTargetOptions()
    {
        var raw = new List<string>(_settings.Settings.WatchedGameProcesses);
        // Prioriza jogos já vinculados com Auto-Stretch e os mais populares de FPS
        var ordered = raw
            .OrderByDescending(g => !string.IsNullOrWhiteSpace(GetCurrentBoundStretchForTarget(g)))
            .ThenByDescending(g => g.Equals("VALORANT-Win64-Shipping", StringComparison.OrdinalIgnoreCase) ||
                                   g.Equals("cs2", StringComparison.OrdinalIgnoreCase) ||
                                   g.Equals("FortniteClient-Win64-Shipping", StringComparison.OrdinalIgnoreCase))
            .ThenBy(GetFriendlyGameName)
            .Select(g => new StretchGameOption(g, GetFriendlyGameName(g)))
            .ToList();

        ordered.Add(new StretchGameOption("__all__", "Todos os jogos FPS"));
        return ordered;
    }

    private void PopulateStretchCombos()
    {
        _suppressStretchComboEvents = true;
        try
        {
            var targets = GetStretchTargetOptions();
            QuickStretchGameCombo.ItemsSource = targets;

            // Se nenhum jogo foi escolhido ainda ou o escolhido saiu, seleciona o 1º vinculado ou Valorant
            if (!targets.Any(t => t.Key.Equals(_selectedQuickStretchGameKey, StringComparison.OrdinalIgnoreCase)))
            {
                _selectedQuickStretchGameKey = targets.FirstOrDefault()?.Key ?? "__all__";
            }
            QuickStretchGameCombo.SelectedValue = _selectedQuickStretchGameKey;

            QuickStretchResCombo.ItemsSource = _displayModes;
            string bound = GetCurrentBoundStretchForTarget(_selectedQuickStretchGameKey);
            if (!string.IsNullOrWhiteSpace(bound) && _displayModes.Any(m => m.Key.Equals(bound, StringComparison.OrdinalIgnoreCase)))
            {
                _selectedQuickStretchResKey = bound;
            }
            else if (string.IsNullOrWhiteSpace(_selectedQuickStretchResKey) ||
                     !_displayModes.Any(m => m.Key.Equals(_selectedQuickStretchResKey, StringComparison.OrdinalIgnoreCase)))
            {
                var pref = _displayModes.FirstOrDefault(m => m.Width == 1440 && m.Height == 1080)
                    ?? _displayModes.FirstOrDefault(m => m.Width == 1280 && m.Height == 960)
                    ?? _displayModes.FirstOrDefault();
                _selectedQuickStretchResKey = pref?.Key ?? "";
            }
            if (!string.IsNullOrEmpty(_selectedQuickStretchResKey))
            {
                QuickStretchResCombo.SelectedValue = _selectedQuickStretchResKey;
            }
        }
        finally
        {
            _suppressStretchComboEvents = false;
        }
    }

    private static string GetFriendlyGameName(string processName) => processName switch
    {
        "__all__" => "Todos os jogos FPS",
        "VALORANT-Win64-Shipping" or "VALORANT" => "Valorant",
        "cs2" => "CS2",
        "FortniteClient-Win64-Shipping" => "Fortnite",
        "r5apex" => "Apex Legends",
        "RainbowSix" => "Rainbow Six",
        "Overwatch" => "Overwatch 2",
        "League of Legends" => "League of Legends",
        "RocketLeague" => "Rocket League",
        "TslGame" => "PUBG",
        _ => processName
    };

    private string GetCurrentBoundStretchForTarget(string target)
    {
        if (target == "__all__")
            return _settings.Settings.DefaultAutoStretchResolution ?? "";
        return _settings.Settings.GameProfiles.TryGetValue(target, out var prof)
            ? prof.StretchResolution
            : "";
    }

    private void UpdateQuickStretchButtonUi()
    {
        CurrentDisplayModeText.Text = $"Tela atual: {DisplayStretchService.GetCurrentModeLabel()}";

        var activeEntries = new List<string>();
        if (!string.IsNullOrWhiteSpace(_settings.Settings.DefaultAutoStretchResolution))
            activeEntries.Add($"Todos ({_settings.Settings.DefaultAutoStretchResolution})");
        foreach (var kv in _settings.Settings.GameProfiles)
        {
            if (!string.IsNullOrWhiteSpace(kv.Value.StretchResolution))
                activeEntries.Add($"{GetFriendlyGameName(kv.Key)} ({kv.Value.StretchResolution})");
        }

        if (activeEntries.Count > 0)
        {
            ActiveAutoStretchSummaryText.Text = $"✓ Auto-Stretch ativo: {string.Join(", ", activeEntries)}";
            ActiveAutoStretchSummaryText.Foreground = EmeraldBrush;
            StretchAccordionDot.Fill = EmeraldBrush;
            StretchAccordionStatusText.Text = DisplayStretchService.IsStretched
                ? $"Esticado agora · {DisplayStretchService.ActiveStretchLabel}"
                : $"Ativo · {activeEntries[0]}{(activeEntries.Count > 1 ? $" (+{activeEntries.Count - 1})" : "")}";
            StretchAccordionStatusText.Foreground = SecondaryTextBrush;
        }
        else
        {
            ActiveAutoStretchSummaryText.Text = "Nenhum jogo vinculado ainda — escolha o jogo, a resolução e clique em Ativar.";
            ActiveAutoStretchSummaryText.Foreground = AmberBrush;
            StretchAccordionDot.Fill = DisplayStretchService.IsStretched ? EmeraldBrush : InactiveDotBrush;
            StretchAccordionStatusText.Text = DisplayStretchService.IsStretched
                ? $"Esticado agora · {DisplayStretchService.ActiveStretchLabel}"
                : "Inativo · Padrão do monitor";
            StretchAccordionStatusText.Foreground = MutedTextBrush;
        }

        if (_displayModes.Count == 0)
        {
            QuickStretchTestBtn.IsEnabled = false;
            QuickStretchBindBtn.IsEnabled = false;
            return;
        }

        var mode = _displayModes.FirstOrDefault(m => m.Key.Equals(_selectedQuickStretchResKey, StringComparison.OrdinalIgnoreCase))
            ?? _displayModes[0];
        _selectedQuickStretchResKey = mode.Key;
        QuickStretchTestBtn.IsEnabled = true;
        QuickStretchBindBtn.IsEnabled = true;

        string boundKey = GetCurrentBoundStretchForTarget(_selectedQuickStretchGameKey);
        if (string.IsNullOrWhiteSpace(boundKey))
        {
            QuickStretchBindBtn.Content = "Ativar";
            QuickStretchBindBtn.Background = CreateFrozenBrush(_theme.Accent);
            QuickStretchBindBtn.Foreground = AccentForegroundBrush();
        }
        else if (boundKey.Equals(mode.Key, StringComparison.OrdinalIgnoreCase))
        {
            QuickStretchBindBtn.Content = "Desativar";
            QuickStretchBindBtn.Background = EmeraldBrush;
            QuickStretchBindBtn.Foreground = Brushes.White;
        }
        else
        {
            QuickStretchBindBtn.Content = "Atualizar";
            QuickStretchBindBtn.Background = CreateFrozenBrush(_theme.Accent);
            QuickStretchBindBtn.Foreground = AccentForegroundBrush();
        }

        RefreshStretchReadinessUi(forceShow: false);
        RenderStretchPresets();
    }

    private void RenderStretchPresets()
    {
        StretchPresetsGrid.Children.Clear();
        if (_stretchPresets.Count == 0)
            _stretchPresets = DisplayStretchService.GetRecommendedPresets(_displayModes);

        string boundKey = GetCurrentBoundStretchForTarget(_selectedQuickStretchGameKey);

        foreach (var preset in _stretchPresets)
        {
            bool isSelected = preset.IsNative
                ? string.IsNullOrWhiteSpace(boundKey)
                : boundKey.Equals(preset.ModeKey, StringComparison.OrdinalIgnoreCase);

            var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left };
            stack.Children.Add(new TextBlock
            {
                Text = isSelected ? $"✓ {preset.Title}" : preset.Title,
                Foreground = isSelected ? EmeraldBrush : PrimaryTextBrush,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 9.8,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            stack.Children.Add(new TextBlock
            {
                Text = preset.Subtitle,
                Foreground = SecondaryTextBrush,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 8.8,
                Margin = new Thickness(0, 1, 0, 0)
            });

            var btn = new Button
            {
                Content = stack,
                Style = (Style)FindResource("PillButtonStyle"),
                Background = isSelected
                    ? CreateFrozenBrush(Color.FromArgb(52, 16, 185, 129))
                    : CreateFrozenBrush(Color.FromArgb(30, 255, 255, 255)),
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(8, 5, 8, 5),
                Margin = new Thickness(2),
                ToolTip = preset.IsNative
                    ? "Desativa o esticado automático para este jogo (mantém tela normal)"
                    : $"Ativa {preset.Width}×{preset.Height} @ {preset.RefreshHz} Hz automaticamente ao abrir o jogo"
            };
            var captured = preset;
            btn.Click += (_, _) => ApplyStretchPreset(captured);
            StretchPresetsGrid.Children.Add(btn);
        }
    }

    private void ApplyStretchPreset(StretchPreset preset)
    {
        string target = string.IsNullOrWhiteSpace(_selectedQuickStretchGameKey) ? "__all__" : _selectedQuickStretchGameKey;
        string targetModeKey = preset.IsNative ? "" : preset.ModeKey;

        if (target == "__all__")
        {
            _settings.Settings.DefaultAutoStretchResolution = targetModeKey;
        }
        else
        {
            if (!_settings.Settings.GameProfiles.TryGetValue(target, out var prof))
            {
                prof = new GameProfile
                {
                    CloseBloatApps = _settings.Settings.GameModeCloseBloatApps,
                    BoostPriority = _settings.Settings.GameModeBoostPriority,
                    UseHighResTimer = _settings.Settings.AdvancedHighPrecisionTimer
                };
            }
            prof.StretchResolution = targetModeKey;
            _settings.Settings.GameProfiles[target] = prof;
        }

        if (!string.IsNullOrWhiteSpace(targetModeKey))
        {
            _selectedQuickStretchResKey = targetModeKey;
            _suppressStretchComboEvents = true;
            try { QuickStretchResCombo.SelectedValue = targetModeKey; }
            finally { _suppressStretchComboEvents = false; }
        }

        _manualNativeOverrideGame = null;
        _settings.SaveSettings();
        PopulateStretchCombos();
        UpdateQuickStretchButtonUi();
        if (_activeTab == "aim") RecalculateSensitivityUi();

        string friendly = GetFriendlyGameName(target);
        if (preset.IsNative)
        {
            if (DisplayStretchService.IsStretched &&
                (target == "__all__" || string.Equals(_autoStretchedForGame, target, StringComparison.OrdinalIgnoreCase)))
            {
                _autoStretchedForGame = null;
                DisplayStretchService.RestoreNativeResolution();
                UpdateQuickStretchButtonUi();
            }
            ActivityLogService.Record("Auto-Stretch", $"{friendly}: Nativa (Auto-Stretch desativado)");
            _osd.ShowNotification("\uE7F4", $"Auto-Stretch desativado ({friendly})", "Monitor manterá a resolução nativa", OsdTone.Warning);
            return;
        }

        ActivityLogService.Record("Auto-Stretch", $"{friendly}: {preset.Title} ({preset.Width}×{preset.Height}@{preset.RefreshHz})");
        var runningProcs = SystemHealthService.GetRunningProcessNamesFast();
        var (matchedGame, _, stretchKey) = _gameMode.ResolveStretchTarget(runningProcs);
        if (!string.IsNullOrEmpty(matchedGame) && !string.IsNullOrEmpty(stretchKey))
        {
            var (ok, msg) = DisplayStretchService.ApplyStretchMode(stretchKey);
            if (ok)
            {
                _autoStretchedForGame = matchedGame;
                UpdateQuickStretchButtonUi();
                _osd.ShowNotification("\uE7F4", $"Mudando resolução → {DisplayStretchService.ActiveStretchLabel}", $"Aplicado para {GetFriendlyGameName(matchedGame)} em execução", OsdTone.Stretch);
                return;
            }
            StretchReadinessBox.Visibility = Visibility.Visible;
            StretchReadinessText.Text = $"⚠️ {msg}";
            StretchReadinessText.Foreground = AmberBrush;
            _osd.ShowNotification("\uE7BA", "Não foi possível aplicar resolução", msg, OsdTone.Warning);
            return;
        }

        RefreshStretchReadinessUi(forceShow: true);
        _osd.ShowNotification("\uE7F4", $"Auto-Stretch salvo ({friendly})", $"Iniciará em {preset.Width}×{preset.Height} @ {preset.RefreshHz} Hz ao abrir o jogo", OsdTone.Stretch);
    }

    private void ToggleCustomResBtn_Click(object sender, RoutedEventArgs e)
    {
        bool show = CustomStretchRow.Visibility != Visibility.Visible;
        CustomStretchRow.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        ToggleCustomResBtn.Content = show ? "Fechar" : "Outra...";
    }

    private void ToggleStretchManualHotkey()
    {
        if (DisplayStretchService.IsStretched)
        {
            if (!string.IsNullOrEmpty(_autoStretchedForGame))
                _manualNativeOverrideGame = _autoStretchedForGame;
            _autoStretchedForGame = null;
            var (ok, msg) = DisplayStretchService.RestoreNativeResolution();
            UpdateQuickStretchButtonUi();
            if (ok) ActivityLogService.Record("Auto-Stretch", msg);
            _osd.ShowNotification(
                "\uE7F4",
                ok ? "Resolução nativa restaurada" : "Falha ao restaurar resolução",
                ok ? DisplayStretchService.GetCurrentModeLabel() : msg,
                ok ? OsdTone.Stretch : OsdTone.Warning);
            return;
        }

        var runningProcs = SystemHealthService.GetRunningProcessNamesFast();
        var (matchedGame, _, stretchKey) = _gameMode.ResolveStretchTarget(runningProcs);
        if (string.IsNullOrWhiteSpace(stretchKey))
        {
            stretchKey = GetCurrentBoundStretchForTarget(_selectedQuickStretchGameKey);
        }
        if (string.IsNullOrWhiteSpace(stretchKey))
        {
            stretchKey = _selectedQuickStretchResKey;
        }
        if (string.IsNullOrWhiteSpace(stretchKey))
        {
            _osd.ShowNotification("\uE7BA", "Nenhuma resolução configurada", "Escolha um preset na aba Turbo primeiro.", OsdTone.Warning);
            return;
        }

        var (applyOk, applyMsg) = DisplayStretchService.ApplyStretchMode(stretchKey);
        if (applyOk)
        {
            _manualNativeOverrideGame = null;
            _autoStretchedForGame = matchedGame;
            UpdateQuickStretchButtonUi();
            ActivityLogService.Record("Auto-Stretch", applyMsg);
            _osd.ShowNotification(
                "\uE7F4",
                $"Mudando resolução → {DisplayStretchService.ActiveStretchLabel}",
                string.IsNullOrEmpty(matchedGame) ? "Atalho manual • Pressione novamente para nativa" : $"Ativo para {GetFriendlyGameName(matchedGame)}",
                OsdTone.Stretch);
        }
        else
        {
            _osd.ShowNotification("\uE7BA", "Não foi possível esticar tela", applyMsg, OsdTone.Warning);
        }
    }

    private void QuickStretchGameCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressStretchComboEvents) return;
        if (QuickStretchGameCombo.SelectedValue is string key && !string.IsNullOrWhiteSpace(key))
        {
            _selectedQuickStretchGameKey = key;
            string bound = GetCurrentBoundStretchForTarget(key);
            if (!string.IsNullOrWhiteSpace(bound) && _displayModes.Any(m => m.Key.Equals(bound, StringComparison.OrdinalIgnoreCase)))
            {
                _suppressStretchComboEvents = true;
                try
                {
                    _selectedQuickStretchResKey = bound;
                    QuickStretchResCombo.SelectedValue = bound;
                }
                finally { _suppressStretchComboEvents = false; }
            }
            UpdateQuickStretchButtonUi();
        }
    }

    private void QuickStretchResCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressStretchComboEvents) return;
        if (QuickStretchResCombo.SelectedValue is string key && !string.IsNullOrWhiteSpace(key))
        {
            _selectedQuickStretchResKey = key;
            UpdateQuickStretchButtonUi();
        }
    }

    private void CheckStretchReadyBtn_Click(object sender, RoutedEventArgs e)
    {
        var report = RefreshStretchReadinessUi(forceShow: true);
        _osd.ShowMessage(report.AllOk ? "\uE73E" : "\uE7BA", report.Summary);
    }

    private StretchReadinessReport RefreshStretchReadinessUi(bool forceShow)
    {
        string bound = GetCurrentBoundStretchForTarget(_selectedQuickStretchGameKey);
        var report = DisplayStretchService.CheckStretchReadiness(_selectedQuickStretchGameKey, bound, _selectedQuickStretchResKey);

        bool hasAlert = !string.IsNullOrWhiteSpace(bound) && !report.AllOk;
        if (forceShow || hasAlert)
        {
            StretchReadinessBox.Visibility = Visibility.Visible;
            StretchReadinessText.Text = report.Details;
            StretchReadinessText.Foreground = report.AllOk ? EmeraldBrush : AmberBrush;
        }
        else
        {
            StretchReadinessBox.Visibility = Visibility.Collapsed;
        }

        return report;
    }

    private void QuickStretchBindBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_displayModes.Count == 0) return;

        string target = string.IsNullOrWhiteSpace(_selectedQuickStretchGameKey) ? "__all__" : _selectedQuickStretchGameKey;
        var mode = _displayModes.FirstOrDefault(m => m.Key.Equals(_selectedQuickStretchResKey, StringComparison.OrdinalIgnoreCase))
            ?? _displayModes[0];
        string currentBound = GetCurrentBoundStretchForTarget(target);
        bool disabling = currentBound.Equals(mode.Key, StringComparison.OrdinalIgnoreCase);

        if (target == "__all__")
        {
            _settings.Settings.DefaultAutoStretchResolution = disabling ? "" : mode.Key;
        }
        else
        {
            if (!_settings.Settings.GameProfiles.TryGetValue(target, out var prof))
            {
                prof = new GameProfile
                {
                    CloseBloatApps = _settings.Settings.GameModeCloseBloatApps,
                    BoostPriority = _settings.Settings.GameModeBoostPriority,
                    UseHighResTimer = _settings.Settings.AdvancedHighPrecisionTimer
                };
            }
            prof.StretchResolution = disabling ? "" : mode.Key;
            _settings.Settings.GameProfiles[target] = prof;
        }

        _manualNativeOverrideGame = null;
        _settings.SaveSettings();
        PopulateStretchCombos();
        UpdateQuickStretchButtonUi();

        string friendly = GetFriendlyGameName(target);
        if (disabling)
        {
            if (DisplayStretchService.IsStretched &&
                (target == "__all__" || string.Equals(_autoStretchedForGame, target, StringComparison.OrdinalIgnoreCase)))
            {
                _autoStretchedForGame = null;
                DisplayStretchService.RestoreNativeResolution();
                UpdateQuickStretchButtonUi();
            }
            ActivityLogService.Record("Auto-Stretch", $"Desativado para {friendly}");
            _osd.ShowMessage("\uE7F4", $"Auto-Stretch desativado ({friendly})");
        }
        else
        {
            ActivityLogService.Record("Auto-Stretch", $"Ativado para {friendly}: {mode.DisplayLabel}");
            var runningProcs = SystemHealthService.GetRunningProcessNamesFast();
            var (matchedGame, _, stretchKey) = _gameMode.ResolveStretchTarget(runningProcs);
            if (!string.IsNullOrEmpty(matchedGame) && !string.IsNullOrEmpty(stretchKey))
            {
                var (ok, msg) = DisplayStretchService.ApplyStretchMode(stretchKey);
                if (ok)
                {
                    _autoStretchedForGame = matchedGame;
                    UpdateQuickStretchButtonUi();
                    _osd.ShowMessage("\uE7F4", $"Auto-Stretch aplicado agora: {DisplayStretchService.ActiveStretchLabel}");
                    return;
                }
                StretchReadinessBox.Visibility = Visibility.Visible;
                StretchReadinessText.Text = $"⚠️ {msg}";
                StretchReadinessText.Foreground = AmberBrush;
                _osd.ShowMessage("\uE7BA", msg);
                return;
            }
            RefreshStretchReadinessUi(forceShow: true);
            _osd.ShowMessage("\uE73E", $"Auto-Stretch salvo para {friendly} ({mode.Width}×{mode.Height})!");
        }
    }

    private void QuickStretchTestBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_displayModes.Count == 0) return;
        var mode = _displayModes.FirstOrDefault(m => m.Key.Equals(_selectedQuickStretchResKey, StringComparison.OrdinalIgnoreCase))
            ?? _displayModes[0];
        StartStretchTest10s(mode.Key, keepIfConfirmed: true);
    }

    private void RestoreNativeResBtn_Click(object sender, RoutedEventArgs e)
        => RestoreNativeResolutionAction();

    private void RestoreNativeResolutionAction()
    {
        _stretchTestTimer.Stop();
        _isStretchTesting = false;
        if (!string.IsNullOrEmpty(_autoStretchedForGame))
        {
            _manualNativeOverrideGame = _autoStretchedForGame;
            _autoStretchedForGame = null;
        }
        var (ok, msg) = DisplayStretchService.RestoreNativeResolution();
        if (DisplayVibranceService.IsBoosted)
        {
            _autoVibrancedForGame = null;
            DisplayVibranceService.RestoreOriginalVibrance();
            SyncVibranceUi();
        }
        UpdateQuickStretchButtonUi();
        if (ok) ActivityLogService.Record("Resolução", msg);
        _osd.ShowNotification(
            ok ? "\uE7F4" : "\uE7BA",
            ok ? "Resolução e cores padrão restauradas" : "Falha ao restaurar resolução",
            ok ? DisplayStretchService.GetCurrentModeLabel() : msg,
            ok ? OsdTone.Stretch : OsdTone.Warning);
    }

    private void StartStretchTest10s(string modeKey, bool keepIfConfirmed)
    {
        var (ok, msg) = DisplayStretchService.ApplyStretchMode(modeKey);
        if (!ok)
        {
            StretchReadinessBox.Visibility = Visibility.Visible;
            StretchReadinessText.Text = $"⚠️ Falha ao testar: {msg}";
            StretchReadinessText.Foreground = AmberBrush;
            _osd.ShowMessage("\uE7BA", msg);
            return;
        }

        UpdateQuickStretchButtonUi();
        StretchReadinessBox.Visibility = Visibility.Visible;
        StretchReadinessText.Text = $"✓ Teste aplicado na tela: {DisplayStretchService.ActiveStretchLabel}. Confirme no modal ou aguarde 10s.";
        StretchReadinessText.Foreground = EmeraldBrush;
        _isStretchTesting = true;
        _stretchTestSecondsLeft = 10;

        ShowCustomConfirmModal(
            title: $"Teste Seguro: {DisplayStretchService.ActiveStretchLabel}",
            badges: "Reversão automática em 10s  •  Sem risco de tela preta",
            whatItDoes: keepIfConfirmed
                ? "A resolução esticada está aplicada temporariamente agora. Se ficar boa no seu monitor, clique em 'Manter' (ou 'Cancelar' para voltar à nativa)."
                : "Testando a resolução configurada para este jogo. Clique em 'Aprovar e Voltar' para salvar e devolver sua área de trabalho à resolução nativa.",
            benefits: "• A resolução é aplicada 1 única vez quando o jogo abre e restaurada automaticamente ao fechar (Alt+Tab instantâneo em Janela Sem Borda).",
            drawbacks: "• Se a imagem ficar fora de escala ou com barras pretas, aguarde a contagem ou clique em Cancelar — o Zefir reverte sozinho. Confira também o Guia NVIDIA/AMD.",
            confirmLabel: keepIfConfirmed ? "Manter (10s)" : "Ficou ótimo! (10s)",
            onConfirmAsync: () =>
            {
                _stretchTestTimer.Stop();
                _isStretchTesting = false;
                if (!keepIfConfirmed)
                {
                    DisplayStretchService.RestoreNativeResolution();
                    UpdateQuickStretchButtonUi();
                    _osd.ShowMessage("\uE73E", "Resolução esticada aprovada para o jogo!");
                }
                else
                {
                    ActivityLogService.Record("Resolução", $"Auto-Stretch aplicado manualmente ({DisplayStretchService.ActiveStretchLabel})");
                    _osd.ShowMessage("\uE7F4", $"Esticada ativa: {DisplayStretchService.ActiveStretchLabel}");
                }
                return Task.CompletedTask;
            });

        _stretchTestTimer.Start();
    }

    private void OnStretchTestTimerTick(object? sender, EventArgs e)
    {
        if (!_isStretchTesting)
        {
            _stretchTestTimer.Stop();
            return;
        }

        _stretchTestSecondsLeft--;
        if (_stretchTestSecondsLeft <= 0)
        {
            CancelStretchTestAndRevert();
        }
        else
        {
            AdvModalBadgesText.Text = $"Reversão automática em {_stretchTestSecondsLeft}s  •  Sem risco de tela preta";
        }
    }

    private void CancelStretchTestAndRevert()
    {
        _stretchTestTimer.Stop();
        if (!_isStretchTesting) return;
        _isStretchTesting = false;
        CloseAdvancedWarningModal();
        DisplayStretchService.RestoreNativeResolution();
        UpdateQuickStretchButtonUi();
        _osd.ShowMessage("\uE777", "Teste encerrado — resolução nativa restaurada");
    }

    private async void SaveSetupSnapshotBtn_Click(object sender, RoutedEventArgs e)
    {
        SaveSetupSnapshotBtn.IsEnabled = false;
        try
        {
            var snap = await Task.Run(SetupGuardianService.CaptureCurrentSnapshot);
            _settings.Settings.SavedSetupSnapshot = snap;
            _settings.SaveSettings();
            _currentDrifts.Clear();
            SetupDriftBanner.Visibility = Visibility.Collapsed;
            SetupDriftListPanel.Visibility = Visibility.Collapsed;
            SetupGuardianStatusText.Text =
                $"Setup Ideal salvo em {snap.SavedAtUtc.ToLocalTime():dd/MM HH:mm} (Monitor {snap.MonitorHz} Hz).";
            ActivityLogService.Record("Guardião", $"Snapshot do Setup Ideal salvo (Monitor {snap.MonitorHz} Hz)");
            _osd.ShowMessage("\uE73E", "Setup Ideal salvo no Guardião!");
        }
        finally
        {
            SaveSetupSnapshotBtn.IsEnabled = true;
        }
    }

    private async void CheckSetupDriftBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_settings.Settings.SavedSetupSnapshot == null)
        {
            _osd.ShowMessage("\uE7BA", "Clique em 'Salvar Ideal' primeiro para criar seu snapshot.");
            return;
        }

        CheckSetupDriftBtn.IsEnabled = false;
        try
        {
            var drifts = await Task.Run(() => SetupGuardianService.CheckForDrift(_settings.Settings.SavedSetupSnapshot));
            RenderSetupDrifts(drifts, showBanner: drifts.Count > 0);
            if (drifts.Count == 0)
            {
                SetupGuardianStatusText.Text = "✓ Tudo intacto! Nenhuma atualização do Windows alterou seu Setup Ideal.";
                _osd.ShowMessage("\uE73E", "Setup Ideal 100% intacto!");
            }
        }
        finally
        {
            CheckSetupDriftBtn.IsEnabled = true;
        }
    }

    private void RenderSetupDrifts(List<SetupDriftItem> drifts, bool showBanner)
    {
        _currentDrifts = drifts;
        SetupDriftListPanel.Children.Clear();

        if (drifts.Count == 0)
        {
            SetupDriftBanner.Visibility = Visibility.Collapsed;
            SetupDriftListPanel.Visibility = Visibility.Collapsed;
            return;
        }

        SetupDriftBannerText.Text = $"⚠️ O Windows alterou {drifts.Count} ajuste(s) do seu Setup Ideal.";
        SetupDriftBanner.Visibility = showBanner ? Visibility.Visible : Visibility.Collapsed;
        SetupGuardianStatusText.Text = $"Atenção: {drifts.Count} diferença(s) detectada(s) em relação ao seu Setup Ideal:";
        SetupDriftListPanel.Visibility = Visibility.Visible;

        foreach (var d in drifts)
        {
            SetupDriftListPanel.Children.Add(new TextBlock
            {
                Text = $"• {d.Title}: {d.Detail}",
                Foreground = AmberBrush,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 9.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 3)
            });
        }
    }

    private async void RestoreSetupDriftBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_currentDrifts.Count == 0) return;
        var driftsCopy = _currentDrifts.ToList();
        var (fixedCount, skipped) = await Task.Run(() =>
            SetupGuardianService.RestoreAutoFixableDrifts(driftsCopy, _settings, _gameMode.IsActive));

        if (_settings.Settings.SavedSetupSnapshot != null)
        {
            var remaining = await Task.Run(() => SetupGuardianService.CheckForDrift(_settings.Settings.SavedSetupSnapshot));
            RenderSetupDrifts(remaining, showBanner: remaining.Count > 0);
        }

        string msg = fixedCount > 0
            ? $"{fixedCount} configuração(ões) restaurada(s)!"
            : (skipped > 0 ? "Ajustes restantes exigem Modo Admin ou alteração manual no Monitor (Hz)." : "Nenhuma alteração pendente.");
        if (fixedCount > 0) ActivityLogService.Record("Guardião", msg);
        _osd.ShowMessage(fixedCount > 0 ? "\uE73E" : "\uE7BA", msg);
    }

    private async void ToggleGameModeBtn_Click(object sender, RoutedEventArgs e)
        => await ToggleGameModeAsync();

    private async Task ToggleGameModeAsync()
    {
        ToggleGameModeBtn.IsEnabled = false;
        try
        {
            if (!_gameMode.IsActive)
            {
                var res = await Task.Run(() => _gameMode.Activate(automatic: false));
                if (_settings.Settings.EnableForensicBlackBox)
                    _forensics.StartSession(res.BoostedGameName ?? "Modo Game", _settings.Settings.WatchedGameProcesses);
                UpdateGameModeUi();
                UpdateHealthUi();
                string details = BuildGameModeServicesSubtitle(res);
                GameModeSummaryText.Text = $"Turbo ativo: {details}.";
                ActivityLogService.Record("Modo Game", $"Ativado ({details})");
                string title = string.IsNullOrEmpty(res.BoostedGameName)
                    ? "Modo Game ATIVO"
                    : $"Modo Game ATIVO ({GetFriendlyGameName(res.BoostedGameName)})";
                _osd.ShowNotification("\uE7FC", title, details, OsdTone.Success);
            }
            else
            {
                var report = _forensics.StopSession(saveReport: true);
                var res = await Task.Run(() => _gameMode.Deactivate());
                UpdateGameModeUi();
                UpdateHealthUi();
                if (report != null) ShowPostMatchReport(report);
                GameModeSummaryText.Text = $"Modo Game encerrado. Plano restaurado para {res.PowerPlanLabel}.";
                ActivityLogService.Record("Modo Game", $"Desativado — plano restaurado ({res.PowerPlanLabel})");
                _osd.ShowNotification("\uE7FC", "Modo Game DESATIVADO", $"Plano restaurado: {res.PowerPlanLabel}", OsdTone.Warning);
            }
        }
        finally
        {
            ToggleGameModeBtn.IsEnabled = true;
        }
    }

    private void UpdateStandbyGuardUi()
    {
        bool enabled = _settings.Settings.AutoStandbyPurgeEnabled;
        double gb = _settings.Settings.AutoStandbyThresholdMb / 1024.0;
        StandbyGuardBtn.Content = enabled
            ? $"Auto-ISLC: ON (< {gb:0.#} GB)"
            : "Auto-ISLC: OFF";
        StandbyGuardBtn.Background = enabled
            ? CreateFrozenBrush(Color.FromArgb(62, 16, 185, 129))
            : CreateFrozenBrush(Color.FromArgb(30, 255, 255, 255));
    }

    private void StandbyGuardBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_settings.Settings.AutoStandbyPurgeEnabled)
        {
            _settings.Settings.AutoStandbyPurgeEnabled = false;
            _settings.SaveSettings();
            UpdateStandbyGuardUi();
            if (_advancedSectionExpanded) RefreshAdvancedTweaksList();
            ActivityLogService.Record("Auto-ISLC", "Guardião Automático de RAM Standby desativado");
            _osd.ShowNotification("\uE950", "Auto-ISLC (Standby Guard) DESATIVADO", "Purga automática de memória Standby desligada", OsdTone.Warning);
            return;
        }

        if (!WindowsThemeService.IsRunningAsAdmin())
        {
            _osd.ShowNotification("\uE72E", "Requer Modo Administrador", "Clique no escudo no topo do Zefir para ativar o Auto-ISLC", OsdTone.Warning);
            return;
        }

        double gb = _settings.Settings.AutoStandbyThresholdMb / 1024.0;
        ShowCustomConfirmModal(
            title: "Auto-ISLC: Guardião Automático de RAM Standby",
            badges: "0% risco anti-ban  •  100% automático  •  API nativa do Windows",
            whatItDoes: $"Durante jogos ou Modo Game, monitora sua RAM física livre e purga automaticamente o cache Standby ocioso do Windows sempre que a memória livre cair abaixo de {gb:0.#} GB (com intervalo mínimo de 2 min).",
            benefits: "• Reduz micro-travadas e melhora 1% lows em partidas longas sem precisar clicar em nenhum botão manual.\n• 0% risco anti-cheat: jamais abre handle nem mexe na memória do jogo — atua apenas na lista Standby ociosa do Windows.",
            drawbacks: "• Requer Modo Administrador (privilégio SeProfileSingleProcessPrivilege).\n• Arquivos em cache ocioso fora do jogo serão recarregados do SSD quando você reabrir outros apps depois.",
            confirmLabel: "Ativar Auto-ISLC",
            onConfirmAsync: () =>
            {
                _settings.Settings.AutoStandbyPurgeEnabled = true;
                _settings.SaveSettings();
                UpdateStandbyGuardUi();
                if (_advancedSectionExpanded) RefreshAdvancedTweaksList();
                ActivityLogService.Record("Auto-ISLC", $"Ativado automaticamente (< {gb:0.#} GB livres)");
                _osd.ShowNotification("\uE950", "Auto-ISLC (Standby Guard) ATIVADO", $"Purga automática abaixo de {gb:0.#} GB livres durante jogos", OsdTone.Success);
                return Task.CompletedTask;
            });
    }

    // ==================== SATURAÇÃO DE CORES / AUTO-VIBRANCE (PRO CATALOG) ====================

    private void InitializeVibranceUi()
    {
        _suppressVibranceComboEvents = true;
        try
        {
            VibranceProCombo.ItemsSource = DisplayVibranceService.ProCatalog;
            var backend = DisplayVibranceService.DetectGpuBackend();
            VibranceGpuBadgeText.Text = backend switch
            {
                VibranceGpuBackend.Nvidia => "NVIDIA",
                VibranceGpuBackend.Amd => "AMD",
                _ => "Sem GPU dedicada"
            };
            VibranceGpuBadgeText.Foreground = backend == VibranceGpuBackend.None ? AmberBrush : EmeraldBrush;
        }
        finally
        {
            _suppressVibranceComboEvents = false;
        }
        SyncVibranceUi();
    }

    private void SyncVibranceUi()
    {
        _suppressVibranceComboEvents = true;
        try
        {
            var s = _settings.Settings;
            int pct = Math.Clamp(s.AutoVibrancePercent, 50, 100);
            AutoVibranceCheck.IsChecked = s.AutoVibranceEnabled;
            VibrancePercentText.Text = $"{pct}%";

            var match = DisplayVibranceService.FindPresetByPercent(pct);
            if (match != null)
            {
                VibranceProCombo.SelectedValue = match.Percent;
                VibrancePresetDescText.Text = match.Description;
            }
            else
            {
                VibranceProCombo.SelectedIndex = -1;
                VibrancePresetDescText.Text = $"Saturação personalizada ({pct}%) • Aplicada via driver oficial da GPU ao abrir jogos.";
            }

            VibrancePreviewBtn.Content = DisplayVibranceService.IsBoosted
                ? "Restaurar (50%)"
                : "Testar agora";

            bool vibActive = s.AutoVibranceEnabled || DisplayVibranceService.IsBoosted;
            VibranceAccordionDot.Fill = vibActive ? EmeraldBrush : InactiveDotBrush;
            string presetTag = match != null ? match.Name : "Personalizado";
            if (DisplayVibranceService.IsBoosted)
            {
                VibranceAccordionStatusText.Text = $"Aplicado agora · {pct}% ({presetTag})";
                VibranceAccordionStatusText.Foreground = SecondaryTextBrush;
            }
            else if (s.AutoVibranceEnabled)
            {
                VibranceAccordionStatusText.Text = $"Ativo em jogos · {pct}% ({presetTag})";
                VibranceAccordionStatusText.Foreground = SecondaryTextBrush;
            }
            else
            {
                VibranceAccordionStatusText.Text = $"Inativo · {pct}% ({presetTag})";
                VibranceAccordionStatusText.Foreground = MutedTextBrush;
            }
        }
        finally
        {
            _suppressVibranceComboEvents = false;
        }
    }

    private void AutoVibranceCheck_Click(object sender, RoutedEventArgs e)
    {
        bool enable = AutoVibranceCheck.IsChecked == true;
        if (enable && DisplayVibranceService.DetectGpuBackend() == VibranceGpuBackend.None)
        {
            AutoVibranceCheck.IsChecked = false;
            _osd.ShowNotification("\uE7BA", "GPU NVIDIA/AMD não detectada", "Auto-Vibrance nativo requer driver NVIDIA ou AMD Adrenalin.", OsdTone.Warning);
            return;
        }

        _settings.Settings.AutoVibranceEnabled = enable;
        _settings.SaveSettings();

        if (!enable)
        {
            _autoVibrancedForGame = null;
            if (DisplayVibranceService.IsBoosted)
            {
                DisplayVibranceService.RestoreOriginalVibrance();
            }
            SyncVibranceUi();
            _osd.ShowNotification("\uE790", "Auto-Vibrance DESATIVADO", "Cores padrão do monitor mantidas", OsdTone.Warning);
            return;
        }

        int pct = _settings.Settings.AutoVibrancePercent;
        var runningProcs = SystemHealthService.GetRunningProcessNamesFast();
        string? vibGame = FindRunningGameForAudio(runningProcs, _gameMode.FindRunningWatchedGame(runningProcs));
        if (!string.IsNullOrEmpty(vibGame) && pct > 50)
        {
            var (ok, msg) = DisplayVibranceService.ApplyVibrancePercent(pct, markAsBoosted: true);
            if (ok)
            {
                _autoVibrancedForGame = vibGame;
                SyncVibranceUi();
                ActivityLogService.Record("Auto-Vibrance", $"{GetFriendlyGameName(vibGame)}: {pct}%");
                _osd.ShowNotification("\uE790", $"Cores vivas ({pct}%) — {GetFriendlyGameName(vibGame)}", "Auto-Vibrance ativado agora • Restaura ao fechar", OsdTone.Stretch);
                return;
            }
            _osd.ShowNotification("\uE7BA", "Falha ao aplicar saturação", msg, OsdTone.Warning);
            return;
        }

        _osd.ShowNotification("\uE790", $"Auto-Vibrance ATIVADO ({pct}%)", "Aplicará cores vivas ao abrir seus jogos", OsdTone.Stretch);
    }

    private void VibranceProCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressVibranceComboEvents) return;
        if (VibranceProCombo.SelectedItem is VibranceProPreset preset)
        {
            ApplyVibranceSelection(preset.Percent, preset.Name);
        }
    }

    private void VibranceMinusBtn_Click(object sender, RoutedEventArgs e)
        => ApplyVibranceSelection(Math.Clamp(_settings.Settings.AutoVibrancePercent - 5, 50, 100), null);

    private void VibrancePlusBtn_Click(object sender, RoutedEventArgs e)
        => ApplyVibranceSelection(Math.Clamp(_settings.Settings.AutoVibrancePercent + 5, 50, 100), null);

    private void ApplyVibranceSelection(int percent, string? presetLabel)
    {
        _settings.Settings.AutoVibrancePercent = Math.Clamp(percent, 50, 100);
        _settings.SaveSettings();

        // Se já estiver com preview ou jogo com vibrance ativo, atualiza ao vivo na hora!
        if (DisplayVibranceService.IsBoosted)
        {
            if (percent <= 50)
            {
                DisplayVibranceService.RestoreOriginalVibrance();
            }
            else
            {
                DisplayVibranceService.ApplyVibrancePercent(percent, markAsBoosted: true);
            }
        }

        SyncVibranceUi();
        string title = string.IsNullOrWhiteSpace(presetLabel)
            ? $"Saturação definida: {percent}%"
            : $"{presetLabel} ({percent}%)";
        _osd.ShowNotification(
            "\uE790",
            title,
            _settings.Settings.AutoVibranceEnabled ? "Aplicado automaticamente ao abrir jogos" : "Marque a caixinha acima ou clique em Testar agora",
            OsdTone.Stretch);
    }

    private void VibrancePreviewBtn_Click(object sender, RoutedEventArgs e)
    {
        if (DisplayVibranceService.IsBoosted)
        {
            _autoVibrancedForGame = null;
            var (rOk, rMsg, restoredPct) = DisplayVibranceService.RestoreOriginalVibrance();
            SyncVibranceUi();
            _osd.ShowNotification(
                "\uE790",
                rOk ? $"Cores padrão restauradas ({restoredPct}%)" : "Não foi possível restaurar",
                rOk ? DisplayVibranceService.GetBackendLabel() : rMsg,
                rOk ? OsdTone.Stretch : OsdTone.Warning);
            return;
        }

        int pct = Math.Clamp(_settings.Settings.AutoVibrancePercent, 50, 100);
        if (pct <= 50)
        {
            _osd.ShowNotification("\uE790", "Escolha um perfil acima de 50% para testar", "Ex.: Competitivo (75%) ou TenZ (100%)", OsdTone.Warning);
            return;
        }

        var (ok, msg) = DisplayVibranceService.ApplyVibrancePercent(pct, markAsBoosted: true);
        SyncVibranceUi();
        _osd.ShowNotification(
            ok ? "\uE790" : "\uE7BA",
            ok ? $"Preview de Saturação ativo ({pct}%)" : "Falha no Auto-Vibrance",
            ok ? $"{DisplayVibranceService.GetBackendLabel()} • Clique novamente para restaurar" : msg,
            ok ? OsdTone.Stretch : OsdTone.Warning);
    }

    private async void QuickCleanShortcutBtn_Click(object sender, RoutedEventArgs e)
    {
        SwitchTab("clean");
        await RunCleanAsync(silentOsd: false);
    }

    private async void CopyDiagnosticBtn_Click(object sender, RoutedEventArgs e)
    {
        CopyDiagnosticBtn.IsEnabled = false;
        CopyDiagnosticBtn.Content = "...";
        try
        {
            string report = await Task.Run(() =>
            {
                var health = SystemHealthService.GetHealthSnapshot();
                var checks = SystemDiagnosticsService.RunGamerCheckup(_gameMode);
                var (ptrSpeed, accelOn) = RawMouseLabService.AuditWindowsMouseSettings();
                var defAudio = AudioSwitchService.GetDefaultPlaybackDevice();
                var defMic = AudioSwitchService.GetDefaultCaptureDevice();
                var s = _settings.Settings;

                var lines = new List<string>
                {
                    $"=== Zefir v{App.AppVersion} — Diagnóstico do PC ===",
                    $"Data: {DateTime.Now:dd/MM/yyyy HH:mm} | Admin: {(WindowsThemeService.IsRunningAsAdmin() ? "Sim" : "Não")} | Uptime: {SystemHealthService.FormatUptime(health.Uptime)}",
                    $"Monitor: {DisplayStretchService.GetCurrentModeLabel()} | GPU Vibrance: {DisplayVibranceService.GetBackendLabel()}",
                    $"RAM: {health.RamUsedGb:0.1} / {health.RamTotalGb:0.1} GB ({health.RamUsedPercent}%) | Disco C:\\: {health.DiskFreeGb:0.1} GB livres ({health.DiskUsedPercent}%)",
                    $"Plano de Energia: {_gameMode.GetActivePowerPlanName()} | Modo Game: {(_gameMode.IsActive ? "ATIVO" : "OFF")}",
                    $"Mouse Windows: {(ptrSpeed == 10 ? "6/11 (1:1 OK)" : $"{ptrSpeed}/20")} | Aceleração: {(accelOn ? "LIGADA" : "OFF")}",
                    $"Áudio Padrão: {defAudio?.Name ?? "N/A"} | Mic Padrão: {defMic?.Name ?? "N/A"}",
                    $"Automações: Auto-Stretch={(string.IsNullOrWhiteSpace(s.DefaultAutoStretchResolution) && s.GameProfiles.Values.All(p => string.IsNullOrWhiteSpace(p.StretchResolution)) ? "OFF" : "ON")} | Auto-Vibrance={(s.AutoVibranceEnabled ? $"{s.AutoVibrancePercent}%" : "OFF")} | Áudio Jogos={(s.AutoAudioSwitchEnabled ? "ON" : "OFF")} | Calls={(s.AutoAudioSwitchOnDiscordCall ? "ON" : "OFF")} | Auto-ISLC={(s.AutoStandbyPurgeEnabled ? "ON" : "OFF")}",
                    "",
                    "--- Check-up Gamer ---"
                };

                foreach (var c in checks)
                {
                    string icon = c.Severity == "ok" ? "[OK]" : (c.Severity == "warn" ? "[AVISO]" : "[INFO]");
                    lines.Add($"{icon} {c.Title}: {c.StatusLabel}");
                }

                return string.Join(Environment.NewLine, lines);
            });

            Clipboard.SetText(report);
            ActivityLogService.Record("Diagnóstico", "Relatório completo copiado para a área de transferência");
            _osd.ShowNotification("\uE8C8", "Diagnóstico completo copiado!", "Hardware, Hz, mouse 6/11, áudio e Check-up prontos para colar", OsdTone.Success);
        }
        catch (Exception ex)
        {
            App.LogError("MainWindow.CopyDiagnosticBtn_Click", ex);
            _osd.ShowNotification("\uE7BA", "Não foi possível copiar diagnóstico", null, OsdTone.Warning);
        }
        finally
        {
            CopyDiagnosticBtn.Content = "Copiar";
            CopyDiagnosticBtn.IsEnabled = true;
        }
    }

    private async void RunCheckupBtn_Click(object sender, RoutedEventArgs e)
    {
        RunCheckupBtn.IsEnabled = false;
        RunCheckupBtn.Content = "Analisando...";
        try
        {
            var checks = await Task.Run(() => SystemDiagnosticsService.RunGamerCheckup(_gameMode));
            CheckupResultsPanel.Children.Clear();
            CheckupResultsPanel.Visibility = Visibility.Visible;

            foreach (var c in checks)
            {
                var color = c.Severity switch
                {
                    "ok" => EmeraldBrush,
                    "warn" => AmberBrush,
                    _ => SecondaryTextBrush
                };

                var itemBorder = new Border
                {
                    Background = CreateFrozenBrush(_theme.CardSubBg),
                    BorderBrush = CreateFrozenBrush(_theme.CardBorder),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(9, 6, 9, 6),
                    Margin = new Thickness(0, 0, 0, 4)
                };

                var stack = new StackPanel();
                var topRow = new Grid();
                topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                topRow.Children.Add(new TextBlock
                {
                    Text = c.Title,
                    Foreground = PrimaryTextBrush,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold
                });

                var statusTb = new TextBlock
                {
                    Text = c.StatusLabel,
                    Foreground = color,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 10,
                    FontWeight = FontWeights.SemiBold
                };
                Grid.SetColumn(statusTb, 1);
                topRow.Children.Add(statusTb);

                stack.Children.Add(topRow);
                stack.Children.Add(new TextBlock
                {
                    Text = c.Detail,
                    Foreground = MutedTextBrush,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 9.5,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 0, 0)
                });

                itemBorder.Child = stack;
                CheckupResultsPanel.Children.Add(itemBorder);
            }
        }
        finally
        {
            RunCheckupBtn.Content = "Reanalisar";
            RunCheckupBtn.IsEnabled = true;
        }
    }

    private async void RefreshTopProcsBtn_Click(object sender, RoutedEventArgs e)
    {
        await RefreshTopProcessesAsync();
    }

    private async Task RefreshTopProcessesAsync()
    {
        RefreshTopProcsBtn.IsEnabled = false;
        RefreshTopProcsBtn.Content = "Lendo...";
        try
        {
            var procs = await Task.Run(() =>
                SystemDiagnosticsService.GetTopMemoryProcesses(_settings.Settings.WatchedGameProcesses, count: 5));
            TopProcessesPanel.Children.Clear();
            TopProcessesPanel.Visibility = Visibility.Visible;

            if (procs.Count == 0)
            {
                TopProcessesPanel.Children.Add(new TextBlock
                {
                    Text = "Nenhum app de usuário consumindo memória relevante.",
                    Foreground = MutedTextBrush,
                    FontSize = 10
                });
                return;
            }

            foreach (var p in procs)
            {
                var rowBorder = new Border
                {
                    Background = CreateFrozenBrush(_theme.CardSubBg),
                    BorderBrush = CreateFrozenBrush(_theme.CardBorder),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(9, 6, 9, 6),
                    Margin = new Thickness(0, 0, 0, 4)
                };

                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                grid.Children.Add(new TextBlock
                {
                    Text = p.Name,
                    Foreground = PrimaryTextBrush,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center
                });

                var memTb = new TextBlock
                {
                    Text = SystemHealthService.FormatBytes(p.MemoryBytes),
                    Foreground = SecondaryTextBrush,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 10,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(8, 0, 8, 0)
                };
                Grid.SetColumn(memTb, 1);
                grid.Children.Add(memTb);

                if (p.IsProtected)
                {
                    var protBadge = CreateSmallBadge("PROTEGIDO", EmeraldBrush);
                    Grid.SetColumn(protBadge, 2);
                    grid.Children.Add(protBadge);
                }
                else
                {
                    string procName = p.Name;
                    long memBytes = p.MemoryBytes;
                    var closeBtn = new Button
                    {
                        Content = "Encerrar",
                        Style = (Style)FindResource("PillButtonStyle"),
                        FontSize = 9.5,
                        Padding = new Thickness(6, 2, 6, 2),
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    closeBtn.Click += (_, _) =>
                    {
                        ShowCustomConfirmModal(
                            title: $"Encerrar {procName}?",
                            badges: $"Consumo atual: {SystemHealthService.FormatBytes(memBytes)}  •  Ação sob sua escolha",
                            whatItDoes: $"Tenta fechar educadamente todas as janelas de '{procName}' e encerra o processo caso continue aberto.",
                            benefits: "• Libera imediatamente a memória RAM e CPU ocupadas por este aplicativo.",
                            drawbacks: "• Qualquer trabalho não salvo dentro deste aplicativo pode ser perdido.\n• Salve seus arquivos antes de confirmar.",
                            confirmLabel: "Encerrar app",
                            onConfirmAsync: async () =>
                            {
                                var (ok, msg) = await Task.Run(() =>
                                    SystemDiagnosticsService.SafeCloseProcessByName(procName, _settings.Settings.WatchedGameProcesses));
                                if (ok) ActivityLogService.Record("Processos", msg);
                                _osd.ShowMessage(ok ? "\uE73E" : "\uE7BA", msg);
                                UpdateHealthUi();
                                await RefreshTopProcessesAsync();
                            });
                    };
                    Grid.SetColumn(closeBtn, 2);
                    grid.Children.Add(closeBtn);
                }

                rowBorder.Child = grid;
                TopProcessesPanel.Children.Add(rowBorder);
            }
        }
        finally
        {
            RefreshTopProcsBtn.Content = "Atualizar";
            RefreshTopProcsBtn.IsEnabled = true;
        }
    }

}
