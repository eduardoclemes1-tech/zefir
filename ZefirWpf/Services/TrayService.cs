using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;

namespace Zefir.Services;

public sealed class TrayService : IDisposable
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private readonly Forms.NotifyIcon _notifyIcon;
    private readonly Forms.ToolStripMenuItem _gameModeItem;
    private readonly Forms.ToolStripMenuItem _autostartItem;
    private readonly Dictionary<string, Forms.ToolStripMenuItem> _scenarioItems = new(StringComparer.OrdinalIgnoreCase);
    private readonly Func<bool> _isGameMode;
    private readonly Func<string> _getActiveScenario;
    private readonly Func<bool> _isAutostart;
    private readonly Dictionary<bool, Icon> _iconCache = new();
    private bool? _lastGameModeState;

    public TrayService(
        Action onToggle,
        Action onToggleGameMode,
        Action<string> onSelectScenario,
        Func<string> getActiveScenario,
        Action onQuickClean,
        Action onOptimizeRam,
        Action onRestoreResolution,
        Action onToggleAudioOutput,
        Action onToggleAutostart,
        Func<bool> isGameMode,
        Func<bool> isAutostart,
        Action onCheckUpdates,
        Action onQuit)
    {
        _isGameMode = isGameMode;
        _getActiveScenario = getActiveScenario;
        _isAutostart = isAutostart;

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Abrir / Ocultar Zefir", null, (_, _) => onToggle());

        _gameModeItem = new Forms.ToolStripMenuItem("Modo Game / Turbo")
        {
            Checked = isGameMode()
        };
        _gameModeItem.Click += (_, _) =>
        {
            onToggleGameMode();
            _gameModeItem.Checked = _isGameMode();
        };
        menu.Items.Add(_gameModeItem);

        // Submenu rápido dos 4 Cenários + Normal
        var scenariosMenu = new Forms.ToolStripMenuItem("Cenários do PC");
        (string Key, string Label)[] scenarios =
        {
            ("normal", "Normal (Padrão)"),
            ("competitive", "Competitivo (FPS Máximo)"),
            ("streamer", "Streamer (OBS/Discord blindados)"),
            ("focus", "Foco / Trabalho"),
            ("silent", "Silencioso / Economia")
        };
        foreach (var (key, label) in scenarios)
        {
            string captured = key;
            var item = new Forms.ToolStripMenuItem(label);
            item.Click += (_, _) => onSelectScenario(captured);
            _scenarioItems[key] = item;
            scenariosMenu.DropDownItems.Add(item);
        }
        menu.Items.Add(scenariosMenu);

        menu.Items.Add("Limpeza rápida agora", null, (_, _) => onQuickClean());
        menu.Items.Add("Otimizar memória RAM", null, (_, _) => onOptimizeRam());
        menu.Items.Add("Restaurar resolução nativa", null, (_, _) => onRestoreResolution());
        menu.Items.Add("Alternar áudio (Headset ↔ Caixa)", null, (_, _) => onToggleAudioOutput());
        menu.Items.Add(new Forms.ToolStripSeparator());

        _autostartItem = new Forms.ToolStripMenuItem("Iniciar com o Windows")
        {
            Checked = isAutostart()
        };
        _autostartItem.Click += (_, _) =>
        {
            onToggleAutostart();
            _autostartItem.Checked = _isAutostart();
        };
        menu.Items.Add(_autostartItem);
        menu.Items.Add("Verificar atualizações", null, (_, _) => onCheckUpdates());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Sair", null, (_, _) => onQuit());

        menu.Opening += (_, _) =>
        {
            _gameModeItem.Checked = _isGameMode();
            _autostartItem.Checked = _isAutostart();
            string activeSc = _getActiveScenario();
            foreach (var (k, it) in _scenarioItems)
            {
                it.Checked = string.Equals(k, activeSc, StringComparison.OrdinalIgnoreCase);
            }
        };

        _notifyIcon = new Forms.NotifyIcon
        {
            Icon = GetOrCreateIcon(isGameMode()),
            Text = "Zefir — Otimizador Windows",
            ContextMenuStrip = menu,
            Visible = true
        };
        _lastGameModeState = isGameMode();

        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
            {
                onToggle();
            }
        };
    }

    public void UpdateIconState(bool gameModeActive)
    {
        if (_lastGameModeState == gameModeActive) return;
        _lastGameModeState = gameModeActive;

        _notifyIcon.Icon = GetOrCreateIcon(gameModeActive);
        _notifyIcon.Text = gameModeActive
            ? "Zefir — Modo Game ATIVO"
            : "Zefir — Otimizador Windows";
    }

    public static ImageSource CreateWindowIconSource()
    {
        using var bmp = RenderIconBitmap(gameModeActive: false, size: 64);
        IntPtr hIcon = bmp.GetHicon();
        try
        {
            var src = Imaging.CreateBitmapSourceFromHIcon(
                hIcon,
                Int32Rect.Empty,
                BitmapSizeOptions.FromWidthAndHeight(64, 64));
            src.Freeze();
            return src;
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    private static Bitmap RenderIconBitmap(bool gameModeActive, int size)
    {
        var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(System.Drawing.Color.Transparent);

        float s = size / 32f;
        var accentCol = gameModeActive
            ? System.Drawing.Color.FromArgb(245, 16, 185, 129)  // Esmeralda Turbo
            : System.Drawing.Color.FromArgb(230, 139, 92, 246); // Violeta Fluent

        using var bgBrush = new SolidBrush(System.Drawing.Color.FromArgb(245, 22, 20, 34));
        using var borderPen = new System.Drawing.Pen(accentCol, 1.8f * s);
        g.FillEllipse(bgBrush, 2 * s, 2 * s, size - 4 * s, size - 4 * s);
        g.DrawEllipse(borderPen, 2 * s, 2 * s, size - 4 * s, size - 4 * s);

        // Raio estilizado "Z" (Zefir Turbo)
        var boltPoints = new[]
        {
            new PointF(17.5f * s, 7.5f * s),
            new PointF(10.5f * s, 16.5f * s),
            new PointF(15.5f * s, 16.5f * s),
            new PointF(14.0f * s, 24.5f * s),
            new PointF(21.5f * s, 15.0f * s),
            new PointF(16.5f * s, 15.0f * s)
        };
        using var boltBrush = new SolidBrush(gameModeActive ? accentCol : System.Drawing.Color.FromArgb(245, 244, 244, 248));
        g.FillPolygon(boltBrush, boltPoints);

        return bmp;
    }

    private Icon GetOrCreateIcon(bool gameModeActive)
    {
        if (_iconCache.TryGetValue(gameModeActive, out var existing)) return existing;
        using var bmp = RenderIconBitmap(gameModeActive, 32);
        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            var ownedClone = (Icon)temp.Clone();
            _iconCache[gameModeActive] = ownedClone;
            return ownedClone;
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        foreach (var ico in _iconCache.Values)
        {
            try { ico.Dispose(); } catch { }
        }
        _iconCache.Clear();
    }
}
