using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Zefir.Services;

namespace Zefir.Controls;

/// <summary>
/// Teste local de Tempo de Reação Humano (5 rodadas, precisão sub-milissegundo via Stopwatch):
/// 100% restrito à janela do Zefir (zero hook global, 0% risco anti-cheat).
/// Útil para comparar na prática o impacto do monitor (60/144/240 Hz), Timer 0,5 ms e DPI do mouse.
/// </summary>
public sealed class ReactionTestWindow : Window
{
    private const int TotalRounds = 5;

    private enum TestState
    {
        Idle,
        WaitingForGreen,
        TooEarly,
        GreenNow,
        RoundDone,
        Finished
    }

    private readonly Random _rng = new();
    private readonly DispatcherTimer _waitTimer;
    private readonly List<double> _samplesMs = new();

    private readonly Border _padBorder;
    private readonly TextBlock _roundText;
    private readonly TextBlock _mainText;
    private readonly TextBlock _subText;
    private readonly TextBlock _historyText;
    private readonly Button _copyResultBtn;

    private TestState _state = TestState.Idle;
    private long _greenStartTs;
    private int _monitorHz;

    public double? LastAverageMs { get; private set; }

    public ReactionTestWindow()
    {
        _monitorHz = SystemDiagnosticsService.GetCurrentMonitorHz();

        Title = "Zefir — Teste de Tempo de Reação (ms)";
        Width = 600;
        Height = 400;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.NoResize;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;

        var rootBorder = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(17, 16, 25)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(145, 139, 92, 246)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5)
        };

        var rootGrid = new Grid();
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Cabeçalho
        var header = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(25, 23, 38)),
            Padding = new Thickness(14, 10, 14, 10),
            CornerRadius = new CornerRadius(5, 5, 0, 0)
        };
        header.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        };

        var headerGrid = new Grid();
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleStack = new StackPanel();
        titleStack.Children.Add(new TextBlock
        {
            Text = "⚡ Teste de Tempo de Reação (ms)",
            Foreground = new SolidColorBrush(Color.FromRgb(244, 244, 248)),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold
        });
        titleStack.Children.Add(new TextBlock
        {
            Text = _monitorHz > 0
                ? $"Monitor atual: {_monitorHz} Hz • Clique ou aperte Espaço assim que ficar verde"
                : "Clique ou aperte Espaço assim que a área ficar verde",
            Foreground = new SolidColorBrush(Color.FromRgb(166, 162, 190)),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 10.2,
            Margin = new Thickness(0, 2, 0, 0)
        });
        Grid.SetColumn(titleStack, 0);
        headerGrid.Children.Add(titleStack);

        _roundText = new TextBlock
        {
            Text = $"0 / {TotalRounds}",
            Foreground = new SolidColorBrush(Color.FromRgb(167, 139, 250)),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 12, 0)
        };
        Grid.SetColumn(_roundText, 1);
        headerGrid.Children.Add(_roundText);

        var closeBtn = CreateActionButton("Fechar (Esc)", Color.FromArgb(45, 255, 255, 255));
        closeBtn.Click += (_, _) => Close();
        Grid.SetColumn(closeBtn, 2);
        headerGrid.Children.Add(closeBtn);

        header.Child = headerGrid;
        Grid.SetRow(header, 0);
        rootGrid.Children.Add(header);

        // Área clicável central
        _padBorder = new Border
        {
            Margin = new Thickness(14, 12, 14, 10),
            CornerRadius = new CornerRadius(5),
            Background = new SolidColorBrush(Color.FromRgb(28, 25, 44)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(80, 139, 92, 246)),
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand
        };

        var padStack = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(24)
        };

        _mainText = new TextBlock
        {
            Text = "Clique aqui para começar",
            Foreground = new SolidColorBrush(Color.FromRgb(244, 244, 248)),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 24,
            FontWeight = FontWeights.Bold,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        _subText = new TextBlock
        {
            Text = "Serão 5 rodadas rápidas. Assim que a tela ficar VERDE, clique ou pressione Espaço.",
            Foreground = new SolidColorBrush(Color.FromRgb(196, 192, 216)),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 11.8,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 0)
        };
        padStack.Children.Add(_mainText);
        padStack.Children.Add(_subText);
        _padBorder.Child = padStack;
        _padBorder.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            HandleTrigger();
        };

        Grid.SetRow(_padBorder, 1);
        rootGrid.Children.Add(_padBorder);

        // Rodapé com histórico + botão copiar
        var footer = new Grid { Margin = new Thickness(14, 0, 14, 12) };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _historyText = new TextBlock
        {
            Text = "Rodadas: —",
            Foreground = new SolidColorBrush(Color.FromRgb(158, 154, 182)),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 10.8,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Grid.SetColumn(_historyText, 0);
        footer.Children.Add(_historyText);

        _copyResultBtn = CreateActionButton("Copiar Resultado", Color.FromRgb(16, 185, 129));
        _copyResultBtn.Visibility = Visibility.Collapsed;
        _copyResultBtn.Click += (_, _) => CopySummaryToClipboard();
        Grid.SetColumn(_copyResultBtn, 1);
        footer.Children.Add(_copyResultBtn);

        Grid.SetRow(footer, 2);
        rootGrid.Children.Add(footer);

        rootBorder.Child = rootGrid;
        Content = rootBorder;

        _waitTimer = new DispatcherTimer();
        _waitTimer.Tick += OnWaitTimerTick;

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
            else if (e.Key == Key.Space)
            {
                HandleTrigger();
                e.Handled = true;
            }
        };
    }

    private static Button CreateActionButton(string text, Color bg)
    {
        return new Button
        {
            Content = text,
            Background = new SolidColorBrush(bg),
            Foreground = new SolidColorBrush(Color.FromRgb(244, 244, 248)),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(11, 5, 11, 5),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Cursor = Cursors.Hand
        };
    }

    private void HandleTrigger()
    {
        switch (_state)
        {
            case TestState.Idle:
            case TestState.Finished:
                _samplesMs.Clear();
                _copyResultBtn.Visibility = Visibility.Collapsed;
                _historyText.Text = "Rodadas: —";
                StartNextRound();
                break;

            case TestState.TooEarly:
            case TestState.RoundDone:
                StartNextRound();
                break;

            case TestState.WaitingForGreen:
                _waitTimer.Stop();
                _state = TestState.TooEarly;
                _padBorder.Background = new SolidColorBrush(Color.FromRgb(120, 53, 15));
                _padBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(251, 191, 36));
                _mainText.Text = "Cedo demais!";
                _subText.Text = "Aguarde ficar VERDE antes de clicar. Clique ou aperte Espaço para repetir esta rodada.";
                break;

            case TestState.GreenNow:
                long elapsedTicks = Stopwatch.GetTimestamp() - _greenStartTs;
                double ms = Math.Round(elapsedTicks * 1000.0 / Stopwatch.Frequency, 1);
                _samplesMs.Add(ms);
                _roundText.Text = $"{_samplesMs.Count} / {TotalRounds}";
                _historyText.Text = "Rodadas: " + string.Join(" • ", _samplesMs.Select(v => $"{v:0} ms"));

                if (_samplesMs.Count >= TotalRounds)
                {
                    ShowFinalSummary();
                }
                else
                {
                    _state = TestState.RoundDone;
                    _padBorder.Background = new SolidColorBrush(Color.FromRgb(28, 25, 44));
                    _padBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(139, 92, 246));
                    _mainText.Text = $"{ms:0} ms";
                    _subText.Text = $"Rodada {_samplesMs.Count}/{TotalRounds} registrada. Clique ou aperte Espaço para a próxima.";
                }
                break;
        }
    }

    private void StartNextRound()
    {
        _waitTimer.Stop();
        _state = TestState.WaitingForGreen;
        _roundText.Text = $"{_samplesMs.Count + 1} / {TotalRounds}";
        _padBorder.Background = new SolidColorBrush(Color.FromRgb(127, 29, 29));
        _padBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(248, 113, 113));
        _mainText.Text = "Aguarde o VERDE...";
        _subText.Text = "Mantenha o dedo pronto — não clique antes de mudar de cor.";

        int delayMs = _rng.Next(1400, 3600);
        _waitTimer.Interval = TimeSpan.FromMilliseconds(delayMs);
        _waitTimer.Start();
    }

    private void OnWaitTimerTick(object? sender, EventArgs e)
    {
        _waitTimer.Stop();
        if (_state != TestState.WaitingForGreen) return;

        _state = TestState.GreenNow;
        _padBorder.Background = new SolidColorBrush(Color.FromRgb(16, 185, 129));
        _padBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(167, 243, 208));
        _mainText.Text = "CLIQUE AGORA!";
        _subText.Text = "Clique ou aperte Espaço!";
        _greenStartTs = Stopwatch.GetTimestamp();
    }

    private void ShowFinalSummary()
    {
        _state = TestState.Finished;
        double avg = _samplesMs.Average();
        double best = _samplesMs.Min();
        var sorted = _samplesMs.OrderBy(v => v).ToList();
        double p95 = sorted[Math.Clamp((int)Math.Ceiling(sorted.Count * 0.95) - 1, 0, sorted.Count - 1)];
        double spread = sorted[^1] - sorted[0];
        LastAverageMs = avg;

        string tier = avg switch
        {
            < 185.0 => "Nível Competitivo Pro",
            < 220.0 => "Reflexo Rápido",
            < 265.0 => "Bom Ritmo",
            _ => "Ritmo Padrão"
        };

        _padBorder.Background = new SolidColorBrush(Color.FromRgb(24, 34, 46));
        _padBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(16, 185, 129));
        _mainText.Text = $"Média: {avg:0} ms";
        _subText.Text =
            $"{tier}\n" +
            $"Melhor: {best:0} ms  •  P95: {p95:0} ms  •  Variação: {spread:0} ms\n\n" +
            "Clique ou aperte Espaço para testar novamente.";
        _copyResultBtn.Visibility = Visibility.Visible;
    }

    private void CopySummaryToClipboard()
    {
        if (_samplesMs.Count == 0) return;
        double avg = _samplesMs.Average();
        double best = _samplesMs.Min();
        string hzPart = _monitorHz > 0 ? $" @ {_monitorHz} Hz" : "";
        string text = $"Zefir Tempo de Reação{hzPart}: Média {avg:0} ms | Melhor {best:0} ms | Rodadas: {string.Join(", ", _samplesMs.Select(v => $"{v:0}ms"))}";
        try
        {
            Clipboard.SetText(text);
            _copyResultBtn.Content = "✓ Copiado!";
        }
        catch { }
    }

    protected override void OnClosed(EventArgs e)
    {
        _waitTimer.Stop();
        base.OnClosed(e);
    }
}
