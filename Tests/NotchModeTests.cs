using System.IO;
using System.Text.Json;
using System.Windows;
using InternetMeter.Models;
using InternetMeter.Services;
using InternetMeter.ViewModels;
using Xunit;
using Forms = System.Windows.Forms;

namespace InternetMeter.Tests;

public class NotchModeTests
{
    private class FakeNetworkService : INetworkService
    {
        public IReadOnlyList<NetworkAdapterInfo> GetAvailableAdapters() => new List<NetworkAdapterInfo>();
        public (double downloadSpeedBytes, double uploadSpeedBytes, bool isConnected) SampleTraffic(string adapterId) => (1024 * 1024, 512 * 1024, true);
        public (long totalDownloadBytes, long totalUploadBytes) GetSessionTotals() => (0, 0);
        public void ResetSessionTotals() { }
        public (long deltaDownloadBytes, long deltaUploadBytes) GetLastSampleDeltas() => (1024 * 1024, 512 * 1024);
    }

    private class FakeSettingsService : ISettingsService
    {
        public AppSettings CurrentSettings { get; set; } = new();
        public AppSettings Load() => CurrentSettings;
        public void Save(AppSettings settings) => CurrentSettings = settings;
    }

    private class FakePingService : IPingService
    {
#pragma warning disable CS0067
        public event Action<PingTelemetry>? LatencyUpdated;
        public event Action<NetworkHealthTelemetry>? HealthUpdated;
#pragma warning restore CS0067
        public bool IsRunning => false;
        public NetworkHealthTelemetry? CurrentHealth => null;
        public void Start(int intervalSeconds = 3, string targetHost = "1.1.1.1") { }
        public void Stop() { }
        public void UpdateThroughput(double downloadSpeedBytes, double uploadSpeedBytes) { }
        public Task<PingTelemetry> ProbeOnceAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(PingTelemetry.CreateOffline());
        public void Dispose() { }
    }

    private class FakeAutoStartService : IAutoStartService
    {
        public bool IsAutoStartEnabled() => false;
        public void SetAutoStart(bool enable, bool startMinimized = true) { }
        public void SyncWithCurrentPath(bool startMinimized = true) { }
    }

    private class FakeProcessNetworkService : IProcessNetworkService
    {
        public ITrafficJournalService Journal { get; set; } = new TrafficJournalService(Path.Combine(Path.GetTempPath(), $"journal_{Guid.NewGuid():N}.json"));
        public void UpdateTraffic(long systemDeltaDlBytes, long systemDeltaUlBytes, double systemDlRate, double systemUlRate) { }
        public IReadOnlyList<ProcessTrafficInfo> GetTopProcesses(int maxCount, SpeedUnit unit, bool isTotalMode, double totalSystemDownloadBytes = 0, double totalSystemUploadBytes = 0) =>
            Array.Empty<ProcessTrafficInfo>();
        public void Reset() { }
    }

    private static MainViewModel CreateViewModel(FakeSettingsService? settings = null)
    {
        return new MainViewModel(
            new FakeNetworkService(),
            settings ?? new FakeSettingsService(),
            new FakePingService(),
            new FakeAutoStartService(),
            new FakeProcessNetworkService());
    }

    [Fact]
    public void AppSettings_SerializesAndDeserializes_NotchProperties()
    {
        var settings = new AppSettings
        {
            DisplayMode = WidgetDisplayMode.Notch,
            NotchExpandOnHover = false,
            NotchMonitorDeviceName = @"\\.\DISPLAY2",
            NotchOffsetX = 145.5
        };

        var json = JsonSerializer.Serialize(settings);
        var restored = JsonSerializer.Deserialize<AppSettings>(json);

        Assert.NotNull(restored);
        Assert.Equal(WidgetDisplayMode.Notch, restored.DisplayMode);
        Assert.False(restored.NotchExpandOnHover);
        Assert.Equal(@"\\.\DISPLAY2", restored.NotchMonitorDeviceName);
        Assert.Equal(145.5, restored.NotchOffsetX);
    }

