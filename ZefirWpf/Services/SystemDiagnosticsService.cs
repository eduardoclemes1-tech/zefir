using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Zefir.Models;

namespace Zefir.Services;

/// <summary>
/// Diagnóstico 100% somente-leitura do PC, monitoramento sob demanda de Top processos,
/// localizador de arquivos grandes e criação de Ponto de Restauração do Windows.
/// </summary>
public static class SystemDiagnosticsService
{
    private const int EnumCurrentSettings = -1;
    private const uint RsmbSignature = 0x52534D42; // 'RSMB'
    private const uint FoDelete = 0x0003;
    private const ushort FofSilent = 0x0004;
    private const ushort FofNoConfirmation = 0x0010;
    private const ushort FofAllowUndo = 0x0040;
    private const ushort FofNoErrorUi = 0x0400;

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

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShFileOpStructW
    {
        public IntPtr hwnd;
        public uint wFunc;
        public string pFrom;
        public string? pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)]
        public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string? lpszProgressTitle;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettingsW(string? lpszDeviceName, int iModeNum, ref DevModeW lpDevMode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint GetSystemFirmwareTable(
        uint firmwareTableProviderSignature,
        uint firmwareTableId,
        IntPtr pFirmwareTableBuffer,
        uint bufferSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus lpSystemPowerStatus);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperationW(ref ShFileOpStructW lpFileOp);

    public static bool HasBattery()
    {
        try
        {
            if (GetSystemPowerStatus(out var s))
                return (s.BatteryFlag & 128) == 0 && s.BatteryFlag != 255;
        }
        catch { }
        return false;
    }

    public static bool IsRunningOnBattery()
    {
        try
        {
            if (GetSystemPowerStatus(out var s))
                return s.ACLineStatus == 0;
        }
        catch { }
        return false;
    }

    public static List<DiagnosticCheckItem> RunGamerCheckup(GameModeService gameMode)
    {
        var items = new List<DiagnosticCheckItem>();

        // 1. Monitor Refresh Rate (Hz)
        var (curHz, maxHz) = GetMonitorRefreshRates();
        if (curHz > 0)
        {
            if (maxHz > curHz + 2)
            {
                items.Add(new DiagnosticCheckItem
                {
                    Title = "Taxa do Monitor (Hz)",
                    StatusLabel = $"{curHz} Hz (suporta {maxHz} Hz!)",
                    Detail = $"Seu monitor aceita até {maxHz} Hz na resolução atual. Ative em Configurações > Tela > Exibição avançada.",
                    Severity = "warn"
                });
            }
            else
            {
                items.Add(new DiagnosticCheckItem
                {
                    Title = "Taxa do Monitor (Hz)",
                    StatusLabel = $"{curHz} Hz (máximo)",
                    Detail = "Seu monitor já está operando na taxa de atualização máxima configurada.",
                    Severity = "ok"
                });
            }
        }

        // 2. RAM Speed / XMP-EXPO Check (SMBIOS Type 17)
        int ramMhz = ReadConfiguredRamSpeedMhz();
        if (ramMhz > 0)
        {
            bool looksBaseJedec = ramMhz <= 2400 || ramMhz == 2666 || ramMhz == 4800;
            items.Add(new DiagnosticCheckItem
            {
                Title = "Velocidade da RAM",
                StatusLabel = $"{ramMhz} MT/s",
                Detail = looksBaseJedec
                    ? "Frequência padrão JEDEC detectada. Verifique se o perfil XMP / DOCP / EXPO está ativo na BIOS (+3% a 15% FPS)."
                    : "Frequência otimizada detectada (acima do padrão básico).",
                Severity = looksBaseJedec ? "warn" : "ok"
            });
        }
        else
        {
            items.Add(new DiagnosticCheckItem
            {
                Title = "Memória RAM (XMP / EXPO)",
                StatusLabel = "Verificar na BIOS",
                Detail = "Não foi possível ler o clock via SMBIOS. Ativar XMP/DOCP/EXPO na BIOS traz o maior ganho real de FPS.",
                Severity = "info"
            });
        }

        // 3. Espaço livre no SSD/Disco C:\
        var health = SystemHealthService.GetHealthSnapshot();
        int freePct = Math.Max(0, 100 - health.DiskUsedPercent);
        items.Add(new DiagnosticCheckItem
        {
            Title = "Espaço livre no Disco C:\\",
            StatusLabel = $"{health.DiskFreeGb:0.0} GB ({freePct}%)",
            Detail = freePct < 15
                ? "Menos de 15% livres pode reduzir a velocidade de escrita do SSD NVMe. Use a aba Limpeza ou Arquivos Grandes."
                : "Folga saudável de armazenamento para desempenho ideal do SSD.",
            Severity = freePct < 15 ? "warn" : "ok"
        });

        // 4. Modo MSI da GPU
        var (msiSupported, gpuName) = AdvancedTweaksService.GetPrimaryGpuMsiStatus();
        if (!string.IsNullOrEmpty(gpuName))
        {
            items.Add(new DiagnosticCheckItem
            {
                Title = "Modo MSI da GPU",
                StatusLabel = msiSupported ? "Ativado" : "Legado (IRQ)",
                Detail = msiSupported
                    ? $"{gpuName} já usa interrupções modernas (MSI) de baixa latência."
                    : $"{gpuName} está em modo legado. Você pode ativar Modo MSI na seção Modo Avançado.",
                Severity = msiSupported ? "ok" : "warn"
            });
        }

        // 5. HAGS + HVCI + Modo de Jogo
        bool hags = GetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 1) == 2;
        bool hvciOff = GetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled", 1) == 0;
        bool winGameMode = GetDword(Registry.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1) == 1;

        items.Add(new DiagnosticCheckItem
        {
            Title = "HAGS & Modo de Jogo",
            StatusLabel = $"HAGS: {(hags ? "ON" : "OFF")} • GameMode: {(winGameMode ? "ON" : "OFF")}",
            Detail = winGameMode
                ? "Modo de Jogo do Windows ativo. HAGS pode ser ajustado no Modo Avançado conforme sua GPU."
                : "Recomendado manter o Modo de Jogo do Windows ativado na aba Windows.",
            Severity = winGameMode ? "ok" : "warn"
        });

        items.Add(new DiagnosticCheckItem
        {
            Title = "Integridade de Memória (HVCI)",
            StatusLabel = hvciOff ? "Desativado (+FPS)" : "Ativo (Segurança)",
            Detail = hvciOff
                ? "HVCI está desligado — foco máximo em FPS e menor latência de CPU."
                : "HVCI está ativo (mais segurança). Para +3% a 10% FPS em jogos, é opcional desativar no Modo Avançado.",
            Severity = "info"
        });

        // 6. TRIM do SSD (NTFS DisableDeleteNotify == 0 significa TRIM ativo)
        bool trimEnabled = GetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\FileSystem", "NtfsDisableDeleteNotify", 0) == 0;
        items.Add(new DiagnosticCheckItem
        {
            Title = "SSD TRIM (Saúde de Escrita)",
            StatusLabel = trimEnabled ? "Ativo (OK)" : "Desativado!",
            Detail = trimEnabled
                ? "TRIM nativo do Windows ativo — preserva a velocidade do SSD. Você pode rodar ReTRIM manual no Modo Avançado."
                : "TRIM desativado reduz a velocidade do SSD com o tempo. Mantenha a otimização de SSD ativada no Windows.",
            Severity = trimEnabled ? "ok" : "warn"
        });

        // 7. Detector Streamer Seguro (OBS Studio + RTSS / HAGS)
        if (EcosystemSyncService.IsObsRunning())
        {
            bool rtss = EcosystemSyncService.IsRtssRunning();
            bool conflictRisk = rtss || hags;
            items.Add(new DiagnosticCheckItem
            {
                Title = "Modo Streamer (OBS Studio)",
                StatusLabel = conflictRisk ? "Atenção (OBS + Hooks/HAGS)" : "OBS Protegido",
                Detail = conflictRisk
                    ? $"OBS detectado{(rtss ? " junto com RTSS" : "")}{(hags ? " e HAGS ativo" : "")}. Se houver travamento de captura ou GPU a 99%, teste limitar FPS ou desativar HAGS no Modo Avançado."
                    : "OBS Studio está rodando e protegido pelo Zefir (nunca entra em EcoQoS nem é encerrado).",
                Severity = conflictRisk ? "warn" : "ok"
            });
        }

        // 8. Plano de Energia e Uptime
        string plan = gameMode.GetActivePowerPlanName();
        items.Add(new DiagnosticCheckItem
        {
            Title = "Energia & Uptime",
            StatusLabel = $"{plan} • {SystemHealthService.FormatUptime(health.Uptime)}",
            Detail = health.Uptime.TotalDays >= 3
                ? "PC há mais de 3 dias sem reinicialização real. Reinicie ou desative Fast Startup no Modo Avançado."
                : "Tempo ligado saudável e plano de energia operacional.",
            Severity = health.Uptime.TotalDays >= 3 ? "warn" : "ok"
        });

        return items;
    }

    public static List<TopProcessItem> GetTopMemoryProcesses(HashSet<string>? watchedGames, int count = 5)
    {
        var grouped = new Dictionary<string, (int Pid, long Mem, bool Protected)>(StringComparer.OrdinalIgnoreCase);
        int selfPid = Environment.ProcessId;

        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                if (proc.Id <= 4 || proc.Id == selfPid || proc.SessionId == 0) continue;
                string name = proc.ProcessName;
                long mem = proc.WorkingSet64;
                bool isProtected = SystemHealthService.IsProtectedProcess(name) ||
                                   (watchedGames != null && watchedGames.Contains(name));

                if (grouped.TryGetValue(name, out var existing))
                {
                    grouped[name] = (existing.Pid, existing.Mem + mem, existing.Protected || isProtected);
                }
                else
                {
                    grouped[name] = (proc.Id, mem, isProtected);
                }
            }
            catch { }
            finally
            {
                proc.Dispose();
            }
        }

        return grouped
            .OrderByDescending(kv => kv.Value.Mem)
            .Take(count)
            .Select(kv => new TopProcessItem
            {
                Pid = kv.Value.Pid,
                Name = kv.Key,
                MemoryBytes = kv.Value.Mem,
                IsProtected = kv.Value.Protected
            })
            .ToList();
    }

    public static (bool Ok, string Message) SafeCloseProcessByName(string processName, HashSet<string>? watchedGames)
    {
        if (SystemHealthService.IsProtectedProcess(processName) ||
            (watchedGames != null && watchedGames.Contains(processName)))
        {
            return (false, $"Protegido: {processName} não pode ser encerrado pelo Zefir.");
        }

        int closed = 0;
        foreach (var proc in Process.GetProcessesByName(processName))
        {
            try
            {
                if (proc.Id == Environment.ProcessId || proc.SessionId == 0) continue;
                if (proc.CloseMainWindow() && proc.WaitForExit(2500))
                {
                    closed++;
                    continue;
                }
                if (!proc.HasExited)
                {
                    proc.Kill(entireProcessTree: false);
                    closed++;
                }
            }
            catch { }
            finally
            {
                proc.Dispose();
            }
        }

        return closed > 0
            ? (true, $"{processName} encerrado ({closed} instância(s))")
            : (false, $"Não foi possível encerrar {processName}.");
    }

    public static List<LargeFileItem> FindLargeFiles(long minBytes = 250L * 1024 * 1024, int maxResults = 10)
    {
        var roots = new List<(string Label, string Path)>
        {
            ("Downloads", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")),
            ("Vídeos", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)),
            ("Área de Trabalho", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)),
            ("Documentos", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments))
        };

        var found = new List<LargeFileItem>();

        foreach (var (label, rootPath) in roots)
        {
            if (string.IsNullOrWhiteSpace(rootPath) || !Directory.Exists(rootPath)) continue;
            var stack = new Stack<(string Dir, int Depth)>();
            stack.Push((rootPath, 0));

            while (stack.Count > 0)
            {
                var (current, depth) = stack.Pop();
                if (depth > 4) continue;

                try
                {
                    foreach (string file in Directory.EnumerateFiles(current))
                    {
                        try
                        {
                            var fi = new FileInfo(file);
                            if (fi.Length >= minBytes)
                            {
                                found.Add(new LargeFileItem
                                {
                                    FullPath = fi.FullName,
                                    FileName = fi.Name,
                                    FolderLabel = label,
                                    SizeBytes = fi.Length
                                });
                            }
                        }
                        catch { }
                    }

                    foreach (string sub in Directory.EnumerateDirectories(current))
                    {
                        try
                        {
                            var di = new DirectoryInfo(sub);
                            if (di.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
                                di.Attributes.HasFlag(FileAttributes.Hidden))
                                continue;
                            stack.Push((sub, depth + 1));
                        }
                        catch { }
                    }
                }
                catch { }
            }
        }

        return found
            .OrderByDescending(f => f.SizeBytes)
            .Take(maxResults)
            .ToList();
    }

    public static (bool Ok, string Message) SendFileToRecycleBin(string filePath)
    {
        try
        {
            if (!File.Exists(filePath))
                return (false, "Arquivo não encontrado.");

            var op = new ShFileOpStructW
            {
                hwnd = IntPtr.Zero,
                wFunc = FoDelete,
                pFrom = filePath + "\0\0",
                pTo = null,
                fFlags = FofAllowUndo | FofNoConfirmation | FofSilent | FofNoErrorUi
            };

            int res = SHFileOperationW(ref op);
            if (res == 0 && !op.fAnyOperationsAborted)
                return (true, $"Enviado para a Lixeira: {Path.GetFileName(filePath)}");

            return (false, "Não foi possível enviar o arquivo para a Lixeira.");
        }
        catch (Exception ex)
        {
            App.LogError("SystemDiagnosticsService.SendFileToRecycleBin", ex);
            return (false, "Erro ao mover arquivo para a Lixeira.");
        }
    }

    public static void RevealFileInExplorer(string filePath)
    {
        try
        {
            if (File.Exists(filePath))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{filePath}\"")
                {
                    UseShellExecute = true
                });
            }
        }
        catch { }
    }

    public static (bool Ok, string Message) CreateSystemRestorePoint()
    {
        if (!WindowsThemeService.IsRunningAsAdmin())
            return (false, "Requer Modo Administrador (clique no escudo no topo).");

        try
        {
            string desc = $"Zefir Backup {DateTime.Now:dd-MM-yyyy HH:mm}";
            var psi = new ProcessStartInfo(
                "powershell.exe",
                $"-NoProfile -ExecutionPolicy Bypass -Command \"Checkpoint-Computer -Description '{desc}' -RestorePointType 'MODIFY_SETTINGS'\"")
            {
                UseShellExecute = false,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                CreateNoWindow = true
            };

            using var p = Process.Start(psi);
            if (p == null) return (false, "Não foi possível iniciar o PowerShell.");
            string stderr = p.StandardError.ReadToEnd();
            p.WaitForExit(45000);

            if (p.ExitCode == 0)
                return (true, "Ponto de Restauração criado com sucesso!");

            if (stderr.Contains("frequency", StringComparison.OrdinalIgnoreCase) ||
                stderr.Contains("24", StringComparison.OrdinalIgnoreCase))
            {
                return (false, "O Windows já criou um Ponto de Restauração recente (limite de 1 a cada 24h).");
            }

            if (stderr.Contains("disabled", StringComparison.OrdinalIgnoreCase) ||
                stderr.Contains("desabilit", StringComparison.OrdinalIgnoreCase))
            {
                return (false, "A Proteção do Sistema está desativada no Disco C:\\.");
            }

            return (false, "Não foi possível criar o Ponto de Restauração (verifique Proteção do Sistema).");
        }
        catch (Exception ex)
        {
            App.LogError("SystemDiagnosticsService.CreateSystemRestorePoint", ex);
            return (false, "Erro ao criar Ponto de Restauração.");
        }
    }

    public static int GetCurrentMonitorHz() => GetMonitorRefreshRates().CurrentHz;

    private static (int CurrentHz, int MaxHz) GetMonitorRefreshRates()
    {
        try
        {
            var current = new DevModeW { dmSize = (ushort)Marshal.SizeOf<DevModeW>() };
            if (!EnumDisplaySettingsW(null, EnumCurrentSettings, ref current))
                return (0, 0);

            int curHz = (int)current.dmDisplayFrequency;
            int maxHz = curHz;

            var mode = new DevModeW { dmSize = (ushort)Marshal.SizeOf<DevModeW>() };
            for (int i = 0; EnumDisplaySettingsW(null, i, ref mode); i++)
            {
                if (mode.dmPelsWidth == current.dmPelsWidth &&
                    mode.dmPelsHeight == current.dmPelsHeight &&
                    mode.dmDisplayFrequency > maxHz &&
                    mode.dmDisplayFrequency <= 1000)
                {
                    maxHz = (int)mode.dmDisplayFrequency;
                }
                mode.dmSize = (ushort)Marshal.SizeOf<DevModeW>();
            }

            return (curHz, maxHz);
        }
        catch
        {
            return (0, 0);
        }
    }

    private static int ReadConfiguredRamSpeedMhz()
    {
        try
        {
            uint size = GetSystemFirmwareTable(RsmbSignature, 0, IntPtr.Zero, 0);
            if (size < 16 || size > 1024 * 1024) return 0;

            IntPtr buf = Marshal.AllocHGlobal((int)size);
            try
            {
                if (GetSystemFirmwareTable(RsmbSignature, 0, buf, size) == 0)
                    return 0;

                byte[] data = new byte[size];
                Marshal.Copy(buf, data, 0, (int)size);

                int pos = 8; // Pula cabeçalho RawSMBIOSData
                int bestSpeed = 0;

                while (pos + 4 < data.Length)
                {
                    byte type = data[pos];
                    byte len = data[pos + 1];
                    if (len < 4 || pos + len > data.Length) break;

                    if (type == 17) // Type 17: Memory Device
                    {
                        ushort memSize = len >= 0x0E ? BitConverter.ToUInt16(data, pos + 0x0C) : (ushort)0;
                        if (memSize > 0)
                        {
                            ushort configuredSpeed = len >= 0x22 ? BitConverter.ToUInt16(data, pos + 0x20) : (ushort)0;
                            ushort ratedSpeed = len >= 0x17 ? BitConverter.ToUInt16(data, pos + 0x15) : (ushort)0;
                            int speed = configuredSpeed > 0 && configuredSpeed < 20000
                                ? configuredSpeed
                                : (ratedSpeed > 0 && ratedSpeed < 20000 ? ratedSpeed : 0);
                            if (speed > bestSpeed) bestSpeed = speed;
                        }
                    }

                    // Avança pela tabela de strings terminada em \0\0
                    int next = pos + len;
                    while (next + 1 < data.Length && !(data[next] == 0 && data[next + 1] == 0))
                    {
                        next++;
                    }
                    pos = next + 2;
                }

                return bestSpeed;
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
        }
        catch
        {
            return 0;
        }
    }

    private static int GetDword(RegistryKey root, string path, string name, int fallback)
    {
        try
        {
            using var key = root.OpenSubKey(path, false);
            object? val = key?.GetValue(name);
            return val != null ? Convert.ToInt32(val) : fallback;
        }
        catch { return fallback; }
    }
}
