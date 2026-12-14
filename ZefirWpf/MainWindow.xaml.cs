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

public partial class MainWindow : Window
{
    private const double BaseWindowWidth = 404;
    private const double BaseWindowHeight = 560;

    private static readonly SolidColorBrush PrimaryTextBrush = CreateFrozenBrush(Color.FromRgb(244, 244, 248));
    private static readonly SolidColorBrush SecondaryTextBrush = CreateFrozenBrush(Color.FromRgb(208, 204, 224));
    private static readonly SolidColorBrush MutedTextBrush = CreateFrozenBrush(Color.FromRgb(142, 138, 166));
    private static readonly SolidColorBrush EmeraldBrush = CreateFrozenBrush(Color.FromRgb(16, 185, 129));
    private static readonly SolidColorBrush AmberBrush = CreateFrozenBrush(Color.FromRgb(251, 191, 36));
    private static readonly SolidColorBrush BadgeBgBrush = CreateFrozenBrush(Color.FromArgb(34, 255, 255, 255));

    private static SolidColorBrush CreateFrozenBrush(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private readonly SettingsService _settings = new();
    private readonly CleanerService _cleaner = new();
    private readonly GameModeService _gameMode;
    private readonly ForensicBlackBoxService _forensics = new();
    private readonly RawMouseLabService _rawMouse = new();
    private readonly HotkeyService _hotkey = new();
    private readonly TrayService _tray;
    private readonly OsdWindow _osd = new();
    private FluentThemePalette _theme;

    private readonly DispatcherTimer _healthTimer;
    private readonly DispatcherTimer _bgMonitorTimer;
    private readonly DispatcherTimer _settingsSaveTimer;
    private readonly DispatcherTimer _stretchTestTimer;

    private List<CleanupCategory> _categories = new();
    private List<StartupEntry> _startupEntries = new();
    private List<TweakItem> _tweaks = new();
    private List<AdvancedTweakItem> _advancedTweaks = new();
    private List<SetupDriftItem> _currentDrifts = new();
    private List<DisplayModeOption> _displayModes = new();
    private int _quickStretchIndex;
    private int _stretchTestSecondsLeft;
    private bool _isStretchTesting;
    private string _selectedProfileStretchKey = "";
    private int _aimGameIndex;
    private int _aimStretchIndex = 2; // 4:3 por padrão
    private SensitivityLabService.PsaSession? _psaSession;
    private DateTime _lastRawMouseUiUpdateUtc = DateTime.MinValue;

    private string _activeTab = "turbo";
    private string _advancedFilter = "all";
    private bool _isVisible;
    private bool _settingsOpen;
    private bool _dialogOpen;
    private bool _advancedSectionExpanded;
    private AdvancedTweakItem? _pendingAdvancedTweak;
    private CheckBox? _pendingAdvancedToggle;
    private Func<Task>? _pendingCustomConfirmAction;
    private string? _selectedProfileGame;
    private bool _pinnedWindow;
    private bool _isScanning;
    private bool _isCleaning;
    private bool _hasScannedOnce;
    private int _bgTickRunning;
    private int _recordingHotkeyId;
    private int _detectedGameTicks;
    private UpdateInfo? _pendingUpdate;
    private DateTime _lastAutoCleanCheckUtc = DateTime.MinValue;

    public MainWindow(bool startMinimized)
    {
        InitializeComponent();

        _gameMode = new GameModeService(_settings);
        _categories = _cleaner.BuildCategories(_settings.Settings.DisabledCategories);

        Icon = TrayService.CreateWindowIconSource();
        ShowInTaskbar = _settings.Settings.ShowInTaskbar;

        bool isAdmin = WindowsThemeService.IsRunningAsAdmin();
        AdminBadge.Visibility = isAdmin ? Visibility.Visible : Visibility.Collapsed;
        ElevateAdminBtn.Visibility = isAdmin ? Visibility.Collapsed : Visibility.Visible;

        _tray = new TrayService(
            onToggle: () => Dispatcher.Invoke(ToggleFlyout),
            onToggleGameMode: () => Dispatcher.Invoke(() => _ = ToggleGameModeAsync()),
            onSelectScenario: sc => Dispatcher.Invoke(() => _ = ApplyScenarioByNameAsync(sc)),
            getActiveScenario: () => _gameMode.ActiveScenario,
            onQuickClean: () => Dispatcher.Invoke(() => _ = RunCleanAsync(silentOsd: true)),
            onOptimizeRam: () => Dispatcher.Invoke(() => _ = RunOptimizeRamAsync()),
            onRestoreResolution: () => Dispatcher.Invoke(RestoreNativeResolutionAction),
            onToggleAutostart: () => Dispatcher.Invoke(ToggleAutostartFromTray),
            isGameMode: () => _gameMode.IsActive,
            isAutostart: WindowsThemeService.IsAutostartEnabled,
            onCheckUpdates: () => Dispatcher.Invoke(() => _ = CheckUpdatesAsync(showUpToDateMsg: true)),
            onQuit: () => Dispatcher.Invoke(QuitApplication));

        _theme = WindowsThemeService.BuildPalette(
            WindowsThemeService.GetWindowsAccentColor(),
            _settings.Settings.TransparentGlass);
        ApplyTheme();

        VersionBadgeText.Text = $"v{App.AppVersion}";
        StatusText.Text = $"Zefir v{App.AppVersion}";
        SyncAllControls();

        OpacitySlider.Minimum = 0.45;
        OpacitySlider.Maximum = 1.0;
        OpacitySlider.Value = Math.Clamp(_settings.Settings.Alpha, 0.45, 1.0);
        OpacityPercentText.Text = $"{(int)Math.Round(OpacitySlider.Value * 100)}%";
        OpacitySlider.ValueChanged += OnOpacitySliderChanged;

        _healthTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _healthTimer.Tick += (_, _) => UpdateHealthUi();

        _bgMonitorTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        _bgMonitorTimer.Tick += async (_, _) => await RunBackgroundMonitorTickAsync();
        _bgMonitorTimer.Start();

        _settingsSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _settingsSaveTimer.Tick += (_, _) =>
        {
            _settingsSaveTimer.Stop();
            _settings.SaveSettings();
        };

        _stretchTestTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _stretchTestTimer.Tick += OnStretchTestTimerTick;
        _displayModes = DisplayStretchService.GetSupportedModes();
        UpdateQuickStretchButtonUi();
        _rawMouse.SampleUpdated += OnRawMouseSampleUpdated;

        SourceInitialized += (_, _) => WindowsThemeService.SetAcrylicBlur(this, _settings.Settings.TransparentGlass);
        Deactivated += OnWindowDeactivated;
        PreviewKeyDown += OnWindowPreviewKeyDown;
        SystemEvents.UserPreferenceChanged += OnSystemPreferenceChanged;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;

        _ = new System.Windows.Interop.WindowInteropHelper(this).EnsureHandle();
        _hotkey.Attach(this);
        RegisterAllHotkeys();

        UpdateNavStyles();
        UpdateHealthUi();
        UpdateGameModeUi();
        UpdateTotalFreedFooter();
        if (!startMinimized)
        {
            _ = RefreshScanAsync();
        }

        // Limpeza automática ao ligar (se configurada), checagem de Guardião de Setup e updates
        _ = Task.Run(async () =>
        {
            await Task.Delay(4500);
            await Dispatcher.InvokeAsync(() => _ = CheckUpdatesAsync(showUpToDateMsg: false));

            if (_settings.Settings.SavedSetupSnapshot != null)
            {
                var drifts = SetupGuardianService.CheckForDrift(_settings.Settings.SavedSetupSnapshot);
                if (drifts.Count > 0)
                {
                    await Dispatcher.InvokeAsync(() => RenderSetupDrifts(drifts, showBanner: true));
                }
            }

            if (_settings.Settings.AutoCleanMode.Equals("startup", StringComparison.OrdinalIgnoreCase))
            {
                await Task.Delay(3000);
                if (_gameMode.FindRunningWatchedGame() == null && !SystemHealthService.IsAnyFullscreenOrD3DGameActive())
                {
                    await Dispatcher.InvokeAsync(() => _ = RunCleanAsync(silentOsd: true));
                }
            }
        });

        if (startMinimized)
        {
            Hide();
            _isVisible = false;
        }
    }

    private void OnSystemPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color)
        {
            Dispatcher.Invoke(() =>
            {
                _theme = WindowsThemeService.BuildPalette(
                    WindowsThemeService.GetWindowsAccentColor(),
                    _settings.Settings.TransparentGlass);
                ApplyTheme();
            });
        }
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode != PowerModes.StatusChange || !_settings.Settings.AutoSwitchPowerOnBattery)
            return;

        _ = Task.Run(() =>
        {
            string? switched = _gameMode.ApplyAutoBatteryPowerPlan();
            if (!string.IsNullOrEmpty(switched))
            {
                ActivityLogService.Record("Energia", switched);
                Dispatcher.Invoke(() =>
                {
                    UpdateGameModeUi();
                    _osd.ShowMessage("\uE945", switched, suppressInFullscreen: true);
                });
            }
        });
    }

    private void ApplyTheme()
    {
        var accentBrush = CreateFrozenBrush(_theme.Accent);
        var headerBrush = CreateFrozenBrush(_theme.HeaderBand);
        var listBrush = CreateFrozenBrush(_theme.ListBand);
        var borderBrush = CreateFrozenBrush(_theme.PanelBorder);

        System.Windows.Application.Current.Resources["AccentBrush"] = accentBrush;

        RootBorder.BorderBrush = borderBrush;
        HeaderBand.Background = headerBrush;
        BodyBand.Background = listBrush;
        FooterBand.Background = headerBrush;

        SettingsHeaderBand.Background = headerBrush;
        SettingsBodyBand.Background = listBrush;
        SettingsFooterBand.Background = headerBrush;

        OpacitySlider.SetThemeColors(_theme.Accent, _theme.AccentHover, _theme.TrackUnfilled);
        _osd.ApplyTheme(_theme);
        UpdateNavStyles();
        UpdateAutoCleanButtons();
        UpdateThresholdButtons();
        UpdateGameModeUi();

        if (IsLoaded)
        {
            WindowsThemeService.SetAcrylicBlur(this, _settings.Settings.TransparentGlass);
        }
    }

    private void SyncAllControls()
    {
        var s = _settings.Settings;
        TransparentGlassCheck.IsChecked = s.TransparentGlass;
        ProtectRecentCheck.IsChecked = s.ProtectRecentTemp24h;
        AnimationsCheck.IsChecked = s.Animations;
        ShowInTaskbarCheck.IsChecked = s.ShowInTaskbar;
        AutostartCheck.IsChecked = WindowsThemeService.IsAutostartEnabled();
        PinWindowCheck.IsChecked = _pinnedWindow;

        AutoGameDetectCheck.IsChecked = s.AutoGameModeDetect;
        DetectFullscreenGamesCheck.IsChecked = s.DetectFullscreenGamesAutomatically;
        CloseBloatCheck.IsChecked = s.GameModeCloseBloatApps;
        EcoQosBloatCheck.IsChecked = s.GameModeEcoQosBloat;
        IsolateECoresCheck.IsChecked = s.GameModeIsolateECores;
        KeepDisplayAwakeCheck.IsChecked = s.GameModeKeepDisplayAwake;
        ForensicBlackBoxCheck.IsChecked = s.EnableForensicBlackBox;
        BoostPriorityCheck.IsChecked = s.GameModeBoostPriority;

        if (s.SavedSetupSnapshot != null)
        {
            SetupGuardianStatusText.Text =
                $"Snapshot salvo em {s.SavedSetupSnapshot.SavedAtUtc.ToLocalTime():dd/MM HH:mm} (Monitor {s.SavedSetupSnapshot.MonitorHz} Hz).";
        }

        SyncMixersCheck.IsChecked = s.SyncWithMixers;
        MixersDuckCycleBtn.Content = $"{s.MixersDuckPercent}%";
        SyncAfterburnerCheck.IsChecked = s.SyncWithAfterburner;
        AfterburnerGameProfileBtn.Content = $"Jogo: Perfil {s.AfterburnerGameProfile}";
        AfterburnerIdleProfileBtn.Content = $"Desktop: Perfil {s.AfterburnerIdleProfile}";
        SyncFanControlCheck.IsChecked = s.SyncWithFanControl;
        FanControlGameInput.Text = s.FanControlGameConfig;
        FanControlIdleInput.Text = s.FanControlIdleConfig;

        UpdateSyncStatusLabels();
        UpdateAutoCleanButtons();
        UpdateThresholdButtons();
        RenderProcessTagLists();
    }

    private void UpdateSyncStatusLabels()
    {
        bool mixersRunning = EcosystemSyncService.IsMixersRunning();
        MixersSyncStatusText.Text = mixersRunning
            ? "Mixers detectado ativo! Volume de fundo no jogo:"
            : "Volume de navegadores/Spotify no jogo (Mixers independente):";

        string? abPath = EcosystemSyncService.DetectAfterburnerPath();
        AfterburnerStatusText.Text = !string.IsNullOrEmpty(abPath)
            ? "Status: MSI Afterburner detectado"
            : "Status: MSI Afterburner não encontrado no caminho padrão";

        string? fcPath = EcosystemSyncService.DetectFanControlPath(_settings.Settings.FanControlPath);
        FanControlStatusText.Text = !string.IsNullOrEmpty(fcPath)
            ? "Status: FanControl detectado (informe os .json de Jogo e Desktop)"
            : "Status: FanControl não encontrado automaticamente";
    }

    private void RegisterAllHotkeys()
    {
        var s = _settings.Settings;

        var r1 = _hotkey.Register(HotkeyService.OpenHotkeyId, s.OpenHotkey, ToggleFlyout);
        OpenHotkeyBtn.Content = string.IsNullOrEmpty(s.OpenHotkey) ? "Clique para definir" : (r1.Ok ? _hotkey.GetHotkeyLabel(HotkeyService.OpenHotkeyId) : s.OpenHotkey);
        ShortcutHintText.Text = string.IsNullOrEmpty(s.OpenHotkey) ? "Tray" : OpenHotkeyBtn.Content.ToString();

        var r2 = _hotkey.Register(HotkeyService.GameModeHotkeyId, s.GameModeHotkey, () => _ = ToggleGameModeAsync());
        GameModeHotkeyBtn.Content = string.IsNullOrEmpty(s.GameModeHotkey) ? "Clique para definir" : (r2.Ok ? _hotkey.GetHotkeyLabel(HotkeyService.GameModeHotkeyId) : s.GameModeHotkey);

        var r3 = _hotkey.Register(HotkeyService.QuickCleanHotkeyId, s.QuickCleanHotkey, () => _ = RunCleanAsync(silentOsd: true));
        QuickCleanHotkeyBtn.Content = string.IsNullOrEmpty(s.QuickCleanHotkey) ? "Clique para definir" : (r3.Ok ? _hotkey.GetHotkeyLabel(HotkeyService.QuickCleanHotkeyId) : s.QuickCleanHotkey);
    }

    // ==================== MOSTRAR / OCULTAR FLYOUT ====================

    public void ToggleFlyout()
    {
        if (_isVisible && IsVisible) HideFlyout();
        else ShowFlyout();
    }

    public void ShowFlyout()
    {
        _settingsOpen = false;
        SettingsView.Visibility = Visibility.Collapsed;
        MainView.Visibility = Visibility.Visible;

        Width = BaseWindowWidth;
        Height = BaseWindowHeight;

        Rect workArea = SystemParameters.WorkArea;
        Left = workArea.Right - BaseWindowWidth - 10;
        Top = workArea.Bottom - BaseWindowHeight - 10;

        UpdateHealthUi();
        UpdateGameModeUi();
        _healthTimer.Start();

        _isVisible = true;
        Show();
        Activate();

        double targetAlpha = Math.Clamp(_settings.Settings.Alpha, 0.45, 1.0);
        if (_settings.Settings.Animations)
        {
            Opacity = 0;
            RootTranslate.Y = 12;
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, targetAlpha, TimeSpan.FromMilliseconds(145))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            });
            RootTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(155))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
        }
        else
        {
            BeginAnimation(OpacityProperty, null);
            RootTranslate.BeginAnimation(TranslateTransform.YProperty, null);
            Opacity = targetAlpha;
            RootTranslate.Y = 0;
        }
    }

    public void HideFlyout()
    {
        if (!_isVisible) return;
        _isVisible = false;
        _recordingHotkeyId = 0;
        StopRawMouseTest();
        CloseAdvancedWarningModal();
        _healthTimer.Stop();

        if (_settings.Settings.Animations)
        {
            var fadeOut = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(110));
            fadeOut.Completed += (_, _) => { if (!_isVisible) Hide(); };
            BeginAnimation(OpacityProperty, fadeOut);
        }
        else
        {
            Hide();
        }
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        if (_pinnedWindow || _recordingHotkeyId != 0 || _dialogOpen || !_isVisible) return;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, async () =>
        {
            await Task.Delay(120);
            if (!_pinnedWindow && _recordingHotkeyId == 0 && !_dialogOpen && _isVisible && !WindowsThemeService.IsOurProcessForeground())
            {
                HideFlyout();
            }
        });
    }

    // ==================== MONITOR EM SEGUNDO PLANO (0% CPU) ====================

    private async Task RunBackgroundMonitorTickAsync()
    {
        if (System.Threading.Interlocked.CompareExchange(ref _bgTickRunning, 1, 0) != 0)
            return;

        try
        {
            string? runningGame = await Task.Run(() => _gameMode.FindRunningWatchedGame());

            // 1. Detecção automática de jogos para Modo Game (aguarda 2 ciclos = ~16s para o jogo/DirectX/anti-cheat estabilizarem)
            if (_settings.Settings.AutoGameModeDetect)
            {
                if (runningGame != null && !_gameMode.IsActive)
                {
                    _detectedGameTicks++;
                    if (_detectedGameTicks >= 2)
                    {
                        var res = await Task.Run(() => _gameMode.Activate(automatic: true, detectedGame: runningGame));
                        if (_settings.Settings.EnableForensicBlackBox)
                            _forensics.StartSession(runningGame, _settings.Settings.WatchedGameProcesses);
                        UpdateGameModeUi();
                        string ramInfo = res.RamFreedBytes > 10 * 1024 * 1024
                            ? $" • +{SystemHealthService.FormatBytes(res.RamFreedBytes)} RAM"
                            : "";
                        _osd.ShowMessage("\uE7FC", $"Modo Game ON ({runningGame}){ramInfo}", suppressInFullscreen: true);
                    }
                }
                else if (runningGame == null)
                {
                    _detectedGameTicks = 0;
                    if (_gameMode.IsActive && _gameMode.ActivatedAutomatically)
                    {
                        var report = _forensics.StopSession(saveReport: true);
                        await Task.Run(() => _gameMode.Deactivate());
                        UpdateGameModeUi();
                        if (report != null) ShowPostMatchReport(report);
                        _osd.ShowMessage("\uE7FC", "Jogo encerrado — plano restaurado", suppressInFullscreen: true);
                    }
                }
            }
            else
            {
                _detectedGameTicks = 0;
            }

            // 2. Agendador de limpeza automática (verifica no máximo a cada 30 min e NUNCA com jogo ou tela cheia ativa)
            if ((DateTime.UtcNow - _lastAutoCleanCheckUtc).TotalMinutes >= 30 && !_isCleaning && !_gameMode.IsActive && runningGame == null)
            {
                bool anyFullscreen = await Task.Run(SystemHealthService.IsAnyFullscreenOrD3DGameActive);
                if (!anyFullscreen)
                {
                    _lastAutoCleanCheckUtc = DateTime.UtcNow;
                    string mode = _settings.Settings.AutoCleanMode;

                    if (mode.Equals("daily", StringComparison.OrdinalIgnoreCase))
                    {
                        if ((DateTime.UtcNow - _settings.Settings.LastAutoCleanUtc).TotalHours >= 24)
                        {
                            await RunCleanAsync(silentOsd: true);
                        }
                    }
                    else if (mode.Equals("threshold", StringComparison.OrdinalIgnoreCase))
                    {
                        long thresholdBytes = _settings.Settings.AutoCleanThresholdMb * 1024L * 1024L;
                        await Task.Run(() => _cleaner.ScanAll(_categories, _settings.Settings.ProtectRecentTemp24h));
                        _hasScannedOnce = true;
                        long selectedBytes = _categories.Where(c => c.IsEnabled).Sum(c => c.ScannedBytes);
                        if (selectedBytes >= thresholdBytes)
                        {
                            await RunCleanAsync(silentOsd: true);
                        }
                    }
                }
            }
        }
        finally
        {
            System.Threading.Interlocked.Exchange(ref _bgTickRunning, 0);
        }
    }

    // ==================== NAVEGAÇÃO 4 ABAS ====================

    private void NavTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tab)
        {
            SwitchTab(tab);
        }
    }

    private void SwitchTab(string tab)
    {
        if (_activeTab == "aim" && tab != "aim")
        {
            StopRawMouseTest();
        }

        _activeTab = tab;
        TurboTabPanel.Visibility = tab == "turbo" ? Visibility.Visible : Visibility.Collapsed;
        AimTabPanel.Visibility = tab == "aim" ? Visibility.Visible : Visibility.Collapsed;
        CleanTabPanel.Visibility = tab == "clean" ? Visibility.Visible : Visibility.Collapsed;
        BootTabPanel.Visibility = tab == "boot" ? Visibility.Visible : Visibility.Collapsed;
        TweaksTabPanel.Visibility = tab == "tweaks" ? Visibility.Visible : Visibility.Collapsed;
        UpdateNavStyles();

        if (tab == "aim")
        {
            RefreshMouseAuditUi();
            RecalculateSensitivityUi();
        }
        else if (tab == "clean")
        {
            RenderCategoriesList();
            if (!_hasScannedOnce) _ = RefreshScanAsync();
        }
        else if (tab == "boot")
        {
            RefreshStartupList();
        }
        else if (tab == "tweaks")
        {
            RefreshTweaksList();
        }
    }

    private void UpdateNavStyles()
    {
        var tabs = new[] { NavTurboBtn, NavAimBtn, NavCleanBtn, NavBootBtn, NavTweaksBtn };
        var activeBg = CreateFrozenBrush(_theme.Accent);

        foreach (var btn in tabs)
        {
            bool active = string.Equals(btn.Tag as string, _activeTab, StringComparison.OrdinalIgnoreCase);
            btn.Background = active ? activeBg : Brushes.Transparent;
            btn.Foreground = active ? PrimaryTextBrush : MutedTextBrush;
        }
    }

    // ==================== TAB 2: LABORATÓRIO MATEMÁTICO DE MIRA ====================

    private void RefreshMouseAuditUi()
    {
        var (speed, accel) = RawMouseLabService.AuditWindowsMouseSettings();
        bool isPerfect = speed == 10 && !accel;
        MouseAuditStatusText.Text = isPerfect
            ? "✓ Ponteiro 6/11 (escala 1:1) • Aceleração OFF (Perfeito!)"
            : $"⚠️ Ponteiro em {speed}/20 (ideal: 10 = 6/11) • Aceleração: {(accel ? "ON" : "OFF")}";
        MouseAuditStatusText.Foreground = isPerfect ? EmeraldBrush : AmberBrush;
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
        AimGameCycleBtn.Content = SensitivityLabService.Games[_aimGameIndex].Name;
        RecalculateSensitivityUi();
    }

    private void AimStretchCycleBtn_Click(object sender, RoutedEventArgs e)
    {
        _aimStretchIndex = (_aimStretchIndex + 1) % SensitivityLabService.StretchRatios.Count;
        AimStretchCycleBtn.Content = $"Proporção: {SensitivityLabService.StretchRatios[_aimStretchIndex].Label}";
        RecalculateSensitivityUi();
    }

    private void CalculateSensBtn_Click(object sender, RoutedEventArgs e)
        => RecalculateSensitivityUi();

    private void RecalculateSensitivityUi()
    {
        var game = SensitivityLabService.Games[Math.Clamp(_aimGameIndex, 0, SensitivityLabService.Games.Count - 1)];
        var stretch = SensitivityLabService.StretchRatios[Math.Clamp(_aimStretchIndex, 0, SensitivityLabService.StretchRatios.Count - 1)];

        AimGameCycleBtn.Content = game.Name;
        AimStretchCycleBtn.Content = $"Proporção: {stretch.Label}";

        if (!TryParseInvariantDouble(AimDpiInput.Text, out double dpi) || dpi < 100) dpi = 800;
        if (!TryParseInvariantDouble(AimSensInput.Text, out double sens) || sens <= 0) sens = 0.35;

        var (curW, _, _) = DisplayStretchService.GetCurrentDisplayMode();
        var res = SensitivityLabService.Analyze(game.Id, dpi, sens, curW > 0 ? curW : 1920, stretch.Ratio);

        AimCm360Text.Text = $"{res.CmPer360:0.0} cm/360°  •  eDPI: {res.Edpi:0}";
        AimZoneText.Text = res.BiomechanicalZone;
        AimZoneText.Foreground = res.CmPer360 is >= 24.0 and <= 55.0 ? EmeraldBrush : AmberBrush;

        if (res.HasPixelSkipping)
        {
            AimPixelSkipText.Foreground = AmberBrush;
            AimPixelSkipText.Text =
                $"⚠️ Pixel Skipping detectado ({res.CountsPerPixel:0.00} counts/px)! Use 1600 DPI × {res.Suggested1600DpiSens:0.000} para zerar pulo de pixel e reduzir latência.";
        }
        else if (dpi < 1200)
        {
            AimPixelSkipText.Foreground = SecondaryTextBrush;
            AimPixelSkipText.Text =
                $"✓ Sem pixel skipping ({res.CountsPerPixel:0.0} counts/px). Dica pró: 1600 DPI × {res.Suggested1600DpiSens:0.000} mantém {res.CmPer360:0.0} cm/360° com ~4ms menos input lag.";
        }
        else
        {
            AimPixelSkipText.Foreground = EmeraldBrush;
            AimPixelSkipText.Text = $"✓ Granularidade ótima ({res.CountsPerPixel:0.0} counts/px) • zero pixel skipping!";
        }

        AimStretchMathText.Text = res.StretchVisualSpeedPct > 0.5
            ? $"Esticado ({stretch.Label}): eixo X parece +{res.StretchVisualSpeedPct:0.0}% mais rápido (m_yaw 1:1 opcional CS2: {res.CompensatedCs2MYaw:0.0000} • Zoom 1:1: {res.Cs2FocalLengthZoom:0.0000})."
            : $"Tela 16:9 nativa (X e Y 1:1 • Zoom Focal 0% CS2: {res.Cs2FocalLengthZoom:0.0000}).";

        AimConversionsText.Text = string.Join("\n", res.Conversions.Select(c => $"{c.GameName,-15}: {c.Sens:0.000}"));
    }

    private void PsaStartBtn_Click(object sender, RoutedEventArgs e)
    {
        var game = SensitivityLabService.Games[Math.Clamp(_aimGameIndex, 0, SensitivityLabService.Games.Count - 1)];
        if (!TryParseInvariantDouble(AimDpiInput.Text, out double dpi) || dpi < 100) dpi = 800;
        if (!TryParseInvariantDouble(PsaMousepadInput.Text, out double padCm) || padCm < 12) padCm = 40;

        double baseSens = SensitivityLabService.ComputeBaseSensFromMousepad(game.Id, dpi, padCm);
        _psaSession = new SensitivityLabService.PsaSession(game.Id, dpi, baseSens);
        PsaActiveBox.Visibility = Visibility.Visible;
        PsaChoiceGrid.Visibility = Visibility.Visible;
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

    private void UpdatePsaUi()
    {
        if (_psaSession == null) return;
        var game = SensitivityLabService.GetGame(_psaSession.GameId);

        if (_psaSession.IsFinished)
        {
            double finalSens = _psaSession.BaseSens;
            double finalCm = (360.0 * 2.54) / (_psaSession.Dpi * finalSens * game.Yaw);
            PsaRoundText.Text = $"✓ PSA Concluído ({game.Name})!";
            PsaInstructionText.Text =
                $"Sensibilidade ideal convergida (±1%): {finalSens:0.000} @ {_psaSession.Dpi:0} DPI ({finalCm:0.1} cm/360°). Já preenchida na calculadora acima!";
            PsaChoiceGrid.Visibility = Visibility.Collapsed;

            AimSensInput.Text = finalSens.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
            RecalculateSensitivityUi();
            ActivityLogService.Record("Mira PSA", $"{game.Name}: {finalSens:0.000} ({finalCm:0.1} cm/360°)");
            _osd.ShowMessage("\uE73E", $"PSA concluído: {finalSens:0.000} ({finalCm:0.1} cm/360°)");
            return;
        }

        double lowCm = (360.0 * 2.54) / (_psaSession.Dpi * _psaSession.LowSens * game.Yaw);
        double highCm = (360.0 * 2.54) / (_psaSession.Dpi * _psaSession.HighSens * game.Yaw);

        PsaRoundText.Text = $"Rodada {_psaSession.CurrentRound} de {_psaSession.TotalRounds} • Base atual: {_psaSession.BaseSens:0.000}";
        PsaInstructionText.Text =
            "Teste as duas no treino (strafe A/D mirando num ponto fixo) e clique na que grudou mais natural:";
        PsaChooseLowBtn.Content = $"Baixa: {_psaSession.LowSens:0.000} ({lowCm:0}cm)";
        PsaChooseHighBtn.Content = $"Alta: {_psaSession.HighSens:0.000} ({highCm:0}cm)";
    }

    private void PollingTestBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_rawMouse.IsActive && !_rawMouse.IsMeasuringDpi)
        {
            StopRawMouseTest();
            return;
        }

        if (_rawMouse.Start(this, dpiCalibrationMode: false))
        {
            PollingTestBtn.Content = "Parar Teste Hz";
            DpiCalibrateBtn.Content = "Medir DPI Real (10cm)";
            RawMouseResultBox.Visibility = Visibility.Visible;
            RawMousePrimaryText.Text = "Mova o mouse em círculos sobre esta janela...";
            RawMouseDetailText.Text = "Medindo pacotes reais da porta USB via Raw Input.";
        }
    }

    private void DpiCalibrateBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_rawMouse.IsActive && _rawMouse.IsMeasuringDpi)
        {
            double counts = _rawMouse.HorizontalRawCounts > 50 ? _rawMouse.HorizontalRawCounts : _rawMouse.TotalRawCounts;
            StopRawMouseTest();

            if (counts < 50)
            {
                RawMousePrimaryText.Text = "Movimento insuficiente para medir DPI.";
                RawMouseDetailText.Text = "Clique em Medir DPI, deslize o mouse exatamente 10 cm em linha reta e clique em Finalizar.";
                return;
            }

            double realDpi = counts / (10.0 / 2.54);
            if (!TryParseInvariantDouble(AimDpiInput.Text, out double nomDpi) || nomDpi < 100) nomDpi = 800;
            if (!TryParseInvariantDouble(AimSensInput.Text, out double sens) || sens <= 0) sens = 0.35;

            double devPct = ((realDpi - nomDpi) / nomDpi) * 100.0;
            double correctedSens = sens * (nomDpi / realDpi);
            string sign = devPct >= 0 ? "+" : "";

            RawMousePrimaryText.Text = $"DPI Real medido: {realDpi:0} DPI (desvio {sign}{devPct:0.1}%)";
            RawMouseDetailText.Text =
                $"Counts brutos em 10 cm: {counts:0}\n" +
                $"Para compensar o desvio do sensor ({nomDpi:0} → {realDpi:0} DPI), use sensibilidade {correctedSens:0.000}.";
            ActivityLogService.Record("Mira DPI", $"DPI real medido: {realDpi:0} ({sign}{devPct:0.1}%)");
            return;
        }

        if (_rawMouse.Start(this, dpiCalibrationMode: true))
        {
            DpiCalibrateBtn.Content = "Finalizar (10 cm)";
            PollingTestBtn.Content = "Testar Polling (Hz)";
            RawMouseResultBox.Visibility = Visibility.Visible;
            RawMousePrimaryText.Text = "Medindo counts brutos (0 counts)...";
            RawMouseDetailText.Text = "Encoste o mouse no 0 cm de uma régua no mousepad, arraste reto até 10 cm e clique em 'Finalizar (10 cm)'.";
        }
    }

    private void OnRawMouseSampleUpdated()
    {
        if ((DateTime.UtcNow - _lastRawMouseUiUpdateUtc).TotalMilliseconds < 90) return;
        _lastRawMouseUiUpdateUtc = DateTime.UtcNow;

        Dispatcher.BeginInvoke(() =>
        {
            if (!_rawMouse.IsActive) return;
            if (_rawMouse.IsMeasuringDpi)
            {
                double estDpi = _rawMouse.HorizontalRawCounts / (10.0 / 2.54);
                RawMousePrimaryText.Text = $"Counts horizontais: {_rawMouse.HorizontalRawCounts} (est. {estDpi:0} DPI em 10 cm)";
            }
            else
            {
                string stability = _rawMouse.PeakHz >= 900 ? "Excelente (1000Hz+)"
                    : _rawMouse.PeakHz >= 450 ? "Bom (500Hz)"
                    : "Baixo (125Hz — verifique driver/USB)";
                RawMousePrimaryText.Text = $"Polling Rate: {_rawMouse.CurrentHz} Hz  •  Pico: {_rawMouse.PeakHz} Hz";
                RawMouseDetailText.Text = $"Estabilidade da porta USB: {stability}. Continue girando em círculos ou clique em Parar.";
            }
        });
    }

    private void StopRawMouseTest()
    {
        if (!_rawMouse.IsActive) return;
        _rawMouse.Stop();
        PollingTestBtn.Content = "Testar Polling (Hz)";
        DpiCalibrateBtn.Content = "Medir DPI Real (10cm)";
    }

    private static bool TryParseInvariantDouble(string? text, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string normalized = text.Trim().Replace(',', '.');
        return double.TryParse(normalized, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value);
    }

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
            GameStatusGlyph.Foreground = MutedTextBrush;
            GameModeCard.BorderBrush = CreateFrozenBrush(Color.FromArgb(46, 255, 255, 255));
            PowerPlanText.Text = $"Plano atual: {_gameMode.GetActivePowerPlanName()}";
        }
        UpdateScenarioButtons();
    }

    private void UpdateScenarioButtons()
    {
        var buttons = new[] { ScenarioCompetitiveBtn, ScenarioStreamerBtn, ScenarioFocusBtn, ScenarioSilentBtn };
        var activeBg = CreateFrozenBrush(_theme.Accent);
        var inactiveBg = CreateFrozenBrush(Color.FromArgb(34, 255, 255, 255));
        string cur = _gameMode.ActiveScenario;

        foreach (var b in buttons)
        {
            bool active = string.Equals(b.Tag as string, cur, StringComparison.OrdinalIgnoreCase);
            b.Background = active ? activeBg : inactiveBg;
        }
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
        _osd.ShowMessage("\uE7FC", summary);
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

    private void UpdateQuickStretchButtonUi()
    {
        CurrentDisplayModeText.Text = $"Tela atual: {DisplayStretchService.GetCurrentModeLabel()}";
        if (_displayModes.Count == 0)
        {
            QuickStretchCycleBtn.Content = "Nenhum modo extra detectado";
            QuickStretchTestBtn.IsEnabled = false;
            return;
        }
        _quickStretchIndex = Math.Clamp(_quickStretchIndex, 0, _displayModes.Count - 1);
        QuickStretchCycleBtn.Content = _displayModes[_quickStretchIndex].DisplayLabel;
        QuickStretchTestBtn.IsEnabled = true;
    }

    private void QuickStretchCycleBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_displayModes.Count == 0) return;
        _quickStretchIndex = (_quickStretchIndex + 1) % _displayModes.Count;
        UpdateQuickStretchButtonUi();
    }

    private void QuickStretchTestBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_displayModes.Count == 0) return;
        var mode = _displayModes[Math.Clamp(_quickStretchIndex, 0, _displayModes.Count - 1)];
        StartStretchTest10s(mode.Key, keepIfConfirmed: true);
    }

    private void RestoreNativeResBtn_Click(object sender, RoutedEventArgs e)
        => RestoreNativeResolutionAction();

    private void RestoreNativeResolutionAction()
    {
        _stretchTestTimer.Stop();
        _isStretchTesting = false;
        var (ok, msg) = DisplayStretchService.RestoreNativeResolution();
        UpdateQuickStretchButtonUi();
        if (ok) ActivityLogService.Record("Resolução", msg);
        _osd.ShowMessage(ok ? "\uE7F4" : "\uE7BA", msg);
    }

    private void StartStretchTest10s(string modeKey, bool keepIfConfirmed)
    {
        var (ok, msg) = DisplayStretchService.ApplyStretchMode(modeKey);
        if (!ok)
        {
            _osd.ShowMessage("\uE7BA", msg);
            return;
        }

        UpdateQuickStretchButtonUi();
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
                string details = $"{res.PowerPlanLabel}";
                if (res.RamFreedBytes > 5 * 1024 * 1024)
                    details += $" • +{SystemHealthService.FormatBytes(res.RamFreedBytes)} RAM";
                if (res.ClosedBackgroundApps > 0)
                    details += $" • {res.ClosedBackgroundApps} apps fechados";
                GameModeSummaryText.Text = $"Turbo ativo: {details}.";
                ActivityLogService.Record("Modo Game", $"Ativado ({details})");
                _osd.ShowMessage("\uE7FC", $"Modo Game ATIVO ({details})");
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
                _osd.ShowMessage("\uE7FC", $"Modo Game OFF ({res.PowerPlanLabel})");
            }
        }
        finally
        {
            ToggleGameModeBtn.IsEnabled = true;
        }
    }

    private async void OptimizeRamBtn_Click(object sender, RoutedEventArgs e)
        => await RunOptimizeRamAsync();

    private async Task RunOptimizeRamAsync()
    {
        OptimizeRamBtn.IsEnabled = false;
        OptimizeRamBtn.Content = "Otimizando...";
        try
        {
            long freed = await Task.Run(() => SystemHealthService.OptimizeRam(_settings.Settings.WatchedGameProcesses));
            UpdateHealthUi();
            string msg = freed > 2 * 1024 * 1024
                ? $"RAM otimizada: +{SystemHealthService.FormatBytes(freed)} livres"
                : "Memória RAM já está otimizada";
            _osd.ShowMessage("\uE950", msg);
        }
        finally
        {
            OptimizeRamBtn.Content = "Otimizar RAM";
            OptimizeRamBtn.IsEnabled = true;
        }
    }

    private async void QuickCleanShortcutBtn_Click(object sender, RoutedEventArgs e)
    {
        SwitchTab("clean");
        await RunCleanAsync(silentOsd: false);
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
                    Background = CreateFrozenBrush(Color.FromArgb(90, 18, 16, 28)),
                    BorderBrush = CreateFrozenBrush(Color.FromArgb(26, 255, 255, 255)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(3),
                    Padding = new Thickness(8, 6, 8, 6),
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
                    Background = CreateFrozenBrush(Color.FromArgb(90, 18, 16, 28)),
                    BorderBrush = CreateFrozenBrush(Color.FromArgb(24, 255, 255, 255)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(3),
                    Padding = new Thickness(8, 5, 8, 5),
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

    // ==================== TAB 2: LIMPEZA ====================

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
                    Background = CreateFrozenBrush(Color.FromArgb(90, 18, 16, 28)),
                    BorderBrush = CreateFrozenBrush(Color.FromArgb(24, 255, 255, 255)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(3),
                    Padding = new Thickness(7, 5, 7, 5),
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
        var inactiveBg = CreateFrozenBrush(Color.FromArgb(34, 255, 255, 255));

        foreach (var b in buttons)
        {
            bool active = string.Equals(b.Tag as string, _settings.Settings.AutoCleanMode, StringComparison.OrdinalIgnoreCase);
            b.Background = active ? activeBg : inactiveBg;
        }
    }

    private void UpdateTotalFreedFooter()
    {
        TotalFreedFooterText.Text = $"Total já liberado: {SystemHealthService.FormatBytes(_settings.Settings.TotalBytesFreed)}";
    }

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
                BorderBrush = CreateFrozenBrush(Color.FromArgb(26, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 0, 0, 5)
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
        var inactiveBg = CreateFrozenBrush(Color.FromArgb(34, 255, 255, 255));
        foreach (var b in buttons)
        {
            bool active = string.Equals(b.Tag as string, _advancedFilter, StringComparison.OrdinalIgnoreCase);
            b.Background = active ? activeBg : inactiveBg;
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
                Background = CreateFrozenBrush(Color.FromArgb(140, 26, 20, 34)),
                BorderBrush = CreateFrozenBrush(Color.FromArgb(48, 251, 191, 36)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(9, 7, 9, 7),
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
        _settings.Settings.TransparentGlass = TransparentGlassCheck.IsChecked == true;
        _theme = WindowsThemeService.BuildPalette(
            WindowsThemeService.GetWindowsAccentColor(),
            _settings.Settings.TransparentGlass);
        ApplyTheme();
        _settings.SaveSettings();
    }

    private void ProtectRecentCheck_Click(object sender, RoutedEventArgs e)
    {
        _settings.Settings.ProtectRecentTemp24h = ProtectRecentCheck.IsChecked == true;
        _settings.SaveSettings();
        _ = RefreshScanAsync();
    }

    private void AnimationsCheck_Click(object sender, RoutedEventArgs e)
    {
        _settings.Settings.Animations = AnimationsCheck.IsChecked == true;
        _settings.SaveSettings();
    }

    private void ShowInTaskbarCheck_Click(object sender, RoutedEventArgs e)
    {
        _settings.Settings.ShowInTaskbar = ShowInTaskbarCheck.IsChecked == true;
        ShowInTaskbar = _settings.Settings.ShowInTaskbar;
        _settings.SaveSettings();
    }

    private void AutostartCheck_Click(object sender, RoutedEventArgs e)
    {
        WindowsThemeService.SetAutostart(AutostartCheck.IsChecked == true);
        AutostartCheck.IsChecked = WindowsThemeService.IsAutostartEnabled();
    }

    private void ToggleAutostartFromTray()
    {
        WindowsThemeService.SetAutostart(!WindowsThemeService.IsAutostartEnabled());
        AutostartCheck.IsChecked = WindowsThemeService.IsAutostartEnabled();
    }

    private void PinWindowCheck_Click(object sender, RoutedEventArgs e)
        => _pinnedWindow = PinWindowCheck.IsChecked == true;

    private void AutoGameDetectCheck_Click(object sender, RoutedEventArgs e)
    {
        _settings.Settings.AutoGameModeDetect = AutoGameDetectCheck.IsChecked == true;
        _settings.SaveSettings();
    }

    private void DetectFullscreenGamesCheck_Click(object sender, RoutedEventArgs e)
    {
        _settings.Settings.DetectFullscreenGamesAutomatically = DetectFullscreenGamesCheck.IsChecked == true;
        _settings.SaveSettings();
    }

    private void AddWatchedGameBtn_Click(object sender, RoutedEventArgs e)
    {
        string raw = NormalizeProcessInput(AddGameInput.Text);
        if (string.IsNullOrEmpty(raw)) return;

        if (_settings.Settings.WatchedGameProcesses.Add(raw))
        {
            _settings.SaveSettings();
            RenderProcessTagLists();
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

        var profile = new GameProfile
        {
            CloseBloatApps = ProfileCloseBloatCheck.IsChecked == true,
            BoostPriority = ProfileBoostPriorityCheck.IsChecked == true,
            UseHighResTimer = ProfileHighResTimerCheck.IsChecked == true,
            StretchResolution = _selectedProfileStretchKey
        };

        _settings.Settings.GameProfiles[_selectedProfileGame] = profile;
        _settings.SaveSettings();
        GameProfileTitleText.Text = $"Perfil personalizado: {_selectedProfileGame}";
        StatusText.Text = $"Perfil salvo para {_selectedProfileGame}";
        RenderProcessTagLists();
    }

    private void ResetGameProfileBtn_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_selectedProfileGame)) return;
        _settings.Settings.GameProfiles.Remove(_selectedProfileGame);
        _selectedProfileStretchKey = "";
        _settings.SaveSettings();
        SelectGameProfile(_selectedProfileGame);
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
                Background = isSelected ? CreateFrozenBrush(Color.FromArgb(95, _theme.Accent.R, _theme.Accent.G, _theme.Accent.B)) : BadgeBgBrush,
                BorderBrush = isSelected || hasCustomProfile
                    ? CreateFrozenBrush(_theme.Accent)
                    : CreateFrozenBrush(Color.FromArgb(40, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(6, 2, 4, 2),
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
        _settings.Settings.GameModeCloseBloatApps = CloseBloatCheck.IsChecked == true;
        _settings.SaveSettings();
    }

    private void EcoQosBloatCheck_Click(object sender, RoutedEventArgs e)
    {
        bool wantEnable = EcoQosBloatCheck.IsChecked == true;
        if (!wantEnable)
        {
            _settings.Settings.GameModeEcoQosBloat = false;
            _settings.SaveSettings();
            EcoQosService.RestoreAllEcoQos();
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
                _osd.ShowMessage("\uE73E", "EcoQoS ativado para o Modo Game");
                return Task.CompletedTask;
            });
    }

    private void KeepDisplayAwakeCheck_Click(object sender, RoutedEventArgs e)
    {
        _settings.Settings.GameModeKeepDisplayAwake = KeepDisplayAwakeCheck.IsChecked == true;
        _settings.SaveSettings();
        if (!_settings.Settings.GameModeKeepDisplayAwake)
        {
            EcoQosService.SetKeepDisplayAwake(false);
        }
    }

    private void IsolateECoresCheck_Click(object sender, RoutedEventArgs e)
    {
        bool want = IsolateECoresCheck.IsChecked == true;
        if (!want)
        {
            _settings.Settings.GameModeIsolateECores = false;
            _settings.SaveSettings();
            CpuTopologyService.RestoreAllAffinities();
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
                _osd.ShowMessage("\uE73E", "Isolamento de E-Cores ativado!");
                return Task.CompletedTask;
            });
    }

    private void ForensicBlackBoxCheck_Click(object sender, RoutedEventArgs e)
    {
        _settings.Settings.EnableForensicBlackBox = ForensicBlackBoxCheck.IsChecked == true;
        _settings.SaveSettings();
        if (!_settings.Settings.EnableForensicBlackBox)
        {
            _forensics.StopSession(saveReport: false);
        }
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
                    Background = CreateFrozenBrush(Color.FromArgb(90, 18, 16, 28)),
                    BorderBrush = CreateFrozenBrush(Color.FromArgb(24, 255, 255, 255)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(3),
                    Padding = new Thickness(7, 5, 7, 5),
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
        _settings.Settings.SyncWithFanControl = SyncFanControlCheck.IsChecked == true;
        _settings.SaveSettings();
        StatusText.Text = _settings.Settings.SyncWithFanControl
            ? "Sincronização com FanControl ativada"
            : "Sincronização com FanControl desativada";
    }

    private void SaveFanControlBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.Settings.FanControlGameConfig = FanControlGameInput.Text.Trim();
        _settings.Settings.FanControlIdleConfig = FanControlIdleInput.Text.Trim();
        _settings.SaveSettings();
        StatusText.Text = "Configs do FanControl salvas";
    }

    private void BoostPriorityCheck_Click(object sender, RoutedEventArgs e)
    {
        _settings.Settings.GameModeBoostPriority = BoostPriorityCheck.IsChecked == true;
        _settings.SaveSettings();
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
        var inactiveBg = CreateFrozenBrush(Color.FromArgb(34, 255, 255, 255));

        foreach (var b in buttons)
        {
            bool active = int.TryParse(b.Tag as string, out int val) && val == _settings.Settings.AutoCleanThresholdMb;
            b.Background = active ? activeBg : inactiveBg;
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

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_recordingHotkeyId != 0)
        {
            HandleHotkeyRecording(e);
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

        _settings.SaveSettings();
        RegisterAllHotkeys();
        StatusText.Text = $"Atalho salvo: {combo}";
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
            _stretchTestTimer.Stop();
            _isStretchTesting = false;
            _rawMouse.Dispose();
            _forensics.StopSession(saveReport: false);
            if (_gameMode.IsActive || _gameMode.ActiveScenario != "normal") _gameMode.Deactivate();
            if (DisplayStretchService.IsStretched) DisplayStretchService.RestoreNativeResolution();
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
