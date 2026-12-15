using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Zefir.Services;

public sealed class FpsGameSpec
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string ProcessName { get; init; }
    public required double Yaw { get; init; }
    public required double DefaultHFov { get; init; }
    public required double DefaultHFov16By9 { get; init; }
    public bool UsesVerticalFov { get; init; }
    public required string AdsRecommendation { get; init; }
}

public sealed class GameConversionEntry
{
    public required string GameId { get; init; }
    public required string GameName { get; init; }
    public double Sens { get; init; }
    public required string CopyCommand { get; init; }
}

public sealed class SensitivityAnalysisResult
{
    public double CmPer360 { get; init; }
    public double Edpi { get; init; }
    public string BiomechanicalZone { get; init; } = "";
    public bool IsIdealBiomechanicalZone { get; init; }
    public double EffectiveHFov { get; init; }
    public double DegreesPerCount { get; init; }
    public double CountsPerPixel { get; init; }
    public bool HasPixelSkipping { get; init; }
    public double Suggested1600DpiSens { get; init; }
    public double StretchFactorX { get; init; }
    public double StretchVisualSpeedPct { get; init; }
    public double CompensatedCs2MYaw { get; init; }
    public double Cs2FocalLengthZoom { get; init; }
    public string AdsRecommendation { get; init; } = "";
    public List<GameConversionEntry> Conversions { get; init; } = new();
}

/// <summary>
/// Motor matemático puro de sensibilidade para FPS:
/// - Equação universal cm/360° + conversão exata (cm/360° ou MDH 0% Focal Length) entre 7 jogos FPS
/// - Verificador Anti Pixel-Skipping no centro da projeção perspectiva + equivalente 1600 DPI
/// - Matemática de resolução esticada usando aspect ratio real do monitor + ADS/Scope por jogo
/// - Assistente PSA (Busca Binária em 7 iterações com Empate e Desfazer)
/// </summary>
public static class SensitivityLabService
{
    public static readonly List<FpsGameSpec> Games = new()
    {
        new()
        {
            Id = "valorant", Name = "Valorant", ProcessName = "VALORANT-Win64-Shipping",
            Yaw = 0.07, DefaultHFov = 103.0, DefaultHFov16By9 = 103.0,
            AdsRecommendation = "Scoped/ADS 1.000 mantém escala Focal Length 0% (1:1)."
        },
        new()
        {
            Id = "cs2", Name = "CS2 / Source", ProcessName = "cs2",
            Yaw = 0.022, DefaultHFov = 90.0, DefaultHFov16By9 = 106.26,
            AdsRecommendation = "zoom_sensitivity_ratio 0.8189 (1º zoom AWP) / 0.8231 (2º zoom) = MDH 0%."
        },
        new()
        {
            Id = "apex", Name = "Apex Legends", ProcessName = "r5apex",
            Yaw = 0.022, DefaultHFov = 106.0, DefaultHFov16By9 = 106.0,
            AdsRecommendation = "ADS Mouse Sensitivity Multiplier 1.00 (ou 1.0x optic = 1.00) preserva MDH 0%."
        },
        new()
        {
            Id = "fortnite", Name = "Fortnite (%)", ProcessName = "FortniteClient-Win64-Shipping",
            Yaw = 0.005555, DefaultHFov = 80.0, DefaultHFov16By9 = 80.0,
            AdsRecommendation = "Targeting / Scope em 100% preserva velocidade visual proporcional no centro."
        },
        new()
        {
            Id = "cod", Name = "CoD / Warzone", ProcessName = "cod",
            Yaw = 0.0066, DefaultHFov = 105.0, DefaultHFov16By9 = 105.0,
            AdsRecommendation = "ADS Sensitivity Type: Relative • Monitor Distance Coefficient 1.33 (ou 0.00 para MDH 0%)."
        },
        new()
        {
            Id = "ow2", Name = "Overwatch 2", ProcessName = "Overwatch",
            Yaw = 0.0066, DefaultHFov = 103.0, DefaultHFov16By9 = 103.0,
            AdsRecommendation = "Relative Aim Sensitivity While Zoomed: 37.89% (Ashe 51.47%) = MDH 0%."
        },
        new()
        {
            Id = "r6", Name = "Rainbow Six", ProcessName = "RainbowSix",
            Yaw = 0.00572957795, DefaultHFov = 90.0, DefaultHFov16By9 = 121.28, UsesVerticalFov = true,
            AdsRecommendation = "R6 usa VFOV: para MDH 0% use 1.0x ≈ 58 e 2.5x ACOG ≈ 100."
        }
    };

