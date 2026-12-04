using System.IO;
using System.Text.RegularExpressions;
using InternetMeter.Common;
using InternetMeter.Models;
using InternetMeter.Services;
using InternetMeter.ViewModels;
using Xunit;

namespace InternetMeter.Tests;

public class RollingHistoryServiceTests
{
    [Fact]
    public void RollingHistoryService_StoresAndRetrieves_WithinCapacity()
    {
        var service = new RollingHistoryService(capacity: 100);
        var baseTime = new DateTime(2026, 10, 29, 12, 0, 0);

        for (int i = 0; i < 50; i++)
        {
            service.RecordSample(
                timestamp: baseTime.AddSeconds(i),
                downloadSpeedBytes: (i + 1) * 1024 * 1024,
                uploadSpeedBytes: (i + 1) * 512 * 1024,
                topProcessName: i % 2 == 0 ? "brave.exe" : "code.exe",
                topProcessSpeedBytes: (i + 1) * 1024 * 1024);
        }

        Assert.Equal(50, service.Count);
        var all = service.GetAllSamples();
        Assert.Equal(50, all.Count);
        Assert.Equal(baseTime, all[0].Timestamp);
        Assert.Equal(baseTime.AddSeconds(49), all[49].Timestamp);
        Assert.Equal(50 * 1024 * 1024, all[49].DownloadSpeedBytes);
    }

    [Fact]
    public void RollingHistoryService_OverwritesOldest_WhenExceedingCapacity()
    {
        var service = new RollingHistoryService(capacity: 5);
        var baseTime = new DateTime(2026, 10, 29, 12, 0, 0);

        // Record 8 samples in a 5-capacity buffer
        for (int i = 0; i < 8; i++)
        {
            service.RecordSample(
                timestamp: baseTime.AddSeconds(i),
                downloadSpeedBytes: i * 1000,
                uploadSpeedBytes: i * 500,
                topProcessName: "test.exe",
                topProcessSpeedBytes: i * 1000);
        }

        Assert.Equal(5, service.Count);
        var all = service.GetAllSamples();
        Assert.Equal(5, all.Count);

        // Samples 0, 1, 2 were overwritten; should contain 3, 4, 5, 6, 7
        Assert.Equal(baseTime.AddSeconds(3), all[0].Timestamp);
        Assert.Equal(3000, all[0].DownloadSpeedBytes);
        Assert.Equal(baseTime.AddSeconds(7), all[4].Timestamp);
        Assert.Equal(7000, all[4].DownloadSpeedBytes);
    }

    [Fact]
    public void RollingHistoryService_GetSamples_SlicesByDuration()
    {
        var service = new RollingHistoryService(capacity: 3600);
        var baseTime = new DateTime(2026, 10, 29, 12, 0, 0);

        for (int i = 0; i < 1800; i++) // 30 minutes of 1Hz samples
        {
            service.RecordSample(
                timestamp: baseTime.AddSeconds(i),
                downloadSpeedBytes: 1024 * 1024,
                uploadSpeedBytes: 512 * 1024,
                topProcessName: "app.exe",
                topProcessSpeedBytes: 1024 * 1024);
        }

        var slice15m = service.GetSamples(TimeSpan.FromMinutes(15));
        Assert.Equal(900, slice15m.Count);

        var slice30m = service.GetSamples(TimeSpan.FromMinutes(30));
        Assert.Equal(1800, slice30m.Count);

        var slice60m = service.GetSamples(TimeSpan.FromMinutes(60));
        Assert.Equal(1800, slice60m.Count); // only 1800 recorded so far
    }

    [Fact]
    public void RollingHistoryService_Clear_ResetsCountAndSamples()
    {
        var service = new RollingHistoryService(capacity: 10);
        service.RecordSample(DateTime.Now, 100, 100, "app", 100);
        service.RecordSample(DateTime.Now, 200, 200, "app", 200);
        Assert.Equal(2, service.Count);

        service.Clear();
        Assert.Equal(0, service.Count);
        Assert.Empty(service.GetAllSamples());
    }

    [Fact]
    public void BandwidthAnalyticsViewModel_CalculatesPeakAndAverageAccurately()
    {
        var history = new RollingHistoryService(capacity: 100);
        var baseTime = new DateTime(2026, 10, 29, 14, 0, 0);

        history.RecordSample(baseTime.AddSeconds(0), 10 * 1024 * 1024, 2 * 1024 * 1024, "browser.exe", 10 * 1024 * 1024);
        history.RecordSample(baseTime.AddSeconds(1), 50 * 1024 * 1024, 5 * 1024 * 1024, "game_download.exe", 50 * 1024 * 1024); // peak DL
        history.RecordSample(baseTime.AddSeconds(2), 20 * 1024 * 1024, 30 * 1024 * 1024, "backup.exe", 30 * 1024 * 1024); // peak UL

        var vm = new BandwidthAnalyticsViewModel(history, SpeedUnit.MBps, ThemePalette.CyberpunkNeon);

        Assert.Equal(3, vm.CurrentSamples.Count);
        Assert.Contains("50.00 MB/s", vm.PeakDownloadText);
        Assert.Contains("game_download.exe", vm.PeakDownloadSubtext);
        Assert.Contains("30.00 MB/s", vm.PeakUploadText);
        Assert.Contains("backup.exe", vm.PeakUploadSubtext);
        Assert.Equal("Cyberpunk Neon", vm.CurrentTokens.Name);
    }

