using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Zefir.Models;

namespace Zefir.Services;

public sealed class StretchReadinessReport
{
    public bool DriverSupportsMode { get; init; }
    public bool IsBoundToGame { get; init; }
    public string Summary { get; init; } = "";
    public string Details { get; init; } = "";
    public bool AllOk { get; init; }
}

public sealed record StretchPreset(
    string Id,
    string Title,
    string Subtitle,
    int Width,
    int Height,
    int RefreshHz,
    string ModeKey,
    bool IsNative);

/// <summary>
/// Auto-Stretch Real por Jogo (100% nativo via ChangeDisplaySettingsExW / EnumDisplaySettingsW):
/// - Lista apenas resoluções e taxas de Hz reais suportadas pelo monitor/driver.
/// - Usa CDS_FULLSCREEN (mudança temporária sem gravar no Registro: se o PC reiniciar, volta à nativa).
/// - Aplica ao abrir o jogo e restaura SOMENTE ao fechar o jogo (Alt+Tab instantâneo sem piscar em Janela Sem Borda).
/// - Zero injeção de DLL, zero toque em processos/arquivos de jogo, 0% risco anti-cheat.
/// </summary>
public static class DisplayStretchService
{
    private const int EnumCurrentSettings = -1;
    private const int EnumRegistrySettings = -2;
    private const uint DmBitsPerPel = 0x00040000;
    private const uint DmPelsWidth = 0x00080000;
    private const uint DmPelsHeight = 0x00100000;
    private const uint DmDisplayFrequency = 0x00400000;
    private const uint DmDisplayFixedOutput = 0x20000000;
    private const uint DmdfoStretch = 1;
    private const uint CdsTest = 0x00000002;
    private const uint CdsFullscreen = 0x00000004;
    private const int DispChangeSuccessful = 0;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DevModeW
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dmDeviceName;
        public ushort dmSpecVersion;
        public ushort dmDriverVersion;
        public ushort dmSize;
        public ushort dmDriverExtra;
        public uint dmFields;
        public int dmPositionX;
        public int dmPositionY;
        public uint dmDisplayOrientation;
        public uint dmDisplayFixedOutput;
        public short dmColor;
        public short dmDuplex;
        public short dmYResolution;
        public short dmTTOption;
        public short dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dmFormName;
        public ushort dmLogPixels;
        public uint dmBitsPerPel;
        public uint dmPelsWidth;
        public uint dmPelsHeight;
        public uint dmDisplayFlags;
        public uint dmDisplayFrequency;
        public uint dmICMMethod;
        public uint dmICMIntent;
        public uint dmMediaType;
        public uint dmDitherType;
        public uint dmReserved1;
        public uint dmReserved2;
        public uint dmPanningWidth;
        public uint dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettingsW(string? lpszDeviceName, int iModeNum, ref DevModeW lpDevMode);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int ChangeDisplaySettingsExW(
        string? lpszDeviceName,
        ref DevModeW lpDevMode,
        IntPtr hwnd,
        uint dwFlags,
        IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "ChangeDisplaySettingsExW")]
    private static extern int ChangeDisplaySettingsExResetW(
        string? lpszDeviceName,
        IntPtr lpDevMode,
        IntPtr hwnd,
        uint dwFlags,
        IntPtr lParam);

    private static readonly object Sync = new();
    private static DevModeW? _savedNativeMode;

    public static bool IsStretched { get; private set; }
    public static string? ActiveStretchLabel { get; private set; }
    public static string? ActiveStretchKey { get; private set; }

    public static double GetNativeAspectRatio()
    {
        var (w, h, _) = GetRegistryNativeMode();
        if (w <= 0 || h <= 0) (w, h, _) = GetCurrentDisplayMode();
        return (w > 0 && h > 0) ? (double)w / h : 16.0 / 9.0;
    }

    public static double? TryGetModeAspectRatio(string? modeKey)
    {
        if (string.IsNullOrWhiteSpace(modeKey)) return null;
        if (!TryParseModeKey(modeKey, out int w, out int h, out _)) return null;
        return h > 0 ? (double)w / h : null;
    }

    private static readonly HashSet<string> PopularStretchedResolutions = new(StringComparer.OrdinalIgnoreCase)
    {
        "1440x1080", "1280x960", "1280x1024", "1080x1080",
        "1680x1050", "1600x1080", "1720x1080", "1440x900",
        "1152x864", "1024x768", "1920x1440", "1350x1080", "1568x1080"
    };

    public static (int Width, int Height, int Hz) GetCurrentDisplayMode()
    {
        try
        {
            var dm = new DevModeW { dmSize = (ushort)Marshal.SizeOf<DevModeW>() };
            if (EnumDisplaySettingsW(null, EnumCurrentSettings, ref dm))
            {
                return ((int)dm.dmPelsWidth, (int)dm.dmPelsHeight, (int)dm.dmDisplayFrequency);
            }
        }
        catch { }
        return (0, 0, 0);
    }

    public static string GetCurrentModeLabel()
    {
        var (w, h, hz) = GetCurrentDisplayMode();
        if (w <= 0 || h <= 0) return "Desconhecida";
        return $"{w}×{h} ({ComputeAspectLabel(w, h)}) @ {hz} Hz";
    }

    /// <summary>
    /// Lista todas as resoluções reais suportadas pelo monitor principal (32-bit, >= 800x600),
    /// sempre selecionando a maior taxa de atualização (Hz) de cada resolução e destacando
    /// no topo as resoluções esticadas mais populares de FPS (4:3, 5:4, 1:1, 16:10).
    /// </summary>
    public static List<DisplayModeOption> GetSupportedModes()
    {
        var bestByRes = new Dictionary<(int W, int H), int>();
        var (nativeW, nativeH, _) = GetRegistryNativeMode();

        try
        {
            var dm = new DevModeW { dmSize = (ushort)Marshal.SizeOf<DevModeW>() };
            for (int i = 0; EnumDisplaySettingsW(null, i, ref dm); i++)
            {
                if (dm.dmBitsPerPel == 32 && dm.dmPelsWidth >= 800 && dm.dmPelsHeight >= 600 && dm.dmDisplayFrequency >= 50)
                {
                    var key = ((int)dm.dmPelsWidth, (int)dm.dmPelsHeight);
                    int hz = (int)dm.dmDisplayFrequency;
                    if (!bestByRes.TryGetValue(key, out int existingHz) || hz > existingHz)
                    {
                        bestByRes[key] = hz;
                    }
                }
                dm.dmSize = (ushort)Marshal.SizeOf<DevModeW>();
            }
        }
        catch { }

        return bestByRes
            .Where(kv => !(kv.Key.W == nativeW && kv.Key.H == nativeH)) // Nativa já é o padrão
            .Select(kv =>
            {
                string resKey = $"{kv.Key.W}x{kv.Key.H}";
                string aspect = ComputeAspectLabel(kv.Key.W, kv.Key.H);
                bool popular = PopularStretchedResolutions.Contains(resKey) ||
                               aspect is "4:3" or "5:4" or "1:1" or "16:10";
                return new DisplayModeOption
                {
                    Width = kv.Key.W,
                    Height = kv.Key.H,
                    RefreshHz = kv.Value,
                    AspectLabel = aspect,
                    IsPopularStretched = popular
                };
            })
            .OrderByDescending(m => PopularStretchedResolutions.Contains($"{m.Width}x{m.Height}"))
            .ThenByDescending(m => m.IsPopularStretched)
            .ThenByDescending(m => m.RefreshHz)
            .ThenByDescending(m => m.Width)
            .ToList();
    }

    public static (bool Ok, string Message) ApplyStretchMode(string modeKey)
    {
        if (string.IsNullOrWhiteSpace(modeKey))
            return (false, "Nenhuma resolução selecionada.");

        if (!TryParseModeKey(modeKey, out int targetW, out int targetH, out int targetHz))
            return (false, $"Formato de resolução inválido: {modeKey}");

        lock (Sync)
        {
            try
            {
                // Salva a resolução nativa real (Registro do Windows) antes da primeira troca,
                // evitando salvar uma resolução já esticada caso o Zefir tenha sido reiniciado durante um jogo.
                if (!IsStretched)
                {
                    var native = new DevModeW { dmSize = (ushort)Marshal.SizeOf<DevModeW>() };
                    if (EnumDisplaySettingsW(null, EnumRegistrySettings, ref native) ||
                        EnumDisplaySettingsW(null, EnumCurrentSettings, ref native))
                    {
                        _savedNativeMode = native;
                    }
                }

                // Procura o DevModeW exato suportado pelo driver (maior Hz se targetHz == 0)
                if (!TryFindExactDriverMode(targetW, targetH, targetHz, out DevModeW matched))
                {
                    return (false, $"Seu monitor/driver não lista {targetW}×{targetH}. Crie a resolução personalizada no Painel NVIDIA/AMD primeiro.");
                }

                uint baseFields = DmPelsWidth | DmPelsHeight | DmBitsPerPel | DmDisplayFrequency;
                matched.dmFields = baseFields | DmDisplayFixedOutput;
                matched.dmDisplayFixedOutput = DmdfoStretch;

                // Tenta primeiro com DMDFO_STRETCH (escala em tela cheia). Se o driver não aceitar o campo, cai para o modo padrão.
                int testRes = ChangeDisplaySettingsExW(null, ref matched, IntPtr.Zero, CdsTest, IntPtr.Zero);
                if (testRes != DispChangeSuccessful)
                {
                    matched.dmFields = baseFields;
                    testRes = ChangeDisplaySettingsExW(null, ref matched, IntPtr.Zero, CdsTest, IntPtr.Zero);
                    if (testRes != DispChangeSuccessful)
                    {
                        App.LogError("DisplayStretchService.ApplyStretchMode", new InvalidOperationException($"CDS_TEST falhou com código {testRes} para {matched.dmPelsWidth}x{matched.dmPelsHeight}@{matched.dmDisplayFrequency}"));
                        return (false, $"Driver recusou o modo {matched.dmPelsWidth}×{matched.dmPelsHeight} @ {matched.dmDisplayFrequency} Hz (cód. {testRes}).");
                    }
                }

                // Aplica temporariamente (CDS_FULLSCREEN = não altera registro permanente do Windows)
                int applyRes = ChangeDisplaySettingsExW(null, ref matched, IntPtr.Zero, CdsFullscreen, IntPtr.Zero);
                var (curW, curH, _) = GetCurrentDisplayMode();
                if (applyRes != DispChangeSuccessful || curW != matched.dmPelsWidth || curH != matched.dmPelsHeight)
                {
                    // Fallback: tenta aplicar sem CDS_FULLSCREEN caso o driver exija modo persistente temporário (restaurado ao fechar o jogo)
                    int fallbackRes = ChangeDisplaySettingsExW(null, ref matched, IntPtr.Zero, 0, IntPtr.Zero);
                    (curW, curH, _) = GetCurrentDisplayMode();
                    if (fallbackRes != DispChangeSuccessful || curW != matched.dmPelsWidth || curH != matched.dmPelsHeight)
                    {
                        App.LogError("DisplayStretchService.ApplyStretchMode", new InvalidOperationException($"ChangeDisplaySettingsExW falhou (CDS_FULLSCREEN={applyRes}, fallback={fallbackRes}, atual={curW}x{curH})"));
                        return (false, $"Não foi possível aplicar {matched.dmPelsWidth}×{matched.dmPelsHeight} (cód. {applyRes}/{fallbackRes}).");
                    }
                }

                IsStretched = true;
                ActiveStretchKey = $"{matched.dmPelsWidth}x{matched.dmPelsHeight}@{matched.dmDisplayFrequency}";
                ActiveStretchLabel = $"{matched.dmPelsWidth}×{matched.dmPelsHeight} @ {matched.dmDisplayFrequency} Hz";
                return (true, $"Resolução esticada ativa: {ActiveStretchLabel}");
            }
            catch (Exception ex)
            {
                App.LogError("DisplayStretchService.ApplyStretchMode", ex);
                return (false, "Erro ao alterar resolução do monitor.");
            }
        }
    }

    public static (bool Ok, string Message) RestoreNativeResolution()
    {
        lock (Sync)
        {
            try
            {
                int res;
                if (_savedNativeMode.HasValue)
                {
                    var native = _savedNativeMode.Value;
                    native.dmFields = DmPelsWidth | DmPelsHeight | DmBitsPerPel | DmDisplayFrequency;
                    res = ChangeDisplaySettingsExW(null, ref native, IntPtr.Zero, 0, IntPtr.Zero);
                }
                else
                {
                    // Fallback seguro: restaura o padrão gravado no Registro do Windows
                    res = ChangeDisplaySettingsExResetW(null, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero);
                }

                if (res != DispChangeSuccessful)
                {
                    ChangeDisplaySettingsExResetW(null, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero);
                }

                IsStretched = false;
                ActiveStretchLabel = null;
                ActiveStretchKey = null;
                _savedNativeMode = null;

                return (true, $"Resolução nativa restaurada: {GetCurrentModeLabel()}");
            }
            catch (Exception ex)
            {
                App.LogError("DisplayStretchService.RestoreNativeResolution", ex);
                return (false, "Não foi possível restaurar a resolução nativa.");
            }
        }
    }

    private static (int W, int H, int Hz) GetRegistryNativeMode()
    {
        try
        {
            var dm = new DevModeW { dmSize = (ushort)Marshal.SizeOf<DevModeW>() };
            if (EnumDisplaySettingsW(null, EnumRegistrySettings, ref dm))
                return ((int)dm.dmPelsWidth, (int)dm.dmPelsHeight, (int)dm.dmDisplayFrequency);
        }
        catch { }
        return GetCurrentDisplayMode();
    }

    private static bool TryFindExactDriverMode(int width, int height, int preferredHz, out DevModeW bestMode)
    {
        bestMode = default;
        bool found = false;
        uint bestHz = 0;

        var dm = new DevModeW { dmSize = (ushort)Marshal.SizeOf<DevModeW>() };
        for (int i = 0; EnumDisplaySettingsW(null, i, ref dm); i++)
        {
            if (dm.dmBitsPerPel == 32 && dm.dmPelsWidth == width && dm.dmPelsHeight == height)
            {
                if (preferredHz > 0 && dm.dmDisplayFrequency == preferredHz)
                {
                    bestMode = dm;
                    return true;
                }
                if (dm.dmDisplayFrequency > bestHz)
                {
                    bestHz = dm.dmDisplayFrequency;
                    bestMode = dm;
                    found = true;
                }
            }
            dm.dmSize = (ushort)Marshal.SizeOf<DevModeW>();
        }
        return found;
    }

    private static bool TryParseModeKey(string key, out int w, out int h, out int hz)
    {
        w = h = hz = 0;
        string[] atParts = key.Trim().Split('@', StringSplitOptions.RemoveEmptyEntries);
        string[] dimParts = atParts[0].Split(new[] { 'x', 'X', '×' }, StringSplitOptions.RemoveEmptyEntries);
        if (dimParts.Length != 2) return false;
        if (!int.TryParse(dimParts[0].Trim(), out w) || !int.TryParse(dimParts[1].Trim(), out h)) return false;
        if (atParts.Length >= 2) int.TryParse(atParts[1].Trim(), out hz);
        return w >= 800 && h >= 600;
    }

    private static string ComputeAspectLabel(int w, int h)
    {
        if (h <= 0) return "";
        double ratio = (double)w / h;
        if (Math.Abs(ratio - 1.0) < 0.03) return "1:1";
        if (Math.Abs(ratio - 1.25) < 0.03) return "5:4";
        if (Math.Abs(ratio - 1.333) < 0.03) return "4:3";
        if (Math.Abs(ratio - 1.6) < 0.03) return "16:10";
        if (Math.Abs(ratio - 1.777) < 0.04) return "16:9";
        if (Math.Abs(ratio - 2.333) < 0.08) return "21:9";
        int g = Gcd(w, h);
        return $"{w / g}:{h / g}";
    }

    private static int Gcd(int a, int b)
    {
        while (b != 0) { int t = b; b = a % b; a = t; }
        return Math.Max(1, a);
    }

    public static List<StretchPreset> GetRecommendedPresets(List<DisplayModeOption> supportedModes)
    {
        var presets = new List<StretchPreset>();
        var (natW, natH, natHz) = GetRegistryNativeMode();
        if (natW <= 0 || natH <= 0) (natW, natH, natHz) = GetCurrentDisplayMode();

        presets.Add(new StretchPreset(
            Id: "native",
            Title: "🖥️ Nativa (Padrão)",
            Subtitle: $"{natW}×{natH} • {natHz} Hz (Normal)",
            Width: natW,
            Height: natH,
            RefreshHz: natHz,
            ModeKey: "",
            IsNative: true));

        DisplayModeOption? FindBest((int W, int H)[] candidates)
        {
            foreach (var (w, h) in candidates)
            {
                var m = supportedModes.FirstOrDefault(x => x.Width == w && x.Height == h);
                if (m != null) return m;
            }
            return null;
        }

        var sharp43Candidates = natH >= 1400
            ? new[] { (1920, 1440), (1440, 1080), (1600, 1200) }
            : new[] { (1440, 1080), (1920, 1440), (1600, 1200) };
        var sharp43 = FindBest(sharp43Candidates);
        if (sharp43 != null)
        {
            presets.Add(new StretchPreset(
                Id: "43_sharp",
                Title: "🎯 4:3 Nítida (Recomendada)",
                Subtitle: $"{sharp43.Width}×{sharp43.Height} • {sharp43.RefreshHz} Hz",
                Width: sharp43.Width,
                Height: sharp43.Height,
                RefreshHz: sharp43.RefreshHz,
                ModeKey: sharp43.Key,
                IsNative: false));
        }

        var classic43 = FindBest(new[] { (1280, 960), (1152, 864), (1024, 768) });
        if (classic43 != null && classic43.Key != sharp43?.Key)
        {
            presets.Add(new StretchPreset(
                Id: "43_classic",
                Title: "🔥 4:3 Clássica Pro",
                Subtitle: $"{classic43.Width}×{classic43.Height} • {classic43.RefreshHz} Hz",
                Width: classic43.Width,
                Height: classic43.Height,
                RefreshHz: classic43.RefreshHz,
                ModeKey: classic43.Key,
                IsNative: false));
        }

        var ultra54 = FindBest(new[] { (1280, 1024), (1568, 1080), (1080, 1080), (1440, 1440) });
        if (ultra54 != null && ultra54.Key != sharp43?.Key && ultra54.Key != classic43?.Key)
        {
            presets.Add(new StretchPreset(
                Id: "54_ultra",
                Title: "⚡ Ultra Esticada",
                Subtitle: $"{ultra54.Width}×{ultra54.Height} • {ultra54.RefreshHz} Hz",
                Width: ultra54.Width,
                Height: ultra54.Height,
                RefreshHz: ultra54.RefreshHz,
                ModeKey: ultra54.Key,
                IsNative: false));
        }

        return presets;
    }

    /// <summary>
    /// Verificação somente-leitura para garantir que driver + vínculo do jogo + config de vídeo (ex.: Valorant)
    /// estão prontos para o Auto-Stretch funcionar sem barras pretas nem piscar no Alt+Tab.
    /// </summary>
    public static StretchReadinessReport CheckStretchReadiness(string targetGame, string? boundModeKey, string? selectedModeKey)
    {
        string? effectiveKey = !string.IsNullOrWhiteSpace(boundModeKey) ? boundModeKey : selectedModeKey;
        bool isBound = !string.IsNullOrWhiteSpace(boundModeKey);
        bool driverOk = false;
        string modeLabel = effectiveKey ?? "nenhuma";

        if (!string.IsNullOrWhiteSpace(effectiveKey) && TryParseModeKey(effectiveKey, out int w, out int h, out int hz))
        {
            driverOk = TryFindExactDriverMode(w, h, hz, out var matched);
            if (driverOk)
            {
                modeLabel = $"{matched.dmPelsWidth}×{matched.dmPelsHeight} @ {matched.dmDisplayFrequency} Hz";
            }
        }

        var notes = new List<string>();
        bool gameConfigWarning = false;

        if (!driverOk)
        {
            notes.Add($"⚠️ O driver de vídeo não listou o modo {modeLabel}.");
        }
        else if (!isBound)
        {
            notes.Add($"ℹ️ Modo {modeLabel} suportado pelo driver. Clique em 'Ativar' para vincular ao jogo.");
        }
        else
        {
            notes.Add($"✓ Driver aceita {modeLabel} e Auto-Stretch está vinculado.");
        }

        if (targetGame.Equals("VALORANT-Win64-Shipping", StringComparison.OrdinalIgnoreCase) ||
            targetGame.Equals("VALORANT", StringComparison.OrdinalIgnoreCase) ||
            targetGame == "__all__")
        {
            var (foundIni, fullscreenMode, letterbox) = ReadLatestValorantDisplayConfig();
            if (foundIni)
            {
                if (fullscreenMode == 0)
                {
                    gameConfigWarning = true;
                    notes.Add("⚠️ Valorant está em Tela Cheia — mude para Janela em Tela Cheia (Sem Borda) para Alt+Tab instantâneo sem piscar.");
                }
                if (letterbox)
                {
                    gameConfigWarning = true;
                    notes.Add("⚠️ No Valorant, 'Método de Proporção' está em Letterbox (barras pretas) — mude para Preencher em Vídeo > Geral.");
                }
                if (fullscreenMode != 0 && !letterbox)
                {
                    notes.Add("✓ Config do Valorant pronta (Sem Borda + Preencher)!");
                }
            }
        }
        else if (targetGame.Equals("cs2", StringComparison.OrdinalIgnoreCase))
        {
            var (foundCs2, cs2Fullscreen, cs2NoWindowBorder) = ReadLatestCs2DisplayConfig();
            if (foundCs2)
            {
                if (cs2Fullscreen && !cs2NoWindowBorder)
                {
                    gameConfigWarning = true;
                    notes.Add("⚠️ CS2 está em Tela Cheia exclusiva — mude para 'Janela em Tela Cheia' (Sem Borda) para Alt+Tab instantâneo sem piscar.");
                }
                else
                {
                    notes.Add("✓ Config do CS2 pronta (Janela em Tela Cheia / Sem Borda)!");
                }
            }
            else
            {
                notes.Add("ℹ️ No CS2: deixe Vídeo em 'Janela em Tela Cheia' (Sem Borda) + proporção 4:3 para Alt+Tab instantâneo.");
            }
        }

        bool allOk = driverOk && isBound && !gameConfigWarning;
        string summary = allOk
            ? $"Tudo pronto ({modeLabel})"
            : !driverOk
                ? "Resolução não listada pelo driver"
                : gameConfigWarning
                    ? "Ajuste rápido no vídeo do jogo recomendado"
                    : "Falta clicar em Ativar";

        return new StretchReadinessReport
        {
            DriverSupportsMode = driverOk,
            IsBoundToGame = isBound,
            Summary = summary,
            Details = string.Join("\n", notes),
            AllOk = allOk
        };
    }

    private static (bool Found, int FullscreenMode, bool Letterbox) ReadLatestValorantDisplayConfig()
    {
        try
        {
            string baseDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "VALORANT", "Saved", "Config");
            if (!Directory.Exists(baseDir)) return (false, -1, false);

            FileInfo? latest = null;
            foreach (string file in Directory.EnumerateFiles(baseDir, "GameUserSettings.ini", SearchOption.AllDirectories))
            {
                if (!file.Contains("WindowsClient", StringComparison.OrdinalIgnoreCase)) continue;
                var fi = new FileInfo(file);
                if (latest == null || fi.LastWriteTimeUtc > latest.LastWriteTimeUtc)
                {
                    latest = fi;
                }
            }

            if (latest == null || !latest.Exists) return (false, -1, false);

            int fsMode = -1;
            bool letterbox = false;
            foreach (string line in File.ReadLines(latest.FullName))
            {
                string t = line.Trim();
                if (t.StartsWith("FullscreenMode=", StringComparison.OrdinalIgnoreCase))
                {
                    int.TryParse(t.Substring("FullscreenMode=".Length), out fsMode);
                }
                else if (t.StartsWith("bShouldLetterbox=", StringComparison.OrdinalIgnoreCase))
                {
                    letterbox = t.Substring("bShouldLetterbox=".Length).Equals("True", StringComparison.OrdinalIgnoreCase);
                }
            }
            return (true, fsMode, letterbox);
        }
        catch
        {
            return (false, -1, false);
        }
    }

    private static (bool Found, bool Fullscreen, bool NoWindowBorder) ReadLatestCs2DisplayConfig()
    {
        try
        {
            var steamRoots = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam", "userdata"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Steam", "userdata"),
                @"C:\Steam\userdata",
                @"D:\Steam\userdata"
            };

            FileInfo? latest = null;
            foreach (string root in steamRoots)
            {
                if (!Directory.Exists(root)) continue;
                foreach (string userDir in Directory.EnumerateDirectories(root))
                {
                    string cfg = Path.Combine(userDir, "730", "local", "cfg", "cs2_video.txt");
                    if (!File.Exists(cfg)) continue;
                    var fi = new FileInfo(cfg);
                    if (latest == null || fi.LastWriteTimeUtc > latest.LastWriteTimeUtc)
                    {
                        latest = fi;
                    }
                }
            }

            if (latest == null || !latest.Exists) return (false, false, false);

            bool fullscreen = false;
            bool noWindowBorder = false;
            foreach (string line in File.ReadLines(latest.FullName))
            {
                string t = line.Trim();
                if (t.Contains("\"setting.fullscreen\"", StringComparison.OrdinalIgnoreCase))
                {
                    fullscreen = t.Contains("\"1\"");
                }
                else if (t.Contains("\"setting.nowindowborder\"", StringComparison.OrdinalIgnoreCase))
                {
                    noWindowBorder = t.Contains("\"1\"");
                }
            }
            return (true, fullscreen, noWindowBorder);
        }
        catch
        {
            return (false, false, false);
        }
    }
}
