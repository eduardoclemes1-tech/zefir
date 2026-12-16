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

    private static readonly SolidColorBrush PrimaryTextBrush = CreateFrozenBrush(Color.FromRgb(242, 242, 245));
    private static readonly SolidColorBrush SecondaryTextBrush = CreateFrozenBrush(Color.FromRgb(200, 200, 212));
    private static readonly SolidColorBrush MutedTextBrush = CreateFrozenBrush(Color.FromRgb(154, 154, 166));
    private static readonly SolidColorBrush InactiveDotBrush = CreateFrozenBrush(Color.FromRgb(110, 110, 122));
    private static readonly SolidColorBrush EmeraldBrush = CreateFrozenBrush(Color.FromRgb(16, 185, 129));
    private static readonly SolidColorBrush AmberBrush = CreateFrozenBrush(Color.FromRgb(251, 191, 36));
    private static readonly SolidColorBrush BadgeBgBrush = CreateFrozenBrush(Color.FromArgb(24, 255, 255, 255));

    private SolidColorBrush AccentForegroundBrush() => CreateFrozenBrush(_theme.AccentOnFill);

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
    private sealed record StretchGameOption(string Key, string Label);

    private List<DisplayModeOption> _displayModes = new();
    private List<StretchPreset> _stretchPresets = new();
    private string _selectedQuickStretchGameKey = "VALORANT-Win64-Shipping";
    private string _selectedQuickStretchResKey = "";
    private bool _suppressStretchComboEvents;
    private int _stretchTestSecondsLeft;
    private bool _isStretchTesting;
    private string _selectedProfileStretchKey = "";
    private string? _autoStretchedForGame;
    private string? _manualNativeOverrideGame;
    private bool _suppressVibranceComboEvents;
    private string? _autoVibrancedForGame;
    private const string DiscordCallTriggerKey = "__discord_call__";
    private const int WmDeviceChange = 0x0219;
    private bool _suppressAudioComboEvents;
    private string? _autoAudioSwitchedReason;
    private string? _manualAudioOverrideReason;
    private string? _lastVoiceCallAppLabel;
    private bool _autoAudioRestorable;
    private int _audioRestoreGraceTicks;
    private bool _lastDiscordCallDetected;
    private bool _mixersHandlesAutoAudio;
    private System.Windows.Interop.HwndSource? _deviceChangeHwndSource;
    private readonly DispatcherTimer _deviceChangeDebounceTimer;

    private int _aimGameIndex;
    private int _aimStretchIndex = 2; // 4:3 por padrão
    private string _aimSubTab = "easy";
    private string _aimConversionMode = "cm360";
    private bool _psaStartFromCurrentSens = true;
    private int _dpiDistanceCm = 10;
    private double _lastMeasuredRealDpi;
    private bool _suppressAimSave;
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
        _osd.NotificationsEnabled = _settings.Settings.ShowOsdNotifications;

        bool isAdmin = WindowsThemeService.IsRunningAsAdmin();
        AdminBadge.Visibility = isAdmin ? Visibility.Visible : Visibility.Collapsed;
        ElevateAdminBtn.Visibility = isAdmin ? Visibility.Collapsed : Visibility.Visible;

        _tray = new TrayService(
            onToggle: () => Dispatcher.Invoke(ToggleFlyout),
            onToggleGameMode: () => Dispatcher.Invoke(() => _ = ToggleGameModeAsync()),
            onSelectScenario: sc => Dispatcher.Invoke(() => _ = ApplyScenarioByNameAsync(sc)),
            getActiveScenario: () => _gameMode.ActiveScenario,
            onQuickClean: () => Dispatcher.Invoke(() => _ = RunCleanAsync(silentOsd: true)),
            onRestoreResolution: () => Dispatcher.Invoke(RestoreNativeResolutionAction),
            onToggleAudioOutput: () => Dispatcher.Invoke(ToggleAudioOutputManual),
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

        _bgMonitorTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2500) };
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

        _deviceChangeDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(750) };
        _deviceChangeDebounceTimer.Tick += (_, _) =>
        {
            _deviceChangeDebounceTimer.Stop();
            RefreshAudioDevicesUi();
        };
        _displayModes = DisplayStretchService.GetSupportedModes();
        _stretchPresets = DisplayStretchService.GetRecommendedPresets(_displayModes);
        var preferredMode = _displayModes.FirstOrDefault(m => m.Width == 1440 && m.Height == 1080)
            ?? _displayModes.FirstOrDefault(m => m.Width == 1280 && m.Height == 960)
            ?? _displayModes.FirstOrDefault();
        if (preferredMode != null) _selectedQuickStretchResKey = preferredMode.Key;

        LoadAimSettingsToUi();
        PopulateStretchCombos();
        UpdateQuickStretchButtonUi();
        RefreshAudioDevicesUi();
        InitializeVibranceUi();
        UpdateStandbyGuardUi();
        UpdateAimSubTabUi();
        _rawMouse.SampleUpdated += OnRawMouseSampleUpdated;

        SourceInitialized += (_, _) => WindowsThemeService.SetAcrylicBlur(this, _settings.Settings.TransparentGlass);
        Deactivated += OnWindowDeactivated;
        PreviewKeyDown += OnWindowPreviewKeyDown;
        SystemEvents.UserPreferenceChanged += OnSystemPreferenceChanged;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;

        IntPtr hwnd = new System.Windows.Interop.WindowInteropHelper(this).EnsureHandle();
        _deviceChangeHwndSource = System.Windows.Interop.HwndSource.FromHwnd(hwnd);
        _deviceChangeHwndSource?.AddHook(OnDeviceChangeWndProc);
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

    private IntPtr OnDeviceChangeWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmDeviceChange)
        {
            int evt = wParam.ToInt32();
            // 0x0007 = DBT_DEVNODES_CHANGED, 0x8000 = DBT_DEVICEARRIVAL, 0x8004 = DBT_DEVICEREMOVECOMPLETE
            if (evt is 0x0007 or 0x8000 or 0x8004)
            {
                _deviceChangeDebounceTimer.Stop();
                _deviceChangeDebounceTimer.Start();
            }
        }
        return IntPtr.Zero;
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
        var accentHoverBrush = CreateFrozenBrush(_theme.AccentHover);
        var accentSoftBrush = CreateFrozenBrush(_theme.AccentSoft);
        var accentBorderBrush = CreateFrozenBrush(_theme.AccentBorder);
        var accentTextBrush = CreateFrozenBrush(_theme.AccentText);
        var accentOnFillBrush = CreateFrozenBrush(_theme.AccentOnFill);
        var cardBrush = CreateFrozenBrush(_theme.CardBg);
        var subCardBrush = CreateFrozenBrush(_theme.CardSubBg);
        var cardBorderBrush = CreateFrozenBrush(_theme.CardBorder);

        var headerBrush = CreateFrozenBrush(_theme.HeaderBand);
        var listBrush = CreateFrozenBrush(_theme.ListBand);
        var borderBrush = CreateFrozenBrush(_theme.PanelBorder);

        var res = System.Windows.Application.Current.Resources;
        res["AccentBrush"] = accentBrush;
        res["AccentHoverBrush"] = accentHoverBrush;
        res["AccentSoftBrush"] = accentSoftBrush;
        res["AccentBorderBrush"] = accentBorderBrush;
        res["AccentTextBrush"] = accentTextBrush;
        res["AccentOnFillBrush"] = accentOnFillBrush;
        res["SurfaceCardBrush"] = cardBrush;
        res["SurfaceSubCardBrush"] = subCardBrush;
        res["SurfaceBorderBrush"] = cardBorderBrush;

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
        UpdateAimSubTabUi();
        UpdateAdvancedFilterButtons();
        UpdateQuickStretchButtonUi();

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
        ShowOsdNotificationsCheck.IsChecked = s.ShowOsdNotifications;
        _osd.NotificationsEnabled = s.ShowOsdNotifications;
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
        LoadAimSettingsToUi();
        PopulateStretchCombos();
        UpdateQuickStretchButtonUi();
        AutoAudioSwitchCheck.IsChecked = s.AutoAudioSwitchEnabled;
        AutoAudioDiscordCheck.IsChecked = s.AutoAudioSwitchOnDiscordCall;
        AutoAudioOnlyRestoreCheck.IsChecked = s.AutoAudioOnlyRestoreIfSwitched;
        UpdateDiscordAudioStatusUi();
        RefreshAudioDevicesUi();
        SyncVibranceUi();
        UpdateStandbyGuardUi();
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

        var r4 = _hotkey.Register(HotkeyService.AudioToggleHotkeyId, s.AudioToggleHotkey, ToggleAudioOutputManual);
        AudioToggleHotkeyBtn.Content = string.IsNullOrEmpty(s.AudioToggleHotkey) ? "Clique para definir" : (r4.Ok ? _hotkey.GetHotkeyLabel(HotkeyService.AudioToggleHotkeyId) : s.AudioToggleHotkey);

        var r5 = _hotkey.Register(HotkeyService.StretchToggleHotkeyId, s.StretchToggleHotkey, ToggleStretchManualHotkey);
        StretchToggleHotkeyBtn.Content = string.IsNullOrEmpty(s.StretchToggleHotkey) ? "Clique para definir" : (r5.Ok ? _hotkey.GetHotkeyLabel(HotkeyService.StretchToggleHotkeyId) : s.StretchToggleHotkey);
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
            var runningProcs = await Task.Run(SystemHealthService.GetRunningProcessNamesFast);
            string? runningGame = await Task.Run(() => _gameMode.FindRunningWatchedGame(runningProcs));

            // 1. Auto-Stretch Real independente do Modo Game (funciona mesmo se AutoGameModeDetect estiver desligado)
            var (stretchGame, _, stretchKey) = _gameMode.ResolveStretchTarget(runningProcs, runningGame);
            if (!string.IsNullOrEmpty(stretchGame) && !string.IsNullOrEmpty(stretchKey))
            {
                if (!DisplayStretchService.IsStretched &&
                    !_isStretchTesting &&
                    !string.Equals(_manualNativeOverrideGame, stretchGame, StringComparison.OrdinalIgnoreCase))
                {
                    var (stOk, stMsg) = await Task.Run(() => DisplayStretchService.ApplyStretchMode(stretchKey));
                    if (stOk)
                    {
                        _autoStretchedForGame = stretchGame;
                        UpdateQuickStretchButtonUi();
                        string friendly = GetFriendlyGameName(stretchGame);
                        ActivityLogService.Record("Auto-Stretch", $"{friendly}: {DisplayStretchService.ActiveStretchLabel}");
                        _osd.ShowNotification(
                            "\uE7F4",
                            $"Iniciando {friendly} em {DisplayStretchService.ActiveStretchLabel}",
                            "Resolução esticada ativa • Restaura ao fechar o jogo",
                            OsdTone.Stretch,
                            suppressInExclusiveFullscreen: true);
                    }
                    else
                    {
                        _manualNativeOverrideGame = stretchGame;
                        _osd.ShowNotification(
                            "\uE7BA",
                            "Auto-Stretch não aplicado",
                            stMsg,
                            OsdTone.Warning,
                            suppressInExclusiveFullscreen: true);
                    }
                }
            }
            else
            {
                if (_autoStretchedForGame != null && !GameModeService.IsProcessOrAliasRunning(_autoStretchedForGame, runningProcs))
                {
                    string closedGame = GetFriendlyGameName(_autoStretchedForGame);
                    _autoStretchedForGame = null;
                    _manualNativeOverrideGame = null;
                    if (DisplayStretchService.IsStretched && !_isStretchTesting)
                    {
                        var (resOk, resMsg) = await Task.Run(DisplayStretchService.RestoreNativeResolution);
                        UpdateQuickStretchButtonUi();
                        if (resOk) ActivityLogService.Record("Auto-Stretch", resMsg);
                        _osd.ShowNotification(
                            "\uE7F4",
                            $"{closedGame} fechado — voltando à resolução nativa",
                            DisplayStretchService.GetCurrentModeLabel(),
                            OsdTone.Stretch,
                            suppressInExclusiveFullscreen: true);
                    }
                }
                else if (_manualNativeOverrideGame != null && !GameModeService.IsProcessOrAliasRunning(_manualNativeOverrideGame, runningProcs))
                {
                    _manualNativeOverrideGame = null;
                }
            }

            // 1b. Troca Automática de Áudio (Opcional — cede automaticamente se o Mixers estiver gerenciando)
            bool wantAudioGame = _settings.Settings.AutoAudioSwitchEnabled;
            bool wantAudioDiscord = _settings.Settings.AutoAudioSwitchOnDiscordCall;
            bool mixersOwnsAudio = EcosystemSyncService.IsMixersHandlingAutoAudio(runningProcs);
            if (mixersOwnsAudio != _mixersHandlesAutoAudio)
            {
                _mixersHandlesAutoAudio = mixersOwnsAudio;
                UpdateDiscordAudioStatusUi();
            }

            if (mixersOwnsAudio)
            {
                _autoAudioSwitchedReason = null;
                _autoAudioRestorable = false;
                _manualAudioOverrideReason = null;
                _audioRestoreGraceTicks = 0;
                if (_lastDiscordCallDetected)
                {
                    _lastDiscordCallDetected = false;
                    _lastVoiceCallAppLabel = null;
                    UpdateDiscordAudioStatusUi();
                }
            }
            else
            {
                string? detectedVoiceApp = null;
                bool inDiscordCall = false;
                if (wantAudioDiscord)
                {
                    var voiceResult = await Task.Run(() =>
                    {
                        bool active = AudioSwitchService.IsVoiceCallActive(runningProcs, out string? label);
                        return (active, label);
                    });
                    inDiscordCall = voiceResult.active;
                    detectedVoiceApp = voiceResult.label;
                }
                if (inDiscordCall != _lastDiscordCallDetected ||
                    !string.Equals(detectedVoiceApp, _lastVoiceCallAppLabel, StringComparison.OrdinalIgnoreCase))
                {
                    _lastDiscordCallDetected = inDiscordCall;
                    _lastVoiceCallAppLabel = detectedVoiceApp;
                    UpdateDiscordAudioStatusUi();
                }

                if ((wantAudioGame || wantAudioDiscord) && !string.IsNullOrWhiteSpace(_settings.Settings.GameAudioDeviceId))
                {
                    string? audioGame = wantAudioGame ? FindRunningGameForAudio(runningProcs, runningGame) : null;
                    string? activeTrigger = !string.IsNullOrEmpty(audioGame)
                        ? audioGame
                        : (inDiscordCall ? DiscordCallTriggerKey : null);

                    if (activeTrigger != null)
                    {
                        _audioRestoreGraceTicks = 0;
                        if (_autoAudioSwitchedReason != null)
                        {
                            _autoAudioSwitchedReason = activeTrigger;
                        }
                        else if (!string.Equals(_manualAudioOverrideReason, activeTrigger, StringComparison.OrdinalIgnoreCase))
                        {
                            bool alreadyOnHeadset = await Task.Run(() => AudioSwitchService.IsDeviceCurrentlyDefault(
                                _settings.Settings.GameAudioDeviceId,
                                _settings.Settings.GameAudioDeviceName,
                                isCapture: false));

                            if (alreadyOnHeadset)
                            {
                                // Usuário já estava usando o fone antes do jogo/call: evita estalo e respeita preferência ao encerrar
                                _autoAudioSwitchedReason = activeTrigger;
                                _autoAudioRestorable = !_settings.Settings.AutoAudioOnlyRestoreIfSwitched;
                            }
                            else
                            {
                                var (aOk, _, appliedName) = await Task.Run(() => ApplyAudioProfile(_settings.Settings, toHeadset: true));
                                if (aOk)
                                {
                                    _autoAudioSwitchedReason = activeTrigger;
                                    _autoAudioRestorable = true;
                                    RefreshAudioDevicesUi();
                                    bool isDiscordTrigger = activeTrigger == DiscordCallTriggerKey;
                                    string voiceLabel = string.IsNullOrWhiteSpace(_lastVoiceCallAppLabel) ? "Discord" : _lastVoiceCallAppLabel;
                                    string logTag = isDiscordTrigger ? $"{voiceLabel} Call" : GetFriendlyGameName(activeTrigger);
                                    string title = isDiscordTrigger
                                        ? $"Call no {voiceLabel} — Fone ativado"
                                        : $"Áudio de jogo ativado ({GetFriendlyGameName(activeTrigger)})";
                                    ActivityLogService.Record("Áudio Auto", $"{logTag}: {appliedName}");
                                    _osd.ShowNotification(
                                        "\uE7F6",
                                        title,
                                        $"Saída: {appliedName}",
                                        OsdTone.Audio,
                                        suppressInExclusiveFullscreen: true);
                                }
                            }
                        }
                    }
                    else if (_autoAudioSwitchedReason != null)
                    {
                        bool readyToRestore = _autoAudioSwitchedReason != DiscordCallTriggerKey || ++_audioRestoreGraceTicks >= 2;
                        if (readyToRestore)
                        {
                            string prevReason = _autoAudioSwitchedReason;
                            bool shouldRestore = _autoAudioRestorable || !_settings.Settings.AutoAudioOnlyRestoreIfSwitched;
                            _autoAudioSwitchedReason = null;
                            _autoAudioRestorable = false;
                            _manualAudioOverrideReason = null;
                            _audioRestoreGraceTicks = 0;

                            if (shouldRestore && !string.IsNullOrWhiteSpace(_settings.Settings.DesktopAudioDeviceId))
                            {
                                var (dOk, _, deskName) = await Task.Run(() => ApplyAudioProfile(_settings.Settings, toHeadset: false));
                                if (dOk)
                                {
                                    RefreshAudioDevicesUi();
                                    bool wasDiscord = prevReason == DiscordCallTriggerKey;
                                    ActivityLogService.Record("Áudio Auto", $"Restaurado: {deskName}");
                                    _osd.ShowNotification(
                                        "\uE767",
                                        wasDiscord ? "Call encerrada — Áudio restaurado" : "Jogo fechado — Áudio restaurado",
                                        $"Saída: {deskName}",
                                        OsdTone.Audio,
                                        suppressInExclusiveFullscreen: true);
                                }
                            }
                        }
                    }
                    else
                    {
                        _audioRestoreGraceTicks = 0;
                        _manualAudioOverrideReason = null;
                    }
                }
            }

            // 1c. Auto-Vibrance / Saturação de Cores por Jogo (NVIDIA NVAPI / AMD ADL — 0% risco anti-ban)
            if (_settings.Settings.AutoVibranceEnabled && _settings.Settings.AutoVibrancePercent > 50)
            {
                string? vibGame = FindRunningGameForAudio(runningProcs, runningGame);
                if (!string.IsNullOrEmpty(vibGame))
                {
                    if (_autoVibrancedForGame == null && !DisplayVibranceService.IsBoosted)
                    {
                        int targetPct = _settings.Settings.AutoVibrancePercent;
                        var (vOk, _) = await Task.Run(() => DisplayVibranceService.ApplyVibrancePercent(targetPct, markAsBoosted: true));
                        if (vOk)
                        {
                            _autoVibrancedForGame = vibGame;
                            SyncVibranceUi();
                            string friendly = GetFriendlyGameName(vibGame);
                            ActivityLogService.Record("Auto-Vibrance", $"{friendly}: {targetPct}%");
                            _osd.ShowNotification(
                                "\uE790",
                                $"Cores vivas ({targetPct}%) — {friendly}",
                                "Auto-Vibrance ativo • Restaura automaticamente ao fechar",
                                OsdTone.Stretch,
                                suppressInExclusiveFullscreen: true);
                        }
                    }
                }
                else if (_autoVibrancedForGame != null && !GameModeService.IsProcessOrAliasRunning(_autoVibrancedForGame, runningProcs))
                {
                    string closedGame = GetFriendlyGameName(_autoVibrancedForGame);
                    _autoVibrancedForGame = null;
                    if (DisplayVibranceService.IsBoosted)
                    {
                        var (rOk, _, restoredPct) = await Task.Run(() => DisplayVibranceService.RestoreOriginalVibrance());
                        SyncVibranceUi();
                        if (rOk)
                        {
                            ActivityLogService.Record("Auto-Vibrance", $"Restaurado para {restoredPct}%");
                            _osd.ShowNotification(
                                "\uE790",
                                $"{closedGame} fechado — Saturação restaurada ({restoredPct}%)",
                                "Cores padrão do Desktop restauradas",
                                OsdTone.Stretch,
                                suppressInExclusiveFullscreen: true);
                        }
                    }
                }
            }
            else if (_autoVibrancedForGame != null && DisplayVibranceService.IsBoosted)
            {
                _autoVibrancedForGame = null;
                await Task.Run(() => DisplayVibranceService.RestoreOriginalVibrance());
                SyncVibranceUi();
            }

            // 2. Detecção automática de jogos para Modo Game (aguarda 3 ciclos = ~7,5s para o jogo/DirectX/anti-cheat estabilizarem)
            if (_settings.Settings.AutoGameModeDetect)
            {
                if (runningGame != null && !_gameMode.IsActive)
                {
                    _detectedGameTicks++;
                    if (_detectedGameTicks >= 3)
                    {
                        var res = await Task.Run(() => _gameMode.Activate(automatic: true, detectedGame: runningGame));
                        if (!string.IsNullOrEmpty(res.StretchAppliedLabel))
                        {
                            _autoStretchedForGame = runningGame;
                            UpdateQuickStretchButtonUi();
                        }
                        if (_settings.Settings.EnableForensicBlackBox)
                            _forensics.StartSession(runningGame, _settings.Settings.WatchedGameProcesses);
                        UpdateGameModeUi();
                        _osd.ShowNotification(
                            "\uE7FC",
                            $"Modo Game ATIVO ({GetFriendlyGameName(runningGame)})",
                            BuildGameModeServicesSubtitle(res),
                            OsdTone.Success,
                            suppressInExclusiveFullscreen: true);
                    }
                }
                else if (runningGame == null)
                {
                    _detectedGameTicks = 0;
                    if (_gameMode.IsActive && _gameMode.ActivatedAutomatically)
                    {
                        var report = _forensics.StopSession(saveReport: true);
                        var off = await Task.Run(() => _gameMode.Deactivate());
                        _autoStretchedForGame = null;
                        _manualNativeOverrideGame = null;
                        UpdateGameModeUi();
                        UpdateQuickStretchButtonUi();
                        if (report != null) ShowPostMatchReport(report);
                        _osd.ShowNotification(
                            "\uE7FC",
                            "Jogo encerrado — Modo Game desativado",
                            $"Plano restaurado: {off.PowerPlanLabel}",
                            OsdTone.Warning,
                            suppressInExclusiveFullscreen: true);
                    }
                }
            }
            else
            {
                _detectedGameTicks = 0;
            }

            // 2b. Auto-ISLC (Standby Guard): purga Standby ociosa automaticamente quando RAM livre cai durante jogos (0% toque no jogo)
            if (_settings.Settings.AutoStandbyPurgeEnabled && (runningGame != null || _gameMode.IsActive))
            {
                int thresholdMb = _settings.Settings.AutoStandbyThresholdMb;
                var (purged, freedBytes, freeAfterGb) = await Task.Run(() => AdvancedTweaksService.TryAutoPurgeStandbyIfNeeded(thresholdMb));
                if (purged && freedBytes >= 64L * 1024 * 1024)
                {
                    string freedLabel = SystemHealthService.FormatBytes(freedBytes);
                    ActivityLogService.Record("Auto-ISLC", $"Standby purgada: +{freedLabel} ({freeAfterGb:0.1} GB livres)");
                    _osd.ShowNotification(
                        "\uE950",
                        $"Standby Guard: +{freedLabel} RAM livres",
                        $"Memória ociosa liberada automaticamente ({freeAfterGb:0.1} GB livres • 0% toque no jogo)",
                        OsdTone.Success,
                        suppressInExclusiveFullscreen: true);
                }
            }

            // 3. Agendador de limpeza automática (verifica no máximo a cada 30 min e NUNCA com jogo ou tela cheia ativa)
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

    // ==================== NAVEGAÇÃO 5 ABAS ====================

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
        var accentBrush = CreateFrozenBrush(_theme.Accent);

        foreach (var btn in tabs)
        {
            bool active = string.Equals(btn.Tag as string, _activeTab, StringComparison.OrdinalIgnoreCase);
            btn.Background = Brushes.Transparent;
            btn.BorderBrush = active ? accentBrush : Brushes.Transparent;
            btn.Foreground = active ? PrimaryTextBrush : MutedTextBrush;
        }
    }

}
