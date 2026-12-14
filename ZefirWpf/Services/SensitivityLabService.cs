using System;
using System.Collections.Generic;
using System.Linq;

namespace Zefir.Services;

public sealed class FpsGameSpec
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required double Yaw { get; init; }
    public required double DefaultHFov { get; init; }
}

public sealed class SensitivityAnalysisResult
{
    public double CmPer360 { get; init; }
    public double Edpi { get; init; }
    public string BiomechanicalZone { get; init; } = "";
    public double DegreesPerCount { get; init; }
    public double CountsPerPixel { get; init; }
    public bool HasPixelSkipping { get; init; }
    public double Suggested1600DpiSens { get; init; }
    public double StretchFactorX { get; init; }
    public double StretchVisualSpeedPct { get; init; }
    public double CompensatedCs2MYaw { get; init; }
    public double Cs2FocalLengthZoom { get; init; }
    public List<(string GameName, double Sens)> Conversions { get; init; } = new();
}

/// <summary>
/// Motor matemático puro de sensibilidade para FPS:
/// - Equação universal cm/360° + conversão exata entre 7 jogos FPS
/// - Verificador Anti Pixel-Skipping (resolução angular por count) + equivalente 1600 DPI
/// - Matemática de resolução esticada (4:3, 5:4, 1:1, 16:10 vs 16:9) + Focal Length 0% (ADS/Scope)
/// - Assistente PSA (Busca Binária em 7 iterações convergindo a ±1%)
/// </summary>
public static class SensitivityLabService
{
    public static readonly List<FpsGameSpec> Games = new()
    {
        new() { Id = "valorant", Name = "Valorant", Yaw = 0.07, DefaultHFov = 103.0 },
        new() { Id = "cs2", Name = "CS2 / Source", Yaw = 0.022, DefaultHFov = 90.0 },
        new() { Id = "apex", Name = "Apex Legends", Yaw = 0.022, DefaultHFov = 106.0 },
        new() { Id = "fortnite", Name = "Fortnite (%)", Yaw = 0.005555, DefaultHFov = 80.0 },
        new() { Id = "cod", Name = "CoD / Warzone", Yaw = 0.0066, DefaultHFov = 105.0 },
        new() { Id = "ow2", Name = "Overwatch 2", Yaw = 0.0066, DefaultHFov = 103.0 },
        new() { Id = "r6", Name = "Rainbow Six", Yaw = 0.00572957795, DefaultHFov = 90.0 }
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

    public static SensitivityAnalysisResult Analyze(
        string gameId,
        double dpi,
        double sens,
        int screenWidthPx,
        double stretchedAspectRatio)
    {
        var source = GetGame(gameId);
        double safeDpi = Math.Clamp(dpi, 100, 32000);
        double safeSens = Math.Clamp(sens, 0.001, 500.0);
        int safeWidth = Math.Max(800, screenWidthPx);

        double cm360 = (360.0 * 2.54) / (safeDpi * safeSens * source.Yaw);
        double edpi = safeDpi * safeSens;

        string zone = cm360 switch
        {
            > 60.0 => "Muito baixa (braço completo — ótima precisão, exige mousepad gigante)",
            >= 35.0 => "Faixa Tática Ideal (35–55 cm/360° — ouro em Valorant/CS2)",
            >= 24.0 => "Faixa Híbrida/Tracking (24–35 cm/360° — ótima em Apex/CoD/Fortnite)",
            _ => "Alta (< 24 cm/360° — pulso rápido, mais difícil em micro-ajustes)"
        };

        // Anti Pixel-Skipping: compara ângulo girado por 1 count vs ângulo de 1 pixel horizontal
        double degPerCount = safeSens * source.Yaw;
        double degPerPixel = source.DefaultHFov / safeWidth;
        double countsPerPixel = degPerCount > 0 ? degPerPixel / degPerCount : 99.0;
        bool pixelSkipping = countsPerPixel < 1.0;

        double sensAt1600 = safeSens * (safeDpi / 1600.0);

        // Matemática do esticado em monitor 16:9
        double monitorRatio = 16.0 / 9.0;
        double k = stretchedAspectRatio > 0.1 ? Math.Max(1.0, monitorRatio / stretchedAspectRatio) : 1.0;
        double speedPct = (k - 1.0) * 100.0;
        double compMYaw = 0.022 / k;

        // Focal Length 0% (ex: CS2 AWP 1º zoom 40° vs 90°)
        double tanRatio = Math.Tan(20.0 * Math.PI / 180.0) / Math.Tan(45.0 * Math.PI / 180.0);
        double cs2ZoomRatio = tanRatio / (40.0 / 90.0); // ~0.8189

        var conversions = Games
            .Select(g => (g.Name, (360.0 * 2.54) / (safeDpi * cm360 * g.Yaw)))
            .ToList();

        return new SensitivityAnalysisResult
        {
            CmPer360 = cm360,
            Edpi = edpi,
            BiomechanicalZone = zone,
            DegreesPerCount = degPerCount,
            CountsPerPixel = countsPerPixel,
            HasPixelSkipping = pixelSkipping,
            Suggested1600DpiSens = sensAt1600,
            StretchFactorX = k,
            StretchVisualSpeedPct = speedPct,
            CompensatedCs2MYaw = compMYaw,
            Cs2FocalLengthZoom = cs2ZoomRatio,
            Conversions = conversions
        };
    }

    public sealed class PsaSession
    {
        public string GameId { get; }
        public double Dpi { get; }
        public int StepIndex { get; private set; } // 0..6 (7 rodadas)
        public double BaseSens { get; private set; }
        public bool IsFinished => StepIndex >= PsaSchedule.Length;

        public double LowSens => IsFinished ? BaseSens : BaseSens * PsaSchedule[StepIndex].LowMult;
        public double HighSens => IsFinished ? BaseSens : BaseSens * PsaSchedule[StepIndex].HighMult;
        public int CurrentRound => Math.Min(StepIndex + 1, PsaSchedule.Length);
        public int TotalRounds => PsaSchedule.Length;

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
            BaseSens = (BaseSens + chosen) / 2.0;
            StepIndex++;
        }
    }
}