    [Fact]
    public void BandwidthAnalyticsViewModel_GeneratesValidCsvContent()
    {
        var history = new RollingHistoryService(capacity: 10);
        var sampleTime = new DateTime(2026, 10, 29, 12, 30, 0, DateTimeKind.Utc);
        history.RecordSample(sampleTime, 1048576, 524288, "test_client.exe", 1048576);

        var vm = new BandwidthAnalyticsViewModel(history, SpeedUnit.MBps, ThemePalette.EmeraldSky);
        string csv = vm.GenerateCsvContent();

        Assert.Contains("Timestamp,IsoUtcTime,DownloadBytesPerSec,UploadBytesPerSec,DownloadFormatted,UploadFormatted,TopProcess,TopProcessBytesPerSec", csv);
        Assert.Contains("1048576", csv);
        Assert.Contains("524288", csv);
        Assert.Contains("test_client.exe", csv);
    }

    [Fact]
    public void CalculateNiceYMax_ProducesCleanCeilings()
    {
        // 500 KB/s (< 1MB/s floor) -> 1 MB/s
        Assert.Equal(1024 * 1024, BandwidthAnalyticsViewModel.CalculateNiceYMax(500 * 1024));

        // 8 MB/s -> 10 MB/s
        Assert.Equal(10.0 * 1024 * 1024, BandwidthAnalyticsViewModel.CalculateNiceYMax(8 * 1024 * 1024));

        // 18 MB/s -> 25 MB/s
        Assert.Equal(25.0 * 1024 * 1024, BandwidthAnalyticsViewModel.CalculateNiceYMax(18 * 1024 * 1024));

        // 84 MB/s -> 100 MB/s
        Assert.Equal(100.0 * 1024 * 1024, BandwidthAnalyticsViewModel.CalculateNiceYMax(84 * 1024 * 1024));

        // 350 MB/s -> 500 MB/s
        Assert.Equal(500.0 * 1024 * 1024, BandwidthAnalyticsViewModel.CalculateNiceYMax(350 * 1024 * 1024));
    }

    [Fact]
    public void BandwidthAnalyticsViewModel_AutoRefreshesOnSampleRecorded_AndUnsubscribesOnDispose()
    {
        var history = new RollingHistoryService(capacity: 100);
        var baseTime = new DateTime(2026, 12, 4, 9, 0, 0);
        history.RecordSample(baseTime, 1024 * 1024, 512 * 1024, "app1.exe", 1024 * 1024);

        var vm = new BandwidthAnalyticsViewModel(history, SpeedUnit.MBps, ThemePalette.EmeraldSky);
        int redrawCount = 0;
        vm.RequestRedraw += () => redrawCount++;

        Assert.Single(vm.CurrentSamples);

        // Record second sample -> live refresh fires
        history.RecordSample(baseTime.AddSeconds(1), 5 * 1024 * 1024, 1024 * 1024, "app2.exe", 5 * 1024 * 1024);

        Assert.Equal(2, vm.CurrentSamples.Count);
        Assert.Equal(1, redrawCount);
        Assert.Contains("5.00 MB/s", vm.PeakDownloadText);

        // Dispose -> stops reacting to new samples
        vm.Dispose();
        history.RecordSample(baseTime.AddSeconds(2), 10 * 1024 * 1024, 2 * 1024 * 1024, "app3.exe", 10 * 1024 * 1024);

        Assert.Equal(2, vm.CurrentSamples.Count);
        Assert.Equal(1, redrawCount);
    }