    [Fact]
    public void MainViewModel_LegacyCompactSetting_MigratesToCompactRibbonDisplayMode()
    {
        var settings = new FakeSettingsService
        {
            CurrentSettings = new AppSettings
            {
                IsCompactMode = true,
                DisplayMode = null
            }
        };

        var vm = CreateViewModel(settings);

        Assert.Equal(WidgetDisplayMode.CompactRibbon, vm.DisplayMode);
        Assert.True(vm.IsCompactMode);
        Assert.False(vm.IsNotchMode);
        Assert.False(vm.IsFullMode);
    }

    [Fact]
    public void MainViewModel_ToggleNotchMode_PreservesPreviousModeAndFiresEvents()
    {
        var settings = new FakeSettingsService();
        var vm = CreateViewModel(settings);

        var observedModes = new List<WidgetDisplayMode>();
        vm.DisplayModeChanged += mode => observedModes.Add(mode);

        // Toggle Notch on from Full -> returns to Full when toggled off
        vm.ToggleNotchModeCommand.Execute(null);
        Assert.Equal(WidgetDisplayMode.Notch, vm.DisplayMode);
        Assert.True(vm.IsNotchMode);
        Assert.False(vm.IsFullMode);
        Assert.False(vm.IsCompactMode);
        Assert.Equal(WidgetDisplayMode.Notch, settings.CurrentSettings.DisplayMode);

        vm.ToggleNotchModeCommand.Execute(null);
        Assert.Equal(WidgetDisplayMode.Full, vm.DisplayMode);
        Assert.True(vm.IsFullMode);

        // Switch to CompactRibbon, toggle Notch on -> returns to CompactRibbon when toggled off
        vm.IsCompactMode = true;
        vm.ToggleNotchModeCommand.Execute(null);
        Assert.Equal(WidgetDisplayMode.Notch, vm.DisplayMode);

        vm.ToggleNotchModeCommand.Execute(null);
        Assert.Equal(WidgetDisplayMode.CompactRibbon, vm.DisplayMode);
        Assert.True(vm.IsCompactMode);

        Assert.Equal(
            new[]
            {
                WidgetDisplayMode.Notch,
                WidgetDisplayMode.Full,
                WidgetDisplayMode.CompactRibbon,
                WidgetDisplayMode.Notch,
                WidgetDisplayMode.CompactRibbon
            },
            observedModes);
    }

    [Fact]
    public void MainViewModel_NotchSettings_PersistAndResetToDefaults()
    {
        var settings = new FakeSettingsService();
        var vm = CreateViewModel(settings);

        vm.NotchExpandOnHover = false;
        vm.SaveNotchPosition(@"\\.\DISPLAY3", 220.0);
        vm.SetDisplayMode(WidgetDisplayMode.Notch);

        Assert.False(settings.CurrentSettings.NotchExpandOnHover);
        Assert.Equal(@"\\.\DISPLAY3", vm.GetSavedNotchMonitor());
        Assert.Equal(220.0, vm.GetSavedNotchOffsetX());
        Assert.Equal(WidgetDisplayMode.Notch, settings.CurrentSettings.DisplayMode);

        vm.ResetAllSavedData(clearCrashLogs: false);

        Assert.Equal(WidgetDisplayMode.Full, vm.DisplayMode);
        Assert.True(vm.NotchExpandOnHover);
        Assert.Null(vm.GetSavedNotchMonitor());
        Assert.Null(vm.GetSavedNotchOffsetX());
    }

    [Fact]
    public void MainWindow_NotchMode_DocksTopCenterWithFlushTopMargin()
    {
        RunOnSta(() =>
        {
            var settings = new FakeSettingsService
            {
                CurrentSettings = new AppSettings
                {
                    DisplayMode = WidgetDisplayMode.Notch,
                    AlwaysOnTop = false
                }
            };
            var vm = CreateViewModel(settings);
            var window = new MainWindow(vm)
            {
                ShowActivated = false,
                Opacity = 0
            };

            try
            {
                window.Show();
                FlushDispatcher();

                Assert.Equal(Visibility.Visible, window.NotchPanel.Visibility);
                Assert.Equal(Visibility.Collapsed, window.FullWidgetPanel.Visibility);
                Assert.Equal(Visibility.Collapsed, window.CompactRibbonPanel.Visibility);
                Assert.Equal(0.0, window.WidgetCard.Margin.Top);
                Assert.Equal(new CornerRadius(0, 0, 15, 15), window.WidgetCard.CornerRadius);

                var wa = GetScreenWorkingAreaInDips(window);
                double expectedCenterX = wa.Left + (wa.Width / 2.0);
                double actualCenterX = window.Left + (window.ActualWidth / 2.0);

                Assert.InRange(window.Top, wa.Top - 1.0, wa.Top + 1.0);
                Assert.InRange(actualCenterX, expectedCenterX - 2.0, expectedCenterX + 2.0);
            }
            finally
            {
                window.Close();
                FlushDispatcher();
            }
        });
    }

