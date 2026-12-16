using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace Zefir.Services;

public readonly record struct ProcessRunResult(bool Started, bool TimedOut, int ExitCode, string StdOut, string StdErr);

/// <summary>
/// Executor seguro de processos externos (winget, powershell, netsh, ipconfig, dism, sfc, fsutil):
/// drena StdOut e StdErr concorrentemente de forma assíncrona com timeout estrito,
/// eliminando deadlocks de buffer de pipe e exceções de ExitCode em timeout.
/// </summary>
public static class NativeProcessRunner
{
    public static ProcessRunResult Run(
        string fileName,
        string arguments,
        int timeoutMs,
        bool captureOutput = true)
    {
        return RunAsync(fileName, arguments, timeoutMs, captureOutput).GetAwaiter().GetResult();
    }

    public static async Task<ProcessRunResult> RunAsync(
        string fileName,
        string arguments,
        int timeoutMs,
        bool captureOutput = true,
        CancellationToken externalToken = default)
    {
        try
        {
            var psi = new ProcessStartInfo(fileName, arguments)
            {
                UseShellExecute = false,
                RedirectStandardOutput = captureOutput,
                RedirectStandardError = captureOutput,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi);
            if (proc == null)
                return new ProcessRunResult(false, false, -1, "", "");

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(externalToken);
            timeoutCts.CancelAfter(Math.Max(1000, timeoutMs));
            var token = timeoutCts.Token;

            Task<string> stdoutTask = captureOutput
                ? proc.StandardOutput.ReadToEndAsync(token)
                : Task.FromResult("");
            Task<string> stderrTask = captureOutput
                ? proc.StandardError.ReadToEndAsync(token)
                : Task.FromResult("");

            bool timedOut = false;
            try
            {
                await proc.WaitForExitAsync(token);
            }
            catch (OperationCanceledException)
            {
                timedOut = true;
                try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); } catch { }
            }

            string stdout = "";
            string stderr = "";
            try { stdout = await stdoutTask; } catch { }
            try { stderr = await stderrTask; } catch { }

            int exitCode = (!timedOut && proc.HasExited) ? proc.ExitCode : -1;
            return new ProcessRunResult(true, timedOut, exitCode, stdout, stderr);
        }
        catch (Exception ex)
        {
            App.LogError($"NativeProcessRunner.RunAsync({fileName})", ex);
            return new ProcessRunResult(false, false, -1, "", ex.Message);
        }
    }
}
