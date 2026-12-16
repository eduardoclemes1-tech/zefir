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
    // ==================== TAB 3: LIMPEZA ====================

    private async Task RefreshScanAsync()
    {
        if (_isScanning) return;
        _isScanning = true;
        RescanBtn.IsEnabled = false;
        CleanTotalSizeText.Text = "Analisando...";

        try
        {
            await Task.Run(() => _cleaner.ScanAll(_categories, _settings.Settings.ProtectRecentTemp24h));
            _hasScannedOnce = true;
            RenderCategoriesList();
        }
        finally
        {
            _isScanning = false;
            RescanBtn.IsEnabled = true;
        }
    }

    private void RenderCategoriesList()
    {
        CategoriesPanel.Children.Clear();
        bool isAdmin = WindowsThemeService.IsRunningAsAdmin();
        long selectedBytes = 0;
        int selectedFiles = 0;

        foreach (var cat in _categories)
        {
            if (cat.IsEnabled)
            {
                selectedBytes += cat.ScannedBytes;
                selectedFiles += cat.ScannedFiles;
            }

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
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var icon = new TextBlock
            {
                Text = cat.Glyph,
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 14,
                Foreground = cat.IsEnabled ? CreateFrozenBrush(_theme.Accent) : MutedTextBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };
            Grid.SetColumn(icon, 0);
            grid.Children.Add(icon);

            var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            titleRow.Children.Add(new TextBlock
            {
                Text = cat.Name,
                Foreground = PrimaryTextBrush,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            if (cat.RequiresAdmin && !isAdmin)
            {
                titleRow.Children.Add(new Border
                {
                    Background = BadgeBgBrush,
                    CornerRadius = new CornerRadius(2),
                    Padding = new Thickness(4, 0, 4, 0),
                    Margin = new Thickness(5, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock { Text = "ADMIN", Foreground = AmberBrush, FontSize = 8.5, FontWeight = FontWeights.SemiBold }
                });
            }
            textStack.Children.Add(titleRow);
            textStack.Children.Add(new TextBlock
            {
                Text = cat.Description,
                Foreground = MutedTextBrush,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 10,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            Grid.SetColumn(textStack, 1);
            grid.Children.Add(textStack);

            var sizeStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 10, 0) };
            sizeStack.Children.Add(new TextBlock
            {
                Text = SystemHealthService.FormatBytes(cat.ScannedBytes),
                Foreground = cat.ScannedBytes > 0 ? PrimaryTextBrush : MutedTextBrush,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Right
            });
            sizeStack.Children.Add(new TextBlock
            {
                Text = $"{cat.ScannedFiles} itens",
                Foreground = MutedTextBrush,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 9.5,
                HorizontalAlignment = HorizontalAlignment.Right
            });
            Grid.SetColumn(sizeStack, 2);
            grid.Children.Add(sizeStack);

            var toggle = new CheckBox
            {
                Style = (Style)FindResource("CompactSwitchStyle"),
                IsChecked = cat.IsEnabled,
                VerticalAlignment = VerticalAlignment.Center
            };
            toggle.Click += (_, _) =>
            {
                cat.IsEnabled = toggle.IsChecked == true;
                if (cat.IsEnabled) _settings.Settings.DisabledCategories.Remove(cat.Id);
                else _settings.Settings.DisabledCategories.Add(cat.Id);
                _settings.SaveSettings();
                RenderCategoriesList();
            };
            Grid.SetColumn(toggle, 3);
            grid.Children.Add(toggle);

            card.Child = grid;
            CategoriesPanel.Children.Add(card);
        }

        CleanTotalSizeText.Text = SystemHealthService.FormatBytes(selectedBytes);
        CleanSubStatusText.Text = selectedBytes > 0
            ? $"{selectedFiles} arquivos prontos para limpar com segurança"
            : "Seu sistema está limpinho!";
    }

    private async void RescanBtn_Click(object sender, RoutedEventArgs e)
        => await RefreshScanAsync();

    private async void CleanNowBtn_Click(object sender, RoutedEventArgs e)
        => await RunCleanAsync(silentOsd: false);

    private async Task RunCleanAsync(bool silentOsd)
    {
        if (_isCleaning) return;
        _isCleaning = true;
        CleanNowBtn.IsEnabled = false;
        RescanBtn.IsEnabled = false;

        try
        {
            bool gameRunning = _gameMode.IsActive || await Task.Run(() =>
                _gameMode.FindRunningWatchedGame() != null || SystemHealthService.IsAnyFullscreenOrD3DGameActive());
            var res = await Task.Run(() => _cleaner.CleanSelected(
                _categories,
                _settings.Settings.ProtectRecentTemp24h,
                status => Dispatcher.BeginInvoke(() => CleanSubStatusText.Text = status),
                gameCurrentlyRunning: gameRunning));

            _settings.Settings.LastAutoCleanUtc = DateTime.UtcNow;
            if (res.FreedBytes > 0)
            {
                _settings.Settings.TotalBytesFreed += res.FreedBytes;
                ActivityLogService.Record("Limpeza", $"Liberou {SystemHealthService.FormatBytes(res.FreedBytes)} ({res.DeletedFiles} arquivos)");
            }
            _settings.SaveSettings();
            UpdateTotalFreedFooter();
            UpdateHealthUi();

            await Task.Run(() => _cleaner.ScanAll(_categories, _settings.Settings.ProtectRecentTemp24h));
            RenderCategoriesList();

            string msg = res.FreedBytes > 0
                ? $"Zefir liberou {SystemHealthService.FormatBytes(res.FreedBytes)} ({res.DeletedFiles} arquivos)"
                : "Nenhum arquivo pendente para limpar";
            CleanSubStatusText.Text = msg;

            if (silentOsd || res.FreedBytes > 0)
            {
                _osd.ShowMessage("\uE74D", msg, suppressInFullscreen: silentOsd);
            }
        }
        finally
        {
            _isCleaning = false;
            CleanNowBtn.IsEnabled = true;
            RescanBtn.IsEnabled = true;
        }
    }

    private void AutoCleanModeBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string mode)
        {
            _settings.Settings.AutoCleanMode = mode;
            _settings.SaveSettings();
            UpdateAutoCleanButtons();
        }
    }

    private async void ScanLargeFilesBtn_Click(object sender, RoutedEventArgs e)
    {
        await RefreshLargeFilesAsync();
    }

    private async Task RefreshLargeFilesAsync()
    {
        ScanLargeFilesBtn.IsEnabled = false;
        ScanLargeFilesBtn.Content = "Buscando...";
        try
        {
            var files = await Task.Run(() => SystemDiagnosticsService.FindLargeFiles());
            LargeFilesPanel.Children.Clear();
            LargeFilesPanel.Visibility = Visibility.Visible;

            if (files.Count == 0)
            {
                LargeFilesPanel.Children.Add(new TextBlock
                {
                    Text = "Nenhum arquivo acima de 250 MB encontrado nas suas pastas pessoais.",
                    Foreground = MutedTextBrush,
                    FontSize = 10,
                    TextWrapping = TextWrapping.Wrap
                });
                return;
            }

            foreach (var f in files)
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

                var infoStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
                infoStack.Children.Add(new TextBlock
                {
                    Text = f.FileName,
                    Foreground = PrimaryTextBrush,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 10.2,
                    FontWeight = FontWeights.SemiBold,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    ToolTip = f.FullPath
                });
                infoStack.Children.Add(new TextBlock
                {
                    Text = $"{SystemHealthService.FormatBytes(f.SizeBytes)} • {f.FolderLabel}",
                    Foreground = MutedTextBrush,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 9.2
                });
                Grid.SetColumn(infoStack, 0);
                grid.Children.Add(infoStack);

                var btnStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                string filePath = f.FullPath;
                string fileName = f.FileName;
                long sizeBytes = f.SizeBytes;

                var openBtn = new Button
                {
                    Content = "Pasta",
                    Style = (Style)FindResource("PillButtonStyle"),
                    FontSize = 9.2,
                    Padding = new Thickness(6, 2, 6, 2),
                    Margin = new Thickness(0, 0, 4, 0),
                    ToolTip = "Abrir local no Explorador de Arquivos"
                };
                openBtn.Click += (_, _) => SystemDiagnosticsService.RevealFileInExplorer(filePath);
                btnStack.Children.Add(openBtn);

                var delBtn = new Button
                {
                    Content = "Lixeira",
                    Style = (Style)FindResource("PillButtonStyle"),
                    FontSize = 9.2,
                    Padding = new Thickness(6, 2, 6, 2),
                    ToolTip = "Enviar com segurança para a Lixeira"
                };
                delBtn.Click += (_, _) =>
                {
                    ShowCustomConfirmModal(
                        title: $"Mover '{fileName}' para a Lixeira?",
                        badges: $"{SystemHealthService.FormatBytes(sizeBytes)}  •  Recuperável pela Lixeira",
                        whatItDoes: $"Move o arquivo '{filePath}' para a Lixeira do Windows (nunca faz exclusão permanente).",
                        benefits: $"• Ajuda a liberar {SystemHealthService.FormatBytes(sizeBytes)} de espaço em disco após esvaziar a Lixeira.",
                        drawbacks: "• Certifique-se de que não precisa mais deste arquivo pessoal/instalador/vídeo antes de movê-lo.",
                        confirmLabel: "Mover para Lixeira",
                        onConfirmAsync: async () =>
                        {
                            var (ok, msg) = await Task.Run(() => SystemDiagnosticsService.SendFileToRecycleBin(filePath));
                            if (ok) ActivityLogService.Record("Arquivos Grandes", msg);
                            _osd.ShowMessage(ok ? "\uE74D" : "\uE7BA", msg);
                            await RefreshLargeFilesAsync();
                            _ = RefreshScanAsync();
                        });
                };
                btnStack.Children.Add(delBtn);

                Grid.SetColumn(btnStack, 1);
                grid.Children.Add(btnStack);

                rowBorder.Child = grid;
                LargeFilesPanel.Children.Add(rowBorder);
            }
        }
        finally
        {
            ScanLargeFilesBtn.Content = "Rebuscar";
            ScanLargeFilesBtn.IsEnabled = true;
        }
    }

    private void UpdateAutoCleanButtons()
    {
        AutoThresholdBtn.Content = _settings.Settings.AutoCleanThresholdMb >= 1024
            ? $"> {_settings.Settings.AutoCleanThresholdMb / 1024} GB"
            : $"> {_settings.Settings.AutoCleanThresholdMb} MB";

        var buttons = new[] { AutoOffBtn, AutoStartupBtn, AutoDailyBtn, AutoThresholdBtn };
        var activeBg = CreateFrozenBrush(_theme.Accent);
        var activeFg = AccentForegroundBrush();
        var inactiveBg = BadgeBgBrush;

        foreach (var b in buttons)
        {
            bool active = string.Equals(b.Tag as string, _settings.Settings.AutoCleanMode, StringComparison.OrdinalIgnoreCase);
            b.Background = active ? activeBg : inactiveBg;
            b.Foreground = active ? activeFg : PrimaryTextBrush;
        }
    }

    private void UpdateTotalFreedFooter()
    {
        TotalFreedFooterText.Text = $"Total já liberado: {SystemHealthService.FormatBytes(_settings.Settings.TotalBytesFreed)}";
    }

}
