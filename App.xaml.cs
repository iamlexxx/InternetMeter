using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using InternetMeter.Common;
using InternetMeter.Services;
using InternetMeter.ViewModels;
using WpfApplication = System.Windows.Application;

namespace InternetMeter;

public partial class App : WpfApplication
{
    private static readonly object CrashLogLock = new();
    private const long MaxCrashLogBytes = 512 * 1024;
    private static Mutex? _instanceMutex;
    private const string MutexName = @"Global\InternetMeter_SingleInstance_Mutex_9D4F28A1";
    private const string FallbackMutexName = @"Local\InternetMeter_SingleInstance_Mutex_9D4F28A1";

    private MainWindow? _mainWindow;
    private PingService? _pingService;
    private ProcessNetworkService? _processNetworkService;
    private MainViewModel? _viewModel;
    private bool _crashHandlersAttached;

    protected override void OnStartup(StartupEventArgs e)
    {
        bool waitMutex = e.Args.Any(a => string.Equals(a, "--wait-mutex", StringComparison.OrdinalIgnoreCase));
        bool isOnlyInstance = AcquireInstanceMutex(waitMutex ? 5000 : 0);

        if (!isOnlyInstance)
        {
            // Signal the already running instance to restore & activate itself
            NativeMethods.SignalExistingInstance();

            // Terminate immediately with zero delay
            Environment.Exit(0);
            return;
        }

        base.OnStartup(e);

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        _crashHandlersAttached = true;

        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        var networkService = new NetworkService();
        var settingsService = new SettingsService();
        var autoStartService = new AutoStartService();
        _processNetworkService = new ProcessNetworkService();
        var rollingHistoryService = new RollingHistoryService(RollingHistoryService.DefaultCapacity, enablePersistence: true);
        _pingService = new PingService();
        _viewModel = new MainViewModel(networkService, settingsService, _pingService, autoStartService, _processNetworkService, rollingHistoryService);

        _mainWindow = new MainWindow(_viewModel);

        bool isAutostart = e.Args.Any(a => string.Equals(a, "--autostart", StringComparison.OrdinalIgnoreCase) ||
                                           string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));