    [Fact]
    public void MainWindow_NotchMode_ExpandAndCollapse_UpdatesCardDimensionsWithoutMovingHostWindow()
    {
        RunOnSta(() =>
        {
            var settings = new FakeSettingsService
            {
                CurrentSettings = new AppSettings
                {
                    DisplayMode = WidgetDisplayMode.Notch,
                    AlwaysOnTop = false
                }
            };
            var vm = CreateViewModel(settings);
            var window = new MainWindow(vm)
            {
                ShowActivated = false,
                Opacity = 0
            };

            try
            {
                window.Show();
                FlushDispatcher();

                var wa = GetScreenWorkingAreaInDips(window);
                double expectedCenterX = wa.Left + (wa.Width / 2.0);

                double hostLeft = window.Left;
                double hostTop = window.Top;
                double hostWidth = window.ActualWidth;
                double hostHeight = window.ActualHeight;

                double collapsedWidth = window.WidgetCard.ActualWidth;
                double collapsedHeight = window.WidgetCard.ActualHeight;

                window.SetNotchExpanded(true, animate: false);
                FlushDispatcher();

                Assert.True(vm.IsNotchExpanded);
                Assert.Equal(Visibility.Visible, window.NotchExpandedDrawer.Visibility);
                Assert.Equal(new CornerRadius(0, 0, 15, 15), window.WidgetCard.CornerRadius);

                double expandedWidth = window.WidgetCard.ActualWidth;
                double expandedHeight = window.WidgetCard.ActualHeight;
                var cardOffset = window.WidgetCard.TransformToAncestor(window).Transform(new System.Windows.Point(0, 0));
                double expandedCardCenterX = window.Left + cardOffset.X + (window.WidgetCard.RenderSize.Width / 2.0);

                Assert.True(expandedWidth > collapsedWidth, $"Expected expanded card width ({expandedWidth}) > collapsed width ({collapsedWidth}).");
                Assert.True(expandedHeight > collapsedHeight, $"Expected expanded card height ({expandedHeight}) > collapsed height ({collapsedHeight}).");
                Assert.Equal(hostLeft, window.Left, 0.5);
                Assert.Equal(hostTop, window.Top, 0.5);
                Assert.Equal(hostWidth, window.ActualWidth, 0.5);
                Assert.Equal(hostHeight, window.ActualHeight, 0.5);
                Assert.InRange(expandedCardCenterX, expectedCenterX - 2.0, expectedCenterX + 2.0);

                window.SetNotchExpanded(false, animate: false);
                FlushDispatcher();

                Assert.False(vm.IsNotchExpanded);
                Assert.Equal(Visibility.Collapsed, window.NotchExpandedDrawer.Visibility);
                Assert.Equal(collapsedWidth, window.WidgetCard.ActualWidth, 1.5);
                Assert.Equal(collapsedHeight, window.WidgetCard.ActualHeight, 1.5);
                Assert.Equal(hostLeft, window.Left, 0.5);
                Assert.Equal(hostTop, window.Top, 0.5);
                Assert.Equal(hostWidth, window.ActualWidth, 0.5);
                Assert.Equal(hostHeight, window.ActualHeight, 0.5);
            }
            finally
            {
                window.Close();
                FlushDispatcher();
            }
        });
    }

