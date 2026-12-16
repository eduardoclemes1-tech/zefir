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
    // ==================== TROCA AUTOMÁTICA DE ÁUDIO ====================

    private static (bool Ok, string Message, string? AppliedName) ApplyAudioProfile(UserSettings s, bool toHeadset)
    {
        string outId = toHeadset ? s.GameAudioDeviceId : s.DesktopAudioDeviceId;
        string outName = toHeadset ? s.GameAudioDeviceName : s.DesktopAudioDeviceName;
        var res = AudioSwitchService.SetDefaultDevice(outId, outName, isCapture: false);
        if (!res.Ok) return res;

        string micId = toHeadset ? s.GameMicDeviceId : s.DesktopMicDeviceId;
        string micName = toHeadset ? s.GameMicDeviceName : s.DesktopMicDeviceName;
        if (!string.IsNullOrWhiteSpace(micId))
        {
            AudioSwitchService.SetDefaultDevice(micId, micName, isCapture: true);
        }
        return res;
    }

    private void UpdateAudioAccordionSummaryUi()
    {
        var s = _settings.Settings;
        bool onGames = s.AutoAudioSwitchEnabled;
        bool onCalls = s.AutoAudioSwitchOnDiscordCall;
        bool active = onGames || onCalls;

        MixersAudioDeferBanner.Visibility = _mixersHandlesAutoAudio ? Visibility.Visible : Visibility.Collapsed;
        if (_mixersHandlesAutoAudio)
        {
            AudioAccordionDot.Fill = InactiveDotBrush;
            AudioAccordionStatusText.Text = "Gerenciado pelo Mixers (sem conflito)";
            AudioAccordionStatusText.Foreground = MutedTextBrush;
            return;
        }

        AudioAccordionDot.Fill = active ? EmeraldBrush : InactiveDotBrush;
        if (_lastDiscordCallDetected && onCalls)
        {
            string appLabel = string.IsNullOrWhiteSpace(_lastVoiceCallAppLabel) ? "Discord" : _lastVoiceCallAppLabel;
            AudioAccordionStatusText.Text = $"Em call ({appLabel}) · Fone ativo";
            AudioAccordionStatusText.Foreground = EmeraldBrush;
        }
        else if (onGames && onCalls)
        {
            AudioAccordionStatusText.Text = "Ativo · Jogos + Calls";
            AudioAccordionStatusText.Foreground = SecondaryTextBrush;
        }
        else if (onGames)
        {
            AudioAccordionStatusText.Text = "Ativo · Jogos";
            AudioAccordionStatusText.Foreground = SecondaryTextBrush;
        }
        else if (onCalls)
        {
            AudioAccordionStatusText.Text = "Ativo · Calls (Discord/TS)";
            AudioAccordionStatusText.Foreground = SecondaryTextBrush;
        }
        else
        {
            AudioAccordionStatusText.Text = "Opcional · Inativo";
            AudioAccordionStatusText.Foreground = MutedTextBrush;
        }
    }

    private void UpdateDiscordAudioStatusUi()
    {
        if (!_settings.Settings.AutoAudioSwitchOnDiscordCall)
        {
            DiscordAudioStatusText.Visibility = Visibility.Collapsed;
            UpdateAudioAccordionSummaryUi();
            return;
        }

        DiscordAudioStatusText.Visibility = Visibility.Visible;
        if (_lastDiscordCallDetected)
        {
            string appLabel = string.IsNullOrWhiteSpace(_lastVoiceCallAppLabel) ? "Discord" : _lastVoiceCallAppLabel;
            DiscordAudioStatusText.Text = $"Call no {appLabel} detectada — fone ativo";
            DiscordAudioStatusText.Foreground = EmeraldBrush;
        }
        else
        {
            DiscordAudioStatusText.Text = "No Discord/TeamSpeak, deixe Saída/Entrada em 'Padrão'.";
            DiscordAudioStatusText.Foreground = MutedTextBrush;
        }
        UpdateAudioAccordionSummaryUi();
    }

    private void UpdateBluetoothMicWarningUi()
    {
        var s = _settings.Settings;
        bool hasBtMic =
            (!string.IsNullOrWhiteSpace(s.GameMicDeviceId) && AudioSwitchService.IsLikelyBluetoothHandsFree(s.GameMicDeviceName)) ||
            (!string.IsNullOrWhiteSpace(s.DesktopMicDeviceId) && AudioSwitchService.IsLikelyBluetoothHandsFree(s.DesktopMicDeviceName));
        BluetoothMicWarningText.Visibility = hasBtMic ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AutoAudioOnlyRestoreCheck_Click(object sender, RoutedEventArgs e)
    {
        bool on = AutoAudioOnlyRestoreCheck.IsChecked == true;
        _settings.Settings.AutoAudioOnlyRestoreIfSwitched = on;
        _settings.SaveSettings();
        _osd.ShowNotification(
            "\uE7F6",
            on ? "Restauração inteligente ATIVADA" : "Restauração automática sempre ativa",
            on ? "Só volta para a caixa se o Zefir tiver trocado" : "Sempre volta para a caixa ao encerrar jogo/call",
            on ? OsdTone.Audio : OsdTone.Warning);
    }

    private string? FindRunningGameForAudio(HashSet<string> runningProcs, string? detectedGame)
    {
        if (!string.IsNullOrWhiteSpace(detectedGame)) return detectedGame;
        foreach (string g in _settings.Settings.WatchedGameProcesses)
        {
            if (GameModeService.IsProcessOrAliasRunning(g, runningProcs))
                return g;
        }
        return null;
    }

    private void RefreshAudioDevicesUi()
    {
        _suppressAudioComboEvents = true;
        try
        {
            var s = _settings.Settings;
            var playback = AudioSwitchService.GetPlaybackDevices();
            var capture = AudioSwitchService.GetCaptureDevices();

            var defOut = playback.FirstOrDefault(d => d.IsDefault) ?? playback.FirstOrDefault();
            CurrentAudioDeviceText.Text = defOut != null
                ? $"Saída atual: {defOut.Name}"
                : "Saída atual: nenhuma detectada";

            var gameOutList = BuildAudioComboList(playback, s.GameAudioDeviceId, s.GameAudioDeviceName, isCapture: false, includeNone: false);
            var deskOutList = BuildAudioComboList(playback, s.DesktopAudioDeviceId, s.DesktopAudioDeviceName, isCapture: false, includeNone: false);

            // Auto-preenche padrões inteligentes na primeira vez se ainda estiverem vazios
            bool autoFilled = false;
            if (string.IsNullOrWhiteSpace(s.DesktopAudioDeviceId) && defOut != null)
            {
                s.DesktopAudioDeviceId = defOut.DeviceId;
                s.DesktopAudioDeviceName = defOut.Name;
                autoFilled = true;
            }
            if (string.IsNullOrWhiteSpace(s.GameAudioDeviceId) && playback.Count > 0)
            {
                var other = playback.FirstOrDefault(d => !d.DeviceId.Equals(s.DesktopAudioDeviceId, StringComparison.OrdinalIgnoreCase)) ?? defOut;
                if (other != null)
                {
                    s.GameAudioDeviceId = other.DeviceId;
                    s.GameAudioDeviceName = other.Name;
                    autoFilled = true;
                }
            }
            if (autoFilled) _settings.SaveSettings();

            GameAudioDeviceCombo.ItemsSource = gameOutList;
            DesktopAudioDeviceCombo.ItemsSource = deskOutList;
            if (!string.IsNullOrWhiteSpace(s.GameAudioDeviceId)) GameAudioDeviceCombo.SelectedValue = s.GameAudioDeviceId;
            if (!string.IsNullOrWhiteSpace(s.DesktopAudioDeviceId)) DesktopAudioDeviceCombo.SelectedValue = s.DesktopAudioDeviceId;

            var gameMicList = BuildAudioComboList(capture, s.GameMicDeviceId, s.GameMicDeviceName, isCapture: true, includeNone: true);
            var deskMicList = BuildAudioComboList(capture, s.DesktopMicDeviceId, s.DesktopMicDeviceName, isCapture: true, includeNone: true);
            GameMicDeviceCombo.ItemsSource = gameMicList;
            DesktopMicDeviceCombo.ItemsSource = deskMicList;
            GameMicDeviceCombo.SelectedValue = s.GameMicDeviceId ?? "";
            DesktopMicDeviceCombo.SelectedValue = s.DesktopMicDeviceId ?? "";

            AudioSwitchHintText.Visibility = playback.Count <= 1 ? Visibility.Visible : Visibility.Collapsed;
            _mixersHandlesAutoAudio = EcosystemSyncService.IsMixersHandlingAutoAudio();
            UpdateBluetoothMicWarningUi();
            UpdateAudioAccordionSummaryUi();
        }
        finally
        {
            _suppressAudioComboEvents = false;
        }
    }

    private static List<AudioEndpointItem> BuildAudioComboList(
        List<AudioEndpointItem> activeDevices,
        string? savedId,
        string? savedName,
        bool isCapture,
        bool includeNone)
    {
        var list = new List<AudioEndpointItem>();
        if (includeNone)
        {
            list.Add(new AudioEndpointItem
            {
                DeviceId = "",
                Name = "Não alterar",
                IsCapture = isCapture
            });
        }

        list.AddRange(activeDevices);

        if (!string.IsNullOrWhiteSpace(savedId) &&
            !list.Any(d => d.DeviceId.Equals(savedId, StringComparison.OrdinalIgnoreCase)))
        {
            list.Add(new AudioEndpointItem
            {
                DeviceId = savedId,
                Name = string.IsNullOrWhiteSpace(savedName) ? "Dispositivo salvo" : savedName,
                IsCapture = isCapture,
                IsDisconnectedPlaceholder = true
            });
        }

        return list;
    }

    private void RefreshAudioDevicesBtn_Click(object sender, RoutedEventArgs e)
    {
        RefreshAudioDevicesUi();
        _osd.ShowMessage("\uE72C", "Dispositivos de áudio atualizados");
    }

    private void QuickAudioToggleBtn_Click(object sender, RoutedEventArgs e)
        => ToggleAudioOutputManual();

    private void ToggleMicSwitchRowBtn_Click(object sender, RoutedEventArgs e)
    {
        bool show = MicSwitchRow.Visibility != Visibility.Visible;
        MicSwitchRow.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        ToggleMicSwitchRowBtn.Content = show
            ? "Ocultar microfone automático"
            : "Microfone automático (opcional)";
    }

    private void AutoAudioSwitchCheck_Click(object sender, RoutedEventArgs e)
    {
        _settings.Settings.AutoAudioSwitchEnabled = AutoAudioSwitchCheck.IsChecked == true;
        _manualAudioOverrideReason = null;
        _audioRestoreGraceTicks = 0;
        var runningProcs = SystemHealthService.GetRunningProcessNamesFast();
        _mixersHandlesAutoAudio = EcosystemSyncService.IsMixersHandlingAutoAudio(runningProcs);
        _settings.SaveSettings();
        UpdateAudioAccordionSummaryUi();

        if (_settings.Settings.AutoAudioSwitchEnabled && !string.IsNullOrWhiteSpace(_settings.Settings.GameAudioDeviceId))
        {
            if (_mixersHandlesAutoAudio)
            {
                _osd.ShowNotification(
                    "\uE7F6",
                    "Zefir em espera (Mixers no controle)",
                    "Zero conflito: o Mixers já gerencia o áudio. O Zefir assume só se fechar o Mixers.",
                    OsdTone.Audio);
                return;
            }

            string? audioGame = FindRunningGameForAudio(runningProcs, _gameMode.FindRunningWatchedGame(runningProcs));
            if (!string.IsNullOrEmpty(audioGame))
            {
                bool alreadyOnHeadset = AudioSwitchService.IsDeviceCurrentlyDefault(
                    _settings.Settings.GameAudioDeviceId,
                    _settings.Settings.GameAudioDeviceName,
                    isCapture: false);
                var (ok, msg, appliedName) = ApplyAudioProfile(_settings.Settings, toHeadset: true);
                if (ok)
                {
                    _autoAudioSwitchedReason = audioGame;
                    _autoAudioRestorable = !alreadyOnHeadset || !_settings.Settings.AutoAudioOnlyRestoreIfSwitched;
                    RefreshAudioDevicesUi();
                    ActivityLogService.Record("Áudio Auto", $"Ativado ({appliedName})");
                    _osd.ShowNotification("\uE7F6", $"Áudio automático (Jogos) ATIVADO", $"Fone ativo agora: {appliedName}", OsdTone.Audio);
                    return;
                }
                _osd.ShowNotification("\uE7BA", "Falha ao trocar áudio", msg, OsdTone.Warning);
                return;
            }
            _osd.ShowNotification("\uE7F6", "Áudio automático (Jogos) ATIVADO", $"Trocará para {_settings.Settings.GameAudioDeviceName} ao abrir jogos", OsdTone.Audio);
        }
        else
        {
            if (!_settings.Settings.AutoAudioSwitchEnabled &&
                _autoAudioSwitchedReason != null &&
                _autoAudioSwitchedReason != DiscordCallTriggerKey)
            {
                _autoAudioSwitchedReason = null;
                _autoAudioRestorable = false;
            }
            _osd.ShowNotification("\uE767", "Áudio automático (Jogos) DESATIVADO", "O Zefir não trocará o áudio ao abrir jogos", OsdTone.Warning);
        }
    }

    private void AutoAudioDiscordCheck_Click(object sender, RoutedEventArgs e)
    {
        _settings.Settings.AutoAudioSwitchOnDiscordCall = AutoAudioDiscordCheck.IsChecked == true;
        _manualAudioOverrideReason = null;
        _audioRestoreGraceTicks = 0;

        if (!_settings.Settings.AutoAudioSwitchOnDiscordCall)
        {
            _lastDiscordCallDetected = false;
            _lastVoiceCallAppLabel = null;
            if (_autoAudioSwitchedReason == DiscordCallTriggerKey)
            {
                _autoAudioSwitchedReason = null;
                _autoAudioRestorable = false;
            }
            _settings.SaveSettings();
            UpdateDiscordAudioStatusUi();
            _osd.ShowNotification("\uE767", "Áudio automático em Calls DESATIVADO", "Discord / Vesktop / TeamSpeak não trocarão o áudio", OsdTone.Warning);
            return;
        }

        var runningProcs = SystemHealthService.GetRunningProcessNamesFast();
        _mixersHandlesAutoAudio = EcosystemSyncService.IsMixersHandlingAutoAudio(runningProcs);
        if (_mixersHandlesAutoAudio)
        {
            _lastDiscordCallDetected = false;
            _lastVoiceCallAppLabel = null;
            _settings.SaveSettings();
            UpdateDiscordAudioStatusUi();
            _osd.ShowNotification(
                "\uE7F6",
                "Zefir em espera (Mixers no controle)",
                "Zero conflito: o Mixers já gerencia o áudio. O Zefir assume só se fechar o Mixers.",
                OsdTone.Audio);
            return;
        }

        _lastDiscordCallDetected = AudioSwitchService.IsVoiceCallActive(runningProcs, out string? appLabel);
        _lastVoiceCallAppLabel = appLabel;
        _settings.SaveSettings();
        UpdateDiscordAudioStatusUi();

        if (_lastDiscordCallDetected && !string.IsNullOrWhiteSpace(_settings.Settings.GameAudioDeviceId))
        {
            bool alreadyOnHeadset = AudioSwitchService.IsDeviceCurrentlyDefault(
                _settings.Settings.GameAudioDeviceId,
                _settings.Settings.GameAudioDeviceName,
                isCapture: false);
            var (ok, msg, appliedName) = ApplyAudioProfile(_settings.Settings, toHeadset: true);
            if (ok)
            {
                _autoAudioSwitchedReason = DiscordCallTriggerKey;
                _autoAudioRestorable = !alreadyOnHeadset || !_settings.Settings.AutoAudioOnlyRestoreIfSwitched;
                string voiceLabel = string.IsNullOrWhiteSpace(appLabel) ? "Discord" : appLabel;
                RefreshAudioDevicesUi();
                ActivityLogService.Record("Áudio Auto", $"{voiceLabel} Call: {appliedName}");
                _osd.ShowNotification("\uE7F6", $"Call no {voiceLabel} — Fone ativado", $"Saída: {appliedName}", OsdTone.Audio);
                return;
            }
            _osd.ShowNotification("\uE7BA", "Falha ao trocar áudio", msg, OsdTone.Warning);
            return;
        }

        _osd.ShowNotification("\uE7F6", "Áudio automático em Calls ATIVADO", "Monitorando Discord / Vesktop / TeamSpeak", OsdTone.Audio);
    }

    private void AudioDeviceCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressAudioComboEvents) return;
        var s = _settings.Settings;

        if (GameAudioDeviceCombo.SelectedItem is AudioEndpointItem gOut)
        {
            s.GameAudioDeviceId = gOut.DeviceId;
            s.GameAudioDeviceName = gOut.Name;
        }
        if (DesktopAudioDeviceCombo.SelectedItem is AudioEndpointItem dOut)
        {
            s.DesktopAudioDeviceId = dOut.DeviceId;
            s.DesktopAudioDeviceName = dOut.Name;
        }
        if (GameMicDeviceCombo.SelectedItem is AudioEndpointItem gMic)
        {
            s.GameMicDeviceId = gMic.DeviceId;
            s.GameMicDeviceName = string.IsNullOrEmpty(gMic.DeviceId) ? "" : gMic.Name;
        }
        if (DesktopMicDeviceCombo.SelectedItem is AudioEndpointItem dMic)
        {
            s.DesktopMicDeviceId = dMic.DeviceId;
            s.DesktopMicDeviceName = string.IsNullOrEmpty(dMic.DeviceId) ? "" : dMic.Name;
        }

        _manualAudioOverrideReason = null;
        _settings.SaveSettings();
        UpdateBluetoothMicWarningUi();
    }

    private void ToggleAudioOutputManual()
    {
        var s = _settings.Settings;
        var playback = AudioSwitchService.GetPlaybackDevices();
        if (playback.Count == 0)
        {
            _osd.ShowMessage("\uE7BA", "Nenhum dispositivo de áudio ativo encontrado.");
            return;
        }

        var currentDef = playback.FirstOrDefault(d => d.IsDefault);
        string? targetId = null;
        string? targetName = null;
        bool goingToGame = false;

        if (!string.IsNullOrWhiteSpace(s.GameAudioDeviceId) &&
            !string.IsNullOrWhiteSpace(s.DesktopAudioDeviceId) &&
            !s.GameAudioDeviceId.Equals(s.DesktopAudioDeviceId, StringComparison.OrdinalIgnoreCase))
        {
            bool currentlyOnGame = currentDef != null &&
                (currentDef.DeviceId.Equals(s.GameAudioDeviceId, StringComparison.OrdinalIgnoreCase) ||
                 currentDef.Name.Equals(s.GameAudioDeviceName, StringComparison.OrdinalIgnoreCase));

            goingToGame = !currentlyOnGame;
            targetId = goingToGame ? s.GameAudioDeviceId : s.DesktopAudioDeviceId;
            targetName = goingToGame ? s.GameAudioDeviceName : s.DesktopAudioDeviceName;
        }
        else if (playback.Count >= 2)
        {
            int curIdx = currentDef != null ? playback.FindIndex(d => d.DeviceId == currentDef.DeviceId) : 0;
            var next = playback[(curIdx + 1) % playback.Count];
            targetId = next.DeviceId;
            targetName = next.Name;
        }
        else
        {
            _osd.ShowMessage("\uE7BA", "Só há 1 dispositivo de áudio conectado no momento.");
            return;
        }

        var (ok, msg, appliedName) = AudioSwitchService.SetDefaultDevice(targetId, targetName, isCapture: false);
        if (!ok)
        {
            _osd.ShowMessage("\uE7BA", msg);
            return;
        }

        if (goingToGame && !string.IsNullOrWhiteSpace(s.GameMicDeviceId))
        {
            AudioSwitchService.SetDefaultDevice(s.GameMicDeviceId, s.GameMicDeviceName, isCapture: true);
        }
        else if (!goingToGame && !string.IsNullOrWhiteSpace(s.DesktopMicDeviceId))
        {
            AudioSwitchService.SetDefaultDevice(s.DesktopMicDeviceId, s.DesktopMicDeviceName, isCapture: true);
        }

        var runningProcs = SystemHealthService.GetRunningProcessNamesFast();
        string? activeGame = s.AutoAudioSwitchEnabled
            ? FindRunningGameForAudio(runningProcs, _gameMode.FindRunningWatchedGame(runningProcs))
            : null;
        string? activeTrigger = !string.IsNullOrEmpty(activeGame)
            ? activeGame
            : (s.AutoAudioSwitchOnDiscordCall && AudioSwitchService.IsDiscordInVoiceCall(runningProcs) ? DiscordCallTriggerKey : null);

        _audioRestoreGraceTicks = 0;
        if (!string.IsNullOrEmpty(activeTrigger))
        {
            _manualAudioOverrideReason = activeTrigger;
            _autoAudioSwitchedReason = goingToGame ? activeTrigger : null;
            _autoAudioRestorable = goingToGame;
        }
        else
        {
            _manualAudioOverrideReason = null;
            _autoAudioSwitchedReason = null;
            _autoAudioRestorable = false;
        }

        RefreshAudioDevicesUi();
        ActivityLogService.Record("Áudio", $"Alternado para {appliedName}");
        _osd.ShowNotification(
            goingToGame ? "\uE7F6" : "\uE767",
            goingToGame ? "Áudio → Fone (Jogo/Call)" : "Áudio → Caixa / Padrão",
            appliedName,
            OsdTone.Audio);
    }

}
