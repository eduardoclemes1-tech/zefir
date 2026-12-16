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
    // ==================== TAB 3: GERENCIADOR DE BOOT ====================

    private void RefreshBootBtn_Click(object sender, RoutedEventArgs e) => RefreshStartupList();

    private void RefreshStartupList()
    {
        _startupEntries = StartupService.LoadStartupEntries();
        StartupListPanel.Children.Clear();

        int enabledCount = _startupEntries.Count(x => x.IsEnabled);
        BootSummaryText.Text = $"{_startupEntries.Count} programas no boot • {enabledCount} ativos";

        bool isAdmin = WindowsThemeService.IsRunningAsAdmin();

        foreach (var entry in _startupEntries)
        {
            var card = new Border
            {
                Background = CreateFrozenBrush(_theme.CardBg),
                BorderBrush = CreateFrozenBrush(Color.FromArgb(26, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 0, 0, 5)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var exeIcon = IconService.GetExeIcon(entry.ExePath);
            if (exeIcon != null)
            {
                var img = new Image { Source = exeIcon, Width = 18, Height = 18, Margin = new Thickness(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(img, 0);
                grid.Children.Add(img);
            }
            else
            {
                var fallback = new TextBlock
                {
                    Text = "\uE756",
                    FontFamily = new FontFamily("Segoe MDL2 Assets"),
                    FontSize = 14,
                    Foreground = MutedTextBrush,
                    Margin = new Thickness(0, 0, 10, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(fallback, 0);
                grid.Children.Add(fallback);
            }

            var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            var nameRow = new StackPanel { Orientation = Orientation.Horizontal };
            nameRow.Children.Add(new TextBlock
            {
                Text = entry.Name,
                Foreground = entry.IsEnabled ? PrimaryTextBrush : MutedTextBrush,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                MaxWidth = 210,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            nameRow.Children.Add(new Border
            {
                Background = BadgeBgBrush,
                CornerRadius = new CornerRadius(2),
                Padding = new Thickness(4, 0, 4, 0),
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = entry.IsProtected ? entry.ProtectionReason : null,
                Child = new TextBlock
                {
                    Text = entry.IsProtected ? "PROTEGIDO" : (entry.RequiresAdmin ? "SISTEMA" : "USUÁRIO"),
                    Foreground = entry.IsProtected ? EmeraldBrush : (entry.RequiresAdmin && !isAdmin ? AmberBrush : SecondaryTextBrush),
                    FontSize = 8.5,
                    FontWeight = FontWeights.SemiBold
                }
            });
            textStack.Children.Add(nameRow);
            textStack.Children.Add(new TextBlock
            {
                Text = entry.IsProtected
                    ? $"{entry.ProtectionReason} • {(string.IsNullOrEmpty(entry.ExePath) ? entry.Command : entry.ExePath)}"
                    : (string.IsNullOrEmpty(entry.ExePath) ? entry.Command : entry.ExePath),
                Foreground = MutedTextBrush,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 9.5,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            Grid.SetColumn(textStack, 1);
            grid.Children.Add(textStack);

            var toggle = new CheckBox
            {
                Style = (Style)FindResource("CompactSwitchStyle"),
                IsChecked = entry.IsEnabled,
                IsEnabled = !entry.IsProtected || !entry.IsEnabled,
                ToolTip = entry.IsProtected ? $"Protegido: {entry.ProtectionReason}" : null,
                VerticalAlignment = VerticalAlignment.Center
            };
            toggle.Click += (_, _) =>
            {
                bool want = toggle.IsChecked == true;
                var (ok, msg) = StartupService.SetEntryEnabled(entry, want);
                if (!ok) toggle.IsChecked = entry.IsEnabled;
                _osd.ShowMessage(ok ? "\uE73E" : "\uE7BA", msg);
                int act = _startupEntries.Count(x => x.IsEnabled);
                BootSummaryText.Text = $"{_startupEntries.Count} programas no boot • {act} ativos";
            };
            Grid.SetColumn(toggle, 2);
            grid.Children.Add(toggle);

            card.Child = grid;
            StartupListPanel.Children.Add(card);
        }
    }

}