    [Fact]
    public void BandwidthAnalyticsViewModel_TimeAlignedX_PositionsPartialWindowAndEmptyRegion()
    {
        var history = new RollingHistoryService(capacity: 3600);
        var baseTime = new DateTime(2026, 12, 4, 9, 0, 0);

        for (int i = 0; i < 60; i++)
        {
            history.RecordSample(baseTime.AddSeconds(i), (i + 1) * 1024, 512, "app.exe", (i + 1) * 1024);
        }

        using var vm = new BandwidthAnalyticsViewModel(history, SpeedUnit.Mbps, ThemePalette.EmeraldSky);
        vm.SetTimeframe(TimeSpan.FromMinutes(30));

        var first = vm.CurrentSamples[0];
        var mid = vm.CurrentSamples[30];
        var last = vm.CurrentSamples[^1];

        double firstX = vm.GetSampleNormalizedX(first);
        double lastX = vm.GetSampleNormalizedX(last);

        // 59s span in a 1800s window sits near the right (~0.967 to 1.0)
        Assert.InRange(firstX, 0.96, 0.98);
        Assert.Equal(1.0, lastX, 4);

        // Unrecorded left region returns null rather than snapping across the empty gap
        Assert.Null(vm.GetSampleAt(0.10));
        Assert.Equal(last, vm.GetSampleAt(1.0));
        Assert.Equal(mid, vm.GetSampleAt(vm.GetSampleNormalizedX(mid)));
        Assert.Contains("59s recorded", vm.SampleCountText);
    }

