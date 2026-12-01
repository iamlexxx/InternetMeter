using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using InternetMeter.Common;
using InternetMeter.Services;
using InternetMeter.ViewModels;
using WpfApplication = System.Windows.Application;

namespace InternetMeter;

public partial class App : WpfApplication
{
    private static Mutex? _instanceMutex;
    private const string MutexName = @"Global\InternetMeter_SingleInstance_Mutex_9D4F28A1";
    private const string FallbackMutexName = @"Local\InternetMeter_SingleInstance_Mutex_9D4F28A1";

    private MainWindow? _mainWindow;
    private PingService? _pingService;
    private ProcessNetworkService? _processNetworkService;
    private MainViewModel? _viewModel;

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

        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        var networkService = new NetworkService();
        var settingsService = new SettingsService();
        var autoStartService = new AutoStartService();
        _processNetworkService = new ProcessNetworkService();
        var rollingHistoryService = new RollingHistoryService();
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
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _viewModel?.Journal.SaveHistory();
        _processNetworkService?.Dispose();
        _pingService?.Dispose();
        ReleaseMutexHandle();

        base.OnExit(e);
    }
}
