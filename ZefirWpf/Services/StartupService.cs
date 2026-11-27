using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;
using Zefir.Models;

namespace Zefir.Services;

/// <summary>
/// Gerenciador de Inicialização nativo: lê HKCU/HKLM Run e alterna o status usando
/// a chave oficial StartupApproved\Run do Windows (exatamente como o Gerenciador de Tarefas),
/// sem apagar entradas nem quebrar aplicativos.
/// </summary>
public static class StartupService
{
    private const string RunSubKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedSubKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    public static List<StartupEntry> LoadStartupEntries()
    {
        var entries = new List<StartupEntry>();
        ReadScope(Registry.CurrentUser, "HKCU", entries);
        ReadScope(Registry.LocalMachine, "HKLM", entries);
        return entries
            .OrderByDescending(e => e.IsEnabled)
            .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static void ReadScope(RegistryKey root, string scopeLabel, List<StartupEntry> target)
    {
        try
        {
            using var runKey = root.OpenSubKey(RunSubKey, false);
            if (runKey == null) return;

            using var approvedKey = root.OpenSubKey(ApprovedSubKey, false);

            foreach (string valueName in runKey.GetValueNames())
            {
                if (string.IsNullOrWhiteSpace(valueName)) continue;
                string cmd = runKey.GetValue(valueName)?.ToString() ?? "";
                if (string.IsNullOrWhiteSpace(cmd)) continue;

                bool isEnabled = true;
                if (approvedKey?.GetValue(valueName) is byte[] raw && raw.Length >= 1)
                {
                    // No Windows: 0x02 ou 0x06 = ativado; 0x03 ou 0x07 (qualquer ímpar) = desativado
                    isEnabled = (raw[0] & 0x01) == 0;
                }

                target.Add(new StartupEntry
                {
                    Name = valueName,
                    Command = cmd,
                    ExePath = ExtractExePath(cmd),
                    RegistryScope = scopeLabel,
                    IsEnabled = isEnabled
                });
            }
        }
        catch
        {
        }
    }

    public static (bool Ok, string Message) SetEntryEnabled(StartupEntry entry, bool enable)
    {
        RegistryKey root = entry.RegistryScope.Equals("HKLM", StringComparison.OrdinalIgnoreCase)
            ? Registry.LocalMachine
            : Registry.CurrentUser;

        try
        {
            using var approvedKey = root.CreateSubKey(ApprovedSubKey, writable: true);
            if (approvedKey == null)
                return (false, "Sem permissão para alterar inicialização.");

            byte[] data = new byte[12];
            data[0] = enable ? (byte)0x02 : (byte)0x03;
            if (!enable)
            {
                long fileTime = DateTime.UtcNow.ToFileTimeUtc();
                byte[] ftBytes = BitConverter.GetBytes(fileTime);
                Array.Copy(ftBytes, 0, data, 4, 8);
            }

            approvedKey.SetValue(entry.Name, data, RegistryValueKind.Binary);
            entry.IsEnabled = enable;
            return (true, enable ? $"{entry.Name} ativado no boot" : $"{entry.Name} desativado do boot");
        }
        catch (UnauthorizedAccessException)
        {
            return (false, "Requer Modo Administrador para itens do sistema (HKLM).");
        }
        catch (Exception ex)
        {
            App.LogError("StartupService.SetEntryEnabled", ex);
            return (false, "Não foi possível alterar o item.");
        }
    }

    private static string ExtractExePath(string command)
    {
        string trimmed = command.Trim();
        if (trimmed.StartsWith('"'))
        {
            int endQuote = trimmed.IndexOf('"', 1);
            if (endQuote > 1) return Environment.ExpandEnvironmentVariables(trimmed[1..endQuote]);
        }

        int exeIdx = trimmed.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exeIdx > 0)
        {
            return Environment.ExpandEnvironmentVariables(trimmed[..(exeIdx + 4)].Trim('"'));
        }

        string firstToken = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
        string expanded = Environment.ExpandEnvironmentVariables(firstToken.Trim('"'));
        return File.Exists(expanded) ? expanded : "";
    }
}