    public static readonly List<(string Label, double Ratio)> StretchRatios = new()
    {
        ("16:9 (Nativa)", 16.0 / 9.0),
        ("16:10 (Esticada leve)", 16.0 / 10.0),
        ("4:3 (1440×1080 / 1280×960)", 4.0 / 3.0),
        ("5:4 (1280×1024)", 5.0 / 4.0),
        ("1:1 (1080×1080)", 1.0)
    };

    private static readonly (double LowMult, double HighMult)[] PsaSchedule =
    {
        (0.50, 1.50),
        (0.60, 1.40),
        (0.70, 1.30),
        (0.80, 1.20),
        (0.90, 1.10),
        (0.95, 1.05),
        (0.98, 1.02)
    };

    public static FpsGameSpec GetGame(string id)
        => Games.FirstOrDefault(g => g.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) ?? Games[0];

    public static double ComputeBaseSensFromMousepad(string gameId, double dpi, double mousepadWidthCm)
    {
        var game = GetGame(gameId);
        double safeDpi = Math.Clamp(dpi, 100, 32000);
        double safeCm = Math.Clamp(mousepadWidthCm, 10, 120);
        return (360.0 * 2.54) / (safeDpi * safeCm * game.Yaw);
    }

    public static double ComputeHorizontalFov(FpsGameSpec game, double customFov, double monitorAspectRatio)
    {
        double safeAspect = monitorAspectRatio > 0.5 ? monitorAspectRatio : (16.0 / 9.0);
        if (customFov >= 40 && customFov <= 160)
        {
            if (game.UsesVerticalFov)
            {
                double halfVRad = (customFov * Math.PI / 180.0) / 2.0;
                return 2.0 * Math.Atan(Math.Tan(halfVRad) * safeAspect) * (180.0 / Math.PI);
            }
            if (game.Id == "cs2")
            {
                // CS2 usa FOV base em 4:3 (ex.: 90° em 4:3 -> ~106.26° em 16:9)
                double halfRad43 = (customFov * Math.PI / 180.0) / 2.0;
                return 2.0 * Math.Atan(Math.Tan(halfRad43) * (safeAspect / (4.0 / 3.0))) * (180.0 / Math.PI);
            }
            return customFov;
        }

        if (Math.Abs(safeAspect - (16.0 / 9.0)) > 0.05)
        {
            double half169 = (game.DefaultHFov16By9 * Math.PI / 180.0) / 2.0;
            return 2.0 * Math.Atan(Math.Tan(half169) * (safeAspect / (16.0 / 9.0))) * (180.0 / Math.PI);
        }

        return game.DefaultHFov16By9;
    }