    [Fact]
    public void BandwidthAnalyticsWindow_HoverTooltipShowsUnits_AndRespondsToSetUnit()
    {
        Exception? staEx = null;
        string? dlTooltipMbps = null;
        string? appTooltipMbps = null;
        string? dlTooltipKbps = null;

        var thread = new Thread(() =>
        {
            try
            {
                var history = new RollingHistoryService(capacity: 100);
                var now = new DateTime(2026, 12, 4, 9, 5, 0);
                history.RecordSample(now.AddSeconds(-1), 1000, 200, "idle.exe", 200);
                history.RecordSample(now, 125_000, 250_000, "small_app.exe", 300); // 1.00 Mbps DL, tiny top app (< 0.01 Mbps)

                var vm = new BandwidthAnalyticsViewModel(history, SpeedUnit.Mbps, ThemePalette.EmeraldSky);
                var win = new Views.BandwidthAnalyticsWindow(vm)
                {
                    Width = 780,
                    Height = 540,
                    ShowActivated = false,
                    Opacity = 0,
                    Left = -10000,
                    Top = -10000
                };
                win.Show();
                win.UpdateLayout();

                var hoverMethod = typeof(Views.BandwidthAnalyticsWindow).GetMethod(
                    "UpdateHoverOverlay",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var dlText = win.FindName("TooltipDlText") as System.Windows.Controls.TextBlock;
                var appText = win.FindName("TooltipAppText") as System.Windows.Controls.TextBlock;

                Assert.NotNull(hoverMethod);
                Assert.NotNull(dlText);
                Assert.NotNull(appText);

                hoverMethod!.Invoke(win, new object[] { 1.0 });
                dlTooltipMbps = dlText!.Text;
                appTooltipMbps = appText!.Text;

                win.SetUnit(SpeedUnit.KBps);
                hoverMethod.Invoke(win, new object[] { 1.0 });
                dlTooltipKbps = dlText.Text;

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

        Assert.Contains("Mbps", dlTooltipMbps);
        Assert.Contains("KB/s", appTooltipMbps);
        Assert.Contains("KB/s", dlTooltipKbps);
    }

    [Fact]
    public void RollingHistoryService_PersistsAndReloads_PrunesOlderThan24h_AndClearDeletesFile()
    {
        string tempTimeline = Path.Combine(Path.GetTempPath(), $"timeline_test_{Guid.NewGuid():N}.bin");
        try
        {
            var now = DateTime.Now;
            var service = new RollingHistoryService(capacity: 100, enablePersistence: true, customFilePath: tempTimeline);
            service.RecordSample(now.AddHours(-26), 999, 888, "stale.exe", 999);
            service.RecordSample(now.AddHours(-12), 1024 * 1024, 512 * 1024, "browser.exe", 1024 * 1024);
            service.RecordSample(now.AddMinutes(-30), 2048, 1024, null, 0);
            service.RecordSample(now, 4096, 2048, "code.exe", 4096);
            service.Save();

            Assert.True(File.Exists(tempTimeline));

            var reloaded = new RollingHistoryService(capacity: 100, enablePersistence: true, customFilePath: tempTimeline);
            var samples = reloaded.GetAllSamples();

            Assert.Equal(3, samples.Count);
            Assert.Equal("browser.exe", samples[0].TopProcessName);
            Assert.Equal(1024 * 1024, samples[0].DownloadSpeedBytes);
            Assert.Null(samples[1].TopProcessName);
            Assert.Equal("code.exe", samples[2].TopProcessName);

            reloaded.Clear();
            Assert.Equal(0, reloaded.Count);
            Assert.False(File.Exists(tempTimeline));
        }
        finally
        {
            if (File.Exists(tempTimeline)) File.Delete(tempTimeline);
        }
    }

    [Fact]
    public void RollingHistoryService_GetSamples_AndViewModel_HandleOfflineGapsAndExtendedTabs()
    {
        var history = new RollingHistoryService();
        Assert.Equal(86400, history.Capacity);

        var morning = new DateTime(2026, 12, 4, 8, 0, 0);
        for (int i = 0; i < 60; i++)
        {
            history.RecordSample(morning.AddSeconds(i), 100_000, 50_000, "morning.exe", 100_000);
        }

        // 4-hour offline gap
        var afternoon = morning.AddHours(4);
        for (int i = 0; i < 60; i++)
        {
            history.RecordSample(afternoon.AddSeconds(i), 200_000, 100_000, "afternoon.exe", 200_000);
        }

        // 15m slice only sees afternoon samples, ignoring the 4-hour-old morning block
        var slice15m = history.GetSamples(TimeSpan.FromMinutes(15));
        Assert.Equal(60, slice15m.Count);
        Assert.All(slice15m, s => Assert.Equal("afternoon.exe", s.TopProcessName));

        using var vm = new BandwidthAnalyticsViewModel(history, SpeedUnit.Mbps, ThemePalette.EmeraldSky);

        vm.SetTimeframe(TimeSpan.FromMinutes(5));
        Assert.True(vm.Is5mActive);

        vm.SetTimeframe(TimeSpan.FromHours(6));
        Assert.True(vm.Is6hActive);
        Assert.Equal(120, vm.CurrentSamples.Count);
        Assert.Contains("4h", vm.SampleCountText);

        // Inside the 4-hour offline gap (roughly 2h into 6h window => normalizedX ~ 0.65)
        double gapMidX = 1.0 - (2.0 / 6.0);
        Assert.Null(vm.GetSampleAt(gapMidX));

        vm.SetTimeframe(TimeSpan.FromHours(24));
        Assert.True(vm.Is24hActive);
    }

    [Fact]
    public void BandwidthAnalyticsWindow_RendersBucketed24hDatasetAndExtendedAxisLabels()
    {
        Exception? staEx = null;
        bool hasDlGeom = false;
        bool hasUlGeom = false;
        string? axis24h = null;
        string? axis6h = null;
        string? axis5m = null;

        var thread = new Thread(() =>
        {
            try
            {
                var history = new RollingHistoryService();
                var start = new DateTime(2026, 12, 4, 1, 0, 0);

                // 2,500 samples in morning + 2,500 samples 2 hours later (> 2 * canvasWidth -> bucketed rendering + gap split)
                for (int i = 0; i < 2500; i++)
                {
                    history.RecordSample(start.AddSeconds(i), (i % 100) * 10_000, (i % 50) * 5_000, "a.exe", 500_000);
                }
                var later = start.AddHours(3);
                for (int i = 0; i < 2500; i++)
                {
                    history.RecordSample(later.AddSeconds(i), (i % 120) * 12_000, (i % 80) * 6_000, "b.exe", 700_000);
                }

                var vm = new BandwidthAnalyticsViewModel(history, SpeedUnit.Mbps, ThemePalette.EmeraldSky);
                var win = new Views.BandwidthAnalyticsWindow(vm)
                {
                    Width = 780,
                    Height = 540,
                    ShowActivated = false,
                    Opacity = 0,
                    Left = -10000,
                    Top = -10000
                };
                win.Show();
                win.UpdateLayout();

                var selectTf = typeof(Views.BandwidthAnalyticsWindow).GetMethod(
                    "SelectTimeframe",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var dlPath = win.FindName("DownloadPath") as System.Windows.Shapes.Path;
                var ulPath = win.FindName("UploadPath") as System.Windows.Shapes.Path;
                var startLabel = win.FindName("XAxisStartLabel") as System.Windows.Controls.TextBlock;

                Assert.NotNull(selectTf);
                Assert.NotNull(dlPath);
                Assert.NotNull(ulPath);
                Assert.NotNull(startLabel);

                selectTf!.Invoke(win, new object[] { TimeSpan.FromHours(24) });
                axis24h = startLabel!.Text;
                hasDlGeom = dlPath!.Data != null && !dlPath.Data.Bounds.IsEmpty;
                hasUlGeom = ulPath!.Data != null && !ulPath.Data.Bounds.IsEmpty;

                selectTf.Invoke(win, new object[] { TimeSpan.FromHours(6) });
                axis6h = startLabel.Text;

                selectTf.Invoke(win, new object[] { TimeSpan.FromMinutes(5) });
                axis5m = startLabel.Text;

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

        Assert.True(hasDlGeom);
        Assert.True(hasUlGeom);
        Assert.Equal("-24h", axis24h);
        Assert.Equal("-6h", axis6h);
        Assert.Equal("-5m", axis5m);
    }
}