    [Fact]
    public void MainWindow_NotchMode_AnimatedExpandAndCollapse_KeepsHostStationaryAndSettlesCleanly()
    {
        RunOnSta(() =>
        {
            var settings = new FakeSettingsService
            {
                CurrentSettings = new AppSettings
                {
                    DisplayMode = WidgetDisplayMode.Notch,
                    AlwaysOnTop = false
                }
            };
            var vm = CreateViewModel(settings);
            var window = new MainWindow(vm)
            {
                ShowActivated = false,
                Opacity = 0
            };

            try
            {
                window.Show();
                FlushDispatcher();

                double hostLeft = window.Left;
                double hostTop = window.Top;
                double hostWidth = window.ActualWidth;
                double hostHeight = window.ActualHeight;
                double restingCardWidth = window.WidgetCard.ActualWidth;
                double restingCardHeight = window.WidgetCard.ActualHeight;

                window.SetNotchExpanded(true, animate: true);
                PumpDispatcherFor(300);

                Assert.True(vm.IsNotchExpanded);
                Assert.Equal(Visibility.Visible, window.NotchExpandedDrawer.Visibility);
                Assert.True(window.WidgetCard.ActualWidth > restingCardWidth);
                Assert.True(window.WidgetCard.ActualHeight > restingCardHeight);
                Assert.Equal(hostLeft, window.Left, 0.5);
                Assert.Equal(hostTop, window.Top, 0.5);
                Assert.Equal(hostWidth, window.ActualWidth, 0.5);
                Assert.Equal(hostHeight, window.ActualHeight, 0.5);

                window.SetNotchExpanded(false, animate: true);
                PumpDispatcherFor(300);

                Assert.False(vm.IsNotchExpanded);
                Assert.Equal(Visibility.Collapsed, window.NotchExpandedDrawer.Visibility);
                Assert.Equal(restingCardWidth, window.WidgetCard.ActualWidth, 1.5);
                Assert.Equal(restingCardHeight, window.WidgetCard.ActualHeight, 1.5);
                Assert.Equal(hostLeft, window.Left, 0.5);
                Assert.Equal(hostTop, window.Top, 0.5);
                Assert.Equal(hostWidth, window.ActualWidth, 0.5);
                Assert.Equal(hostHeight, window.ActualHeight, 0.5);
            }
            finally
            {
                window.Close();
                FlushDispatcher();
            }
        });
    }

    [Fact]
    public void MainWindow_SwitchingFromNotchToFull_RestoresSavedCoordinatesAndMargin()
    {
        RunOnSta(() =>
        {
            var settings = new FakeSettingsService
            {
                CurrentSettings = new AppSettings
                {
                    DisplayMode = WidgetDisplayMode.Full,
                    WindowLeft = 320.0,
                    WindowTop = 180.0,
                    AlwaysOnTop = false
                }
            };
            var vm = CreateViewModel(settings);
            var window = new MainWindow(vm)
            {
                ShowActivated = false,
                Opacity = 0
            };

            try
            {
                window.Show();
                FlushDispatcher();

                double fullLeftBefore = window.Left;
                double fullTopBefore = window.Top;
                Assert.Equal(6.0, window.WidgetCard.Margin.Top);

                vm.SetDisplayMode(WidgetDisplayMode.Notch);
                FlushDispatcher();

                Assert.Equal(Visibility.Visible, window.NotchPanel.Visibility);
                Assert.Equal(0.0, window.WidgetCard.Margin.Top);

                vm.ToggleNotchMode();
                FlushDispatcher();

                Assert.Equal(Visibility.Visible, window.FullWidgetPanel.Visibility);
                Assert.Equal(6.0, window.WidgetCard.Margin.Top);
                Assert.Equal(fullLeftBefore, window.Left, 2.0);
                Assert.Equal(fullTopBefore, window.Top, 2.0);
            }
            finally
            {
                window.Close();
                FlushDispatcher();
            }
        });
    }

