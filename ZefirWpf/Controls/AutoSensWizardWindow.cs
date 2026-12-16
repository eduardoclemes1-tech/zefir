using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Zefir.Services;

namespace Zefir.Controls;

/// <summary>
/// Assistente Automático de Sensibilidade (100% local dentro do próprio Zefir — ZERO hook global / 0% risco anti-cheat):
/// - Mantém a DPI exata que o jogador já usa (não altera DPI nem arquivos/memória do jogo).
/// - Usa WM_INPUT (Flags = 0, exclusivamente focado nesta janela) para converter counts do mouse na rotação real do jogo.
/// - Executa 3 etapas rápidas (~35s): 8 alvos médios -> 8 alvos pequenos -> 8s seguindo alvo em movimento,
///   ajustando automaticamente a sensibilidade a cada etapa e entregando 1 número pronto para usar.
/// </summary>
public sealed class AutoSensWizardWindow : Window
{
    private const int WmInput = 0x00FF;
    private const uint RidInput = 0x10000003;
    private const ushort HidUsagePageGeneric = 0x01;
    private const ushort HidUsageGenericMouse = 0x02;
    private const uint RidevRemove = 0x00000001;
    private const uint RimTypeMouse = 0;
    private const ushort RiMouseLeftButtonDown = 0x0001;

    private const double DefaultWindowWidth = 860.0;
    private const double DefaultWindowHeight = 560.0;
    private const int PhaseTargetsCount = 8;
    private const int TrackingDurationSeconds = 8;

    private double ArenaWidth => _arenaCanvas != null && _arenaCanvas.ActualWidth > 100 ? _arenaCanvas.ActualWidth : 824.0;
    private double ArenaHeight => _arenaCanvas != null && _arenaCanvas.ActualHeight > 100 ? _arenaCanvas.ActualHeight : 440.0;

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputDevice
    {
        public ushort UsagePage;
        public ushort Usage;
        public uint Flags;
        public IntPtr Target;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputHeader
    {
        public uint dwType;
        public uint dwSize;
        public IntPtr hDevice;
        public IntPtr wParam;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterRawInputDevices(RawInputDevice[] pRawInputDevices, uint uiNumDevices, uint cbSize);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputData(IntPtr hRawInput, uint uiCommand, IntPtr pData, ref uint pcbSize, uint cbSizeHeader);

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(IntPtr hWnd, ref NativePoint lpPoint);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr hWnd, out NativeRect lpRect);

    [DllImport("user32.dll")]
    private static extern bool ClipCursor(ref NativeRect lpRect);

    [DllImport("user32.dll", EntryPoint = "ClipCursor")]
    private static extern bool ReleaseClipCursor(IntPtr lpRect);

    private readonly FpsGameSpec _game;
    private readonly double _dpi;
    private readonly double _initialUserSens;
    private readonly Random _rng = new();
    private readonly DispatcherTimer _tickTimer;

    private readonly TextBlock _headerSubText;
    private readonly TextBlock _progressText;
    private readonly Canvas _arenaCanvas;
    private readonly Ellipse _targetCircle;
    private readonly Ellipse _targetCenterDot;
    private readonly Line _crossH;
    private readonly Line _crossV;

    // Telas de fluxo (1 = Escolha inicial, 2 = Calibração ativa, 3 = Resultado pronto)
    private readonly Border _introOverlay;
    private readonly Border _resultOverlay;
    private readonly TextBlock _resultSensText;
    private readonly TextBlock _resultDescText;
    private readonly Button _applyResultBtn;
    private readonly CheckBox _fullscreenCheck;
    private bool _cursorClipped;
    private bool _isFullscreenActive;

    // Raw Input (somente em foco nesta janela)
    private HwndSource? _hwndSource;
    private IntPtr _hwnd;
    private IntPtr _rawBuffer = IntPtr.Zero;
    private int _rawBufferSize;
    private bool _rawRegistered;

    // Estado do teste
    private int _phase; // 0 = idle, 1 = alvos médios, 2 = alvos finos, 3 = tracking 8s
    private double _testSens;
    private int _phaseStepIndex;
    private double _crossX = 412.0;
    private double _crossY = 220.0;

    // Alvo atual (Fases 1 e 2)
    private double _targetX;
    private double _targetY;
    private double _targetRadius = 22.0;
    private double _strokeStartX;
    private double _strokeStartY;
    private bool _overshotCurrent;
    private bool _pausedShortCurrent;
    private long _lastMoveTs;
    private double _lastCrossX;
    private double _lastCrossY;

    // Métricas por fase
    private int _phaseOvershoots;
    private int _phaseUndershoots;
    private int _phaseTotalShots;
    private int _totalOvershoots;
    private int _totalUndershoots;
    private int _allHits;
    private int _allShots;

    // Tracking (Fase 3)
    private long _trackingStartTs;
    private double _trackPhaseAngle;
    private double _trackPrevX;
    private double _trackSignedLagSum;
    private double _trackAbsErrorSum;
    private int _trackSamples;
    private long _lastRecenterTs;

    public double? AppliedSens { get; private set; }
    public string ResultSummary { get; private set; } = "";

    public AutoSensWizardWindow(FpsGameSpec game, double currentDpi, double currentSens)
    {
        _game = game;
        _dpi = Math.Clamp(currentDpi, 100.0, 32000.0);
        _initialUserSens = Math.Clamp(currentSens, 0.001, 500.0);
        _testSens = _initialUserSens;

        Title = $"Zefir — Calibração Automática ({_game.Name})";
        Width = DefaultWindowWidth;
        Height = DefaultWindowHeight;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.NoResize;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;

        var rootBorder = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(17, 16, 25)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(160, 139, 92, 246)),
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
            Padding = new Thickness(16, 11, 16, 11),
            CornerRadius = new CornerRadius(6, 6, 0, 0)
        };
        header.MouseLeftButtonDown += (_, e) =>
        {
            if (_phase == 0 && e.ButtonState == MouseButtonState.Pressed) DragMove();
        };

