using System.IO;
using System.Text.Json;
using System.Windows.Media;
using InternetMeter.Common;
using InternetMeter.Models;
using InternetMeter.Services;
using InternetMeter.ViewModels;
using Xunit;

namespace InternetMeter.Tests;

public class ThemeCustomizerTests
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
        public bool IsRunning => false;
        public NetworkHealthTelemetry? CurrentHealth => null;
#pragma warning disable CS0067
        public event Action<PingTelemetry>? LatencyUpdated;
        public event Action<NetworkHealthTelemetry>? HealthUpdated;
#pragma warning restore CS0067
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

    [Fact]
    public void ThemeTokens_EmeraldSky_ReturnsCorrectPaletteColorsAndFrozenBrushes()
    {
        var tokens = ThemeManager.GetTokens(ThemePalette.EmeraldSky);

        Assert.Equal("Emerald & Sky", tokens.Name);
        Assert.Equal("#10B981", tokens.DownloadColorHex);
        Assert.Equal("#38BDF8", tokens.UploadColorHex);
        Assert.True(tokens.DownloadBrush.IsFrozen);
        Assert.True(tokens.UploadBrush.IsFrozen);
        Assert.True(tokens.CardBackgroundBrush.IsFrozen);
        Assert.True(tokens.CardBorderBrush.IsFrozen);
        Assert.True(tokens.DownloadAreaBrush.IsFrozen);
        Assert.True(tokens.UploadAreaBrush.IsFrozen);
    }

    [Fact]
    public void ThemeTokens_CyberpunkNeon_ReturnsCorrectPaletteColors()
    {
        var tokens = ThemeManager.GetTokens(ThemePalette.CyberpunkNeon);

        Assert.Equal("Cyberpunk Neon", tokens.Name);
        Assert.Equal("#F43F5E", tokens.DownloadColorHex);
        Assert.Equal("#06B6D4", tokens.UploadColorHex);
        Assert.True(tokens.DownloadBrush.IsFrozen);
        Assert.True(tokens.UploadBrush.IsFrozen);
    }

    [Fact]
    public void ThemeTokens_MonochromeStealth_ReturnsCorrectPaletteColors()
    {
        var tokens = ThemeManager.GetTokens(ThemePalette.MonochromeStealth);

        Assert.Equal("Monochrome Stealth", tokens.Name);
        Assert.Equal("#F8FAFC", tokens.DownloadColorHex);
        Assert.Equal("#94A3B8", tokens.UploadColorHex);
        Assert.Equal("#64748B", tokens.TextSecondaryHex);
        Assert.True(tokens.DownloadBrush.IsFrozen);
        Assert.True(tokens.UploadBrush.IsFrozen);
    }

    [Fact]
    public void ThemeTokens_SolarAmber_ReturnsCorrectPaletteColors()
    {
        var tokens = ThemeManager.GetTokens(ThemePalette.SolarAmber);

        Assert.Equal("Solar Amber", tokens.Name);
        Assert.Equal("#F59E0B", tokens.DownloadColorHex);
        Assert.Equal("#EAB308", tokens.UploadColorHex);
        Assert.True(tokens.DownloadBrush.IsFrozen);
        Assert.True(tokens.UploadBrush.IsFrozen);
    }

    [Fact]
    public void ThemeTokens_Light_ReturnsCorrectDaylightColorsAndFrozenBrushes()
    {
        var tokens = ThemeManager.GetTokens(ThemePalette.Light);

        Assert.Equal("Light (Daylight)", tokens.Name);
        Assert.Equal("#F8FAFC", tokens.CardBackgroundHex);
        Assert.Equal("#0F172A", tokens.TextPrimaryHex);
        Assert.Equal("#059669", tokens.DownloadColorHex);
        Assert.Equal("#0284C7", tokens.UploadColorHex);
        Assert.True(tokens.CardBackgroundBrush.IsFrozen);
        Assert.True(tokens.TextPrimaryBrush.IsFrozen);
        Assert.True(tokens.SurfaceElevatedBrush.IsFrozen);
    }

    [Fact]
    public void AppSettings_SerializesAndDeserializes_ThemeAndScalingProperties()
    {
        var settings = new AppSettings
        {
            Theme = ThemePalette.CyberpunkNeon,
            UiScale = 1.25
        };

        var json = JsonSerializer.Serialize(settings);
        var deserialized = JsonSerializer.Deserialize<AppSettings>(json);

        Assert.NotNull(deserialized);
        Assert.Equal(ThemePalette.CyberpunkNeon, deserialized.Theme);
        Assert.Equal(1.25, deserialized.UiScale);
    }

    [Fact]
    public void MainViewModel_SetTheme_UpdatesThemeAndNotifiesProperties()
    {
        var fakeSettings = new FakeSettingsService
        {
            CurrentSettings = new AppSettings { Theme = ThemePalette.EmeraldSky }
        };

        var vm = new MainViewModel(
            new FakeNetworkService(),
            fakeSettings,
            new FakePingService(),
            new FakeAutoStartService(),
            new FakeProcessNetworkService());

        var notifiedProps = new List<string>();
        vm.PropertyChanged += (s, e) =>
        {
            if (e.PropertyName != null) notifiedProps.Add(e.PropertyName);
        };

        vm.SetTheme(ThemePalette.Light);

        Assert.Equal(ThemePalette.Light, vm.CurrentTheme);
        Assert.Equal(ThemePalette.Light, fakeSettings.CurrentSettings.Theme);
        Assert.Contains(nameof(vm.CurrentTheme), notifiedProps);
        Assert.Contains(nameof(vm.DownloadBrush), notifiedProps);
        Assert.Contains(nameof(vm.UploadBrush), notifiedProps);
        Assert.Contains(nameof(vm.CardBackgroundBrush), notifiedProps);
        Assert.Contains(nameof(vm.TextPrimaryBrush), notifiedProps);
        Assert.Contains(nameof(vm.SurfaceElevatedBrush), notifiedProps);
    }

    [Fact]
    public void MainViewModel_SetScale_ClampsBetweenBoundsAndTriggersEvent()
    {
        var fakeSettings = new FakeSettingsService
        {
            CurrentSettings = new AppSettings { UiScale = 1.0 }
        };

        var vm = new MainViewModel(
            new FakeNetworkService(),
            fakeSettings,
            new FakePingService(),
            new FakeAutoStartService(),
            new FakeProcessNetworkService());

        double? receivedScale = null;
        vm.UiScaleChanged += sc => receivedScale = sc;

        // Test 125% and 150% presets
        vm.SetScale(1.25);
        Assert.Equal(1.25, vm.UiScale);
        Assert.Equal(1.25, receivedScale);
        Assert.Equal(1.25, fakeSettings.CurrentSettings.UiScale);

        vm.SetScale(1.5);
        Assert.Equal(1.5, vm.UiScale);
        Assert.Equal(1.5, receivedScale);
        Assert.Equal(1.5, fakeSettings.CurrentSettings.UiScale);

        // Test lower bound clamping (0.70)
        vm.SetScale(0.30);
        Assert.Equal(0.70, vm.UiScale);
        Assert.Equal(0.70, fakeSettings.CurrentSettings.UiScale);

        // Test upper bound clamping (1.50)
        vm.SetScale(2.50);
        Assert.Equal(1.50, vm.UiScale);
        Assert.Equal(1.50, fakeSettings.CurrentSettings.UiScale);
    }

    [Fact]
    public void BandwidthAnalyticsAndUsageReport_FollowThemeChanges()
    {
        var analyticsVm = new BandwidthAnalyticsViewModel(
            new RollingHistoryService(),
            SpeedUnit.Mbps,
            ThemePalette.EmeraldSky);

        Assert.Equal("#090B12", analyticsVm.CurrentTokens.PlotBackgroundHex);

        analyticsVm.CurrentTheme = ThemePalette.Light;
        Assert.Equal("#F8FAFC", analyticsVm.CurrentTokens.CardBackgroundHex);
        Assert.Equal("#FFFFFF", analyticsVm.CurrentTokens.PlotBackgroundHex);
        Assert.Equal("#F1F5F9", analyticsVm.CurrentTokens.PanelBackgroundHex);

        Exception? staEx = null;
        string? initialBg = null;
        string? updatedBg = null;
        bool themePropertyNotified = false;

        var thread = new Thread(() =>
        {
            string tempJournal = Path.Combine(Path.GetTempPath(), $"report_theme_{Guid.NewGuid():N}.json");
            try
            {
                var journal = new TrafficJournalService(tempJournal);
                var win = new Views.UsageReportWindow(journal, SpeedUnit.Mbps, isKernelTrackingActive: true, theme: ThemePalette.Light);
                win.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(Views.UsageReportWindow.Theme))
                    {
                        themePropertyNotified = true;
                    }
                };
                initialBg = win.Theme.CardBackgroundHex;
                win.SetTheme(ThemePalette.SolarAmber);
                updatedBg = win.Theme.CardBackgroundHex;
                win.Close();
            }
            catch (Exception ex)
            {
                staEx = ex;
            }
            finally
            {
                if (File.Exists(tempJournal)) File.Delete(tempJournal);
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (staEx != null) throw staEx;

        Assert.Equal("#F8FAFC", initialBg);
        Assert.Equal("#14100D", updatedBg);
        Assert.True(themePropertyNotified);
    }

    [Fact]
    public void AboutWindow_FollowsThemeAndKernelTrackingStatus()
    {
        Exception? staEx = null;
        string? initialBg = null;
        string? updatedBg = null;
        string? initialSpec = null;
        string? updatedSpec = null;
        string? versionText = null;
        bool themeNotified = false;

        var thread = new Thread(() =>
        {
            try
            {
                var win = new Views.AboutWindow(ThemePalette.Light, isKernelTrackingActive: true);
                win.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(Views.AboutWindow.Theme))
                    {
                        themeNotified = true;
                    }
                };
                versionText = win.AppVersionText;
                initialBg = win.Theme.CardBackgroundHex;
                win.SetTheme(ThemePalette.CyberpunkNeon);
                updatedBg = win.Theme.CardBackgroundHex;
                win.Close();

                var details = new Views.AboutDetailsWindow(ThemePalette.Light, isKernelTrackingActive: true);
                initialSpec = details.TrackingSpecText;
                details.SetKernelTrackingActive(false);
                updatedSpec = details.TrackingSpecText;
                details.Close();
            }
            catch (Exception ex)
            {
                staEx = ex;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (staEx != null) throw staEx;

        Assert.Equal($"v{MainViewModel.CurrentVersion}", versionText);
        Assert.Equal("#F8FAFC", initialBg);
        Assert.Equal("#0B0C16", updatedBg);
        Assert.Equal("Kernel ETW Active (TCP/UDP, Admin)", initialSpec);
        Assert.Equal("Standard Mode (Restart as Admin for ETW)", updatedSpec);
        Assert.True(themeNotified);
    }

    [Fact]
    public void DataCapConfigWindow_FollowsThemeChanges()
    {
        Exception? staEx = null;
        string? initialBg = null;
        string? updatedBg = null;
        bool themeNotified = false;

        var thread = new Thread(() =>
        {
            string tempJournal = Path.Combine(Path.GetTempPath(), $"cap_journal_{Guid.NewGuid():N}.json");
            try
            {
                var settingsService = new FakeSettingsService();
                var journal = new TrafficJournalService(tempJournal);
                var dataCapService = new DataCapService(settingsService, journal);
                var win = new Views.DataCapConfigWindow(settingsService, dataCapService, ThemePalette.Light);
                if (win.DataContext is System.ComponentModel.INotifyPropertyChanged npc)
                {
                    npc.PropertyChanged += (_, e) =>
                    {
                        if (e.PropertyName == nameof(Views.DataCapConfigWindow.Theme))
                        {
                            themeNotified = true;
                        }
                    };
                }

                initialBg = win.Theme.CardBackgroundHex;
                win.SetTheme(ThemePalette.SolarAmber);
                updatedBg = win.Theme.CardBackgroundHex;
                win.Close();
            }
            catch (Exception ex)
            {
                staEx = ex;
            }
            finally
            {
                if (File.Exists(tempJournal)) File.Delete(tempJournal);
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (staEx != null) throw staEx;

        Assert.Equal("#F8FAFC", initialBg);
        Assert.Equal("#14100D", updatedBg);
        Assert.True(themeNotified);
    }

    [Fact]
    public void AdminPromptWindow_FollowsThemeChanges()
    {
        Exception? staEx = null;
        string? initialBg = null;
        string? updatedBg = null;
        bool themeNotified = false;

        var thread = new Thread(() =>
        {
            try
            {
                var win = new Views.AdminPromptWindow(ThemePalette.Light);
                win.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(Views.AdminPromptWindow.Theme))
                    {
                        themeNotified = true;
                    }
                };
                initialBg = win.Theme.CardBackgroundHex;
                win.SetTheme(ThemePalette.CyberpunkNeon);
                updatedBg = win.Theme.CardBackgroundHex;
                win.Close();
            }
            catch (Exception ex)
            {
                staEx = ex;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (staEx != null) throw staEx;

        Assert.Equal("#F8FAFC", initialBg);
        Assert.Equal("#0B0C16", updatedBg);
        Assert.True(themeNotified);
    }

    [Fact]
    public void MainViewModel_ContextMenuThemeBrushes_UpdateBetweenDarkAndLightThemes()
    {
        var vm = new MainViewModel(
            new FakeNetworkService(),
            new FakeSettingsService(),
            new FakePingService(),
            new FakeAutoStartService(),
            new FakeProcessNetworkService());

        vm.SetTheme(ThemePalette.Light);

        Assert.Equal(Color.FromRgb(0xF8, 0xFA, 0xFC), vm.CardBackgroundBrush.Color);
        Assert.Equal(Color.FromRgb(0xCB, 0xD5, 0xE1), vm.CardBorderBrush.Color);
        Assert.Equal(Color.FromRgb(0x0F, 0x17, 0x2A), vm.TextPrimaryBrush.Color);
        Assert.Equal(Color.FromRgb(0xDB, 0xEA, 0xFE), vm.CurrentTokens.RowSelectedBgBrush.Color);
        Assert.Equal(Color.FromRgb(0x0F, 0x17, 0x2A), vm.CurrentTokens.RowSelectedFgBrush.Color);
        Assert.Equal(Color.FromRgb(0xDC, 0xFC, 0xE7), vm.CurrentTokens.ActiveBadgeBgBrush.Color);
        Assert.Equal(Color.FromRgb(0x15, 0x80, 0x3D), vm.CurrentTokens.ActiveBadgeFgBrush.Color);

        vm.SetTheme(ThemePalette.SolarAmber);

        Assert.Equal(Color.FromRgb(0x14, 0x10, 0x0D), vm.CardBackgroundBrush.Color);
        Assert.Equal(Color.FromRgb(0x33, 0x22, 0x14), vm.CardBorderBrush.Color);
        Assert.Equal(Color.FromRgb(0xF8, 0xFA, 0xFC), vm.TextPrimaryBrush.Color);
    }

    [Fact]
    public void UsageReportWindow_SortToggle_UpdatesColumnIndicatorsAndRowOrder()
    {
        Exception? staEx = null;
        System.ComponentModel.ListSortDirection? initialTotalDir = null;
        System.ComponentModel.ListSortDirection? afterAppClickDir = null;
        System.ComponentModel.ListSortDirection? afterAppSecondClickDir = null;
        string? firstRowAfterAppAsc = null;
        string? firstRowAfterUptimeDesc = null;

        var thread = new Thread(() =>
        {
            string tempJournal = Path.Combine(Path.GetTempPath(), $"sort_journal_{Guid.NewGuid():N}.json");
            try
            {
                var journal = new TrafficJournalService(tempJournal);
                var now = DateTime.UtcNow;
                journal.RecordTraffic("zeta.exe", null, null, 900, 100, 0, 0, true, now.AddMinutes(-2));
                journal.RecordTraffic("alpha.exe", null, null, 200, 100, 0, 0, true, now.AddMinutes(-30));

                var win = new Views.UsageReportWindow(journal, SpeedUnit.Mbps, isKernelTrackingActive: true);
                var grid = win.FindName("RecordsGrid") as System.Windows.Controls.DataGrid;
                var reload = typeof(Views.UsageReportWindow).GetMethod("ReloadData", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var sorting = typeof(Views.UsageReportWindow).GetMethod("RecordsGrid_Sorting", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                Assert.NotNull(grid);
                Assert.NotNull(reload);
                Assert.NotNull(sorting);

                reload!.Invoke(win, null);
                var totalCol = grid!.Columns.Single(c => c.SortMemberPath == nameof(ProcessUsageRecord.CombinedBytes));
                var appCol = grid.Columns.Single(c => c.SortMemberPath == nameof(ProcessUsageRecord.ProcessName));
                var uptimeCol = grid.Columns.Single(c => c.SortMemberPath == nameof(ProcessUsageRecord.ActiveSeconds));
                initialTotalDir = totalCol.SortDirection;

                // Click Application -> Ascending first (alpha.exe)
                sorting!.Invoke(win, new object[] { grid, new System.Windows.Controls.DataGridSortingEventArgs(appCol) });
                afterAppClickDir = appCol.SortDirection;
                firstRowAfterAppAsc = ((IReadOnlyList<ProcessUsageRecord>)grid.ItemsSource)[0].ProcessName;

                // Click Application again -> Descending (zeta.exe)
                sorting.Invoke(win, new object[] { grid, new System.Windows.Controls.DataGridSortingEventArgs(appCol) });
                afterAppSecondClickDir = appCol.SortDirection;

                // Click Uptime -> Descending first (alpha.exe ran 30m vs zeta.exe 2m)
                sorting.Invoke(win, new object[] { grid, new System.Windows.Controls.DataGridSortingEventArgs(uptimeCol) });
                firstRowAfterUptimeDesc = ((IReadOnlyList<ProcessUsageRecord>)grid.ItemsSource)[0].ProcessName;

                win.Close();
            }
            catch (Exception ex)
            {
                staEx = ex;
            }
            finally
            {
                if (File.Exists(tempJournal)) File.Delete(tempJournal);
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (staEx != null) throw staEx;

        Assert.Equal(System.ComponentModel.ListSortDirection.Descending, initialTotalDir);
        Assert.Equal(System.ComponentModel.ListSortDirection.Ascending, afterAppClickDir);
        Assert.Equal(System.ComponentModel.ListSortDirection.Descending, afterAppSecondClickDir);
        Assert.Equal("alpha.exe", firstRowAfterAppAsc);
        Assert.Equal("alpha.exe", firstRowAfterUptimeDesc);
    }
}
