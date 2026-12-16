using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Zefir.Services;

namespace Zefir.Controls;

public enum OsdTone
{
    Accent,
    Success,
    Stretch,
    Audio,
    Warning
}

/// <summary>
/// Sistema de notificações flutuantes (OSD) estilo Mixers:
/// - 100% click-through e sem roubar foco (WS_EX_NOACTIVATE | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW).
/// - Suporta fila empilhada (até 4 avisos simultâneos) para que Auto-Stretch, Áudio e Modo Game
///   nunca sobrescrevam um ao outro quando um jogo abre.
/// - Visível normalmente em jogos Janela Sem Borda; suprime apenas em Tela Cheia Exclusiva Direct3D (FSE)
///   quando suppressInExclusiveFullscreen = true.
/// </summary>
public sealed class OsdWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExTransparent = 0x00000020;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;
    private const int QunsRunningD3DFullScreen = 3;
    private const int MaxVisibleToasts = 4;

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int pquns);

    private sealed class ToastEntry
    {
        public required Border Card { get; init; }
        public required DispatcherTimer Timer { get; init; }
        public bool IsClosing { get; set; }
    }

    private readonly StackPanel _toastStack;
    private readonly List<ToastEntry> _activeToasts = new();

    private SolidColorBrush _bgBrush;
    private SolidColorBrush _accentBrush;
    private SolidColorBrush _borderSubtleBrush;
    private string _lastKey = "";
    private DateTime _lastShownUtc = DateTime.MinValue;

    public bool NotificationsEnabled { get; set; } = true;

    public OsdWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        IsHitTestVisible = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;

        _bgBrush = CreateFrozenBrush(Color.FromArgb(242, 22, 22, 26));
        _accentBrush = CreateFrozenBrush(Color.FromRgb(0, 120, 212));
        _borderSubtleBrush = CreateFrozenBrush(Color.FromArgb(120, 0, 120, 212));

        _toastStack = new StackPanel
        {
            Orientation = Orientation.Vertical,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        Content = _toastStack;

        SourceInitialized += (_, _) => ApplyNoActivateExStyle();

        // Pré-cria o handle e aplica WS_EX_NOACTIVATE antes do primeiro Show()
        // para nunca roubar foco nem derrubar jogos em Tela Cheia.
        try
        {
            _ = new WindowInteropHelper(this).EnsureHandle();
            ApplyNoActivateExStyle();
        }
        catch { }
    }

    private static SolidColorBrush CreateFrozenBrush(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private void ApplyNoActivateExStyle()
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        int ex = GetWindowLong(hwnd, GwlExStyle);
        SetWindowLong(hwnd, GwlExStyle, ex | WsExTransparent | WsExToolWindow | WsExNoActivate);
    }

    /// <summary>
    /// Retorna true apenas em Direct3D Fullscreen Exclusive real (FSE).
    /// Jogos em Janela Sem Borda retornam false para que o OSD apareça normalmente sem roubar foco (estilo Mixers).
    /// </summary>
    public static bool IsExclusiveDirect3DFullscreen()
    {
        try
        {
            return SHQueryUserNotificationState(out int state) == 0 &&
                   state == QunsRunningD3DFullScreen;
        }
        catch
        {
            return false;
        }
    }

    public void ApplyTheme(FluentThemePalette theme)
    {
        _bgBrush = CreateFrozenBrush(Color.FromArgb(242, theme.HeaderBand.R, theme.HeaderBand.G, theme.HeaderBand.B));
        _accentBrush = CreateFrozenBrush(theme.Accent);
        _borderSubtleBrush = CreateFrozenBrush(Color.FromArgb(145, theme.Accent.R, theme.Accent.G, theme.Accent.B));
    }

    /// <summary>
    /// Sobrecarga compatível com chamadas curtas existentes (1 linha).
    /// </summary>
    public void ShowMessage(string mdl2Glyph, string text, bool suppressInFullscreen = false)
    {
        OsdTone tone = mdl2Glyph switch
        {
            "\uE7BA" or "\uE72E" => OsdTone.Warning,
            "\uE7F4" => OsdTone.Stretch,
            "\uE7F6" or "\uE767" or "\uE720" => OsdTone.Audio,
            "\uE73E" or "\uE7FC" => OsdTone.Success,
            _ => OsdTone.Accent
        };
        ShowNotification(mdl2Glyph, text, subtitle: null, tone: tone, suppressInExclusiveFullscreen: suppressInFullscreen);
    }

    /// <summary>
    /// Exibe uma notificação flutuante rica (título + subtítulo opcional + barra lateral colorida por categoria),
    /// empilhando múltiplos avisos sem sobrescrever eventos simultâneos.
    /// </summary>
    public void ShowNotification(
        string mdl2Glyph,
        string title,
        string? subtitle = null,
        OsdTone tone = OsdTone.Accent,
        bool suppressInExclusiveFullscreen = false)
    {
        if (!NotificationsEnabled || string.IsNullOrWhiteSpace(title))
            return;

        if (suppressInExclusiveFullscreen && IsExclusiveDirect3DFullscreen())
            return;

        string dedupeKey = $"{title}|{subtitle ?? ""}";
        DateTime nowUtc = DateTime.UtcNow;
        if (dedupeKey == _lastKey && (nowUtc - _lastShownUtc).TotalMilliseconds < 400)
            return;
        _lastKey = dedupeKey;
        _lastShownUtc = nowUtc;

        Color toneColor = tone switch
        {
            OsdTone.Success => Color.FromRgb(16, 185, 129),
            OsdTone.Stretch => _accentBrush.Color,
            OsdTone.Audio => Color.FromRgb(56, 189, 248),
            OsdTone.Warning => Color.FromRgb(251, 191, 36),
            _ => _accentBrush.Color
        };
        var stripeBrush = CreateFrozenBrush(toneColor);
        var cardBorderBrush = CreateFrozenBrush(Color.FromArgb(64, 255, 255, 255));

        var iconText = new TextBlock
        {
            Text = mdl2Glyph,
            FontFamily = new FontFamily("Segoe MDL2 Assets"),
            FontSize = 15,
            Foreground = stripeBrush,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0)
        };

        var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        textStack.Children.Add(new TextBlock
        {
            Text = title,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 12.2,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White,
            MaxWidth = 310,
            TextTrimming = TextTrimming.CharacterEllipsis
        });

        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            textStack.Children.Add(new TextBlock
            {
                Text = subtitle,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 10.3,
                Foreground = CreateFrozenBrush(Color.FromRgb(192, 188, 214)),
                MaxWidth = 310,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 1.5, 0, 0)
            });
        }

        var innerGrid = new Grid();
        innerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        innerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        innerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var leftStripe = new Border
        {
            Width = 3,
            CornerRadius = new CornerRadius(2),
            Background = stripeBrush,
            Margin = new Thickness(7, 2, 10, 2)
        };
        Grid.SetColumn(leftStripe, 0);
        Grid.SetColumn(iconText, 1);
        Grid.SetColumn(textStack, 2);
        innerGrid.Children.Add(leftStripe);
        innerGrid.Children.Add(iconText);
        innerGrid.Children.Add(textStack);

        var card = new Border
        {
            Background = _bgBrush,
            BorderBrush = cardBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(0, 8, 13, 8),
            Margin = new Thickness(0, 6, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            Opacity = 0,
            Child = innerGrid
        };

        // Limita pilha a MaxVisibleToasts removendo o mais antigo
        while (_activeToasts.Count >= MaxVisibleToasts)
        {
            RemoveToastImmediately(_activeToasts[0]);
        }

        int durationMs = string.IsNullOrWhiteSpace(subtitle) ? 2300 : 3000;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(durationMs) };
        var entry = new ToastEntry { Card = card, Timer = timer };
        timer.Tick += (_, _) => DismissToast(entry);

        _activeToasts.Add(entry);
        _toastStack.Children.Add(card);

        ApplyNoActivateExStyle();
        if (!IsVisible) Show();
        RepositionBottomRight();

        var fadeIn = new DoubleAnimation(0, 0.97, TimeSpan.FromMilliseconds(140));
        card.BeginAnimation(OpacityProperty, fadeIn);
        timer.Start();
    }

    private void DismissToast(ToastEntry entry)
    {
        if (entry.IsClosing) return;
        entry.IsClosing = true;
        entry.Timer.Stop();

        var fadeOut = new DoubleAnimation(entry.Card.Opacity, 0, TimeSpan.FromMilliseconds(180));
        fadeOut.Completed += (_, _) => RemoveToastImmediately(entry);
        entry.Card.BeginAnimation(OpacityProperty, fadeOut);
    }

    private void RemoveToastImmediately(ToastEntry entry)
    {
        entry.Timer.Stop();
        _activeToasts.Remove(entry);
        _toastStack.Children.Remove(entry.Card);

        if (_activeToasts.Count == 0)
        {
            Hide();
        }
        else
        {
            RepositionBottomRight();
        }
    }

    private void RepositionBottomRight()
    {
        UpdateLayout();
        Rect workArea = SystemParameters.WorkArea;
        double w = ActualWidth > 0 ? ActualWidth : DesiredSize.Width;
        double h = ActualHeight > 0 ? ActualHeight : DesiredSize.Height;
        Left = workArea.Right - w - 14;
        Top = workArea.Bottom - h - 14;
    }
}