        var headerGrid = new Grid();
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleStack = new StackPanel();
        titleStack.Children.Add(new TextBlock
        {
            Text = $"✨ Calibração Automática de Sensibilidade • {_game.Name}",
            Foreground = new SolidColorBrush(Color.FromRgb(244, 244, 248)),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 14,
            FontWeight = FontWeights.SemiBold
        });
        _headerSubText = new TextBlock
        {
            Text = $"Mantendo sua DPI atual ({_dpi:0} DPI) • Zero alteração nos arquivos do jogo",
            Foreground = new SolidColorBrush(Color.FromRgb(176, 172, 200)),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 10.5,
            Margin = new Thickness(0, 2, 0, 0)
        };
        titleStack.Children.Add(_headerSubText);
        Grid.SetColumn(titleStack, 0);
        headerGrid.Children.Add(titleStack);

        _progressText = new TextBlock
        {
            Text = "Pronto",
            Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153)),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 14, 0)
        };
        Grid.SetColumn(_progressText, 1);
        headerGrid.Children.Add(_progressText);

        var closeBtn = CreateStyledButton("Sair (Esc)", Color.FromArgb(45, 255, 255, 255));
        closeBtn.Click += (_, _) => Close();
        Grid.SetColumn(closeBtn, 2);
        headerGrid.Children.Add(closeBtn);

        header.Child = headerGrid;
        Grid.SetRow(header, 0);
        rootGrid.Children.Add(header);

        // Host da Arena + Overlays
        var bodyHost = new Grid { Margin = new Thickness(16, 12, 16, 16) };
        Grid.SetRow(bodyHost, 1);

        _arenaCanvas = new Canvas
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            Background = new SolidColorBrush(Color.FromRgb(13, 12, 21)),
            ClipToBounds = true
        };

        _targetCircle = new Ellipse
        {
            Fill = new SolidColorBrush(Color.FromArgb(215, 139, 92, 246)),
            Stroke = new SolidColorBrush(Color.FromRgb(237, 233, 254)),
            StrokeThickness = 2,
            Visibility = Visibility.Collapsed
        };
        _targetCenterDot = new Ellipse
        {
            Width = 6,
            Height = 6,
            Fill = new SolidColorBrush(Color.FromRgb(52, 211, 153)),
            Visibility = Visibility.Collapsed
        };

        // Mira central virtual (+)
        var crossBrush = new SolidColorBrush(Color.FromRgb(52, 211, 153));
        _crossH = new Line { X1 = -8, X2 = 8, Y1 = 0, Y2 = 0, Stroke = crossBrush, StrokeThickness = 2, Visibility = Visibility.Collapsed };
        _crossV = new Line { X1 = 0, X2 = 0, Y1 = -8, Y2 = 8, Stroke = crossBrush, StrokeThickness = 2, Visibility = Visibility.Collapsed };

        _arenaCanvas.Children.Add(_targetCircle);
        _arenaCanvas.Children.Add(_targetCenterDot);
        _arenaCanvas.Children.Add(_crossH);
        _arenaCanvas.Children.Add(_crossV);
        bodyHost.Children.Add(_arenaCanvas);

        // ===== TELA 1: ESCOLHA DO ESTILO (1 CLIQUE) =====
        _introOverlay = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(242, 16, 15, 25)),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(26, 20, 26, 20),
            Visibility = Visibility.Visible
        };

        var introStack = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            MaxWidth = 660
        };
        introStack.Children.Add(new TextBlock
        {
            Text = "Vamos descobrir sua sensibilidade ideal em ~35 segundos",
            Foreground = new SolidColorBrush(Color.FromRgb(244, 244, 248)),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 17,
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 6)
        });
        introStack.Children.Add(new TextBlock
        {
            Text = $"Não precisa sair do jogo nem mudar os {_dpi:0} DPI do seu mouse.\n" +
                   "Você vai clicar em alguns alvos aqui dentro e o Zefir ajusta a sensibilidade sozinho conforme a sua mão.",
            Foreground = new SolidColorBrush(Color.FromRgb(196, 192, 216)),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 12,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 18)
        });
        introStack.Children.Add(new TextBlock
        {
            Text = "Escolha como você prefere começar:",
            Foreground = new SolidColorBrush(Color.FromRgb(221, 214, 254)),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 10)
        });

        var styleGrid = new System.Windows.Controls.Primitives.UniformGrid
        {
            Columns = 2,
            Margin = new Thickness(0, 0, 0, 8)
        };

        styleGrid.Children.Add(CreateStartOptionButton(
            "🐢 Precisão (Movimento com o braço)",
            "Mira mais firme para segurar ângulos e acertar cabeça.",
            () => StartWizardFromCm360(46.0)));

        styleGrid.Children.Add(CreateStartOptionButton(
            "⚖️ Equilibrado (Recomendado)",
            "Melhor equilíbrio entre precisão e agilidade.",
            () => StartWizardFromCm360(35.0)));

        styleGrid.Children.Add(CreateStartOptionButton(
            "⚡ Ágil (Movimento com o pulso)",
            "Mais leve e rápida para virar com pouco espaço.",
            () => StartWizardFromCm360(25.0)));

        styleGrid.Children.Add(CreateStartOptionButton(
            $"🎯 Refinar minha sens atual ({_initialUserSens.ToString("0.###", CultureInfo.InvariantCulture)})",
            "Começa exatamente da sensibilidade que você já usa.",
            () => StartWizardWithSens(_initialUserSens)));

        introStack.Children.Add(styleGrid);

        _fullscreenCheck = new CheckBox
        {
            Content = "🖥️ Executar em Tela Cheia (Recomendado — escala 1:1 real igual ao jogo)",
            IsChecked = true,
            Foreground = new SolidColorBrush(Color.FromRgb(221, 214, 254)),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 11.2,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 6, 0, 2),
            Cursor = Cursors.Hand
        };
        introStack.Children.Add(_fullscreenCheck);

        introStack.Children.Add(new TextBlock
        {
            Text = "Dica: durante o teste, a mira verde (+) tem a mesma velocidade angular do jogo. Aperte ESC a qualquer momento para cancelar.",
            Foreground = new SolidColorBrush(Color.FromRgb(142, 138, 166)),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 10.5,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0)
        });

        _introOverlay.Child = introStack;
        bodyHost.Children.Add(_introOverlay);

        // ===== TELA 3: RESULTADO PRONTO =====
        _resultOverlay = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(245, 16, 15, 25)),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(28, 22, 28, 22),
            Visibility = Visibility.Collapsed
        };

        var resultCard = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(27, 25, 42)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(140, 16, 185, 129)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(26, 22, 26, 22),
            MaxWidth = 540,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };

        var resultStack = new StackPanel();
        resultStack.Children.Add(new TextBlock
        {
            Text = "✅ Sua sensibilidade ideal está pronta!",
            Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153)),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 8)
        });

        _resultSensText = new TextBlock
        {
            Text = "0.000",
            Foreground = new SolidColorBrush(Color.FromRgb(244, 244, 248)),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 34,
            FontWeight = FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 8)
        };
        resultStack.Children.Add(_resultSensText);

        _resultDescText = new TextBlock
        {
            Text = "",
            Foreground = new SolidColorBrush(Color.FromRgb(208, 204, 224)),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 0, 0, 18)
        };
        resultStack.Children.Add(_resultDescText);

        var resultBtnRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center
        };

        var retryBtn = CreateStyledButton("Refazer Teste", Color.FromArgb(40, 255, 255, 255));
        retryBtn.Padding = new Thickness(14, 8, 14, 8);
        retryBtn.Margin = new Thickness(0, 0, 10, 0);
        retryBtn.Click += (_, _) =>
        {
            _resultOverlay.Visibility = Visibility.Collapsed;
            _introOverlay.Visibility = Visibility.Visible;
            _progressText.Text = "Pronto";
        };

        _applyResultBtn = CreateStyledButton("Usar e Copiar", Color.FromRgb(16, 185, 129));
        _applyResultBtn.Padding = new Thickness(18, 8, 18, 8);
        _applyResultBtn.Click += (_, _) =>
        {
            AppliedSens = _testSens;
            DialogResult = true;
            Close();
        };

        resultBtnRow.Children.Add(retryBtn);
        resultBtnRow.Children.Add(_applyResultBtn);
        resultStack.Children.Add(resultBtnRow);
        resultCard.Child = resultStack;
        _resultOverlay.Child = resultCard;
        bodyHost.Children.Add(_resultOverlay);

        rootGrid.Children.Add(bodyHost);
        rootBorder.Child = rootGrid;
        Content = rootBorder;

        _tickTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _tickTimer.Tick += OnWizardTick;

        Deactivated += (_, _) =>
        {
            if (_phase != 0) AbortActiveCalibration();
        };

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                if (_phase != 0)
                {
                    AbortActiveCalibration();
                    e.Handled = true;
                }
                else
                {
                    Close();
                    e.Handled = true;
                }
            }
        };
    }

    private Button CreateStartOptionButton(string title, string subtitle, Action onClick)
    {
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left };
        stack.Children.Add(new TextBlock
        {
            Text = title,
            Foreground = new SolidColorBrush(Color.FromRgb(244, 244, 248)),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 12.2,
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap
        });
        stack.Children.Add(new TextBlock
        {
            Text = subtitle,
            Foreground = new SolidColorBrush(Color.FromRgb(176, 172, 200)),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 10.2,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 3, 0, 0)
        });

        var btn = new Button
        {
            Content = stack,
            Background = new SolidColorBrush(Color.FromArgb(46, 139, 92, 246)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(90, 139, 92, 246)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(14, 12, 14, 12),
            Margin = new Thickness(5),
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Cursor = Cursors.Hand
        };
        btn.Click += (_, _) => onClick();
        return btn;
    }

    private static Button CreateStyledButton(string text, Color bgColor)
    {
        return new Button
        {
            Content = text,
            Background = new SolidColorBrush(bgColor),
            Foreground = new SolidColorBrush(Color.FromRgb(244, 244, 248)),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(12, 6, 12, 6),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Cursor = Cursors.Hand
        };
    }

    private void StartWizardFromCm360(double targetCm360)
    {
        double sens = (360.0 * 2.54) / (_dpi * targetCm360 * _game.Yaw);
        StartWizardWithSens(sens);
    }

    private void SetFullscreenMode(bool enable)
    {
        if (enable == _isFullscreenActive) return;
        _isFullscreenActive = enable;

        if (enable)
        {
            Left = 0;
            Top = 0;
            Width = SystemParameters.PrimaryScreenWidth;
            Height = SystemParameters.PrimaryScreenHeight;
        }
        else
        {
            Width = DefaultWindowWidth;
            Height = DefaultWindowHeight;
            Left = Math.Max(0, (SystemParameters.PrimaryScreenWidth - Width) / 2.0);
            Top = Math.Max(0, (SystemParameters.PrimaryScreenHeight - Height) / 2.0);
        }

        UpdateLayout();
    }

    private void StartWizardWithSens(double startSens)
    {
        _testSens = Math.Clamp(startSens, 0.001, 500.0);
        _allHits = 0;
        _allShots = 0;
        _totalOvershoots = 0;
        _totalUndershoots = 0;
        _introOverlay.Visibility = Visibility.Collapsed;
        _resultOverlay.Visibility = Visibility.Collapsed;

        SetFullscreenMode(_fullscreenCheck.IsChecked == true);

        if (!StartRawInput())
        {
            SetFullscreenMode(false);
            MessageBox.Show("Não foi possível iniciar a leitura de mouse na janela.", "Zefir", MessageBoxButton.OK, MessageBoxImage.Warning);
            _introOverlay.Visibility = Visibility.Visible;
            return;
        }

        _arenaCanvas.Cursor = Cursors.None;
        _crossH.Visibility = Visibility.Visible;
        _crossV.Visibility = Visibility.Visible;
        _targetCircle.Visibility = Visibility.Visible;
        _targetCenterDot.Visibility = Visibility.Visible;

        _crossX = ArenaWidth / 2.0;
        _crossY = ArenaHeight / 2.0;
        UpdateCrosshairVisual();
        ApplyCursorClip();
        RecenterPhysicalCursorIfNeeded(force: true);

        BeginPhase1();
        _tickTimer.Start();
    }

    private void BeginPhase1()
    {
        _phase = 1;
        _phaseStepIndex = 0;
        _phaseOvershoots = 0;
        _phaseUndershoots = 0;
        _phaseTotalShots = 0;
        _targetRadius = 22.0;

        _headerSubText.Text = "Etapa 1 de 3: Clique nos alvos roxos normalmente";
        _progressText.Text = $"Etapa 1/3 • Alvo 1/{PhaseTargetsCount}";
        SpawnTarget();
    }

    private void BeginPhase2()
    {
        _phase = 2;
        _phaseStepIndex = 0;
        _phaseOvershoots = 0;
        _phaseUndershoots = 0;
        _phaseTotalShots = 0;
        _targetRadius = 15.0;

        _headerSubText.Text = "Etapa 2 de 3: Alvos menores para ajuste fino";
        _progressText.Text = $"Etapa 2/3 • Alvo 1/{PhaseTargetsCount}";
        SpawnTarget();
    }

    private void BeginPhase3()
    {
        _phase = 3;
        _targetRadius = 20.0;
        _trackingStartTs = Stopwatch.GetTimestamp();
        _trackPhaseAngle = 0;
        _trackPrevX = ArenaWidth / 2.0;
        _trackSignedLagSum = 0;
        _trackAbsErrorSum = 0;
        _trackSamples = 0;

        _headerSubText.Text = "Etapa 3 de 3: Apenas mantenha a mira verde (+) em cima do círculo em movimento!";
        _progressText.Text = $"Etapa 3/3 • {TrackingDurationSeconds}s";

        _targetX = ArenaWidth / 2.0;
        _targetY = ArenaHeight / 2.0;
        UpdateTargetVisual();
    }

    private void SpawnTarget()
    {
        double w = ArenaWidth;
        double h = ArenaHeight;
        double padX = Math.Clamp(w * 0.08, 48.0, 140.0);
        double padY = Math.Clamp(h * 0.10, 48.0, 110.0);
        double minDist = Math.Clamp(w * 0.18, 140.0, 260.0);
        double maxDist = Math.Clamp(w * 0.44, 340.0, 680.0);
        double nextX = w / 2.0;
        double nextY = h / 2.0;

        for (int attempt = 0; attempt < 25; attempt++)
        {
            double x = padX + _rng.NextDouble() * Math.Max(40.0, w - padX * 2);
            double y = padY + _rng.NextDouble() * Math.Max(40.0, h - padY * 2);
            double dist = Math.Sqrt((x - _crossX) * (x - _crossX) + (y - _crossY) * (y - _crossY));
            nextX = x;
            nextY = y;
            if (dist >= minDist && dist <= maxDist) break;
        }

        _targetX = nextX;
        _targetY = nextY;
        _strokeStartX = _crossX;
        _strokeStartY = _crossY;
        _lastCrossX = _crossX;
        _lastCrossY = _crossY;
        _lastMoveTs = Stopwatch.GetTimestamp();
        _overshotCurrent = false;
        _pausedShortCurrent = false;

        UpdateTargetVisual();
    }

    private void UpdateTargetVisual()
    {
        double d = _targetRadius * 2.0;
        _targetCircle.Width = d;
        _targetCircle.Height = d;
        Canvas.SetLeft(_targetCircle, _targetX - _targetRadius);
        Canvas.SetTop(_targetCircle, _targetY - _targetRadius);

        Canvas.SetLeft(_targetCenterDot, _targetX - 3.0);
        Canvas.SetTop(_targetCenterDot, _targetY - 3.0);
    }

    private void UpdateCrosshairVisual()
    {
        _crossH.X1 = _crossX - 9;
        _crossH.X2 = _crossX + 9;
        _crossH.Y1 = _crossY;
        _crossH.Y2 = _crossY;

        _crossV.X1 = _crossX;
        _crossV.X2 = _crossX;
        _crossV.Y1 = _crossY - 9;
        _crossV.Y2 = _crossY + 9;
    }

    private void OnWizardTick(object? sender, EventArgs e)
    {
        if (_phase == 0)
        {
            _tickTimer.Stop();
            return;
        }

        RecenterPhysicalCursorIfNeeded(force: false);

        if (_phase == 3)
        {
            double elapsedSec = (Stopwatch.GetTimestamp() - _trackingStartTs) / (double)Stopwatch.Frequency;
            int rem = Math.Max(0, (int)Math.Ceiling(TrackingDurationSeconds - elapsedSec));
            _progressText.Text = $"Etapa 3/3 • {rem}s";

            // Movimento horizontal suave em senoide baseado no tempo real (independente de timer 15,6ms vs 0,5ms)
            _trackPhaseAngle = elapsedSec * 3.0;
            double newTargetX = (ArenaWidth / 2.0) + Math.Sin(_trackPhaseAngle) * (ArenaWidth * 0.34);
            double newTargetY = (ArenaHeight / 2.0) + Math.Sin(_trackPhaseAngle * 2.0) * Math.Min(48.0, ArenaHeight * 0.08);
            double velDir = Math.Sign(newTargetX - _trackPrevX);
            _trackPrevX = newTargetX;
            _targetX = newTargetX;
            _targetY = newTargetY;
            UpdateTargetVisual();

            if (elapsedSec >= 0.8 && Math.Abs(velDir) > 0.1)
            {
                // Erro na direção do movimento: positivo = mira ficou ATRÁS (sens lenta); negativo = mira passou À FRENTE (sens rápida)
                double errAlongDir = (_targetX - _crossX) * velDir;
                _trackSignedLagSum += errAlongDir;
                _trackAbsErrorSum += Math.Abs(_targetX - _crossX);
                _trackSamples++;
            }

            if (elapsedSec >= TrackingDurationSeconds)
            {
                FinishWizard();
            }
        }
    }

    private void HandleVirtualClick()
    {
        if (_phase is not (1 or 2)) return;

        double dist = Math.Sqrt((_crossX - _targetX) * (_crossX - _targetX) + (_crossY - _targetY) * (_crossY - _targetY));
        _allShots++;
        _phaseTotalShots++;

        if (dist <= _targetRadius + 3.0)
        {
            _allHits++;
            if (_overshotCurrent) { _phaseOvershoots++; _totalOvershoots++; }
            else if (_pausedShortCurrent) { _phaseUndershoots++; _totalUndershoots++; }

            _phaseStepIndex++;
            if (_phaseStepIndex >= PhaseTargetsCount)
            {
                ApplyFlickPhaseAdjustment(maxDeltaPct: _phase == 1 ? 0.12 : 0.06);
                if (_phase == 1) BeginPhase2();
                else BeginPhase3();
                return;
            }

            _progressText.Text = $"Etapa {_phase}/3 • Alvo {_phaseStepIndex + 1}/{PhaseTargetsCount}";
            SpawnTarget();
        }
        else
        {
            // Clique fora conta como pista forte de overshoot/undershoot
            double vx = _targetX - _strokeStartX;
            double vy = _targetY - _strokeStartY;
            double totalDist = Math.Sqrt(vx * vx + vy * vy);
            if (totalDist > 20.0)
            {
                double proj = (_crossX - _strokeStartX) * (vx / totalDist) + (_crossY - _strokeStartY) * (vy / totalDist);
                if (proj > totalDist) { _phaseOvershoots++; _totalOvershoots++; }
                else { _phaseUndershoots++; _totalUndershoots++; }
            }
        }
    }

    private void ApplyFlickPhaseAdjustment(double maxDeltaPct)
    {
        int denom = Math.Max(1, _phaseTotalShots);
        double overRate = (double)_phaseOvershoots / denom;
        double underRate = (double)_phaseUndershoots / denom;
        double diff = overRate - underRate;

        // Se passou mais do alvo -> diminui sens; se parou antes -> aumenta sens
        double delta = Math.Clamp(-diff * maxDeltaPct, -maxDeltaPct, maxDeltaPct);
        if (Math.Abs(delta) >= 0.015)
        {
            _testSens = Math.Clamp(_testSens * (1.0 + delta), 0.001, 500.0);
        }
    }

    private void FinishWizard()
    {
        _tickTimer.Stop();

        string trackingVerdict = "Tracking equilibrado";
        if (_trackSamples > 10)
        {
            double avgLag = _trackSignedLagSum / _trackSamples;
            // Se ficou consistentemente > 14px atrás do alvo móvel -> sobe até +4%; se passou à frente -> reduz até -4%
            if (avgLag > 14.0)
            {
                _testSens *= 1.04;
                trackingVerdict = "Tracking levemente atrasado (+4%)";
            }
            else if (avgLag < -14.0)
            {
                _testSens *= 0.96;
                trackingVerdict = "Tracking levemente adiantado (-4%)";
            }
            _testSens = Math.Clamp(_testSens, 0.001, 500.0);
        }

        ReleaseCursorClip();
        StopRawInput();
        _phase = 0;
        _arenaCanvas.Cursor = Cursors.Arrow;
        _crossH.Visibility = Visibility.Collapsed;
        _crossV.Visibility = Visibility.Collapsed;
        _targetCircle.Visibility = Visibility.Collapsed;
        _targetCenterDot.Visibility = Visibility.Collapsed;
        SetFullscreenMode(false);

        double cm360 = (360.0 * 2.54) / (_dpi * _testSens * _game.Yaw);
        double accPct = _allShots > 0 ? (_allHits * 100.0) / _allShots : 100.0;
        string styleDesc = cm360 switch
        {
            > 50.0 => "Ritmo de Precisão Máxima — mira muito estável para segurar pixel.",
            >= 32.0 => "Ritmo Equilibrado — excelente tanto para travar mira quanto para girar rápido.",
            _ => "Ritmo Ágil — movimentos rápidos com pouco esforço no pulso."
        };

        string sensFormatted = _testSens.ToString("0.000", CultureInfo.InvariantCulture);
        ResultSummary = $"{sensFormatted} @ {_dpi:0} DPI ({cm360:0.0} cm/360°)";

        _progressText.Text = "Concluído!";
        _headerSubText.Text = $"Resultado pronto para {_game.Name} mantendo {_dpi:0} DPI";
        _resultSensText.Text = sensFormatted;
        _resultDescText.Text =
            $"{styleDesc}\n\n" +
            $"Jogo: {_game.Name}  •  DPI mantida: {_dpi:0}\n" +
            $"Precisão no teste: {accPct:0}%  •  Giro 360°: {cm360:0.0} cm\n" +
            $"Diagnóstico: {_totalOvershoots} overshoot(s) • {_totalUndershoots} undershoot(s) • {trackingVerdict}";
        _applyResultBtn.Content = $"✅ Usar e Copiar ({sensFormatted})";
        _resultOverlay.Visibility = Visibility.Visible;
    }

    private void AbortActiveCalibration()
    {
        _tickTimer.Stop();
        ReleaseCursorClip();
        StopRawInput();
        _phase = 0;
        _arenaCanvas.Cursor = Cursors.Arrow;
        _crossH.Visibility = Visibility.Collapsed;
        _crossV.Visibility = Visibility.Collapsed;
        _targetCircle.Visibility = Visibility.Collapsed;
        _targetCenterDot.Visibility = Visibility.Collapsed;
        SetFullscreenMode(false);
        _introOverlay.Visibility = Visibility.Visible;
        _progressText.Text = "Cancelado";
        _headerSubText.Text = $"Mantendo sua DPI atual ({_dpi:0} DPI) • Zero alteração nos arquivos do jogo";
    }

    private void ApplyCursorClip()
    {
        if (_hwnd == IntPtr.Zero || !GetClientRect(_hwnd, out var client)) return;
        var topLeft = new NativePoint { X = client.Left + 8, Y = client.Top + 60 };
        var bottomRight = new NativePoint { X = Math.Max(client.Left + 40, client.Right - 8), Y = Math.Max(client.Top + 100, client.Bottom - 8) };
        if (ClientToScreen(_hwnd, ref topLeft) && ClientToScreen(_hwnd, ref bottomRight))
        {
            var clipRect = new NativeRect
            {
                Left = topLeft.X,
                Top = topLeft.Y,
                Right = bottomRight.X,
                Bottom = bottomRight.Y
            };
            _cursorClipped = ClipCursor(ref clipRect);
        }
    }

    private void ReleaseCursorClip()
    {
        if (_cursorClipped)
        {
            _cursorClipped = false;
            try { ReleaseClipCursor(IntPtr.Zero); } catch { }
        }
    }

    private void RecenterPhysicalCursorIfNeeded(bool force)
    {
        if (_phase == 0 || _hwnd == IntPtr.Zero || !IsActive) return;

        long now = Stopwatch.GetTimestamp();
        if (!force && (now - _lastRecenterTs) * 1000.0 / Stopwatch.Frequency < 60.0) return;
        _lastRecenterTs = now;

        // Usa GetClientRect (pixels físicos reais, 100% imune a escala DPI 125%/150%)
        if (GetClientRect(_hwnd, out var client))
        {
            var pt = new NativePoint
            {
                X = (client.Left + client.Right) / 2,
                Y = (client.Top + client.Bottom) / 2
            };
            if (ClientToScreen(_hwnd, ref pt))
            {
                SetCursorPos(pt.X, pt.Y);
            }
        }
    }

    private bool StartRawInput()
    {
        StopRawInput();
        _hwnd = new WindowInteropHelper(this).Handle;
        if (_hwnd == IntPtr.Zero) return false;
        _hwndSource = HwndSource.FromHwnd(_hwnd);
        if (_hwndSource == null) return false;

        var devices = new[]
        {
            new RawInputDevice
            {
                UsagePage = HidUsagePageGeneric,
                Usage = HidUsageGenericMouse,
                Flags = 0, // Apenas enquanto esta janela do Zefir está em foco (zero hook global!)
                Target = _hwnd
            }
        };
        if (!RegisterRawInputDevices(devices, 1, (uint)Marshal.SizeOf<RawInputDevice>()))
            return false;

        if (_rawBuffer == IntPtr.Zero)
        {
            _rawBuffer = Marshal.AllocHGlobal(256);
            _rawBufferSize = 256;
        }

        _rawRegistered = true;
        _hwndSource.AddHook(WndProc);
        return true;
    }

    private void StopRawInput()
    {
        if (_rawRegistered)
        {
            _rawRegistered = false;
            try { _hwndSource?.RemoveHook(WndProc); } catch { }
            try
            {
                var remove = new[]
                {
                    new RawInputDevice
                    {
                        UsagePage = HidUsagePageGeneric,
                        Usage = HidUsageGenericMouse,
                        Flags = RidevRemove,
                        Target = IntPtr.Zero
                    }
                };
                RegisterRawInputDevices(remove, 1, (uint)Marshal.SizeOf<RawInputDevice>());
            }
            catch { }
        }

        if (_rawBuffer != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_rawBuffer);
            _rawBuffer = IntPtr.Zero;
            _rawBufferSize = 0;
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmInput && _rawRegistered && _phase != 0)
        {
            ProcessRawPacket(lParam);
        }
        return IntPtr.Zero;
    }

    private void ProcessRawPacket(IntPtr hRawInput)
    {
        uint headerSize = (uint)Marshal.SizeOf<RawInputHeader>();
        uint size = 0;
        GetRawInputData(hRawInput, RidInput, IntPtr.Zero, ref size, headerSize);
        if (size < headerSize + 20 || size > 4096) return;

        if (size > _rawBufferSize)
        {
            if (_rawBuffer != IntPtr.Zero) Marshal.FreeHGlobal(_rawBuffer);
            _rawBuffer = Marshal.AllocHGlobal((int)size);
            _rawBufferSize = (int)size;
        }

        if (GetRawInputData(hRawInput, RidInput, _rawBuffer, ref size, headerSize) != size) return;
        if ((uint)Marshal.ReadInt32(_rawBuffer, 0) != RimTypeMouse) return;

        int mouseOffset = (int)headerSize;
        ushort usFlags = (ushort)Marshal.ReadInt16(_rawBuffer, mouseOffset);
        if ((usFlags & 0x01) != 0) return;

        // usButtonFlags fica em mouseOffset + 4 (após usFlags [2] + pad [2])
        ushort buttonFlags = (ushort)Marshal.ReadInt16(_rawBuffer, mouseOffset + 4);
        int dx = Marshal.ReadInt32(_rawBuffer, mouseOffset + 12);
        int dy = Marshal.ReadInt32(_rawBuffer, mouseOffset + 16);

        if (dx != 0 || dy != 0)
        {
            // Usa a largura real do monitor (PrimaryScreenWidth) para escala angular 1:1 idêntica ao jogo
            double effectiveMonitorWidth = Math.Max(ArenaWidth, SystemParameters.PrimaryScreenWidth);
            double degPerCount = _testSens * _game.Yaw;
            double radPerCount = degPerCount * Math.PI / 180.0;
            double halfFovRad = (_game.DefaultHFov16By9 * Math.PI / 180.0) / 2.0;
            double pxPerRad = (effectiveMonitorWidth / 2.0) / Math.Tan(halfFovRad);
            double pxPerCount = radPerCount * pxPerRad;

            _crossX = Math.Clamp(_crossX + dx * pxPerCount, 12.0, ArenaWidth - 12.0);
            _crossY = Math.Clamp(_crossY + dy * pxPerCount, 12.0, ArenaHeight - 12.0);
            UpdateCrosshairVisual();

            if (_phase is 1 or 2)
            {
                double vx = _targetX - _strokeStartX;
                double vy = _targetY - _strokeStartY;
                double totalDist = Math.Sqrt(vx * vx + vy * vy);
                if (totalDist > 20.0)
                {
                    double proj = (_crossX - _strokeStartX) * (vx / totalDist) + (_crossY - _strokeStartY) * (vy / totalDist);
                    if (proj > totalDist + _targetRadius * 0.65)
                    {
                        _overshotCurrent = true;
                    }

                    long now = Stopwatch.GetTimestamp();
                    double step = Math.Sqrt((_crossX - _lastCrossX) * (_crossX - _lastCrossX) + (_crossY - _lastCrossY) * (_crossY - _lastCrossY));
                    double pauseMs = (now - _lastMoveTs) * 1000.0 / Stopwatch.Frequency;
                    if (step < 2.0 && pauseMs > 110.0 && proj > 20.0 && proj < totalDist - _targetRadius * 1.1)
                    {
                        _pausedShortCurrent = true;
                    }
                    if (step >= 2.0)
                    {
                        _lastCrossX = _crossX;
                        _lastCrossY = _crossY;
                        _lastMoveTs = now;
                    }
                }
            }
        }

        if ((buttonFlags & RiMouseLeftButtonDown) != 0)
        {
            HandleVirtualClick();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _tickTimer.Stop();
        ReleaseCursorClip();
        StopRawInput();
        base.OnClosed(e);
    }
}
