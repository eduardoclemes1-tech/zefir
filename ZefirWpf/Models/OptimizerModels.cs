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
    public long RamFreedBytes { get; init; }
    public string? BoostedGameName { get; init; }
}

public sealed class GameProfile
{
    public bool CloseBloatApps { get; set; } = true;
    public bool BoostPriority { get; set; } = false;
    public bool UseHighResTimer { get; set; } = false;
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
