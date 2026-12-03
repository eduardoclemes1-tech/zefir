using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Zefir.Models;

namespace Zefir.Services;

/// <summary>
/// Registro transparente das ações executadas pelo Zefir (%APPDATA%\Zefir\history.json).
/// </summary>
public static class ActivityLogService
{
    private const int MaxEntries = 80;
    private static readonly object Sync = new();
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    private static string HistoryPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Zefir",
        "history.json");

    public static void Record(string category, string message)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        lock (Sync)
        {
            try
            {
                var list = ReadInternal();
                list.Insert(0, new ActivityLogEntry
                {
                    TimestampUtc = DateTime.UtcNow,
                    Category = category,
                    Message = message
                });
                if (list.Count > MaxEntries)
                {
                    list = list.Take(MaxEntries).ToList();
                }

                string? dir = Path.GetDirectoryName(HistoryPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(HistoryPath, JsonSerializer.Serialize(list, JsonOpts));
            }
            catch { }
        }
    }

    public static List<ActivityLogEntry> GetRecent(int count = 30)
    {
        lock (Sync)
        {
            return ReadInternal().Take(count).ToList();
        }
    }

    public static void Clear()
    {
        lock (Sync)
        {
            try
            {
                if (File.Exists(HistoryPath)) File.Delete(HistoryPath);
            }
            catch { }
        }
    }

    private static List<ActivityLogEntry> ReadInternal()
    {
        try
        {
            if (File.Exists(HistoryPath))
            {
                string json = File.ReadAllText(HistoryPath);
                var parsed = JsonSerializer.Deserialize<List<ActivityLogEntry>>(json, JsonOpts);
                if (parsed != null) return parsed;
            }
        }
        catch { }
        return new List<ActivityLogEntry>();
    }
}
