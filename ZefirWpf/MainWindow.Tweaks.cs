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
    // ==================== TAB 4: AJUSTES WINDOWS & REDE ====================

    private void RefreshTweaksList()
    {
        _tweaks = TweaksService.LoadTweaks();
        TweaksListPanel.Children.Clear();

        foreach (var tweak in _tweaks)
        {
            var card = new Border
            {
                Background = CreateFrozenBrush(_theme.CardBg),
                BorderBrush = CreateFrozenBrush(_theme.CardBorder),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(11, 8, 11, 8),
                Margin = new Thickness(0, 0, 0, 6)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            titleRow.Children.Add(new TextBlock
            {
                Text = tweak.Title,
                Foreground = PrimaryTextBrush,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold
            });
            titleRow.Children.Add(new Border
            {
                Background = BadgeBgBrush,
                CornerRadius = new CornerRadius(2),
                Padding = new Thickness(4, 0, 4, 0),
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = tweak.ImpactTag,
                    Foreground = CreateFrozenBrush(_theme.AccentHover),
                    FontSize = 8.5,
                    FontWeight = FontWeights.SemiBold
                }
            });
            textStack.Children.Add(titleRow);
            textStack.Children.Add(new TextBlock
            {
                Text = tweak.Description,
                Foreground = MutedTextBrush,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 10,
                TextWrapping = TextWrapping.Wrap
            });
            Grid.SetColumn(textStack, 0);
            grid.Children.Add(textStack);

            var toggle = new CheckBox
            {
                Style = (Style)FindResource("CompactSwitchStyle"),
                IsChecked = tweak.IsApplied,
                VerticalAlignment = VerticalAlignment.Center
            };
            toggle.Click += (_, _) =>
            {
                bool apply = toggle.IsChecked == true;
                var (ok, msg) = TweaksService.SetTweak(tweak.Id, apply);
                if (!ok) toggle.IsChecked = tweak.IsApplied;
                else
                {
                    tweak.IsApplied = apply;
                    ActivityLogService.Record("Windows", msg);
                }
                _osd.ShowMessage(ok ? "\uE73E" : "\uE7BA", msg);
            };
            Grid.SetColumn(toggle, 1);
            grid.Children.Add(toggle);

            card.Child = grid;
            TweaksListPanel.Children.Add(card);
        }

        if (_advancedSectionExpanded)
        {
            _ = RefreshAdvancedTweaksListAsync();
        }
    }

    private void ToggleAdvancedSectionBtn_Click(object sender, RoutedEventArgs e)
    {
        _advancedSectionExpanded = !_advancedSectionExpanded;
        AdvancedFilterBar.Visibility = _advancedSectionExpanded ? Visibility.Visible : Visibility.Collapsed;
        AdvancedTweaksListPanel.Visibility = _advancedSectionExpanded ? Visibility.Visible : Visibility.Collapsed;
        ToggleAdvancedSectionBtn.Content = _advancedSectionExpanded ? "Ocultar" : "Expandir";
        if (_advancedSectionExpanded)
        {
            UpdateAdvancedFilterButtons();
            _ = RefreshAdvancedTweaksListAsync();
        }
    }

    private void AdvFilterBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string filter)
        {
            _advancedFilter = filter;
            UpdateAdvancedFilterButtons();
            if (_advancedTweaks.Count > 0) RenderAdvancedTweaksList();
            else _ = RefreshAdvancedTweaksListAsync();
        }
    }

    private void UpdateAdvancedFilterButtons()
    {
        var buttons = new[] { AdvFilterAllBtn, AdvFilterHwBtn, AdvFilterGpoBtn, AdvFilterMaintBtn };
        var activeBg = CreateFrozenBrush(_theme.Accent);
        var activeFg = AccentForegroundBrush();
        var inactiveBg = BadgeBgBrush;
        foreach (var b in buttons)
        {
            bool active = string.Equals(b.Tag as string, _advancedFilter, StringComparison.OrdinalIgnoreCase);
            b.Background = active ? activeBg : inactiveBg;
            b.Foreground = active ? activeFg : PrimaryTextBrush;
        }
    }

    private bool MatchesAdvancedFilter(AdvancedTweakItem item)
    {
        return _advancedFilter switch
        {
            "gpo" => item.Id.StartsWith("gpo_", StringComparison.OrdinalIgnoreCase),
            "maint" => item.IsActionOnly,
            "hw" => !item.Id.StartsWith("gpo_", StringComparison.OrdinalIgnoreCase) && !item.IsActionOnly,
            _ => true
        };
    }

    private async Task RefreshAdvancedTweaksListAsync()
    {
        var loaded = await Task.Run(() => AdvancedTweaksService.LoadAdvancedTweaks(_settings));
        _advancedTweaks = loaded;
        RenderAdvancedTweaksList();
    }

    private void RefreshAdvancedTweaksList()
    {
        _ = RefreshAdvancedTweaksListAsync();
    }

    private void RenderAdvancedTweaksList()
    {
        AdvancedTweaksListPanel.Children.Clear();
        bool isAdmin = WindowsThemeService.IsRunningAsAdmin();

        foreach (var item in _advancedTweaks.Where(MatchesAdvancedFilter))
        {
            var card = new Border
            {
                Background = CreateFrozenBrush(_theme.CardSubBg),
                BorderBrush = CreateFrozenBrush(Color.FromArgb(56, 251, 191, 36)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 0, 0, 5)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            var titleRow = new WrapPanel { Orientation = Orientation.Horizontal };
            titleRow.Children.Add(new TextBlock
            {
                Text = item.Title,
                Foreground = PrimaryTextBrush,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 5, 1)
            });

            titleRow.Children.Add(CreateSmallBadge(item.ImpactTag, AmberBrush));
            if (item.RequiresAdmin && !isAdmin)
            {
                titleRow.Children.Add(CreateSmallBadge("ADMIN", AmberBrush));
            }
            if (item.RequiresReboot)
            {
                titleRow.Children.Add(CreateSmallBadge("REINICIAR", SecondaryTextBrush));
            }

            textStack.Children.Add(titleRow);
            textStack.Children.Add(new TextBlock
            {
                Text = item.ShortDescription,
                Foreground = MutedTextBrush,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 9.8,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0)
            });
            Grid.SetColumn(textStack, 0);
            grid.Children.Add(textStack);

            var captured = item;
            if (item.IsActionOnly)
            {
                var actionBtn = new Button
                {
                    Content = "Executar",
                    Style = (Style)FindResource("PillButtonStyle"),
                    FontSize = 10,
                    Padding = new Thickness(8, 3, 8, 3),
                    VerticalAlignment = VerticalAlignment.Center
                };
                actionBtn.Click += (_, _) => ShowAdvancedWarningModal(captured, null);
                Grid.SetColumn(actionBtn, 1);
                grid.Children.Add(actionBtn);
            }
            else
            {
                var toggle = new CheckBox
                {
                    Style = (Style)FindResource("CompactSwitchStyle"),
                    IsChecked = item.IsApplied,
                    VerticalAlignment = VerticalAlignment.Center
                };
                toggle.Click += (_, _) =>
                {
                    bool wantEnable = toggle.IsChecked == true;
                    if (wantEnable)
                    {
                        // Segura desligado até o usuário confirmar conscientemente no aviso
                        toggle.IsChecked = false;
                        ShowAdvancedWarningModal(captured, toggle);
                    }
                    else
                    {
                        var (ok, msg) = AdvancedTweaksService.ApplyAdvancedTweak(captured.Id, false, _settings, _gameMode.IsActive, _gameMode);
                        if (!ok) toggle.IsChecked = captured.IsApplied;
                        else
                        {
                            captured.IsApplied = false;
                            if (captured.Id == "auto_standby_guard") UpdateStandbyGuardUi();
                            ActivityLogService.Record("Avançado", $"{captured.Title} — revertido");
                        }
                        _osd.ShowMessage(ok ? "\uE73E" : "\uE7BA", msg);
                    }
                };
                Grid.SetColumn(toggle, 1);
                grid.Children.Add(toggle);
            }

            card.Child = grid;
            AdvancedTweaksListPanel.Children.Add(card);
        }
    }

    private static Border CreateSmallBadge(string text, SolidColorBrush fg)
    {
        return new Border
        {
            Background = BadgeBgBrush,
            CornerRadius = new CornerRadius(2),
            Padding = new Thickness(4, 0, 4, 0),
            Margin = new Thickness(0, 0, 4, 1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = text,
                Foreground = fg,
                FontSize = 8.2,
                FontWeight = FontWeights.SemiBold
            }
        };
    }

    private void ShowAdvancedWarningModal(AdvancedTweakItem item, CheckBox? sourceToggle)
    {
        _pendingCustomConfirmAction = null;
        _pendingAdvancedTweak = item;
        _pendingAdvancedToggle = sourceToggle;

        AdvModalTitleText.Text = item.Title;
        var flags = new List<string> { "100% reversível" };
        if (item.RequiresAdmin) flags.Add("Requer Modo Admin");
        if (item.RequiresReboot) flags.Add("Requer reiniciar o PC");
        AdvModalBadgesText.Text = string.Join("  •  ", flags);

        AdvModalWhatText.Text = item.WhatItDoes;
        AdvModalBenefitsText.Text = item.Benefits;
        AdvModalDrawbacksText.Text = item.Drawbacks;
        AdvModalConfirmBtn.Content = item.IsActionOnly ? "Entendi, executar" : "Entendi, ativar";

        AdvancedWarningOverlay.Visibility = Visibility.Visible;
    }

    private void ShowCustomConfirmModal(
        string title,
        string badges,
        string whatItDoes,
        string benefits,
        string drawbacks,
        string confirmLabel,
        Func<Task> onConfirmAsync)
    {
        _pendingAdvancedTweak = null;
        _pendingAdvancedToggle = null;
        _pendingCustomConfirmAction = onConfirmAsync;

        AdvModalTitleText.Text = title;
        AdvModalBadgesText.Text = badges;
        AdvModalWhatText.Text = whatItDoes;
        AdvModalBenefitsText.Text = benefits;
        AdvModalDrawbacksText.Text = drawbacks;
        AdvModalConfirmBtn.Content = confirmLabel;

        AdvancedWarningOverlay.Visibility = Visibility.Visible;
    }

    private void AdvModalCancelBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_isStretchTesting)
        {
            CancelStretchTestAndRevert();
            return;
        }
        CloseAdvancedWarningModal();
    }

    private async void AdvModalConfirmBtn_Click(object sender, RoutedEventArgs e)
    {
        var customAction = _pendingCustomConfirmAction;
        var item = _pendingAdvancedTweak;
        var toggle = _pendingAdvancedToggle;

        // Se o usuário confirmou o teste de resolução, desarma a reversão automática antes de fechar o modal
        if (_isStretchTesting)
        {
            _stretchTestTimer.Stop();
            _isStretchTesting = false;
        }

        CloseAdvancedWarningModal();

        if (customAction != null)
        {
            await customAction();
            return;
        }

        if (item == null) return;

        var (ok, msg) = await Task.Run(() =>
            AdvancedTweaksService.ApplyAdvancedTweak(item.Id, true, _settings, _gameMode.IsActive, _gameMode));

        if (!item.IsActionOnly)
        {
            item.IsApplied = ok;
            if (toggle != null) toggle.IsChecked = ok;
            if (item.Id == "auto_standby_guard") UpdateStandbyGuardUi();
        }
        else
        {
            UpdateHealthUi();
        }

        if (ok) ActivityLogService.Record("Avançado", msg);
        _osd.ShowMessage(ok ? "\uE73E" : "\uE7BA", msg);
    }

    private void CloseAdvancedWarningModal()
    {
        if (_isStretchTesting)
        {
            _stretchTestTimer.Stop();
            _isStretchTesting = false;
            DisplayStretchService.RestoreNativeResolution();
            UpdateQuickStretchButtonUi();
        }
        AdvancedWarningOverlay.Visibility = Visibility.Collapsed;
        _pendingAdvancedTweak = null;
        _pendingAdvancedToggle = null;
        _pendingCustomConfirmAction = null;
    }

    private void CreateRestorePointBtn_Click(object sender, RoutedEventArgs e)
    {
        ShowCustomConfirmModal(
            title: "Criar Ponto de Restauração do Windows",
            badges: "Requer Modo Admin  •  Backup nativo do sistema",
            whatItDoes: "Executa Checkpoint-Computer do Windows para salvar um ponto de restauração do Registro, drivers e configurações atuais do sistema.",
            benefits: "• Permite reverter o Windows facilmente caso você teste ajustes avançados e queira voltar ao estado exato de hoje.\n• Não altera seus arquivos pessoais.",
            drawbacks: "• Ocupa espaço temporário gerenciado pela Proteção do Sistema no Disco C:\\ e leva cerca de 10 a 30 segundos.\n• O Windows permite no máximo 1 ponto automático a cada 24 horas.",
            confirmLabel: "Criar Ponto agora",
            onConfirmAsync: async () =>
            {
                CreateRestorePointBtn.IsEnabled = false;
                CreateRestorePointBtn.Content = "Criando...";
                RestorePointStatusText.Text = "Criando Ponto de Restauração do Windows (pode levar ~20s)...";
                try
                {
                    var (ok, msg) = await Task.Run(SystemDiagnosticsService.CreateSystemRestorePoint);
                    RestorePointStatusText.Text = msg;
                    if (ok) ActivityLogService.Record("Backup", msg);
                    _osd.ShowMessage(ok ? "\uE73E" : "\uE7BA", msg);
                }
                finally
                {
                    CreateRestorePointBtn.Content = "Criar Backup";
                    CreateRestorePointBtn.IsEnabled = true;
                }
            });
    }

    private async void FlushDnsBtn_Click(object sender, RoutedEventArgs e)
    {
        var (ok, msg) = await Task.Run(TweaksService.FlushDns);
        _osd.ShowMessage(ok ? "\uE774" : "\uE7BA", msg);
    }

    private async void DnsCloudflareBtn_Click(object sender, RoutedEventArgs e)
    {
        var (ok, msg) = await Task.Run(() => TweaksService.ApplyFastDns("cloudflare"));
        if (ok) ActivityLogService.Record("Rede", msg);
        _osd.ShowMessage(ok ? "\uE774" : "\uE72E", msg);
    }

    private async void DnsGoogleBtn_Click(object sender, RoutedEventArgs e)
    {
        var (ok, msg) = await Task.Run(() => TweaksService.ApplyFastDns("google"));
        if (ok) ActivityLogService.Record("Rede", msg);
        _osd.ShowMessage(ok ? "\uE774" : "\uE72E", msg);
    }

    private async void DnsAutoBtn_Click(object sender, RoutedEventArgs e)
    {
        var (ok, msg) = await Task.Run(() => TweaksService.ApplyFastDns("auto"));
        if (ok) ActivityLogService.Record("Rede", msg);
        _osd.ShowMessage(ok ? "\uE774" : "\uE72E", msg);
    }

    private async void TestPingBtn_Click(object sender, RoutedEventArgs e)
    {
        TestPingBtn.IsEnabled = false;
        TestPingBtn.Content = "Testando latência...";
        PingResultText.Visibility = Visibility.Visible;
        PingResultText.Text = "Medindo ping...";

        try
        {
            var results = await TweaksService.TestPingAsync();
            var parts = results.Select(r => r.Success ? $"{r.Label}: {r.RoundtripMs} ms" : $"{r.Label}: falha");
            PingResultText.Text = string.Join("  •  ", parts);
        }
        catch
        {
            PingResultText.Text = "Não foi possível medir a latência.";
        }
        finally
        {
            TestPingBtn.Content = "Ping Rápido";
            TestPingBtn.IsEnabled = true;
        }
    }

    private async void RunNetworkXRayBtn_Click(object sender, RoutedEventArgs e)
    {
        RunNetworkXRayBtn.IsEnabled = false;
        RunNetworkXRayBtn.Content = "Analisando...";
        NetworkSparklineHost.Visibility = Visibility.Visible;
        NetworkXRayLinkText.Text = "Testando link físico, roteador e estabilidade (10 pacotes)...";
        NetworkXRayDetailText.Text = "";

        try
        {
            var r = await BenchmarkAndXRayService.RunNetworkXRayAsync();
            string linkLabel = r.LinkSpeedMbps > 0 ? $"{r.LinkSpeedMbps} Mbps" : "N/D";
            if (r.IsLinkCapped100Mbps)
            {
                NetworkXRayLinkText.Foreground = AmberBrush;
                NetworkXRayLinkText.Text = $"⚠️ {r.ConnectionType} ({r.InterfaceName}) em {linkLabel} — cabo/porta capado em 100 Mbps!";
            }
            else
            {
                NetworkXRayLinkText.Foreground = EmeraldBrush;
                NetworkXRayLinkText.Text = $"✓ {r.ConnectionType} ({r.InterfaceName}) • Link: {linkLabel}";
            }

            NetworkXRayDetailText.Text =
                $"Roteador: {r.RouterAvgMs:0.#} ms (jitter {r.RouterJitterMs:0.#} ms, perda {r.RouterLossPct}%)\n" +
                $"Internet 1.1.1.1: {r.InternetAvgMs:0.#} ms (jitter {r.InternetJitterMs:0.#} ms, perda {r.InternetLossPct}%)";

            DrawSparkline(NetworkSparkline, NetworkSparklineCanvas, r.InternetSamplesMs);
            ActivityLogService.Record("Rede", $"Raio-X: {r.ConnectionType} {linkLabel} • Ping {r.InternetAvgMs:0.#} ms • Jitter {r.InternetJitterMs:0.#} ms");
        }
        catch
        {
            NetworkXRayLinkText.Text = "Não foi possível completar o Raio-X de Rede.";
        }
        finally
        {
            RunNetworkXRayBtn.Content = "Raio-X (Jitter + Cabo)";
            RunNetworkXRayBtn.IsEnabled = true;
        }
    }

    private async void RunJitterBtn_Click(object sender, RoutedEventArgs e)
    {
        RunJitterBtn.IsEnabled = false;
        RunJitterBtn.Content = "Medindo...";
        BenchmarkResultHost.Visibility = Visibility.Visible;
        BenchmarkHeadlineText.Text = "Medindo jitter do agendador do Windows...";
        BenchmarkDetailText.Text = "";

        try
        {
            var j = await BenchmarkAndXRayService.RunSchedulerJitterTestAsync();
            BenchmarkHeadlineText.Text = $"Fluidez do Sistema: Nota {j.Grade} • Desvio médio: {j.AvgDeviationMs:0.##} ms (pico {j.MaxSpikeMs:0.##} ms)";
            BenchmarkDetailText.Text = j.Summary;
            JitterSparklineCanvas.Visibility = Visibility.Visible;
            DrawSparkline(JitterSparkline, JitterSparklineCanvas, j.SamplesMs);
            ActivityLogService.Record("Benchmark", $"Fluidez Nota {j.Grade} (jitter médio {j.AvgDeviationMs:0.##} ms)");
        }
        finally
        {
            RunJitterBtn.Content = "Medir Fluidez (Jitter)";
            RunJitterBtn.IsEnabled = true;
        }
    }

    private async void RunZefirScoreBtn_Click(object sender, RoutedEventArgs e)
    {
        RunZefirScoreBtn.IsEnabled = false;
        RunZefirScoreBtn.Content = "Calculando...";
        BenchmarkResultHost.Visibility = Visibility.Visible;
        JitterSparklineCanvas.Visibility = Visibility.Collapsed;
        BenchmarkHeadlineText.Text = "Executando benchmark real (Jitter + SSD + Rede + RAM)...";
        BenchmarkDetailText.Text = "";

        try
        {
            var (cur, prev) = await BenchmarkAndXRayService.RunZefirScoreBenchmarkAsync();
            string deltaStr = "";
            if (prev != null)
            {
                int diff = cur.TotalScore - prev.TotalScore;
                string sign = diff >= 0 ? "+" : "";
                deltaStr = $" (anterior: {prev.TotalScore} • {sign}{diff} pts)";
            }

            BenchmarkHeadlineText.Text = $"Zefir Score: {cur.TotalScore}/100 (Nota {cur.Grade}){deltaStr}";
            BenchmarkDetailText.Text =
                $"Jitter SO: {cur.JitterMs:0.##} ms • Disco 1MB: {cur.DiskMs:0.#} ms • Ping: {cur.NetMs:0.#} ms • RAM livre: {cur.FreeRamPct}%";
            ActivityLogService.Record("Benchmark", $"Zefir Score: {cur.TotalScore}/100 (Nota {cur.Grade}){deltaStr}");
        }
        finally
        {
            RunZefirScoreBtn.Content = "Rodar Zefir Score";
            RunZefirScoreBtn.IsEnabled = true;
        }
    }

    private static void DrawSparkline(Polyline line, Canvas canvas, List<double> samples)
    {
        line.Points.Clear();
        if (samples == null || samples.Count < 2) return;

        double w = canvas.ActualWidth > 40 ? canvas.ActualWidth : 330;
        double h = canvas.Height > 10 ? canvas.Height - 4 : 30;
        double min = samples.Min();
        double max = samples.Max();
        double range = Math.Max(1.0, max - min);

        for (int i = 0; i < samples.Count; i++)
        {
            double x = (i / (double)(samples.Count - 1)) * w;
            double norm = (samples[i] - min) / range;
            double y = h - (norm * (h - 4)) + 2;
            line.Points.Add(new Point(x, y));
        }
    }

    private void RestoreDefaultsBtn_Click(object sender, RoutedEventArgs e)
    {
        TweaksService.RestoreAllDefaults();
        RefreshTweaksList();
        _osd.ShowMessage("\uE777", "Ajustes restaurados para o padrão do Windows");
    }

}
