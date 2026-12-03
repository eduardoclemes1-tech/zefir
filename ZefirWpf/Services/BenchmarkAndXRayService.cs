using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Zefir.Models;

namespace Zefir.Services;

/// <summary>
/// Diagnósticos objetivos de desempenho real (100% sob demanda, zero injeção, zero risco anti-cheat):
/// - Termômetro de Fluidez Real (Jitter do agendador / LatencyMon-Lite)
/// - Raio-X de Rede Gamer (Velocidade negociada 100 Mbps vs 1 Gbps, Jitter e Packet Loss)
/// - Zefir Score Pessoal (Antes vs. Depois salvo localmente)
/// </summary>
public static class BenchmarkAndXRayService
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    private static string ScoresPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Zefir",
        "scores.json");

    /// <summary>
    /// Mede a precisão e estabilidade do agendador do Windows ao longo de 60 amostras (~1,5s a 3s).
    /// Quanto menor o desvio acima do intervalo pedido, mais fluido é o frame pacing / input lag do sistema.
    /// </summary>
    public static Task<JitterTestResult> RunSchedulerJitterTestAsync()
    {
        return Task.Run(() =>
        {
            const int sampleCount = 60;
            const double targetMs = 5.0;
            var samples = new List<double>(sampleCount);
            var sw = new Stopwatch();

            // Aquecimento curto
            Thread.Sleep(5);

            for (int i = 0; i < sampleCount; i++)
            {
                sw.Restart();
                Thread.Sleep(5);
                sw.Stop();

                double elapsedMs = sw.Elapsed.TotalMilliseconds;
                double deviation = Math.Max(0, elapsedMs - targetMs);
                samples.Add(Math.Round(deviation, 2));
            }

            double avgDev = samples.Average();
            double maxSpike = samples.Max();

            string grade;
            string summary;
            if (avgDev <= 1.5 && maxSpike <= 4.0)
            {
                grade = "S";
                summary = "Excelente! Agendador ultrarresponsivo com jitter mínimo.";
            }
            else if (avgDev <= 4.0 && maxSpike <= 12.0)
            {
                grade = "A";
                summary = "Muito bom! Sistema fluido e estável para jogos.";
            }
            else if (avgDev <= 11.0)
            {
                grade = "B";
                summary = "Padrão do Windows (timer ~15,6 ms). Ativar Timer 0,5 ms no Modo Game reduz esse jitter.";
            }
            else
            {
                grade = "C";
                summary = "Jitter elevado detectado — verifique apps pesados em fundo, Core Parking ou drivers.";
            }

            return new JitterTestResult
            {
                SamplesMs = samples,
                AvgDeviationMs = Math.Round(avgDev, 2),
                MaxSpikeMs = Math.Round(maxSpike, 2),
                Grade = grade,
                Summary = summary
            };
        });
    }

    /// <summary>
    /// Raio-X de Rede Gamer: detecta link negociado (alerta se cabo Ethernet caiu para 100 Mbps!),
    /// e mede Ping médio, Jitter e Perda de Pacotes para Roteador local e Internet (1.1.1.1).
    /// </summary>
    public static async Task<NetworkXRayResult> RunNetworkXRayAsync()
    {
        var iface = GetPrimaryPhysicalInterface();
        string ifaceName = iface?.Name ?? "Desconhecida";
        bool isEthernet = iface?.NetworkInterfaceType == NetworkInterfaceType.Ethernet;
        string connType = iface == null ? "Desconhecida" : (isEthernet ? "Cabo Ethernet" : "Wi-Fi");
        long linkMbps = iface != null && iface.Speed > 0 ? iface.Speed / 1_000_000L : 0;
        bool capped100 = isEthernet && linkMbps > 0 && linkMbps <= 100;

        string? gateway = iface?.GetIPProperties().GatewayAddresses
            .FirstOrDefault(g => g.Address.AddressFamily == AddressFamily.InterNetwork)?
            .Address.ToString();

        var routerTask = MeasureHostPingSeriesAsync(gateway, 8);
        var inetTask = MeasureHostPingSeriesAsync("1.1.1.1", 10);

        var (rAvg, rJitter, rLoss, _) = await routerTask;
        var (iAvg, iJitter, iLoss, iSamples) = await inetTask;

        return new NetworkXRayResult
        {
            InterfaceName = ifaceName,
            ConnectionType = connType,
            LinkSpeedMbps = linkMbps,
            IsLinkCapped100Mbps = capped100,
            RouterAvgMs = rAvg,
            RouterJitterMs = rJitter,
            RouterLossPct = rLoss,
            InternetAvgMs = iAvg,
            InternetJitterMs = iJitter,
            InternetLossPct = iLoss,
            InternetSamplesMs = iSamples
        };
    }

    public static async Task<(ZefirScoreEntry Current, ZefirScoreEntry? Previous)> RunZefirScoreBenchmarkAsync()
    {
        var previous = LoadRecentScores().FirstOrDefault();

        var jitterTask = RunSchedulerJitterTestAsync();
        var netTask = MeasureHostPingSeriesAsync("1.1.1.1", 6);
        var diskTask = Task.Run(MeasureDiskTempResponseMs);

        var jitter = await jitterTask;
        var (netAvg, netJitter, netLoss, _) = await netTask;
        double diskMs = await diskTask;
        var health = SystemHealthService.GetHealthSnapshot();
        int freeRamPct = Math.Clamp(100 - health.RamUsedPercent, 0, 100);

        // Pontuação honesta (0 a 100) baseada em 4 pilares reais
        int jitterPts = (int)Math.Clamp(Math.Round(30.0 - jitter.AvgDeviationMs * 1.4), 5, 30);
        int diskPts = (int)Math.Clamp(Math.Round(25.0 - diskMs * 0.25), 5, 25);
        int netPts = netLoss >= 50
            ? 5
            : (int)Math.Clamp(Math.Round(25.0 - Math.Max(0, netAvg - 10) * 0.25 - netJitter * 0.8), 5, 25);
        int ramPts = (int)Math.Clamp(Math.Round(freeRamPct * 0.28), 4, 20);

        int total = Math.Clamp(jitterPts + diskPts + netPts + ramPts, 10, 100);
        string grade = total >= 88 ? "S" : total >= 75 ? "A" : total >= 60 ? "B" : "C";

        var entry = new ZefirScoreEntry
        {
            TimestampUtc = DateTime.UtcNow,
            TotalScore = total,
            Grade = grade,
            JitterMs = jitter.AvgDeviationMs,
            DiskMs = Math.Round(diskMs, 1),
            NetMs = Math.Round(netAvg, 1),
            FreeRamPct = freeRamPct
        };

        SaveScore(entry);
        return (entry, previous);
    }

    public static List<ZefirScoreEntry> LoadRecentScores()
    {
        try
        {
            if (File.Exists(ScoresPath))
            {
                string json = File.ReadAllText(ScoresPath);
                var list = JsonSerializer.Deserialize<List<ZefirScoreEntry>>(json, JsonOpts);
                if (list != null) return list;
            }
        }
        catch { }
        return new List<ZefirScoreEntry>();
    }

    private static void SaveScore(ZefirScoreEntry entry)
    {
        try
        {
            var list = LoadRecentScores();
            list.Insert(0, entry);
            if (list.Count > 20) list = list.Take(20).ToList();
            string? dir = Path.GetDirectoryName(ScoresPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(ScoresPath, JsonSerializer.Serialize(list, JsonOpts));
        }
        catch { }
    }

    private static double MeasureDiskTempResponseMs()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"zefir_bench_{Guid.NewGuid():N}.tmp");
        try
        {
            byte[] data = new byte[1024 * 1024]; // 1 MB
            new Random(42).NextBytes(data);

            var sw = Stopwatch.StartNew();
            using (var fs = new FileStream(tempFile, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                fs.Write(data, 0, data.Length);
                fs.Flush(true);
            }
            _ = File.ReadAllBytes(tempFile);
            sw.Stop();
            return sw.Elapsed.TotalMilliseconds;
        }
        catch
        {
            return 25.0;
        }
        finally
        {
            try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
        }
    }

    private static async Task<(double AvgMs, double JitterMs, int LossPct, List<double> Samples)> MeasureHostPingSeriesAsync(
        string? host, int count)
    {
        var samples = new List<double>();
        if (string.IsNullOrWhiteSpace(host))
            return (0, 0, 100, samples);

        int failed = 0;
        using var ping = new Ping();
        for (int i = 0; i < count; i++)
        {
            try
            {
                var reply = await ping.SendPingAsync(host, 1000);
                if (reply.Status == IPStatus.Success)
                {
                    samples.Add(reply.RoundtripTime);
                }
                else
                {
                    failed++;
                }
            }
            catch
            {
                failed++;
            }
            await Task.Delay(120);
        }

        int lossPct = (int)Math.Round(failed * 100.0 / count);
        if (samples.Count == 0)
            return (0, 0, lossPct, samples);

        double avg = Math.Round(samples.Average(), 1);
        double jitter = 0;
        if (samples.Count >= 2)
        {
            double diffSum = 0;
            for (int i = 1; i < samples.Count; i++)
            {
                diffSum += Math.Abs(samples[i] - samples[i - 1]);
            }
            jitter = Math.Round(diffSum / (samples.Count - 1), 1);
        }

        return (avg, jitter, lossPct, samples);
    }

    private static readonly string[] VirtualKeywords =
    {
        "vEthernet", "WSL", "Hyper-V", "Radmin", "Hamachi", "ZeroTier", "Tailscale",
        "WireGuard", "TAP-", "Wintun", "VMware", "VirtualBox", "OpenVPN", "NordLynx",
        "Cloudflare", "Bluetooth", "Virtual", "Pseudo"
    };

    private static NetworkInterface? GetPrimaryPhysicalInterface()
    {
        try
        {
            var candidates = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n =>
                    n.OperationalStatus == OperationalStatus.Up &&
                    (n.NetworkInterfaceType == NetworkInterfaceType.Ethernet ||
                     n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) &&
                    !VirtualKeywords.Any(kw => $"{n.Name} {n.Description}".Contains(kw, StringComparison.OrdinalIgnoreCase)) &&
                    n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork))
                .ToList();

            return candidates.FirstOrDefault(n => n.NetworkInterfaceType == NetworkInterfaceType.Ethernet)
                   ?? candidates.FirstOrDefault();
        }
        catch
        {
            return null;
        }
    }
}
