using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Zefir.Controls;

/// <summary>
/// Mini Arena de Diagnóstico de Mira (100% local em WPF Canvas — zero hook global / 0% risco anti-cheat):
/// mede Overshoot (passou do alvo = sensibilidade alta) vs Undershoot (parou antes = sensibilidade baixa)
/// e tempo médio de aquisição ao longo de 25 segundos para sugerir ajuste objetivo da sensibilidade.
/// </summary>
public sealed class AimArenaWindow : Window
{
    private const int DurationSeconds = 25;
    private const double TargetDiameter = 34.0;
    private const double TargetRadius = TargetDiameter / 2.0;

    private readonly string _gameName;
    private readonly double _currentSens;
    private readonly double _currentDpi;
    private readonly Random _rng = new();
    private readonly DispatcherTimer _countdownTimer;

    private readonly TextBlock _timerText;
    private readonly TextBlock _statsText;
    private readonly TextBlock _hintText;
    private readonly Canvas _arenaCanvas;
    private readonly Ellipse _targetDot;
    private readonly Border _resultOverlay;
    private readonly TextBlock _resultTitleText;
    private readonly TextBlock _resultDetailText;
    private readonly Button _applySuggestionBtn;

    private int _secondsLeft = DurationSeconds;
    private bool _running;
    private bool _finished;
    private double _suggestedSens;

    // Estado por alvo
    private Point _targetCenter;
    private Point _strokeOrigin;
    private long _targetSpawnTs;
    private long _lastMoveTs;
    private Point _lastMovePos;
    private bool _targetOvershot;
    private bool _targetPausedShort;

    // Métricas globais
    private int _hits;
    private int _misses;
    private int _overshoots;
    private int _undershoots;
    private readonly List<double> _reactionTimesMs = new();

    public double? SuggestedSensToApply { get; private set; }