        if (isAutostart && _viewModel.StartMinimizedOnBoot)
        {
            // Keep window hidden in tray during auto-start boot
            _mainWindow.Visibility = Visibility.Hidden;
        }
        else
        {
            _mainWindow.Show();
        }
    }

    private static bool AcquireInstanceMutex(int maxWaitMs)
    {
        var sw = Stopwatch.StartNew();
        while (true)
        {
            if (TryCreateMutex(MutexName, out bool isOnly) || TryCreateMutex(FallbackMutexName, out isOnly))
            {
                if (isOnly) return true;
                ReleaseMutexHandle();
            }

            if (sw.ElapsedMilliseconds >= maxWaitMs)
            {
                return false;
            }
            Thread.Sleep(100);
        }
    }

    private static bool TryCreateMutex(string name, out bool isOnlyInstance)
    {
        try
        {
            _instanceMutex = new Mutex(true, name, out isOnlyInstance);
            return true;
        }
        catch (AbandonedMutexException)
        {
            isOnlyInstance = true;
            return true;
        }
        catch
        {
            isOnlyInstance = false;
            return false;
        }
    }

    private static void ReleaseMutexHandle()
    {
        if (_instanceMutex != null)
        {
            try
            {
                _instanceMutex.ReleaseMutex();
            }
            catch
            {
                // Not owned by current thread or process tearing down
            }
            try
            {
                _instanceMutex.Dispose();
            }
            catch
            {
                // Process teardown
            }
            finally
            {
                _instanceMutex = null;
            }
        }
    }

    public static bool RelaunchAsAdministrator()
    {
        string? exePath = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName;
        if (string.IsNullOrEmpty(exePath)) return false;

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = "--wait-mutex",
                Verb = "runas",
                UseShellExecute = true
            };

            var started = Process.Start(psi);
            if (started == null) return false;

            if (Current is App app)
            {
                app._viewModel?.Journal.SaveHistory();
                app._viewModel?.RollingHistory.Save();
                app._processNetworkService?.Dispose();
            }
            ReleaseMutexHandle();
            Current?.Shutdown();
            return true;
        }
        catch (Win32Exception)
        {
            // User declined UAC prompt
            return false;
        }
        catch
        {
            return false;
        }
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        _viewModel?.Journal.SaveHistory();
        _viewModel?.RollingHistory.Save();
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_crashHandlersAttached)
        {
            DispatcherUnhandledException -= OnDispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException -= OnDomainUnhandledException;
            TaskScheduler.UnobservedTaskException -= OnUnobservedTaskException;
            _crashHandlersAttached = false;
        }

        _viewModel?.Journal.SaveHistory();
        _viewModel?.RollingHistory.Save();
        _processNetworkService?.Dispose();
        _pingService?.Dispose();
        ReleaseMutexHandle();

        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        WriteCrashLog("DispatcherUnhandledException", e.Exception, isTerminating: true);
        _viewModel?.Journal.SaveHistory();
        _viewModel?.RollingHistory.Save();
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        WriteCrashLog("AppDomain.UnhandledException", e.ExceptionObject as Exception, e.IsTerminating);
        if (e.IsTerminating)
        {
            _viewModel?.Journal.SaveHistory();
            _viewModel?.RollingHistory.Save();
        }
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        WriteCrashLog("TaskScheduler.UnobservedTaskException", e.Exception, isTerminating: false);
        e.SetObserved();
    }

    public static string GetDefaultCrashLogPath()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(appData, "InternetMeter", "crash.log");
    }

    public static void ClearCrashLogs(string? customLogPath = null)
    {
        try
        {
            string logPath = string.IsNullOrWhiteSpace(customLogPath) ? GetDefaultCrashLogPath() : customLogPath;
            lock (CrashLogLock)
            {
                if (File.Exists(logPath))
                {
                    File.Delete(logPath);
                }
                string prevPath = logPath + ".prev";
                if (File.Exists(prevPath))
                {
                    File.Delete(prevPath);
                }
            }
        }
        catch
        {
            // Silently ignore file lock errors during cleanup
        }
    }

    public static void WriteCrashLog(string source, Exception? exception, bool? isTerminating = null, string? customLogPath = null)
    {
        try
        {
            string logPath = string.IsNullOrWhiteSpace(customLogPath) ? GetDefaultCrashLogPath() : customLogPath;
            string? dir = Path.GetDirectoryName(logPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var sb = new StringBuilder();
            sb.AppendLine("================================================================================");
            sb.AppendLine($"Timestamp : {DateTime.UtcNow:yyyy-MM-ddTHH:mm:ssZ} (Local: {DateTime.Now:yyyy-MM-dd HH:mm:ss})");
            sb.AppendLine($"Version   : InternetMeter {MainViewModel.CurrentVersion}");
            sb.AppendLine($"Source    : {source}{(isTerminating.HasValue ? $" (IsTerminating: {isTerminating.Value})" : string.Empty)}");
            sb.AppendLine($"OS        : {Environment.OSVersion} (64-bit OS: {Environment.Is64BitOperatingSystem})");
            sb.AppendLine($"Elevated  : {IsProcessElevated()}");
            sb.AppendLine("--------------------------------------------------------------------------------");
            sb.AppendLine(exception?.ToString() ?? "<non-Exception or null error object>");
            sb.AppendLine();

            lock (CrashLogLock)
            {
                if (File.Exists(logPath) && new FileInfo(logPath).Length >= MaxCrashLogBytes)
                {
                    File.Move(logPath, logPath + ".prev", overwrite: true);
                }

                File.AppendAllText(logPath, sb.ToString(), Encoding.UTF8);
            }
        }
        catch
        {
            // Never throw from global crash logger
        }
    }

    private static bool IsProcessElevated()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }
}
