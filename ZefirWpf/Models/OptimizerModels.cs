using System.Collections.Generic;

namespace Zefir.Models;

public sealed class CleanupCategory
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required string Glyph { get; init; }
    public bool RequiresAdmin { get; init; }
    public bool IsRecycleBin { get; init; }
    public bool RespectRecentAgeGuard { get; init; }
    public List<string> TargetDirectories { get; init; } = new();
    public string FilePattern { get; init; } = "*";

    public bool IsEnabled { get; set; } = true;
    public long ScannedBytes { get; set; }
    public int ScannedFiles { get; set; }
}

public sealed class CleanResult
{
    public long FreedBytes { get; set; }
    public int DeletedFiles { get; set; }
    public int SkippedFiles { get; set; }
    public int CategoriesCleaned { get; set; }
}

public sealed class SystemHealthInfo
{
    public int RamUsedPercent { get; init; }
    public double RamUsedGb { get; init; }
    public double RamTotalGb { get; init; }
    public double DiskFreeGb { get; init; }
    public double DiskTotalGb { get; init; }
    public int DiskUsedPercent { get; init; }
    public System.TimeSpan Uptime { get; init; }
}

public sealed class PingTestResult
{
    public required string Label { get; init; }
    public required string Host { get; init; }
    public long RoundtripMs { get; init; }
    public bool Success { get; init; }
}

public sealed class StartupEntry
{
    public required string Name { get; init; }
    public required string Command { get; init; }
    public required string ExePath { get; init; }
    public required string RegistryScope { get; init; } // "HKCU" ou "HKLM"
    public bool IsEnabled { get; set; }
    public bool IsProtected { get; init; }
    public string ProtectionReason { get; init; } = "";
    public bool RequiresAdmin => RegistryScope.Equals("HKLM", System.StringComparison.OrdinalIgnoreCase);
}

public sealed class TweakItem
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required string ImpactTag { get; init; }
    public bool IsApplied { get; set; }
}

public sealed class AdvancedTweakItem
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required string ShortDescription { get; init; }
    public required string ImpactTag { get; init; }
    public bool RequiresAdmin { get; init; }
    public bool RequiresReboot { get; init; }
    public bool IsActionOnly { get; init; }
    public required string WhatItDoes { get; init; }
    public required string Benefits { get; init; }
    public required string Drawbacks { get; init; }
    public bool IsApplied { get; set; }
}

public sealed class GameModeResult
{
    public bool Activated { get; init; }
    public string PowerPlanLabel { get; init; } = "";
    public int ClosedBackgroundApps { get; init; }
    public int EcoQosAppsCount { get; init; }
    public int IsolatedCoreAppsCount { get; init; }
    public bool HighResTimerEnabled { get; init; }
    public long RamFreedBytes { get; init; }
    public string? BoostedGameName { get; init; }
    public string? StretchAppliedLabel { get; init; }
    public string? StretchErrorMessage { get; init; }
}

public sealed class GameProfile
{
    public bool CloseBloatApps { get; set; } = true;
    public bool BoostPriority { get; set; } = false;
    public bool UseHighResTimer { get; set; } = false;
    public string StretchResolution { get; set; } = ""; // ex: "1440x1080@144" ou "" = nativa
    public double? AimDpi { get; set; }
    public double? AimSens { get; set; }
    public double? AimFov { get; set; }
}

public sealed class DisplayModeOption
{
    public int Width { get; init; }
    public int Height { get; init; }
    public int RefreshHz { get; init; }
    public required string AspectLabel { get; init; }
    public bool IsPopularStretched { get; init; }
    public string Key => $"{Width}x{Height}@{RefreshHz}";
    public string DisplayLabel => $"{Width}×{Height} ({AspectLabel}) • {RefreshHz} Hz";
}

public sealed class DiagnosticCheckItem
{
    public required string Title { get; init; }
    public required string StatusLabel { get; init; }
    public required string Detail { get; init; }
    public required string Severity { get; init; } // "ok", "warn", "info"
}

public sealed class TopProcessItem
{
    public int Pid { get; init; }
    public required string Name { get; init; }
    public long MemoryBytes { get; init; }
    public bool IsProtected { get; init; }
}

public sealed class LargeFileItem
{
    public required string FullPath { get; init; }
    public required string FileName { get; init; }
    public required string FolderLabel { get; init; }
    public long SizeBytes { get; init; }
}

public sealed class ActivityLogEntry
{
    public System.DateTime TimestampUtc { get; set; }
    public string Category { get; set; } = "";
    public string Message { get; set; } = "";
}

public sealed class WingetUpgradeItem
{
    public required string Name { get; init; }
    public required string PackageId { get; init; }
    public required string CurrentVersion { get; init; }
    public required string AvailableVersion { get; init; }
    public bool IsGamingRelevant { get; init; }
}

public sealed class CpuTopologyInfo
{
    public int TotalLogicalCores { get; init; }
    public bool HasHybridECores { get; init; }
    public bool HasMultiL3Ccd { get; init; }
    public ulong BackgroundCoreMask { get; init; }
    public int BackgroundCoreCount { get; init; }
    public required string SummaryLabel { get; init; }
}

public sealed class ForensicEvent
{
    public required string TimeLabel { get; init; }
    public required string Kind { get; init; } // "CPU", "RAM", "REDE"
    public required string Detail { get; init; }
    public string? CulpritProcess { get; init; }
}

public sealed class PostMatchReport
{
    public required string GameName { get; init; }
    public System.TimeSpan Duration { get; init; }
    public int PeakCpuPercent { get; init; }
    public double MinFreeRamGb { get; init; }
    public long AvgPingMs { get; init; }
    public long MaxPingMs { get; init; }
    public List<ForensicEvent> Events { get; init; } = new();
}

public sealed class SetupSnapshot
{
    public System.DateTime SavedAtUtc { get; set; }
    public int MonitorHz { get; set; }
    public bool GameDvrDisabled { get; set; }
    public bool WindowsGameModeOn { get; set; }
    public bool MouseAccelDisabled { get; set; }
    public bool FastStartupDisabled { get; set; }
    public bool GpoExcludeDrivers { get; set; }
    public bool GpoDisableWidgets { get; set; }
    public bool TrimEnabled { get; set; }
    public bool MousePointer1To1 { get; set; } = true;
}

public sealed class SetupDriftItem
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required string Detail { get; init; }
    public bool CanAutoFix { get; init; }
}

public sealed class JitterTestResult
{
    public List<double> SamplesMs { get; init; } = new();
    public double AvgDeviationMs { get; init; }
    public double MaxSpikeMs { get; init; }
    public required string Grade { get; init; }
    public required string Summary { get; init; }
}

public sealed class NetworkXRayResult
{
    public required string InterfaceName { get; init; }
    public required string ConnectionType { get; init; }
    public long LinkSpeedMbps { get; init; }
    public bool IsLinkCapped100Mbps { get; init; }
    public double RouterAvgMs { get; init; }
    public double RouterJitterMs { get; init; }
    public int RouterLossPct { get; init; }
    public double InternetAvgMs { get; init; }
    public double InternetJitterMs { get; init; }
    public int InternetLossPct { get; init; }
    public List<double> InternetSamplesMs { get; init; } = new();
}

public sealed class ZefirScoreEntry
{
    public System.DateTime TimestampUtc { get; set; }
    public int TotalScore { get; set; }
    public string Grade { get; set; } = "B";
    public double JitterMs { get; set; }
    public double DiskMs { get; set; }
    public double NetMs { get; set; }
    public int FreeRamPct { get; set; }
}
