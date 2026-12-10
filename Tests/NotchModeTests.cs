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

    [Theory]
    [InlineData(0.0, 1.0, false)]
    [InlineData(48.0, 1.0, false)]
    [InlineData(49.0, 1.0, true)]
    [InlineData(60.0, 1.25, false)]
    [InlineData(61.0, 1.25, true)]
    public void ShouldDetachNotchToCompact_EvaluatesTopZoneBoundary(double offsetFromTop, double scale, bool expected)
    {
        var workArea = new Rect(0, 0, 1920, 1040);
        bool actual = MainWindow.ShouldDetachNotchToCompact(workArea.Top + offsetFromTop, workArea, scale);
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(-10.0, 1.0, true)]
    [InlineData(0.0, 1.0, true)]
    [InlineData(4.0, 1.0, true)]
    [InlineData(8.0, 1.0, false)]
    [InlineData(30.0, 1.0, false)]
    [InlineData(5.0, 1.25, true)]
    public void ShouldDockToNotch_EvaluatesTopEdgeBoundary(double offsetFromTop, double scale, bool expected)
    {
        var workArea = new Rect(0, 0, 1920, 1040);
        bool actual = MainWindow.ShouldDockToNotch(workArea.Top + offsetFromTop, workArea, scale);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void MainWindow_NotchDropBelowTopZone_DetachesToCompactRibbonAtDroppedPosition()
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
                string? deviceName = GetScreenDeviceName(window);

                // Drop within top zone -> stays in Notch Mode
                bool detachedTop = window.HandleNotchDropAt(wa.Left + 300.0, wa.Top + 20.0, wa.Left + 360.0, wa, deviceName);
                FlushDispatcher();
                Assert.False(detachedTop);
                Assert.Equal(WidgetDisplayMode.Notch, vm.DisplayMode);

                // Drop below top zone -> switches to Compact Ribbon at dropped coordinates
                double dropLeft = wa.Left + 260.0;
                double dropTop = wa.Top + 180.0;
                bool detached = window.HandleNotchDropAt(dropLeft, dropTop, dropLeft + 65.0, wa, deviceName);
                FlushDispatcher();

                Assert.True(detached);
                Assert.Equal(WidgetDisplayMode.CompactRibbon, vm.DisplayMode);
                Assert.True(vm.IsCompactMode);
                Assert.False(vm.IsNotchMode);
                Assert.Equal(Visibility.Visible, window.CompactRibbonPanel.Visibility);
                Assert.Equal(Visibility.Collapsed, window.NotchPanel.Visibility);
                Assert.Equal(dropLeft, window.Left, 1.5);
                Assert.Equal(dropTop, window.Top, 1.5);
                Assert.Equal(window.Left, settings.CurrentSettings.CompactLeft);
                Assert.Equal(window.Top, settings.CurrentSettings.CompactTop);
            }
            finally
            {
                window.Close();
                FlushDispatcher();
            }
        });
    }

    [Fact]
    public void MainWindow_CompactDropAtTopEdge_DocksIntoNotchModePreservingHorizontalSpot()
    {
        RunOnSta(() =>
        {
            var settings = new FakeSettingsService
            {
                CurrentSettings = new AppSettings
                {
                    DisplayMode = WidgetDisplayMode.CompactRibbon,
                    CompactLeft = 400.0,
                    CompactTop = 200.0,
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
                string? deviceName = GetScreenDeviceName(window);
                double compactWidth = window.ActualWidth;

                // Drop below top dock threshold -> stays Compact Ribbon
                bool dockedAt12 = window.HandleFloatingDropAt(wa.Left + 400.0, wa.Top + 12.0, compactWidth, wa, deviceName);
                FlushDispatcher();
                Assert.False(dockedAt12);
                Assert.Equal(WidgetDisplayMode.CompactRibbon, vm.DisplayMode);

                // Push flush against top edge -> snaps into Notch Mode near dropped horizontal spot
                double dropX = wa.Left + 420.0;
                bool dockedAtTop = window.HandleFloatingDropAt(dropX, wa.Top + 2.0, compactWidth, wa, deviceName);
                FlushDispatcher();

                Assert.True(dockedAtTop);
                Assert.Equal(WidgetDisplayMode.Notch, vm.DisplayMode);
                Assert.True(vm.IsNotchMode);
                Assert.Equal(Visibility.Visible, window.NotchPanel.Visibility);
                Assert.Equal(Visibility.Collapsed, window.CompactRibbonPanel.Visibility);
                Assert.InRange(window.Top, wa.Top - 1.0, wa.Top + 1.0);
                Assert.NotNull(vm.GetSavedNotchOffsetX());

                var cardOrigin = window.WidgetCard.TransformToAncestor(window).Transform(new System.Windows.Point(0, 0));
                double notchCenterX = window.Left + cardOrigin.X + (window.WidgetCard.ActualWidth / 2.0);
                double expectedCenterX = dropX + (compactWidth / 2.0);
                Assert.Equal(expectedCenterX, notchCenterX, 2.0);
            }
            finally
            {
                window.Close();
                FlushDispatcher();
            }
        });
    }

    [Fact]
    public void MainWindow_NotchDragPreview_ShowsCompactRibbonBelowThresholdAndRevertsAbove()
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
                window.SetNotchExpanded(true, animate: false);
                FlushDispatcher();
                Assert.True(vm.IsNotchExpanded);

                // Above detach threshold -> remains Notch preview
                window.UpdateNotchDragPreviewAt(wa.Left + 300.0, wa.Top + 20.0, wa.Left + 365.0, wa);
                FlushDispatcher();
                Assert.False(vm.IsNotchDragCompactPreview);
                Assert.Equal(Visibility.Visible, window.NotchPanel.Visibility);
                Assert.Equal(Visibility.Collapsed, window.CompactRibbonPanel.Visibility);

                // Cross below detach threshold -> live Compact Ribbon preview & collapses drawer
                window.UpdateNotchDragPreviewAt(wa.Left + 300.0, wa.Top + 90.0, wa.Left + 365.0, wa);
                FlushDispatcher();
                Assert.True(vm.IsNotchDragCompactPreview);
                Assert.False(vm.IsNotchExpanded);
                Assert.Equal(WidgetDisplayMode.Notch, vm.DisplayMode);
                Assert.Equal(Visibility.Visible, window.CompactRibbonPanel.Visibility);
                Assert.Equal(Visibility.Collapsed, window.NotchPanel.Visibility);
                Assert.Equal(new CornerRadius(10), window.WidgetCard.CornerRadius);
                Assert.Equal(new Thickness(1), window.WidgetCard.BorderThickness);
                Assert.Equal(new Thickness(6, 4, 6, 4), window.WidgetCard.Padding);

                // Move back into top zone before releasing -> reverts live to Notch preview
                window.UpdateNotchDragPreviewAt(wa.Left + 300.0, wa.Top + 15.0, wa.Left + 365.0, wa);
                FlushDispatcher();
                Assert.False(vm.IsNotchDragCompactPreview);
                Assert.Equal(Visibility.Visible, window.NotchPanel.Visibility);
                Assert.Equal(Visibility.Collapsed, window.CompactRibbonPanel.Visibility);
                Assert.Equal(new CornerRadius(0, 0, 15, 15), window.WidgetCard.CornerRadius);
            }
            finally
            {
                window.Close();
                FlushDispatcher();
            }
        });
    }

    [Fact]
    public void MainWindow_CompactDragPreview_MorphsToNotchSilhouetteAtTopEdge()
    {
        RunOnSta(() =>
        {
            var settings = new FakeSettingsService
            {
                CurrentSettings = new AppSettings
                {
                    DisplayMode = WidgetDisplayMode.CompactRibbon,
                    CompactLeft = 400.0,
                    CompactTop = 200.0,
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
                double compactWidth = window.ActualWidth;

                window.UpdateFloatingDragPreviewAt(wa.Left + 400.0, wa.Top + 25.0, compactWidth, wa);
                FlushDispatcher();
                Assert.False(vm.IsFloatingDragNotchPreview);
                Assert.Equal(new CornerRadius(10), window.WidgetCard.CornerRadius);
                Assert.Equal(new Thickness(1), window.WidgetCard.BorderThickness);

                window.UpdateFloatingDragPreviewAt(wa.Left + 400.0, wa.Top + 2.0, compactWidth, wa);
                FlushDispatcher();
                Assert.True(vm.IsFloatingDragNotchPreview);
                Assert.Equal(WidgetDisplayMode.CompactRibbon, vm.DisplayMode);
                Assert.Equal(new CornerRadius(0, 0, 15, 15), window.WidgetCard.CornerRadius);
                Assert.Equal(new Thickness(1, 0, 1, 1), window.WidgetCard.BorderThickness);

                window.UpdateFloatingDragPreviewAt(wa.Left + 400.0, wa.Top + 20.0, compactWidth, wa);
                FlushDispatcher();
                Assert.False(vm.IsFloatingDragNotchPreview);
                Assert.Equal(new CornerRadius(10), window.WidgetCard.CornerRadius);
            }
            finally
            {
                window.Close();
                FlushDispatcher();
            }
        });
    }

    [Fact]
    public void MainWindow_FullWidget_TopEdgePreviewAndDrop_DocksIntoNotchMode()
    {
        RunOnSta(() =>
        {
            var settings = new FakeSettingsService
            {
                CurrentSettings = new AppSettings
                {
                    DisplayMode = WidgetDisplayMode.Full,
                    WindowLeft = 500.0,
                    WindowTop = 200.0,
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
                string? deviceName = GetScreenDeviceName(window);
                double fullWidth = window.ActualWidth;

                // Top-corner parking (Top = wa.Top + 8) keeps Full Widget without previewing Notch dock
                window.UpdateFloatingDragPreviewAt(wa.Left + 500.0, wa.Top + 8.0, fullWidth, wa);
                FlushDispatcher();
                Assert.False(vm.IsFloatingDragNotchPreview);
                Assert.False(window.HandleFloatingDropAt(wa.Left + 500.0, wa.Top + 8.0, fullWidth, wa, deviceName));
                Assert.Equal(WidgetDisplayMode.Full, vm.DisplayMode);

                // Push Full Widget flush against top edge -> previews Notch silhouette, then docks on release
                double dropX = wa.Left + 520.0;
                window.UpdateFloatingDragPreviewAt(dropX, wa.Top + 2.0, fullWidth, wa);
                FlushDispatcher();
                Assert.True(vm.IsFloatingDragNotchPreview);
                Assert.Equal(new CornerRadius(0, 0, 15, 15), window.WidgetCard.CornerRadius);
                Assert.Equal(new Thickness(1, 0, 1, 1), window.WidgetCard.BorderThickness);

                bool docked = window.HandleFloatingDropAt(dropX, wa.Top + 2.0, fullWidth, wa, deviceName);
                FlushDispatcher();

                Assert.True(docked);
                Assert.Equal(WidgetDisplayMode.Notch, vm.DisplayMode);
                Assert.True(vm.IsNotchMode);
                Assert.Equal(Visibility.Visible, window.NotchPanel.Visibility);
                Assert.Equal(Visibility.Collapsed, window.FullWidgetPanel.Visibility);
                Assert.InRange(window.Top, wa.Top - 1.0, wa.Top + 1.0);

                var cardOrigin = window.WidgetCard.TransformToAncestor(window).Transform(new System.Windows.Point(0, 0));
                double notchCenterX = window.Left + cardOrigin.X + (window.WidgetCard.ActualWidth / 2.0);
                Assert.Equal(dropX + (fullWidth / 2.0), notchCenterX, 2.0);
            }
            finally
            {
                window.Close();
                FlushDispatcher();
            }
        });
    }

    [Fact]
    public void ShowFooterToggle_HidesSessionStatsTextInExpandedNotch_WhileKeepingActionButtonsVisible()
    {
        RunOnSta(() =>
        {
            var settings = new FakeSettingsService
            {
                CurrentSettings = new AppSettings
                {
                    DisplayMode = WidgetDisplayMode.Notch,
                    ShowFooter = true,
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
                window.SetNotchExpanded(true, animate: false);
                FlushDispatcher();

                Assert.Equal(Visibility.Visible, window.NotchSessionStatsText.Visibility);
                Assert.Equal(Visibility.Visible, window.NotchQuickActionsPanel.Visibility);

                vm.ShowFooter = false;
                FlushDispatcher();

                Assert.Equal(Visibility.Collapsed, window.NotchSessionStatsText.Visibility);
                Assert.Equal(Visibility.Visible, window.NotchQuickActionsPanel.Visibility);
            }
            finally
            {
                window.Close();
                FlushDispatcher();
            }
        });
    }

    private static string? GetScreenDeviceName(Window window)
    {
        var hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        var screen = hwnd != IntPtr.Zero ? Forms.Screen.FromHandle(hwnd) : Forms.Screen.PrimaryScreen;
        return screen?.DeviceName;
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
