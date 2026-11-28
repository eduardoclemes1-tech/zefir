using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Zefir.Services;

namespace Zefir.Controls;

public sealed class OsdWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExTransparent = 0x00000020;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;
    private const uint MonitorDefaultToNearest = 0x00000002;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int cbSize;
        public NativeRect rcMonitor;
        public NativeRect rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect lpRect);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfo lpmi);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDesktopWindow();

    [DllImport("user32.dll")]
    private static extern IntPtr GetShellWindow();

    private readonly Border _border;
    private readonly TextBlock _iconText;
    private readonly TextBlock _msgText;
    private readonly DispatcherTimer _hideTimer;

    public OsdWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;

        _iconText = new TextBlock
        {
            FontFamily = new FontFamily("Segoe MDL2 Assets"),
            FontSize = 15,
            Foreground = Brushes.White,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0)
        };

        _msgText = new TextBlock
        {
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White,
            MaxWidth = 300,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };

        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(_iconText);
        panel.Children.Add(_msgText);

        _border = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(238, 22, 20, 32)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(200, 139, 92, 246)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(0),
            Padding = new Thickness(14, 9, 14, 9),
            Child = panel
        };

        Content = _border;

        SourceInitialized += (_, _) => ApplyNoActivateExStyle();

        // Pré-cria o handle e aplica WS_EX_NOACTIVATE antes do primeiro Show()
        // para nunca roubar foco nem derrubar jogos em Tela Cheia Exclusiva (FSE).
        try
        {
            _ = new WindowInteropHelper(this).EnsureHandle();
            ApplyNoActivateExStyle();
        }
        catch { }

        _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1850) };
        _hideTimer.Tick += (_, _) =>
        {
            _hideTimer.Stop();
            var fade = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(160));
            fade.Completed += (_, _) => { if (!_hideTimer.IsEnabled) Hide(); };
            BeginAnimation(OpacityProperty, fade);
        };
    }

    private void ApplyNoActivateExStyle()
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        int ex = GetWindowLong(hwnd, GwlExStyle);
        SetWindowLong(hwnd, GwlExStyle, ex | WsExTransparent | WsExToolWindow | WsExNoActivate);
    }

    public static bool IsForegroundFullscreen()
    {
        try
        {
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == GetDesktopWindow() || fg == GetShellWindow())
                return false;

            if (!GetWindowRect(fg, out NativeRect rect)) return false;
            IntPtr mon = MonitorFromWindow(fg, MonitorDefaultToNearest);
            if (mon == IntPtr.Zero) return false;

            var mi = new MonitorInfo { cbSize = Marshal.SizeOf<MonitorInfo>() };
            if (!GetMonitorInfo(mon, ref mi)) return false;

            return rect.Left <= mi.rcMonitor.Left &&
                   rect.Top <= mi.rcMonitor.Top &&
                   rect.Right >= mi.rcMonitor.Right &&
                   rect.Bottom >= mi.rcMonitor.Bottom;
        }
        catch
        {
            return false;
        }
    }

    public void ApplyTheme(FluentThemePalette theme)
    {
        var bg = new SolidColorBrush(Color.FromArgb(242, theme.HeaderBand.R, theme.HeaderBand.G, theme.HeaderBand.B));
        bg.Freeze();
        var bd = new SolidColorBrush(theme.Accent);
        bd.Freeze();
        _border.Background = bg;
        _border.BorderBrush = bd;
    }

    public void ShowMessage(string mdl2Glyph, string text, bool suppressInFullscreen = false)
    {
        if (suppressInFullscreen && IsForegroundFullscreen())
            return;

        _hideTimer.Stop();
        BeginAnimation(OpacityProperty, null);

        _iconText.Text = mdl2Glyph;
        _msgText.Text = text;

        Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Rect workArea = SystemParameters.WorkArea;
        double estWidth = DesiredSize.Width > 0 ? DesiredSize.Width : 240;
        double estHeight = DesiredSize.Height > 0 ? DesiredSize.Height : 40;
        Left = workArea.Right - estWidth - 14;
        Top = workArea.Bottom - estHeight - 14;

        ApplyNoActivateExStyle();
        Opacity = 0.96;
        Show();
        UpdateLayout();

        Left = workArea.Right - ActualWidth - 14;
        Top = workArea.Bottom - ActualHeight - 14;

        _hideTimer.Start();
    }
}