    public static SensitivityAnalysisResult Analyze(
        string gameId,
        double dpi,
        double sens,
        int screenWidthPx,
        double stretchedAspectRatio,
        double customFov = 0,
        double monitorAspectRatio = 16.0 / 9.0,
        string conversionMode = "cm360")
    {
        var source = GetGame(gameId);
        double safeDpi = Math.Clamp(dpi, 100, 32000);
        double safeSens = Math.Clamp(sens, 0.001, 500.0);
        int safeWidth = Math.Max(800, screenWidthPx);
        double safeMonitorAspect = monitorAspectRatio > 0.5 ? monitorAspectRatio : (16.0 / 9.0);

        double cm360 = (360.0 * 2.54) / (safeDpi * safeSens * source.Yaw);
        double edpi = safeDpi * safeSens;

        bool idealZone = cm360 is >= 24.0 and <= 58.0;
        string zone = cm360 switch
        {
            > 58.0 => "Muito baixa (> 58 cm/360° — braço completo, exige mousepad bem largo)",
            >= 35.0 => "Faixa Tática Ideal (35–58 cm/360° — padrão ouro em Valorant/CS2)",
            >= 24.0 => "Faixa Híbrida/Tracking (24–35 cm/360° — ótima em Apex/CoD/Fortnite)",
            _ => "Alta (< 24 cm/360° — pulso rápido, mais difícil em micro-ajustes)"
        };

        // Anti Pixel-Skipping exato no centro da tela (projeção perspectiva 3D)
        double effectiveHFov = ComputeHorizontalFov(source, customFov, safeMonitorAspect);
        double sourceHalfFovRad = (effectiveHFov * Math.PI / 180.0) / 2.0;
        double degPerCount = safeSens * source.Yaw;
        double degPerPixelCenter = 2.0 * Math.Atan(Math.Tan(sourceHalfFovRad) / (safeWidth / 2.0)) * (180.0 / Math.PI);
        double countsPerPixel = degPerCount > 0 ? degPerPixelCenter / degPerCount : 99.0;
        bool pixelSkipping = countsPerPixel < 1.0;

        double sensAt1600 = safeSens * (safeDpi / 1600.0);

        // Matemática do esticado usando o aspect ratio real do monitor
        double k = stretchedAspectRatio > 0.1 ? Math.Max(1.0, safeMonitorAspect / stretchedAspectRatio) : 1.0;
        double speedPct = (k - 1.0) * 100.0;
        double compMYaw = 0.022 / k;

        // Focal Length 0% (CS2 AWP 1º zoom 40° vs 90°)
        double tanRatio = Math.Tan(20.0 * Math.PI / 180.0) / Math.Tan(45.0 * Math.PI / 180.0);
        double cs2ZoomRatio = tanRatio / (40.0 / 90.0); // ~0.8189

        bool useMdh0 = string.Equals(conversionMode, "mdh0", StringComparison.OrdinalIgnoreCase);
        double sourceTanHalf = Math.Tan(sourceHalfFovRad);

        var conversions = Games.Select(g =>
        {
            double convertedSens = (360.0 * 2.54) / (safeDpi * cm360 * g.Yaw);
            if (useMdh0 && !g.Id.Equals(source.Id, StringComparison.OrdinalIgnoreCase))
            {
                double targetHFov = ComputeHorizontalFov(g, 0, safeMonitorAspect);
                double targetTanHalf = Math.Tan((targetHFov * Math.PI / 180.0) / 2.0);
                if (sourceTanHalf > 0.01)
                {
                    convertedSens *= (targetTanHalf / sourceTanHalf);
                }
            }

            string formatted = convertedSens.ToString("0.000", CultureInfo.InvariantCulture);
            string cmd = g.Id == "cs2" ? $"sensitivity {formatted}" : formatted;

            return new GameConversionEntry
            {
                GameId = g.Id,
                GameName = g.Name,
                Sens = convertedSens,
                CopyCommand = cmd
            };
        }).ToList();

        return new SensitivityAnalysisResult
        {
            CmPer360 = cm360,
            Edpi = edpi,
            BiomechanicalZone = zone,
            IsIdealBiomechanicalZone = idealZone,
            EffectiveHFov = effectiveHFov,
            DegreesPerCount = degPerCount,
            CountsPerPixel = countsPerPixel,
            HasPixelSkipping = pixelSkipping,
            Suggested1600DpiSens = sensAt1600,
            StretchFactorX = k,
            StretchVisualSpeedPct = speedPct,
            CompensatedCs2MYaw = compMYaw,
            Cs2FocalLengthZoom = cs2ZoomRatio,
            AdsRecommendation = source.AdsRecommendation,
            Conversions = conversions
        };
    }

    public sealed class PsaSession
    {
        private readonly Stack<(double PrevBase, string LogLine)> _history = new();

        public string GameId { get; }
        public double Dpi { get; }
        public int StepIndex { get; private set; } // 0..6 (7 rodadas)
        public double BaseSens { get; private set; }
        public bool IsFinished => StepIndex >= PsaSchedule.Length;
        public bool CanUndo => _history.Count > 0;

        public double LowSens => IsFinished ? BaseSens : BaseSens * PsaSchedule[StepIndex].LowMult;
        public double HighSens => IsFinished ? BaseSens : BaseSens * PsaSchedule[StepIndex].HighMult;
        public int CurrentRound => Math.Min(StepIndex + 1, PsaSchedule.Length);
        public int TotalRounds => PsaSchedule.Length;
        public IReadOnlyList<string> HistorySummary => _history.Select(h => h.LogLine).Reverse().ToList();

        public PsaSession(string gameId, double dpi, double initialBaseSens)
        {
            GameId = gameId;
            Dpi = dpi;
            BaseSens = Math.Max(0.01, initialBaseSens);
            StepIndex = 0;
        }

        public void Choose(bool choseHigh)
        {
            if (IsFinished) return;
            double chosen = choseHigh ? HighSens : LowSens;
            string label = $"R{CurrentRound}: {(choseHigh ? "Mais Rápida" : "Mais Lenta")} ({chosen:0.000})";
            _history.Push((BaseSens, label));
            BaseSens = (BaseSens + chosen) / 2.0;
            StepIndex++;
        }

        public void ChooseTie()
        {
            if (IsFinished) return;
            string label = $"R{CurrentRound}: Empate ({BaseSens:0.000})";
            _history.Push((BaseSens, label));
            StepIndex++;
        }

        public bool Undo()
        {
            if (_history.Count == 0) return false;
            var prev = _history.Pop();
            BaseSens = prev.PrevBase;
            if (StepIndex > 0) StepIndex--;
            return true;
        }
    }
}
