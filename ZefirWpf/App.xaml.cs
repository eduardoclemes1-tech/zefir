using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace Zefir;

public partial class App : System.Windows.Application
{
    public const string AppVersion = "3.1.0";
    private const string MutexName = "Zefir_SingleInstance_Mutex_v1";
    private const string ShowEventName = "Zefir_ShowWindow_Event_v1";
    private static readonly object LogLock = new();
    private const long MaxLogBytes = 512 * 1024;

    private Mutex? _singleInstanceMutex;
    private EventWaitHandle? _showWindowEvent;
    private CancellationTokenSource? _eventCts;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        bool isElevationHandoff = e.Args.Any(a =>
            a.Equals("--elevate", StringComparison.OrdinalIgnoreCase));

        bool createdNew = false;
        int attempts = isElevationHandoff ? 25 : 1; // Aguarda até ~3,75s a instância antiga liberar o Mutex ao elevar para Admin
        for (int attempt = 0; attempt < attempts; attempt++)
        {
            _singleInstanceMutex = new Mutex(true, MutexName, out createdNew);
            if (createdNew) break;
            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
            if (attempt + 1 < attempts) Thread.Sleep(150);
        }

        if (!createdNew)
        {
            // Se o Zefir já está rodando na bandeja, sinaliza para abrir o painel imediatamente
            try
            {
                using var evt = EventWaitHandle.OpenExisting(ShowEventName);
                evt.Set();
            }
            catch
            {
            }
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            LogError("DispatcherUnhandledException", args.Exception);
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
            {
                LogError("UnhandledException", ex);
            }
        };

        bool startMinimized = e.Args.Any(a =>
            a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));

        try
        {
            var window = new MainWindow(startMinimized);
            MainWindow = window;

            StartShowSignalListener(window);

            if (!startMinimized)
            {
                window.ShowFlyout();
            }
        }
        catch (Exception ex)
        {
            LogError("OnStartup", ex);
            Shutdown(1);
        }
    }

    private void StartShowSignalListener(MainWindow window)
    {
        try
        {
            _showWindowEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            _eventCts = new CancellationTokenSource();
            var token = _eventCts.Token;

            _ = Task.Run(() =>
            {
                var handles = new WaitHandle[] { _showWindowEvent, token.WaitHandle };
                while (!token.IsCancellationRequested)
                {
                    int signaled = WaitHandle.WaitAny(handles);
                    if (signaled == 0)
                    {
                        Dispatcher.BeginInvoke(() => window.ShowFlyout());
                    }
                    else
                    {
                        break;
                    }
                }
            }, token);
        }
        catch
        {
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            _eventCts?.Cancel();
            _showWindowEvent?.Dispose();
            _eventCts?.Dispose();
            _singleInstanceMutex?.ReleaseMutex();
            _singleInstanceMutex?.Dispose();
        }
        catch
        {
        }
        base.OnExit(e);
    }

    public static void LogError(string context, Exception ex)
    {
        try
        {
            lock (LogLock)
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "Zefir");
                Directory.CreateDirectory(dir);
                string logPath = Path.Combine(dir, "zefir.log");

                if (File.Exists(logPath))
                {
                    var fi = new FileInfo(logPath);
                    if (fi.Length > MaxLogBytes)
                    {
                        string content = File.ReadAllText(logPath);
                        int keepFrom = Math.Max(0, content.Length - (128 * 1024));
                        File.WriteAllText(logPath, content.Substring(keepFrom));
                    }
                }

                string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {context}: {ex}\n";
                File.AppendAllText(logPath, line);
            }
        }
        catch
        {
        }
    }
}
