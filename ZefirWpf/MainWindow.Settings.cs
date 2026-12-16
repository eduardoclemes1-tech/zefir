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
    // ==================== CONFIGURAÇÕES & ATALHOS ====================

    private void ElevateAdminBtn_Click(object sender, RoutedEventArgs e)
    {
        if (WindowsThemeService.RestartAsAdmin())
        {
            QuitApplication();
        }
    }

    private void SettingsBtn_Click(object sender, RoutedEventArgs e)
    {
        _settingsOpen = true;
        SyncAllControls();
        UpdateInstallStatusUi();
        RenderHistoryList();
        MainView.Visibility = Visibility.Collapsed;
        SettingsView.Visibility = Visibility.Visible;
    }

    private void BackToMainBtn_Click(object sender, RoutedEventArgs e)
    {
        _recordingHotkeyId = 0;
        _settingsOpen = false;
        SettingsView.Visibility = Visibility.Collapsed;
        MainView.Visibility = Visibility.Visible;
    }

    private void HideBtn_Click(object sender, RoutedEventArgs e) => HideFlyout();

    private void OnOpacitySliderChanged(double val)
    {
        _settings.Settings.Alpha = Math.Clamp(val, 0.45, 1.0);
        Opacity = _settings.Settings.Alpha;
        OpacityPercentText.Text = $"{(int)Math.Round(_settings.Settings.Alpha * 100)}%";
        _settingsSaveTimer.Stop();
        _settingsSaveTimer.Start();
    }

    private void TransparentGlassCheck_Click(object sender, RoutedEventArgs e)
    {
        bool on = TransparentGlassCheck.IsChecked == true;
        _settings.Settings.TransparentGlass = on;
        _theme = WindowsThemeService.BuildPalette(
            WindowsThemeService.GetWindowsAccentColor(),
            _settings.Settings.TransparentGlass);
        ApplyTheme();
        _settings.SaveSettings();
        _osd.ShowNotification("\uE790", on ? "Modo Vidro Transparente ATIVADO" : "Modo Opaco ATIVADO", null, OsdTone.Accent);
    }

    private void ProtectRecentCheck_Click(object sender, RoutedEventArgs e)
    {
        bool on = ProtectRecentCheck.IsChecked == true;
        _settings.Settings.ProtectRecentTemp24h = on;
        _settings.SaveSettings();
        _ = RefreshScanAsync();
        _osd.ShowNotification("\uE83D", on ? "Proteção 24h em %TEMP% ATIVADA" : "Proteção 24h em %TEMP% DESATIVADA", null, on ? OsdTone.Success : OsdTone.Warning);
    }

    private void AnimationsCheck_Click(object sender, RoutedEventArgs e)
    {
        bool on = AnimationsCheck.IsChecked == true;
        _settings.Settings.Animations = on;
        _settings.SaveSettings();
        _osd.ShowNotification("\uE790", on ? "Animações suaves ATIVADAS" : "Animações suaves DESATIVADAS", null, OsdTone.Accent);
    }

    private void ShowInTaskbarCheck_Click(object sender, RoutedEventArgs e)
    {
        bool on = ShowInTaskbarCheck.IsChecked == true;
        _settings.Settings.ShowInTaskbar = on;
        ShowInTaskbar = on;
        _settings.SaveSettings();
        _osd.ShowNotification("\uE737", on ? "Fixado na Barra de Tarefas" : "Removido da Barra de Tarefas", "Continua acessível na bandeja do relógio", OsdTone.Accent);
    }

    private void ShowOsdNotificationsCheck_Click(object sender, RoutedEventArgs e)
    {
        bool on = ShowOsdNotificationsCheck.IsChecked == true;
        _settings.Settings.ShowOsdNotifications = on;
        _osd.NotificationsEnabled = on;
        _settings.SaveSettings();
        if (on)
        {
            _osd.ShowNotification("\uEA8F", "Notificações flutuantes ATIVADAS", "Você será avisado em trocas de resolução, áudio e serviços", OsdTone.Success);
        }
    }

    private void AutostartCheck_Click(object sender, RoutedEventArgs e)
    {
        WindowsThemeService.SetAutostart(AutostartCheck.IsChecked == true);
        bool enabled = WindowsThemeService.IsAutostartEnabled();
        AutostartCheck.IsChecked = enabled;
        _osd.ShowNotification("\uE7E8", enabled ? "Iniciar com o Windows ATIVADO" : "Iniciar com o Windows DESATIVADO", enabled ? "Zefir iniciará minimizado na bandeja" : null, enabled ? OsdTone.Success : OsdTone.Warning);
    }

    private void ToggleAutostartFromTray()
    {
        WindowsThemeService.SetAutostart(!WindowsThemeService.IsAutostartEnabled());
        bool enabled = WindowsThemeService.IsAutostartEnabled();
        AutostartCheck.IsChecked = enabled;
        _osd.ShowNotification("\uE7E8", enabled ? "Iniciar com o Windows ATIVADO" : "Iniciar com o Windows DESATIVADO", null, enabled ? OsdTone.Success : OsdTone.Warning);
    }

    private void PinWindowCheck_Click(object sender, RoutedEventArgs e)
    {
        _pinnedWindow = PinWindowCheck.IsChecked == true;
        _osd.ShowNotification("\uE718", _pinnedWindow ? "Painel fixado na tela" : "Painel liberado (oculta ao clicar fora)", null, OsdTone.Accent);
    }

    private void AutoGameDetectCheck_Click(object sender, RoutedEventArgs e)
    {
        bool on = AutoGameDetectCheck.IsChecked == true;
        _settings.Settings.AutoGameModeDetect = on;
        _settings.SaveSettings();
        _osd.ShowNotification("\uE7FC", on ? "Detecção automática de jogos ATIVADA" : "Detecção automática de jogos DESATIVADA", on ? "Modo Game ativa sozinho ao abrir seus jogos" : "Modo Game só será ativado manualmente", on ? OsdTone.Success : OsdTone.Warning);
    }

    private void DetectFullscreenGamesCheck_Click(object sender, RoutedEventArgs e)
    {
        bool on = DetectFullscreenGamesCheck.IsChecked == true;
        _settings.Settings.DetectFullscreenGamesAutomatically = on;
        _settings.SaveSettings();
        _osd.ShowNotification("\uE740", on ? "Detecção D3D Tela Cheia ATIVADA" : "Detecção D3D Tela Cheia DESATIVADA", null, on ? OsdTone.Success : OsdTone.Warning);
    }

    private void AddWatchedGameBtn_Click(object sender, RoutedEventArgs e)
    {
        string raw = NormalizeProcessInput(AddGameInput.Text);
        if (string.IsNullOrEmpty(raw)) return;

        if (_settings.Settings.WatchedGameProcesses.Add(raw))
        {
            _settings.SaveSettings();
            RenderProcessTagLists();
            PopulateStretchCombos();
            UpdateQuickStretchButtonUi();
            StatusText.Text = $"Jogo adicionado: {raw}";
        }
        AddGameInput.Clear();
    }

    private void AddBloatAppBtn_Click(object sender, RoutedEventArgs e)
    {
        string raw = NormalizeProcessInput(AddBloatInput.Text);
        if (string.IsNullOrEmpty(raw)) return;

        if (SystemHealthService.IsProtectedProcess(raw))
        {
            StatusText.Text = $"Processo protegido: {raw}";
            return;
        }

        if (_settings.Settings.BackgroundBloatProcesses.Add(raw))
        {
            _settings.SaveSettings();
            RenderProcessTagLists();
            StatusText.Text = $"App adicionado: {raw}";
        }
        AddBloatInput.Clear();
    }

    private static string NormalizeProcessInput(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return "";
        string trimmed = input.Trim().Trim('"');
        if (trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            trimmed = trimmed[..^4];
        return trimmed.Trim();
    }

    private void RenderProcessTagLists()
    {
        RenderTagWrapPanel(
            WatchedGamesPanel,
            _settings.Settings.WatchedGameProcesses,
            onRemove: item =>
            {
                _settings.Settings.WatchedGameProcesses.Remove(item);
                _settings.Settings.GameProfiles.Remove(item);
                if (string.Equals(_selectedProfileGame, item, StringComparison.OrdinalIgnoreCase))
                {
                    _selectedProfileGame = null;
                    GameProfileEditorCard.Visibility = Visibility.Collapsed;
                }
                _settings.SaveSettings();
                RenderProcessTagLists();
            },
            onSelectGame: SelectGameProfile);

        RenderTagWrapPanel(
            BloatAppsPanel,
            _settings.Settings.BackgroundBloatProcesses,
            onRemove: item =>
            {
                _settings.Settings.BackgroundBloatProcesses.Remove(item);
                _settings.SaveSettings();
                RenderProcessTagLists();
            },
            onSelectGame: null);
    }

    private void SelectGameProfile(string gameName)
    {
        _selectedProfileGame = gameName;
        bool hasCustom = _settings.Settings.GameProfiles.TryGetValue(gameName, out var prof);
        GameProfileTitleText.Text = hasCustom
            ? $"Perfil personalizado: {gameName}"
            : $"Perfil de {gameName} (usando padrão global)";

        ProfileCloseBloatCheck.IsChecked = prof?.CloseBloatApps ?? _settings.Settings.GameModeCloseBloatApps;
        ProfileBoostPriorityCheck.IsChecked = prof?.BoostPriority ?? _settings.Settings.GameModeBoostPriority;
        ProfileHighResTimerCheck.IsChecked = prof?.UseHighResTimer ?? _settings.Settings.AdvancedHighPrecisionTimer;
        _selectedProfileStretchKey = prof?.StretchResolution ?? "";
        UpdateProfileStretchButtonUi();
        GameProfileEditorCard.Visibility = Visibility.Visible;
        RenderProcessTagLists();
    }

    private void UpdateProfileStretchButtonUi()
    {
        if (string.IsNullOrWhiteSpace(_selectedProfileStretchKey))
        {
            ProfileStretchCycleBtn.Content = "Nativa (não alterar)";
            ProfileStretchTestBtn.IsEnabled = false;
            return;
        }
        var found = _displayModes.FirstOrDefault(m => m.Key.Equals(_selectedProfileStretchKey, StringComparison.OrdinalIgnoreCase));
        ProfileStretchCycleBtn.Content = found?.DisplayLabel ?? _selectedProfileStretchKey;
        ProfileStretchTestBtn.IsEnabled = true;
    }

    private void ProfileStretchCycleBtn_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_selectedProfileGame)) return;
        if (_displayModes.Count == 0)
        {
            StatusText.Text = "Nenhuma resolução extra encontrada no monitor";
            return;
        }

        if (string.IsNullOrWhiteSpace(_selectedProfileStretchKey))
        {
            _selectedProfileStretchKey = _displayModes[0].Key;
        }
        else
        {
            int idx = _displayModes.FindIndex(m => m.Key.Equals(_selectedProfileStretchKey, StringComparison.OrdinalIgnoreCase));
            _selectedProfileStretchKey = (idx < 0 || idx + 1 >= _displayModes.Count) ? "" : _displayModes[idx + 1].Key;
        }

        UpdateProfileStretchButtonUi();
        SaveSelectedGameProfile();
    }

    private void ProfileStretchTestBtn_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_selectedProfileStretchKey)) return;
        StartStretchTest10s(_selectedProfileStretchKey, keepIfConfirmed: false);
    }

    private void GameProfileOption_Click(object sender, RoutedEventArgs e)
    {
        SaveSelectedGameProfile();
    }

    private void SaveSelectedGameProfile()
    {
        if (string.IsNullOrEmpty(_selectedProfileGame)) return;

        _settings.Settings.GameProfiles.TryGetValue(_selectedProfileGame, out var existing);
        var profile = new GameProfile
        {
            CloseBloatApps = ProfileCloseBloatCheck.IsChecked == true,
            BoostPriority = ProfileBoostPriorityCheck.IsChecked == true,
            UseHighResTimer = ProfileHighResTimerCheck.IsChecked == true,
            StretchResolution = _selectedProfileStretchKey,
            AimDpi = existing?.AimDpi,
            AimSens = existing?.AimSens,
            AimFov = existing?.AimFov
        };

        _manualNativeOverrideGame = null;
        _settings.Settings.GameProfiles[_selectedProfileGame] = profile;
        _settings.SaveSettings();
        GameProfileTitleText.Text = $"Perfil personalizado: {_selectedProfileGame}";
        StatusText.Text = $"Perfil salvo para {_selectedProfileGame}";
        RenderProcessTagLists();
        PopulateStretchCombos();
        UpdateQuickStretchButtonUi();
    }

    private void ResetGameProfileBtn_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_selectedProfileGame)) return;
        _settings.Settings.GameProfiles.Remove(_selectedProfileGame);
        _selectedProfileStretchKey = "";
        _manualNativeOverrideGame = null;
        _settings.SaveSettings();
        SelectGameProfile(_selectedProfileGame);
        PopulateStretchCombos();
        UpdateQuickStretchButtonUi();
        StatusText.Text = $"{_selectedProfileGame} voltou ao padrão global";
    }

    private void ExportSettingsBtn_Click(object sender, RoutedEventArgs e)
    {
        _dialogOpen = true;
        try
        {
            var dlg = new SaveFileDialog
            {
                Title = "Exportar configurações do Zefir",
                Filter = "Configurações Zefir (*.json)|*.json",
                FileName = $"zefir-backup-{DateTime.Now:yyyy-MM-dd}.json"
            };
            if (dlg.ShowDialog() == true)
            {
                var (ok, msg) = _settings.ExportToFile(dlg.FileName);
                StatusText.Text = msg;
                if (ok) ActivityLogService.Record("Backup", $"Configurações exportadas ({System.IO.Path.GetFileName(dlg.FileName)})");
                RenderHistoryList();
            }
        }
        finally
        {
            _dialogOpen = false;
        }
    }

    private void ImportSettingsBtn_Click(object sender, RoutedEventArgs e)
    {
        _dialogOpen = true;
        try
        {
            var dlg = new OpenFileDialog
            {
                Title = "Importar configurações do Zefir",
                Filter = "Configurações Zefir (*.json)|*.json"
            };
            if (dlg.ShowDialog() == true)
            {
                var (ok, msg) = _settings.ImportFromFile(dlg.FileName);
                StatusText.Text = msg;
                if (ok)
                {
                    _categories = _cleaner.BuildCategories(_settings.Settings.DisabledCategories);
                    SyncAllControls();
                    RegisterAllHotkeys();
                    ApplyTheme();
                    ActivityLogService.Record("Backup", $"Configurações importadas ({System.IO.Path.GetFileName(dlg.FileName)})");
                    RenderHistoryList();
                }
            }
        }
        finally
        {
            _dialogOpen = false;
        }
    }

    private void ClearHistoryBtn_Click(object sender, RoutedEventArgs e)
    {
        ActivityLogService.Clear();
        RenderHistoryList();
        StatusText.Text = "Histórico de ações limpo";
    }

    private void RenderHistoryList()
    {
        HistoryListPanel.Children.Clear();
        var entries = ActivityLogService.GetRecent(15);
        if (entries.Count == 0)
        {
            HistoryListPanel.Children.Add(new TextBlock
            {
                Text = "Nenhuma ação registrada ainda.",
                Foreground = MutedTextBrush,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 10
            });
            return;
        }

        foreach (var entry in entries)
        {
            string localTime = entry.TimestampUtc.ToLocalTime().ToString("dd/MM HH:mm");
            var row = new TextBlock
            {
                Text = $"[{localTime}] {entry.Category}: {entry.Message}",
                Foreground = SecondaryTextBrush,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 9.8,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 3)
            };
            HistoryListPanel.Children.Add(row);
        }
    }

    private void RenderTagWrapPanel(
        WrapPanel panel,
        HashSet<string> items,
        Action<string> onRemove,
        Action<string>? onSelectGame)
    {
        panel.Children.Clear();
        foreach (string item in items.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
        {
            bool isSelected = onSelectGame != null &&
                              string.Equals(_selectedProfileGame, item, StringComparison.OrdinalIgnoreCase);
            bool hasCustomProfile = onSelectGame != null &&
                                    _settings.Settings.GameProfiles.ContainsKey(item);

            var chip = new Border
            {
                Background = isSelected ? CreateFrozenBrush(_theme.AccentSoft) : BadgeBgBrush,
                BorderBrush = isSelected || hasCustomProfile
                    ? CreateFrozenBrush(_theme.AccentBorder)
                    : CreateFrozenBrush(_theme.CardBorder),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(7, 2.5, 5, 2.5),
                Margin = new Thickness(0, 0, 4, 4)
            };

            var row = new StackPanel { Orientation = Orientation.Horizontal };
            string captured = item;
            string labelText = hasCustomProfile ? $"★ {item}" : item;

            if (onSelectGame != null)
            {
                var labelBtn = new Button
                {
                    Content = labelText,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Foreground = isSelected ? PrimaryTextBrush : SecondaryTextBrush,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 10,
                    Padding = new Thickness(0),
                    Margin = new Thickness(0, 0, 4, 0),
                    Cursor = Cursors.Hand,
                    VerticalAlignment = VerticalAlignment.Center,
                    ToolTip = "Clique para personalizar perfil deste jogo"
                };
                labelBtn.Click += (_, _) => onSelectGame(captured);
                row.Children.Add(labelBtn);
            }
            else
            {
                row.Children.Add(new TextBlock
                {
                    Text = labelText,
                    Foreground = SecondaryTextBrush,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 10,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 4, 0)
                });
            }

            var removeBtn = new Button
            {
                Content = "×",
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = MutedTextBrush,
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Padding = new Thickness(2, 0, 2, 0),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = $"Remover {item}"
            };
            removeBtn.Click += (_, _) => onRemove(captured);
            row.Children.Add(removeBtn);

            chip.Child = row;
            panel.Children.Add(chip);
        }
    }

    private void CloseBloatCheck_Click(object sender, RoutedEventArgs e)
    {
        bool on = CloseBloatCheck.IsChecked == true;
        _settings.Settings.GameModeCloseBloatApps = on;
        _settings.SaveSettings();
        _osd.ShowNotification("\uE7FC", on ? "Fechar apps de fundo ATIVADO" : "Fechar apps de fundo DESATIVADO", "Aplicado ao iniciar o Modo Game", on ? OsdTone.Success : OsdTone.Warning);
    }

    private void EcoQosBloatCheck_Click(object sender, RoutedEventArgs e)
    {
        bool wantEnable = EcoQosBloatCheck.IsChecked == true;
        if (!wantEnable)
        {
            _settings.Settings.GameModeEcoQosBloat = false;
            _settings.SaveSettings();
            EcoQosService.RestoreAllEcoQos();
            _osd.ShowNotification("\uE7FC", "Modo Eficiência (EcoQoS) DESATIVADO", "Todos os apps de fundo restaurados", OsdTone.Warning);
            return;
        }

        EcoQosBloatCheck.IsChecked = false;
        ShowCustomConfirmModal(
            title: "Modo Eficiência (EcoQoS / E-Cores) em Apps de Fundo",
            badges: "100% reversível  •  API nativa do Windows 11",
            whatItDoes: "Em vez de fechar seus apps da lista de fundo (Chrome, OneDrive, Teams, etc.), o Zefir aplica EcoQoS (Modo Eficiência) neles enquanto o Modo Game estiver ativo, direcionando-os para E-Cores/menor clock e restaurando tudo ao fechar o jogo.",
            benefits: "• Reduz competição de CPU e cache com o jogo SEM fechar suas abas do navegador nem programas.\n• Nunca toca em OBS, Discord, drivers ou jogos.",
            drawbacks: "• Vídeos em alta resolução (ex: YouTube 4K no segundo monitor) podem engasgar levemente enquanto estiverem em Modo Eficiência.",
            confirmLabel: "Entendi, ativar EcoQoS",
            onConfirmAsync: () =>
            {
                _settings.Settings.GameModeEcoQosBloat = true;
                _settings.SaveSettings();
                EcoQosBloatCheck.IsChecked = true;
                ActivityLogService.Record("Modo Game", "Modo Eficiência (EcoQoS) ativado para apps de fundo");
                _osd.ShowNotification("\uE73E", "Modo Eficiência (EcoQoS) ATIVADO", "Apps de fundo irão para E-Cores no Modo Game", OsdTone.Success);
                return Task.CompletedTask;
            });
    }

    private void KeepDisplayAwakeCheck_Click(object sender, RoutedEventArgs e)
    {
        bool on = KeepDisplayAwakeCheck.IsChecked == true;
        _settings.Settings.GameModeKeepDisplayAwake = on;
        _settings.SaveSettings();
        if (!on)
        {
            EcoQosService.SetKeepDisplayAwake(false);
        }
        _osd.ShowNotification("\uE7F4", on ? "Manter tela acordada ATIVADO" : "Manter tela acordada DESATIVADO", on ? "Monitor não suspende durante partidas" : null, on ? OsdTone.Success : OsdTone.Warning);
    }

    private void IsolateECoresCheck_Click(object sender, RoutedEventArgs e)
    {
        bool want = IsolateECoresCheck.IsChecked == true;
        if (!want)
        {
            _settings.Settings.GameModeIsolateECores = false;
            _settings.SaveSettings();
            CpuTopologyService.RestoreAllAffinities();
            _osd.ShowNotification("\uE950", "Isolamento de E-Cores DESATIVADO", "Afinidades de CPU restauradas", OsdTone.Warning);
            return;
        }

        IsolateECoresCheck.IsChecked = false;
        var topo = CpuTopologyService.DetectTopology();
        ShowCustomConfirmModal(
            title: "Isolamento Inteligente de E-Cores / CCD Secundário",
            badges: "0% risco anti-cheat  •  100% reversível  •  Nunca toca em jogos",
            whatItDoes: $"Topologia detectada: {topo.SummaryLabel}.\n\nAo entrar no Modo Game, move APENAS os aplicativos comuns da sua lista de fundo (Chrome, OneDrive, Teams, etc.) para os núcleos secundários — e devolve todos os núcleos ao sair do jogo.",
            benefits: "• Mantém P-Cores e Cache L3 / 3D V-Cache limpos para o jogo (melhora 1% lows).\n• NUNCA abre handle nem altera afinidade do executável do jogo ou anti-cheat (segurança anti-ban total).",
            drawbacks: topo.BackgroundCoreMask == 0
                ? "• Sua CPU possui poucos núcleos lógicos — não terá efeito nesta máquina."
                : "• Aplicativos pesados que você adicionou na lista de fundo ficarão mais lentos enquanto o Modo Game estiver ativo.",
            confirmLabel: "Entendi, ativar isolamento",
            onConfirmAsync: () =>
            {
                _settings.Settings.GameModeIsolateECores = true;
                _settings.SaveSettings();
                IsolateECoresCheck.IsChecked = true;
                ActivityLogService.Record("Modo Game", $"Isolamento de E-Cores/CCD ativado ({topo.SummaryLabel})");
                _osd.ShowNotification("\uE950", "Isolamento de E-Cores ATIVADO", topo.SummaryLabel, OsdTone.Success);
                return Task.CompletedTask;
            });
    }

    private void ForensicBlackBoxCheck_Click(object sender, RoutedEventArgs e)
    {
        bool on = ForensicBlackBoxCheck.IsChecked == true;
        _settings.Settings.EnableForensicBlackBox = on;
        _settings.SaveSettings();
        if (!on)
        {
            _forensics.StopSession(saveReport: false);
        }
        _osd.ShowNotification("\uE9D9", on ? "Caixa-Preta Forense ATIVADA" : "Caixa-Preta Forense DESATIVADA", on ? "Gera relatório pós-partida de CPU, RAM e rede" : null, on ? OsdTone.Success : OsdTone.Warning);
    }

    private async void CheckWingetBtn_Click(object sender, RoutedEventArgs e)
    {
        CheckWingetBtn.IsEnabled = false;
        CheckWingetBtn.Content = "Verificando...";
        WingetStatusText.Text = "Consultando winget (pode levar ~10s)...";
        try
        {
            var (available, items, status) = await EcosystemSyncService.CheckWingetUpgradesAsync();
            WingetStatusText.Text = status;
            WingetUpgradesPanel.Children.Clear();
            WingetUpgradesPanel.Visibility = items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

            foreach (var pkg in items)
            {
                var rowBorder = new Border
                {
                    Background = CreateFrozenBrush(_theme.CardSubBg),
                    BorderBrush = CreateFrozenBrush(_theme.CardBorder),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(8, 6, 8, 6),
                    Margin = new Thickness(0, 0, 0, 4)
                };

                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
                info.Children.Add(new TextBlock
                {
                    Text = pkg.IsGamingRelevant ? $"★ {pkg.Name}" : pkg.Name,
                    Foreground = PrimaryTextBrush,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 10.2,
                    FontWeight = FontWeights.SemiBold,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                info.Children.Add(new TextBlock
                {
                    Text = $"{pkg.CurrentVersion} → {pkg.AvailableVersion} ({pkg.PackageId})",
                    Foreground = MutedTextBrush,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 9.2,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                Grid.SetColumn(info, 0);
                grid.Children.Add(info);

                var captured = pkg;
                var updBtn = new Button
                {
                    Content = "Atualizar",
                    Style = (Style)FindResource("PillButtonStyle"),
                    FontSize = 9.5,
                    Padding = new Thickness(7, 2, 7, 2),
                    VerticalAlignment = VerticalAlignment.Center
                };
                updBtn.Click += (_, _) =>
                {
                    ShowCustomConfirmModal(
                        title: $"Atualizar {captured.Name} via winget?",
                        badges: $"{captured.CurrentVersion} → {captured.AvailableVersion}  •  Oficial Microsoft winget",
                        whatItDoes: $"Executa 'winget upgrade --id {captured.PackageId} --silent' para baixar e instalar a versão oficial mais recente.",
                        benefits: "• Mantém runtimes, drivers de apps e programas atualizados com correções de desempenho e segurança.",
                        drawbacks: "• Se este aplicativo estiver aberto agora, o instalador pode fechá-lo brevemente durante a atualização.",
                        confirmLabel: "Atualizar agora",
                        onConfirmAsync: async () =>
                        {
                            updBtn.IsEnabled = false;
                            updBtn.Content = "Instalando...";
                            var (ok, msg) = await EcosystemSyncService.UpgradeWingetPackageAsync(captured.PackageId, captured.Name);
                            if (ok)
                            {
                                ActivityLogService.Record("winget", msg);
                                updBtn.Content = "Atualizado";
                            }
                            else
                            {
                                updBtn.Content = "Tentar de novo";
                                updBtn.IsEnabled = true;
                            }
                            _osd.ShowMessage(ok ? "\uE73E" : "\uE7BA", msg);
                        });
                };
                Grid.SetColumn(updBtn, 1);
                grid.Children.Add(updBtn);

                rowBorder.Child = grid;
                WingetUpgradesPanel.Children.Add(rowBorder);
            }
        }
        finally
        {
            CheckWingetBtn.Content = "Verificar";
            CheckWingetBtn.IsEnabled = true;
        }
    }

    private void SyncMixersCheck_Click(object sender, RoutedEventArgs e)
    {
        bool want = SyncMixersCheck.IsChecked == true;
        if (!want)
        {
            _settings.Settings.SyncWithMixers = false;
            _settings.SaveSettings();
            EcosystemSyncService.NotifyMixersGameMode(false, null, _settings.Settings.MixersDuckPercent);
            StatusText.Text = "Sincronização com Mixers desativada";
            _osd.ShowNotification("\uE767", "Sincronização Zefir ↔ Mixers DESATIVADA", null, OsdTone.Warning);
            return;
        }

        SyncMixersCheck.IsChecked = false;
        ShowCustomConfirmModal(
            title: "Sincronizar Zefir ↔ Mixers",
            badges: "100% independente  •  0% CPU em segundo plano",
            whatItDoes: "Quando o Zefir ativar o Modo Game, envia um sinal local para o Mixers (se ele estiver rodando) abaixar o volume de apps de fundo como navegadores e Spotify para o nível escolhido — e restaura todos os volumes exatos ao fechar o jogo.",
            benefits: "• Foco total no áudio do jogo e Discord/voz sem precisar abaixar música ou YouTube manualmente.\n• O Mixers continua 100% independente: funciona normalmente mesmo sem o Zefir instalado.",
            drawbacks: "• Só tem efeito se o Mixers (v2.2.0+) estiver rodando com a opção 'Sincronizar com Zefir' ligada.",
            confirmLabel: "Ativar sincronização",
            onConfirmAsync: () =>
            {
                _settings.Settings.SyncWithMixers = true;
                _settings.SaveSettings();
                SyncMixersCheck.IsChecked = true;
                StatusText.Text = "Sincronização Zefir ↔ Mixers ativada";
                ActivityLogService.Record("Ecossistema", "Sincronização com Mixers ativada");
                _osd.ShowNotification("\uE7F6", "Sincronização Zefir ↔ Mixers ATIVADA", $"Mídia de fundo em {_settings.Settings.MixersDuckPercent}% durante jogos", OsdTone.Audio);
                return Task.CompletedTask;
            });
    }

    private void MixersDuckCycleBtn_Click(object sender, RoutedEventArgs e)
    {
        int[] steps = { 15, 20, 30, 50, 0 };
        int idx = Array.IndexOf(steps, _settings.Settings.MixersDuckPercent);
        int next = steps[(idx + 1) % steps.Length];
        _settings.Settings.MixersDuckPercent = next;
        _settings.SaveSettings();
        MixersDuckCycleBtn.Content = next == 0 ? "Mudo (0%)" : $"{next}%";
    }

    private void SyncAfterburnerCheck_Click(object sender, RoutedEventArgs e)
    {
        bool want = SyncAfterburnerCheck.IsChecked == true;
        if (!want)
        {
            _settings.Settings.SyncWithAfterburner = false;
            _settings.SaveSettings();
            _osd.ShowNotification("\uE950", "Sincronização Afterburner DESATIVADA", null, OsdTone.Warning);
            return;
        }

        SyncAfterburnerCheck.IsChecked = false;
        ShowCustomConfirmModal(
            title: "Sincronizar Perfis do MSI Afterburner",
            badges: "Opcional  •  Automação via CLI (-Profile)",
            whatItDoes: $"Ao ativar o Modo Game, chama MSIAfterburner.exe -Profile{_settings.Settings.AfterburnerGameProfile}. Ao sair do jogo, restaura automaticamente para -Profile{_settings.Settings.AfterburnerIdleProfile}.",
            benefits: "• Permite usar curva de ventoinha mais fria ou perfil de undervolt/OC apenas enquanto joga, e manter o PC silencioso no desktop.",
            drawbacks: "• Certifique-se de que os perfis escolhidos já estejam salvos e estáveis dentro do MSI Afterburner antes de ativar.",
            confirmLabel: "Ativar sincronização",
            onConfirmAsync: () =>
            {
                _settings.Settings.SyncWithAfterburner = true;
                _settings.SaveSettings();
                SyncAfterburnerCheck.IsChecked = true;
                ActivityLogService.Record("Ecossistema", $"MSI Afterburner sincronizado (Jogo P{_settings.Settings.AfterburnerGameProfile} / Desktop P{_settings.Settings.AfterburnerIdleProfile})");
                _osd.ShowNotification("\uE950", "MSI Afterburner sincronizado", $"Jogo: Perfil {_settings.Settings.AfterburnerGameProfile} • Desktop: Perfil {_settings.Settings.AfterburnerIdleProfile}", OsdTone.Success);
                return Task.CompletedTask;
            });
    }

    private void AfterburnerGameProfileBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.Settings.AfterburnerGameProfile = (_settings.Settings.AfterburnerGameProfile % 5) + 1;
        _settings.SaveSettings();
        AfterburnerGameProfileBtn.Content = $"Jogo: Perfil {_settings.Settings.AfterburnerGameProfile}";
    }

    private void AfterburnerIdleProfileBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.Settings.AfterburnerIdleProfile = (_settings.Settings.AfterburnerIdleProfile % 5) + 1;
        _settings.SaveSettings();
        AfterburnerIdleProfileBtn.Content = $"Desktop: Perfil {_settings.Settings.AfterburnerIdleProfile}";
    }

    private void SyncFanControlCheck_Click(object sender, RoutedEventArgs e)
    {
        bool on = SyncFanControlCheck.IsChecked == true;
        _settings.Settings.SyncWithFanControl = on;
        _settings.SaveSettings();
        StatusText.Text = on
            ? "Sincronização com FanControl ativada"
            : "Sincronização com FanControl desativada";
        _osd.ShowNotification("\uE950", on ? "Sincronização FanControl ATIVADA" : "Sincronização FanControl DESATIVADA", null, on ? OsdTone.Success : OsdTone.Warning);
    }

    private void SaveFanControlBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.Settings.FanControlGameConfig = FanControlGameInput.Text.Trim();
        _settings.Settings.FanControlIdleConfig = FanControlIdleInput.Text.Trim();
        _settings.SaveSettings();
        StatusText.Text = "Configs do FanControl salvas";
        _osd.ShowNotification("\uE73E", "Configs do FanControl salvas", null, OsdTone.Success);
    }

    private void BoostPriorityCheck_Click(object sender, RoutedEventArgs e)
    {
        bool on = BoostPriorityCheck.IsChecked == true;
        _settings.Settings.GameModeBoostPriority = on;
        _settings.SaveSettings();
        _osd.ShowNotification("\uE7FC", on ? "Boost de Prioridade ATIVADO" : "Boost de Prioridade DESATIVADO", "Jogos com anti-cheat de kernel continuam blindados", on ? OsdTone.Success : OsdTone.Warning);
    }

    private void ThresholdBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && int.TryParse(btn.Tag as string, out int mb))
        {
            _settings.Settings.AutoCleanThresholdMb = mb;
            _settings.SaveSettings();
            UpdateThresholdButtons();
            UpdateAutoCleanButtons();
        }
    }

    private void UpdateThresholdButtons()
    {
        var buttons = new[] { Thresh250Btn, Thresh500Btn, Thresh1024Btn, Thresh2048Btn };
        var activeBg = CreateFrozenBrush(_theme.Accent);
        var activeFg = AccentForegroundBrush();
        var inactiveBg = BadgeBgBrush;

        foreach (var b in buttons)
        {
            bool active = int.TryParse(b.Tag as string, out int val) && val == _settings.Settings.AutoCleanThresholdMb;
            b.Background = active ? activeBg : inactiveBg;
            b.Foreground = active ? activeFg : PrimaryTextBrush;
        }
    }

    private void OpenHotkeyBtn_Click(object sender, RoutedEventArgs e)
    {
        _recordingHotkeyId = HotkeyService.OpenHotkeyId;
        OpenHotkeyBtn.Content = "Pressione a tecla... (Esc cancela)";
    }

    private void ClearOpenHotkeyBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.Settings.OpenHotkey = "";
        _settings.SaveSettings();
        RegisterAllHotkeys();
    }

    private void GameModeHotkeyBtn_Click(object sender, RoutedEventArgs e)
    {
        _recordingHotkeyId = HotkeyService.GameModeHotkeyId;
        GameModeHotkeyBtn.Content = "Pressione a tecla... (Esc cancela)";
    }

    private void ClearGameModeHotkeyBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.Settings.GameModeHotkey = "";
        _settings.SaveSettings();
        RegisterAllHotkeys();
    }

    private void QuickCleanHotkeyBtn_Click(object sender, RoutedEventArgs e)
    {
        _recordingHotkeyId = HotkeyService.QuickCleanHotkeyId;
        QuickCleanHotkeyBtn.Content = "Pressione a tecla... (Esc cancela)";
    }

    private void ClearQuickCleanHotkeyBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.Settings.QuickCleanHotkey = "";
        _settings.SaveSettings();
        RegisterAllHotkeys();
    }

    private void AudioToggleHotkeyBtn_Click(object sender, RoutedEventArgs e)
    {
        _recordingHotkeyId = HotkeyService.AudioToggleHotkeyId;
        AudioToggleHotkeyBtn.Content = "Pressione a tecla... (Esc cancela)";
    }

    private void ClearAudioToggleHotkeyBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.Settings.AudioToggleHotkey = "";
        _settings.SaveSettings();
        RegisterAllHotkeys();
    }

    private void StretchToggleHotkeyBtn_Click(object sender, RoutedEventArgs e)
    {
        _recordingHotkeyId = HotkeyService.StretchToggleHotkeyId;
        StretchToggleHotkeyBtn.Content = "Pressione a tecla... (Esc cancela)";
    }

    private void ClearStretchToggleHotkeyBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.Settings.StretchToggleHotkey = "";
        _settings.SaveSettings();
        RegisterAllHotkeys();
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_recordingHotkeyId != 0)
        {
            HandleHotkeyRecording(e);
            return;
        }

        if (e.Key == Key.Space &&
            !_settingsOpen &&
            _activeTab == "aim" &&
            _aimSubTab == "advanced" &&
            _rawMouse.IsActive &&
            _rawMouse.ActiveMode != RawLabMode.PollingRate &&
            Keyboard.FocusedElement is not TextBox)
        {
            HandleSensorLabSpaceKey();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape)
        {
            if (AdvancedWarningOverlay.Visibility == Visibility.Visible) CloseAdvancedWarningModal();
            else if (_settingsOpen) BackToMainBtn_Click(this, new RoutedEventArgs());
            else HideFlyout();
            e.Handled = true;
        }
    }

    private void HandleHotkeyRecording(KeyEventArgs e)
    {
        e.Handled = true;
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (key == Key.Escape)
        {
            _recordingHotkeyId = 0;
            RegisterAllHotkeys();
            return;
        }

        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
        {
            return;
        }

        var parts = new List<string>();
        var mods = Keyboard.Modifiers;
        if (mods.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (mods.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (mods.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (mods.HasFlag(ModifierKeys.Windows)) parts.Add("Win");

        string keyName = key.ToString();
        if (keyName.Length == 2 && keyName[0] == 'D' && char.IsDigit(keyName[1]))
            keyName = keyName[1].ToString();

        parts.Add(keyName);
        string combo = string.Join("+", parts);

        int id = _recordingHotkeyId;
        _recordingHotkeyId = 0;

        if (id == HotkeyService.OpenHotkeyId) _settings.Settings.OpenHotkey = combo;
        else if (id == HotkeyService.GameModeHotkeyId) _settings.Settings.GameModeHotkey = combo;
        else if (id == HotkeyService.QuickCleanHotkeyId) _settings.Settings.QuickCleanHotkey = combo;
        else if (id == HotkeyService.AudioToggleHotkeyId) _settings.Settings.AudioToggleHotkey = combo;
        else if (id == HotkeyService.StretchToggleHotkeyId) _settings.Settings.StretchToggleHotkey = combo;

        _settings.SaveSettings();
        RegisterAllHotkeys();
        StatusText.Text = $"Atalho salvo: {combo}";
        _osd.ShowNotification("\uE765", $"Atalho salvo: {combo}", null, OsdTone.Success);
    }

    // ==================== INSTALAÇÃO & DESINSTALAÇÃO NO WINDOWS ====================

    private void UpdateInstallStatusUi()
    {
        var st = InstallationService.GetInstallStatus();
        if (st.IsInstalled)
        {
            InstallModeBadgeText.Text = st.IsInnoSetup ? "Instalado (Setup)" : "Instalado";
            InstallModeBadgeText.Foreground = EmeraldBrush;
            InstallStatusDetailText.Text =
                $"Registrado no Menu Iniciar e Painel de Controle ({st.InstallDir}).";

            InstallWindowsBtn.Content = "Recriar Atalhos";
            InstallWindowsBtn.Background = BadgeBgBrush;
            InstallWindowsBtn.Foreground = PrimaryTextBrush;
            InstallWindowsBtn.BorderThickness = new Thickness(1);

            UninstallWindowsBtn.Content = "Desinstalar Zefir";
            UninstallWindowsBtn.Foreground = AmberBrush;
        }
        else
        {
            InstallModeBadgeText.Text = "Modo Portátil";
            InstallModeBadgeText.Foreground = MutedTextBrush;
            InstallStatusDetailText.Text =
                "Instale no Menu Iniciar, Área de Trabalho e Painel de Controle (Programas e Recursos) sem precisar de Admin.";

            InstallWindowsBtn.Content = "Instalar no Windows";
            InstallWindowsBtn.Background = CreateFrozenBrush(_theme.Accent);
            InstallWindowsBtn.Foreground = AccentForegroundBrush();
            InstallWindowsBtn.BorderThickness = new Thickness(0);

            UninstallWindowsBtn.Content = st.HasDesktopShortcut ? "Atualizar Atalhos" : "Atalho Área Trab.";
            UninstallWindowsBtn.Foreground = PrimaryTextBrush;
        }
    }

    private async void InstallWindowsBtn_Click(object sender, RoutedEventArgs e)
    {
        var st = InstallationService.GetInstallStatus();
        if (st.IsInstalled)
        {
            var (ok, msg) = InstallationService.CreateShortcuts(startMenu: true, desktop: true, exePathOverride: st.InstalledExePath);
            UpdateInstallStatusUi();
            _osd.ShowNotification(ok ? "\uE73E" : "\uE7BA", msg, null, ok ? OsdTone.Success : OsdTone.Warning);
            return;
        }

        InstallWindowsBtn.IsEnabled = false;
        try
        {
            var (ok, msg, shouldRelaunch, installedExe) = await Task.Run(() =>
                InstallationService.InstallFromCurrentExecutable(createDesktopShortcut: true));

            UpdateInstallStatusUi();
            if (ok)
            {
                ActivityLogService.Record("Instalação", msg);
                _osd.ShowNotification("\uE896", "Zefir instalado no Windows!", "Disponível no Menu Iniciar, Área de Trabalho e Painel de Controle", OsdTone.Success);

                if (shouldRelaunch && System.IO.File.Exists(installedExe))
                {
                    try
                    {
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(installedExe, "--install-handoff")
                        {
                            UseShellExecute = true
                        });
                        QuitApplication();
                    }
                    catch { }
                }
            }
            else
            {
                _osd.ShowNotification("\uE7BA", "Falha ao instalar", msg, OsdTone.Warning);
            }
        }
        finally
        {
            InstallWindowsBtn.IsEnabled = true;
        }
    }

    private void UninstallOrShortcutBtn_Click(object sender, RoutedEventArgs e)
    {
        var st = InstallationService.GetInstallStatus();
        if (!st.IsInstalled)
        {
            var (ok, msg) = InstallationService.CreateShortcuts(startMenu: true, desktop: true);
            UpdateInstallStatusUi();
            _osd.ShowNotification(ok ? "\uE73E" : "\uE7BA", msg, null, ok ? OsdTone.Success : OsdTone.Warning);
            return;
        }

        if (st.IsInnoSetup && !string.IsNullOrEmpty(st.InnoUninstallerPath))
        {
            ShowCustomConfirmModal(
                title: "Desinstalar o Zefir do Windows?",
                badges: "Desinstalador oficial do Windows  •  Remoção limpa",
                whatItDoes: "Abre o desinstalador oficial do Zefir para remover o programa, atalhos do Menu Iniciar/Área de Trabalho, inicialização automática e registro no Painel de Controle.",
                benefits: "• Remoção 100% limpa sem deixar rastros no sistema.\n• Você poderá escolher se deseja manter ou apagar suas configurações salvas.",
                drawbacks: "• O Zefir será encerrado imediatamente para permitir a remoção completa dos arquivos.",
                confirmLabel: "Desinstalar agora",
                onConfirmAsync: () =>
                {
                    if (InstallationService.LaunchInnoUninstaller(st.InnoUninstallerPath!))
                    {
                        QuitApplication();
                    }
                    return Task.CompletedTask;
                });
            return;
        }

        ShowCustomConfirmModal(
            title: "Desinstalar o Zefir do Windows?",
            badges: "Remoção 100% limpa  •  Sem rastros",
            whatItDoes: "Remove o Zefir de %LOCALAPPDATA%\\Programs\\Zefir, exclui os atalhos do Menu Iniciar e da Área de Trabalho, desativa a inicialização automática, limpa a entrada no Painel de Controle e apaga configurações/logs salvos.",
            benefits: "• Deixa o Windows exatamente como antes, sem arquivos órfãos nem chaves de registro sobrando.",
            drawbacks: "• Seus perfis de jogos e atalhos salvos serão apagados (faça um Exportar .json antes se quiser guardar backup).",
            confirmLabel: "Desinstalar limpo",
            onConfirmAsync: () =>
            {
                InstallationService.UninstallClean(removeUserData: true, restoreWindowsTweaks: false);
                QuitApplication();
                return Task.CompletedTask;
            });
    }

    // ==================== ATUALIZAÇÕES & SAÍDA ====================

    private void CheckUpdatesBtn_Click(object sender, RoutedEventArgs e)
        => _ = CheckUpdatesAsync(showUpToDateMsg: true);

    private async Task CheckUpdatesAsync(bool showUpToDateMsg)
    {
        if (showUpToDateMsg) StatusText.Text = "Verificando atualizações...";
        try
        {
            var info = await UpdateService.CheckForUpdateAsync();
            if (info != null)
            {
                _pendingUpdate = info;
                UpdateBannerText.Text = $"Nova versão v{info.Version} disponível!";
                UpdateBanner.Visibility = Visibility.Visible;
                StatusText.Text = $"Atualização v{info.Version} pronta";
            }
            else if (showUpToDateMsg)
            {
                StatusText.Text = $"Zefir v{App.AppVersion} está atualizado";
            }
        }
        catch
        {
            if (showUpToDateMsg) StatusText.Text = "Nenhuma release publicada ainda";
        }
    }

    private async void UpdateNowBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_pendingUpdate == null) return;
        UpdateNowBtn.IsEnabled = false;
        UpdateBannerText.Text = "Baixando atualização...";

        try
        {
            bool applied = await UpdateService.DownloadAndApplyAsync(
                _pendingUpdate,
                pct => Dispatcher.BeginInvoke(() => UpdateBannerText.Text = $"Baixando v{_pendingUpdate.Version}... {pct}%"));
            if (applied) QuitApplication();
        }
        catch (Exception ex)
        {
            App.LogError("MainWindow.UpdateNowBtn_Click", ex);
            UpdateBannerText.Text = "Falha ao baixar atualização";
            UpdateNowBtn.IsEnabled = true;
        }
    }

    private void QuitBtn_Click(object sender, RoutedEventArgs e) => QuitApplication();

    private void QuitApplication()
    {
        try
        {
            SystemEvents.UserPreferenceChanged -= OnSystemPreferenceChanged;
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            _deviceChangeDebounceTimer.Stop();
            _deviceChangeHwndSource?.RemoveHook(OnDeviceChangeWndProc);
            _stretchTestTimer.Stop();
            _isStretchTesting = false;
            _rawMouse.Dispose();
            _forensics.StopSession(saveReport: false);
            if (_gameMode.IsActive || _gameMode.ActiveScenario != "normal") _gameMode.Deactivate();
            if (DisplayStretchService.IsStretched) DisplayStretchService.RestoreNativeResolution();
            if (DisplayVibranceService.IsBoosted) DisplayVibranceService.RestoreOriginalVibrance();
            if (_autoAudioSwitchedReason != null &&
                (_autoAudioRestorable || !_settings.Settings.AutoAudioOnlyRestoreIfSwitched) &&
                !string.IsNullOrWhiteSpace(_settings.Settings.DesktopAudioDeviceId))
            {
                ApplyAudioProfile(_settings.Settings, toHeadset: false);
            }
            AdvancedTweaksService.DisableHighPrecisionTimer();
            CpuTopologyService.RestoreAllAffinities();
            EcoQosService.RestoreAllEcoQos();
            EcoQosService.SetKeepDisplayAwake(false);
            if (_settings.Settings.SyncWithMixers)
            {
                EcosystemSyncService.NotifyMixersGameMode(false, null, _settings.Settings.MixersDuckPercent);
            }
            _settings.SaveSettings();
            _hotkey.Dispose();
            _tray.Dispose();
            _osd.Close();
        }
        catch
        {
        }
        System.Windows.Application.Current.Shutdown();
    }
}
