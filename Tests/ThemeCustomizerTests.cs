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
        Assert.Equal("#8494AB", tokens.TextSecondaryHex);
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

    [Fact]
    public void UsageReportWindow_YearTabAndKpiSummary_UpdatesSplitRatioAndDailyAverage()
    {
        Exception? staEx = null;
        string? totalVal = null;
        string? totalUnit = null;
        string? dlPct = null;
        string? ulPct = null;
        string? appsCount = null;
        System.Windows.Visibility yearAvgVis = System.Windows.Visibility.Collapsed;
        System.Windows.Visibility sessionAvgVis = System.Windows.Visibility.Visible;
        int rowCount = 0;

        var thread = new Thread(() =>
        {
            string tempJournal = Path.Combine(Path.GetTempPath(), $"year_report_{Guid.NewGuid():N}.json");
            try
            {
                string day10 = DateTime.UtcNow.AddDays(-10).ToString("yyyy-MM-dd");
                string day120 = DateTime.UtcNow.AddDays(-120).ToString("yyyy-MM-dd");
                long oneTb = 1024L * 1024 * 1024 * 1024;
                File.WriteAllText(
                    tempJournal,
                    $"{{\"Version\":1,\"Days\":{{" +
                    $"\"{day10}\":{{\"bigapp.exe\":{{\"Dl\":{oneTb},\"Ul\":0,\"ActiveSec\":3600}}}}," +
                    $"\"{day120}\":{{\"oldapp.exe\":{{\"Dl\":0,\"Ul\":{oneTb},\"ActiveSec\":7200}}}}" +
                    $"}}}}");

                var journal = new TrafficJournalService(tempJournal);
                var win = new Views.UsageReportWindow(journal, SpeedUnit.Mbps, isKernelTrackingActive: true);
                var tabYear = win.FindName("TabYearBtn") as System.Windows.Controls.Button;
                var tabSession = win.FindName("TabSessionBtn") as System.Windows.Controls.Button;
                var totalValTb = win.FindName("SummaryTotalValueText") as System.Windows.Controls.TextBlock;
                var totalUnitTb = win.FindName("SummaryTotalUnitText") as System.Windows.Controls.TextBlock;
                var dlPctTb = win.FindName("SummaryDlPercentText") as System.Windows.Controls.TextBlock;
                var ulPctTb = win.FindName("SummaryUlPercentText") as System.Windows.Controls.TextBlock;
                var appsTb = win.FindName("SummaryAppsTotalText") as System.Windows.Controls.TextBlock;
                var dlAvgTb = win.FindName("SummaryDlAvgText") as System.Windows.Controls.TextBlock;
                var grid = win.FindName("RecordsGrid") as System.Windows.Controls.DataGrid;

                Assert.NotNull(tabYear);
                Assert.NotNull(tabSession);
                Assert.NotNull(grid);

                tabYear!.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                totalVal = totalValTb!.Text;
                totalUnit = totalUnitTb!.Text;
                dlPct = dlPctTb!.Text;
                ulPct = ulPctTb!.Text;
                appsCount = appsTb!.Text;
                yearAvgVis = dlAvgTb!.Visibility;
                rowCount = ((IReadOnlyList<ProcessUsageRecord>)grid!.ItemsSource).Count;

                tabSession!.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                sessionAvgVis = dlAvgTb.Visibility;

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

        Assert.Equal("2.00", totalVal);
        Assert.Equal("TB", totalUnit);
        Assert.Equal("50.0%", dlPct);
        Assert.Equal("50.0%", ulPct);
        Assert.Equal("2", appsCount);
        Assert.Equal(2, rowCount);
        Assert.Equal(System.Windows.Visibility.Visible, yearAvgVis);
        Assert.Equal(System.Windows.Visibility.Collapsed, sessionAvgVis);
    }

    [Fact]
    public void UsageReportWindow_SelectedTabRetainsActiveVioletBrush_WhenKeyboardFocused()
    {
        Exception? staEx = null;
        string? sessionBorderHexInitial = null;
        string? yearBorderHexFocused = null;
        string? sessionBorderHexInactive = null;
        string? expectedActiveHex = null;
        bool yearWasKeyboardFocused = false;

        var thread = new Thread(() =>
        {
            string tempJournal = Path.Combine(Path.GetTempPath(), $"tab_focus_{Guid.NewGuid():N}.json");
            try
            {
                var journal = new TrafficJournalService(tempJournal);
                var win = new Views.UsageReportWindow(journal, SpeedUnit.Mbps, isKernelTrackingActive: true)
                {
                    ShowInTaskbar = false,
                    WindowStartupLocation = System.Windows.WindowStartupLocation.Manual,
                    Left = -32000,
                    Top = -32000
                };

                expectedActiveHex = win.Theme.TabActiveBgHex;
                win.Show();
                win.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);

                var tabSession = (System.Windows.Controls.Button)win.FindName("TabSessionBtn")!;
                var tabYear = (System.Windows.Controls.Button)win.FindName("TabYearBtn")!;
                tabSession.ApplyTemplate();
                tabYear.ApplyTemplate();

                tabSession.Focus();
                win.UpdateLayout();
                var sessionBd = (System.Windows.Controls.Border)tabSession.Template.FindName("bd", tabSession)!;
                sessionBorderHexInitial = (sessionBd.Background as System.Windows.Media.SolidColorBrush)?.Color.ToString();

                tabYear.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                tabYear.Focus();
                win.UpdateLayout();

                yearWasKeyboardFocused = tabYear.IsKeyboardFocused;
                var yearBd = (System.Windows.Controls.Border)tabYear.Template.FindName("bd", tabYear)!;
                yearBorderHexFocused = (yearBd.Background as System.Windows.Media.SolidColorBrush)?.Color.ToString();
                sessionBorderHexInactive = (sessionBd.Background as System.Windows.Media.SolidColorBrush)?.Color.ToString();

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

        string expectedArgb = ((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(expectedActiveHex!)!).ToString();
        Assert.Equal(expectedArgb, sessionBorderHexInitial);
        Assert.True(yearWasKeyboardFocused);
        Assert.Equal(expectedArgb, yearBorderHexFocused);
        Assert.Equal(System.Windows.Media.Colors.Transparent.ToString(), sessionBorderHexInactive);
    }

    [Fact]
    public void AllThemes_MeetWcagContrastForTextControlsAndStatusBadges()
    {
        foreach (ThemePalette palette in Enum.GetValues<ThemePalette>())
        {
            var t = ThemeManager.GetTokens(palette);
            string subtleEffective = CompositeOver(t.SurfaceSubtleHex, t.CardBackgroundHex);

            AssertContrastAtLeast(4.5, t.TextPrimaryHex, t.CardBackgroundHex, $"{palette} TextPrimary on CardBg");
            AssertContrastAtLeast(4.5, t.TextSecondaryHex, t.CardBackgroundHex, $"{palette} TextSecondary on CardBg");
            AssertContrastAtLeast(4.5, t.TextSecondaryHex, t.SurfaceElevatedHex, $"{palette} TextSecondary on SurfaceElevated");
            AssertContrastAtLeast(4.5, t.TextMutedHex, t.CardBackgroundHex, $"{palette} TextMuted on CardBg");
            AssertContrastAtLeast(4.5, t.TextMutedHex, t.SurfaceElevatedHex, $"{palette} TextMuted on SurfaceElevated");
            AssertContrastAtLeast(4.5, t.TextMutedHex, t.PanelBackgroundHex, $"{palette} TextMuted on PanelBg");
            AssertContrastAtLeast(4.5, t.TabActiveFgHex, t.TabActiveBgHex, $"{palette} TabActiveFg on TabActiveBg");
            AssertContrastAtLeast(4.5, t.PrimaryActionFgHex, t.PrimaryActionBgHex, $"{palette} PrimaryActionFg on PrimaryActionBg");
            AssertContrastAtLeast(4.5, t.UnitBadgeTextHex, subtleEffective, $"{palette} UnitBadgeText on SurfaceSubtle");
            AssertContrastAtLeast(4.5, t.ReadableDownloadHex ?? t.DownloadColorHex, t.SurfaceElevatedHex, $"{palette} ReadableDownload on SurfaceElevated");
            AssertContrastAtLeast(4.5, t.ReadableUploadHex ?? t.UploadColorHex, t.SurfaceElevatedHex, $"{palette} ReadableUpload on SurfaceElevated");

            string[] statusHexes =
            {
                t.StatusOptimalHex,
                t.StatusInfoHex,
                t.StatusGradeBHex,
                t.StatusWarningHex,
                t.StatusCriticalHex,
                t.StatusExceededHex,
                t.StatusOfflineHex
            };

            foreach (var statusHex in statusHexes)
            {
                AssertContrastAtLeast(4.5, statusHex, subtleEffective, $"{palette} {statusHex} on SurfaceSubtle");
                AssertContrastAtLeast(4.5, statusHex, t.TooltipBgHex, $"{palette} {statusHex} on TooltipBg");
            }
        }
    }

    [Fact]
    public void MainViewModel_StatusAndQuotaColors_AdaptBetweenLightAndDarkThemes()
    {
        var pingService = new PingService();
        var settings = new FakeSettingsService
        {
            CurrentSettings = new AppSettings { Theme = ThemePalette.Light }
        };
        var vm = new MainViewModel(
            new FakeNetworkService(),
            settings,
            pingService,
            new FakeAutoStartService(),
            new FakeProcessNetworkService());

        pingService.ProcessProbeResult(20, System.Net.NetworkInformation.IPStatus.Success, "1.1.1.1");

        Assert.Equal("#065F46", vm.LatencyColorHex);
        Assert.Equal("#065F46", vm.NetworkQualityGradeColorHex);

        vm.SetTheme(ThemePalette.EmeraldSky);

        Assert.Equal("#10B981", vm.LatencyColorHex);
        Assert.Equal("#10B981", vm.NetworkQualityGradeColorHex);
    }

    [Fact]
    public void MainWindow_InteractiveBadgesAndIconButtons_AreAccessibleButtons()
    {
        Exception? staEx = null;
        string? pingType = null;
        string? dataCapType = null;
        string? compactPingType = null;
        string? compactCapType = null;
        string? pingAutoName = null;
        string? dataCapAutoName = null;
        bool allFocusable = false;

        var thread = new Thread(() =>
        {
            try
            {
                var vm = new MainViewModel(
                    new FakeNetworkService(),
                    new FakeSettingsService(),
                    new FakePingService(),
                    new FakeAutoStartService(),
                    new FakeProcessNetworkService());

                var win = new MainWindow(vm)
                {
                    ShowActivated = false,
                    Opacity = 0,
                    Left = -10000,
                    Top = -10000
                };

                var pingBtn = win.FindName("PingBadgeBorder") as System.Windows.Controls.Button;
                var capBtn = win.FindName("DataCapPanel") as System.Windows.Controls.Button;
                var compactPingBtn = win.FindName("CompactPingBadgeBorder") as System.Windows.Controls.Button;
                var compactCapBtn = win.FindName("CompactDataCapBadge") as System.Windows.Controls.Button;

                pingType = pingBtn?.GetType().Name;
                dataCapType = capBtn?.GetType().Name;
                compactPingType = compactPingBtn?.GetType().Name;
                compactCapType = compactCapBtn?.GetType().Name;

                if (pingBtn != null && capBtn != null && compactPingBtn != null && compactCapBtn != null)
                {
                    pingAutoName = System.Windows.Automation.AutomationProperties.GetName(pingBtn);
                    dataCapAutoName = System.Windows.Automation.AutomationProperties.GetName(capBtn);
                    allFocusable = pingBtn.Focusable && capBtn.Focusable && compactPingBtn.Focusable && compactCapBtn.Focusable;
                }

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

        Assert.Equal("Button", pingType);
        Assert.Equal("Button", dataCapType);
        Assert.Equal("Button", compactPingType);
        Assert.Equal("Button", compactCapType);
        Assert.True(allFocusable);
        Assert.False(string.IsNullOrWhiteSpace(pingAutoName));
        Assert.False(string.IsNullOrWhiteSpace(dataCapAutoName));
    }

    [Fact]
    public void MainViewModel_ResetAllSavedData_ClearsHistoryAndRestoresDefaults()
    {
        var tempJournal = Path.Combine(Path.GetTempPath(), $"reset_journal_{Guid.NewGuid():N}.json");
        try
        {
            var journal = new TrafficJournalService(tempJournal);
            journal.RecordTraffic("testapp.exe", null, null, 2048, 512, 0, 0, true);
            journal.SaveHistory();

            var settings = new FakeSettingsService
            {
                CurrentSettings = new AppSettings
                {
                    Theme = ThemePalette.CyberpunkNeon,
                    UiScale = 1.5,
                    IsCompactMode = true,
                    DataCapEnabled = true,
                    DataCapGigabytes = 500
                }
            };
            var processService = new FakeProcessNetworkService { Journal = journal };
            var rolling = new RollingHistoryService();
            rolling.RecordSample(DateTime.Now, 1000, 500, "testapp.exe", 1500);

            var vm = new MainViewModel(
                new FakeNetworkService(),
                settings,
                new FakePingService(),
                new FakeAutoStartService(),
                processService,
                rolling);

            vm.ResetAllSavedData();

            Assert.Equal(ThemePalette.EmeraldSky, vm.CurrentTheme);
            Assert.Equal(1.0, vm.UiScale);
            Assert.False(vm.IsCompactMode);
            Assert.False(vm.IsDataCapEnabled);
            Assert.Equal(100.0, vm.DataCapGigabytes);
            Assert.Empty(journal.GetRecords(TrafficTimeframe.Today, SpeedUnit.Mbps));
            Assert.False(File.Exists(tempJournal));
            Assert.Equal(0, rolling.Count);
        }
        finally
        {
            if (File.Exists(tempJournal)) File.Delete(tempJournal);
        }
    }

    private static void AssertContrastAtLeast(double minRatio, string fgHex, string bgHex, string label)
    {
        double ratio = ComputeContrastRatio(fgHex, bgHex);
        Assert.True(ratio >= minRatio, $"{label} ({fgHex} on {bgHex}) contrast was {ratio:F2}:1 (< {minRatio:F1}:1)");
    }

    private static double ComputeContrastRatio(string fgHex, string bgHex)
    {
        double l1 = RelativeLuminance((Color)ColorConverter.ConvertFromString(fgHex));
        double l2 = RelativeLuminance((Color)ColorConverter.ConvertFromString(bgHex));
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
    }

    private static string CompositeOver(string overlayHex, string baseHex)
    {
        var fg = (Color)ColorConverter.ConvertFromString(overlayHex);
        var bg = (Color)ColorConverter.ConvertFromString(baseHex);
        double a = fg.A / 255.0;
        byte r = (byte)Math.Round(fg.R * a + bg.R * (1.0 - a));
        byte g = (byte)Math.Round(fg.G * a + bg.G * (1.0 - a));
        byte b = (byte)Math.Round(fg.B * a + bg.B * (1.0 - a));
        return $"#{r:X2}{g:X2}{b:X2}";
    }

    private static double RelativeLuminance(Color c)
    {
        static double Channel(byte v)
        {
            double s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }
}