    [Fact]
    public void MainWindow_NotchMode_HorizontalOffset_MovesLeftAndRightAndClampsInsideMonitor()
    {
        RunOnSta(() =>
        {
            var settings = new FakeSettingsService
            {
                CurrentSettings = new AppSettings
                {
                    DisplayMode = WidgetDisplayMode.Notch,
                    AlwaysOnTop = false
                }
            };
            var vm = CreateViewModel(settings);
            var window = new MainWindow(vm)
            {
                ShowActivated = false,
                Opacity = 0
            };

            try
            {
                window.Show();
                FlushDispatcher();

                var wa = GetScreenWorkingAreaInDips(window);

                // Move near left side (offset 80 px from monitor left)
                window.SetNotchHorizontalOffset(80.0);
                FlushDispatcher();

                var cardOrigin = window.WidgetCard.TransformToAncestor(window).Transform(new System.Windows.Point(0, 0));
                double cardScreenLeft = window.Left + cardOrigin.X;
                Assert.Equal(wa.Left + 80.0, cardScreenLeft, 1.5);
                Assert.Equal(80.0, vm.GetSavedNotchOffsetX());

                // Expand and collapse at off-center position: stays off-center, does not snap to center
                window.SetNotchExpanded(true, animate: false);
                FlushDispatcher();
                var expandedOrigin = window.WidgetCard.TransformToAncestor(window).Transform(new System.Windows.Point(0, 0));
                double expandedScreenLeft = window.Left + expandedOrigin.X;
                Assert.True(window.WidgetCard.ActualWidth >= 300.0);
                Assert.True(expandedScreenLeft >= wa.Left - 0.5);
                Assert.True(expandedScreenLeft + window.WidgetCard.ActualWidth <= wa.Right + 0.5);

                window.SetNotchExpanded(false, animate: false);
                FlushDispatcher();
                var collapsedOrigin = window.WidgetCard.TransformToAncestor(window).Transform(new System.Windows.Point(0, 0));
                Assert.Equal(wa.Left + 80.0, window.Left + collapsedOrigin.X, 1.5);

                // Extreme right offset clamps cleanly inside monitor working area
                window.SetNotchHorizontalOffset(50000.0);
                FlushDispatcher();
                var rightOrigin = window.WidgetCard.TransformToAncestor(window).Transform(new System.Windows.Point(0, 0));
                double rightScreenLeft = window.Left + rightOrigin.X;
                Assert.Equal(wa.Right - window.WidgetCard.ActualWidth, rightScreenLeft, 2.0);

                // Reset back to center
                window.SetNotchHorizontalOffset(null);
                FlushDispatcher();
                var centeredOrigin = window.WidgetCard.TransformToAncestor(window).Transform(new System.Windows.Point(0, 0));
                double centeredCardCenterX = window.Left + centeredOrigin.X + (window.WidgetCard.ActualWidth / 2.0);
                Assert.Equal(wa.Left + (wa.Width / 2.0), centeredCardCenterX, 2.0);
            }
            finally
            {
                window.Close();
                FlushDispatcher();
            }
        });
    }

    private static Rect GetScreenWorkingAreaInDips(Window window)
    {
        var hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        var screen = hwnd != IntPtr.Zero ? Forms.Screen.FromHandle(hwnd) : Forms.Screen.PrimaryScreen!;
        var wa = screen!.WorkingArea;
        var source = PresentationSource.FromVisual(window);
        if (source?.CompositionTarget != null)
        {
            double dpiX = source.CompositionTarget.TransformToDevice.M11;
            double dpiY = source.CompositionTarget.TransformToDevice.M22;
            return new Rect(wa.Left / dpiX, wa.Top / dpiY, wa.Width / dpiX, wa.Height / dpiY);
        }
        return SystemParameters.WorkArea;
    }

    private static void RunOnSta(Action action)
    {
        Exception? threadException = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                threadException = ex;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (threadException != null)
        {
            throw threadException;
        }
    }

    private static void FlushDispatcher()
    {
        var frame = new System.Windows.Threading.DispatcherFrame();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(
            System.Windows.Threading.DispatcherPriority.Background,
            new System.Windows.Threading.DispatcherOperationCallback(_ =>
            {
                frame.Continue = false;
                return null;
            }),
            null);
        System.Windows.Threading.Dispatcher.PushFrame(frame);
    }

    private static void PumpDispatcherFor(int milliseconds)
    {
        var timer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(milliseconds)
        };
        var frame = new System.Windows.Threading.DispatcherFrame();
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        System.Windows.Threading.Dispatcher.PushFrame(frame);
    }
}