    public AimArenaWindow(string gameName, double currentSens, double currentDpi)
    {
        _gameName = gameName;
        _currentSens = Math.Clamp(currentSens, 0.001, 500.0);
        _currentDpi = Math.Clamp(currentDpi, 100.0, 32000.0);

        Title = $"Zefir — Arena de Diagnóstico ({_gameName})";
        Width = 760;
        Height = 500;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.NoResize;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;

        var rootBorder = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(17, 16, 25)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(140, 139, 92, 246)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6)
        };

        var rootGrid = new Grid();
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // Cabeçalho
        var header = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(25, 23, 38)),
            Padding = new Thickness(14, 10, 14, 10),
            CornerRadius = new CornerRadius(6, 6, 0, 0)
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
            Text = $"🎯 Arena de Diagnóstico • {_gameName} (Sens {_currentSens.ToString("0.000", CultureInfo.InvariantCulture)} @ {_currentDpi:0} DPI)",
            Foreground = new SolidColorBrush(Color.FromRgb(244, 244, 248)),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 13,
            FontWeight = FontWeights.SemiBold
        });
        _hintText = new TextBlock
        {
            Text = "Clique nos alvos roxos com seu movimento natural de flick. Detecta se você passa do alvo ou para antes.",
            Foreground = new SolidColorBrush(Color.FromRgb(166, 162, 190)),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 10.5,
            Margin = new Thickness(0, 2, 0, 0)
        };
        titleStack.Children.Add(_hintText);
        Grid.SetColumn(titleStack, 0);
        headerGrid.Children.Add(titleStack);

        var metricsStack = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 12, 0)
        };
        _timerText = new TextBlock
        {
            Text = $"{DurationSeconds}s",
            Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153)),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 15,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 0, 14, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        _statsText = new TextBlock
        {
            Text = "Acertos: 0",
            Foreground = new SolidColorBrush(Color.FromRgb(221, 214, 254)),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        metricsStack.Children.Add(_timerText);
        metricsStack.Children.Add(_statsText);
        Grid.SetColumn(metricsStack, 1);
        headerGrid.Children.Add(metricsStack);

        var closeBtn = CreateHeaderButton("Fechar (Esc)", new SolidColorBrush(Color.FromArgb(45, 255, 255, 255)));
        closeBtn.Click += (_, _) => Close();
        Grid.SetColumn(closeBtn, 2);
        headerGrid.Children.Add(closeBtn);

        header.Child = headerGrid;
        Grid.SetRow(header, 0);
        rootGrid.Children.Add(header);

        // Área da arena
        var arenaHost = new Grid();
        Grid.SetRow(arenaHost, 1);

        _arenaCanvas = new Canvas
        {
            Background = new SolidColorBrush(Color.FromRgb(14, 13, 22)),
            ClipToBounds = true,
            Cursor = Cursors.Cross
        };

        _targetDot = new Ellipse
        {
            Width = TargetDiameter,
            Height = TargetDiameter,
            Fill = new SolidColorBrush(Color.FromRgb(139, 92, 246)),
            Stroke = new SolidColorBrush(Color.FromRgb(237, 233, 254)),
            StrokeThickness = 2,
            Visibility = Visibility.Collapsed
        };
        _arenaCanvas.Children.Add(_targetDot);

        _arenaCanvas.MouseMove += OnArenaMouseMove;
        _arenaCanvas.MouseLeftButtonDown += OnArenaMouseDown;
        arenaHost.Children.Add(_arenaCanvas);

        // Overlay de início / resultado
        _resultOverlay = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(228, 17, 16, 25)),
            Visibility = Visibility.Visible
        };

        var overlayCard = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(27, 25, 42)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(110, 139, 92, 246)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(22, 18, 22, 18),
            MaxWidth = 480,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };

        var cardStack = new StackPanel();
        _resultTitleText = new TextBlock
        {
            Text = "Pronto para testar sua sensibilidade?",
            Foreground = new SolidColorBrush(Color.FromRgb(244, 244, 248)),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 8)
        };
        _resultDetailText = new TextBlock
        {
            Text = "Você terá 25 segundos para clicar nos alvos assim que eles aparecerem.\n\n" +
                   "• Se você passar do alvo antes de voltar (Overshoot), sua sensibilidade tende a estar ALTA.\n" +
                   "• Se você frear antes de chegar nele (Undershoot), sua sensibilidade tende a estar BAIXA.",
            Foreground = new SolidColorBrush(Color.FromRgb(196, 192, 216)),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 14)
        };

        var btnRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        var startOrRetryBtn = CreateHeaderButton("Iniciar Teste (25s)", new SolidColorBrush(Color.FromRgb(124, 58, 237)));
        startOrRetryBtn.Padding = new Thickness(14, 7, 14, 7);
        startOrRetryBtn.Margin = new Thickness(0, 0, 8, 0);
        startOrRetryBtn.Click += (_, _) =>
        {
            StartSession();
            startOrRetryBtn.Content = "Testar Novamente";
        };

        _applySuggestionBtn = CreateHeaderButton("Aplicar Sugestão", new SolidColorBrush(Color.FromRgb(16, 185, 129)));
        _applySuggestionBtn.Padding = new Thickness(14, 7, 14, 7);
        _applySuggestionBtn.Visibility = Visibility.Collapsed;
        _applySuggestionBtn.Click += (_, _) =>
        {
            if (_suggestedSens > 0)
            {
                SuggestedSensToApply = _suggestedSens;
            }
            DialogResult = true;
            Close();
        };

        btnRow.Children.Add(startOrRetryBtn);
        btnRow.Children.Add(_applySuggestionBtn);

        cardStack.Children.Add(_resultTitleText);
        cardStack.Children.Add(_resultDetailText);
        cardStack.Children.Add(btnRow);
        overlayCard.Child = cardStack;
        _resultOverlay.Child = overlayCard;
        arenaHost.Children.Add(_resultOverlay);

        rootGrid.Children.Add(arenaHost);
        rootBorder.Child = rootGrid;
        Content = rootBorder;

        _countdownTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _countdownTimer.Tick += OnCountdownTick;

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
        };
    }

    private static Button CreateHeaderButton(string text, Brush bg)
    {
        return new Button
        {
            Content = text,
            Background = bg,
            Foreground = new SolidColorBrush(Color.FromRgb(244, 244, 248)),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(10, 5, 10, 5),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Cursor = Cursors.Hand
        };
    }

    private void StartSession()
    {
        _hits = 0;
        _misses = 0;
        _overshoots = 0;
        _undershoots = 0;
        _reactionTimesMs.Clear();
        _suggestedSens = 0;
        _secondsLeft = DurationSeconds;
        _running = true;
        _finished = false;

        _timerText.Text = $"{_secondsLeft}s";
        _statsText.Text = "Acertos: 0";
        _applySuggestionBtn.Visibility = Visibility.Collapsed;
        _resultOverlay.Visibility = Visibility.Collapsed;
        _targetDot.Visibility = Visibility.Visible;

        Point center = new(_arenaCanvas.ActualWidth > 100 ? _arenaCanvas.ActualWidth / 2 : 360,
                           _arenaCanvas.ActualHeight > 100 ? _arenaCanvas.ActualHeight / 2 : 200);
        SpawnNextTarget(center);
        _countdownTimer.Start();
    }

    private static double Hypot(double dx, double dy) => Math.Sqrt(dx * dx + dy * dy);

    private void SpawnNextTarget(Point origin)
    {
        double w = _arenaCanvas.ActualWidth > 100 ? _arenaCanvas.ActualWidth : 740;
        double h = _arenaCanvas.ActualHeight > 100 ? _arenaCanvas.ActualHeight : 420;
        double pad = 34.0;

        Point next = origin;
        for (int attempt = 0; attempt < 20; attempt++)
        {
            double x = pad + _rng.NextDouble() * Math.Max(40, w - pad * 2);
            double y = pad + _rng.NextDouble() * Math.Max(40, h - pad * 2);
            double dist = Hypot(x - origin.X, y - origin.Y);
            next = new Point(x, y);
            if (dist >= 140.0) break;
        }

        _targetCenter = next;
        _strokeOrigin = origin;
        _lastMovePos = origin;
        _targetSpawnTs = Stopwatch.GetTimestamp();
        _lastMoveTs = _targetSpawnTs;
        _targetOvershot = false;
        _targetPausedShort = false;

        Canvas.SetLeft(_targetDot, _targetCenter.X - TargetRadius);
        Canvas.SetTop(_targetDot, _targetCenter.Y - TargetRadius);
    }

    private void OnArenaMouseMove(object sender, MouseEventArgs e)
    {
        if (!_running || _finished) return;

        Point pos = e.GetPosition(_arenaCanvas);
        double vx = _targetCenter.X - _strokeOrigin.X;
        double vy = _targetCenter.Y - _strokeOrigin.Y;
        double totalDist = Hypot(vx, vy);
        if (totalDist < 20.0) return;

        // Projeção ao longo da linha entre a origem do flick e o centro do alvo
        double ux = vx / totalDist;
        double uy = vy / totalDist;
        double proj = (pos.X - _strokeOrigin.X) * ux + (pos.Y - _strokeOrigin.Y) * uy;

        if (proj > totalDist + TargetRadius * 0.65)
        {
            _targetOvershot = true;
        }

        long now = Stopwatch.GetTimestamp();
        double stepDist = Hypot(pos.X - _lastMovePos.X, pos.Y - _lastMovePos.Y);
        double elapsedSinceMoveMs = (now - _lastMoveTs) * 1000.0 / Stopwatch.Frequency;

        if (stepDist < 2.0 && elapsedSinceMoveMs > 110.0 && proj > 20.0 && proj < totalDist - TargetRadius * 1.1)
        {
            _targetPausedShort = true;
        }

        if (stepDist >= 2.0)
        {
            _lastMovePos = pos;
            _lastMoveTs = now;
        }
    }

    private void OnArenaMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!_running || _finished) return;

        Point clickPos = e.GetPosition(_arenaCanvas);
        double distToCenter = Hypot(clickPos.X - _targetCenter.X, clickPos.Y - _targetCenter.Y);

        if (distToCenter <= TargetRadius + 2.0)
        {
            _hits++;
            double reactionMs = (Stopwatch.GetTimestamp() - _targetSpawnTs) * 1000.0 / Stopwatch.Frequency;
            _reactionTimesMs.Add(reactionMs);

            if (_targetOvershot) _overshoots++;
            else if (_targetPausedShort) _undershoots++;

            _statsText.Text = $"Acertos: {_hits}  •  Erros: {_misses}";
            SpawnNextTarget(clickPos);
        }
        else
        {
            _misses++;
            double vx = _targetCenter.X - _strokeOrigin.X;
            double vy = _targetCenter.Y - _strokeOrigin.Y;
            double totalDist = Hypot(vx, vy);
            if (totalDist > 20.0)
            {
                double proj = (clickPos.X - _strokeOrigin.X) * (vx / totalDist) + (clickPos.Y - _strokeOrigin.Y) * (vy / totalDist);
                if (proj > totalDist) _overshoots++;
                else _undershoots++;
            }
            _statsText.Text = $"Acertos: {_hits}  •  Erros: {_misses}";
        }
    }

    private void OnCountdownTick(object? sender, EventArgs e)
    {
        _secondsLeft--;
        _timerText.Text = $"{Math.Max(0, _secondsLeft)}s";
        if (_secondsLeft <= 0)
        {
            FinishSession();
        }
    }

    private void FinishSession()
    {
        _countdownTimer.Stop();
        _running = false;
        _finished = true;
        _targetDot.Visibility = Visibility.Collapsed;

        int totalActions = _hits + _misses;
        double avgMs = _reactionTimesMs.Count > 0 ? _reactionTimesMs.Average() : 0;
        double accPct = totalActions > 0 ? (_hits * 100.0) / totalActions : 0;
        int diagDenominator = Math.Max(1, _hits + _misses);
        double overPct = (_overshoots * 100.0) / diagDenominator;
        double underPct = (_undershoots * 100.0) / diagDenominator;

        if (_hits < 8)
        {
            _resultTitleText.Text = "Amostra curta (menos de 8 alvos acertados)";
            _resultDetailText.Text =
                $"Você acertou {_hits} alvos em {DurationSeconds}s. Rode novamente tentando clicar em pelo menos 10–15 alvos para um diagnóstico confiável.";
            _applySuggestionBtn.Visibility = Visibility.Collapsed;
            _resultOverlay.Visibility = Visibility.Visible;
            return;
        }

        double factor = 1.0;
        string verdict;

        if (overPct >= 45 && overPct > underPct + 12)
        {
            factor = overPct >= 65 ? 0.90 : 0.93;
            verdict = $"Você passou do alvo (Overshoot) em {overPct:0}% dos movimentos.\n" +
                      $"Sua sensibilidade está ligeiramente ALTA para seu controle atual — reduzir {(1.0 - factor) * 100:0}% ajuda a travar a mira na cabeça.";
        }
        else if (underPct >= 45 && underPct > overPct + 12)
        {
            factor = underPct >= 65 ? 1.10 : 1.07;
            verdict = $"Você freou antes do alvo (Undershoot) em {underPct:0}% dos movimentos.\n" +
                      $"Sua sensibilidade está ligeiramente BAIXA — aumentar {(factor - 1.0) * 100:0}% deixa o flick mais natural.";
        }
        else
        {
            verdict = "Equilíbrio excelente! Você quase não passou nem freou antes do alvo — sua sensibilidade atual está muito bem encaixada.";
        }

        _suggestedSens = Math.Clamp(_currentSens * factor, 0.001, 500.0);
        _resultTitleText.Text = $"Resultado: {_hits} acertos ({accPct:0}% precisão • {avgMs:0} ms/alvo)";
        _resultDetailText.Text =
            $"Overshoot (passou): {overPct:0}%   •   Undershoot (parou antes): {underPct:0}%\n\n" +
            $"{verdict}\n\n" +
            (Math.Abs(factor - 1.0) > 0.005
                ? $"Sensibilidade atual: {_currentSens.ToString("0.000", CultureInfo.InvariantCulture)}  →  Sugerida: {_suggestedSens.ToString("0.000", CultureInfo.InvariantCulture)}"
                : $"Sensibilidade recomendada mantida em {_currentSens.ToString("0.000", CultureInfo.InvariantCulture)}.");

        if (Math.Abs(factor - 1.0) > 0.005)
        {
            _applySuggestionBtn.Content = $"Aplicar ({_suggestedSens.ToString("0.000", CultureInfo.InvariantCulture)})";
            _applySuggestionBtn.Visibility = Visibility.Visible;
        }
        else
        {
            _applySuggestionBtn.Visibility = Visibility.Collapsed;
        }

        _resultOverlay.Visibility = Visibility.Visible;
    }

    protected override void OnClosed(EventArgs e)
    {
        _countdownTimer.Stop();
        base.OnClosed(e);
    }
}
