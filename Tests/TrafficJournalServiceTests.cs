using System.IO;
using InternetMeter.Models;
using InternetMeter.Services;
using Xunit;

namespace InternetMeter.Tests;

public class TrafficJournalServiceTests : IDisposable
{
    private readonly string _tempFile;
    private readonly TrafficJournalService _journal;

    public TrafficJournalServiceTests()
    {
        _tempFile = Path.Combine(Path.GetTempPath(), $"traffic_test_{Guid.NewGuid():N}.json");
        _journal = new TrafficJournalService(_tempFile);
    }

    public void Dispose()
    {
        if (File.Exists(_tempFile))
        {
            try { File.Delete(_tempFile); } catch { }
        }
    }

    [Fact]
    public void RecordTraffic_AccumulatesDeltas_ForSameProcess()
    {
        // Act
        _journal.RecordTraffic("chrome.exe", @"C:\Chrome\chrome.exe", null, 1000, 200, 500, 100, true);
        _journal.RecordTraffic("chrome.exe", @"C:\Chrome\chrome.exe", null, 3000, 800, 1500, 400, true);

        // Assert
        var records = _journal.GetRecords(TrafficTimeframe.Session, SpeedUnit.Mbps);
        Assert.Single(records);

        var r = records[0];
        Assert.Equal("chrome.exe", r.ProcessName);
        Assert.Equal(4000, r.TotalDownloadBytes);
        Assert.Equal(1000, r.TotalUploadBytes);
        Assert.Equal(5000, r.CombinedBytes);
        Assert.True(r.IsActive);
    }

    [Fact]
    public void RecordTraffic_PreservesData_WhenProcessTerminates()
    {
        // Act: git.exe downloads 5 MB and then terminates
        _journal.RecordTraffic("git.exe", @"C:\Git\git.exe", null, 5_000_000, 20_000, 1_000_000, 5_000, true);
        
        // Simulating PID vanished: active list now only contains chrome
        _journal.UpdateActiveProcessList(new HashSet<string> { "chrome.exe" });

        // Assert: git data must STILL be preserved in session and marked as closed/inactive
        var records = _journal.GetRecords(TrafficTimeframe.Session, SpeedUnit.MBps);
        var gitRecord = records.FirstOrDefault(r => r.ProcessName.Equals("git.exe", StringComparison.OrdinalIgnoreCase));

        Assert.NotNull(gitRecord);
        Assert.Equal(5_000_000, gitRecord.TotalDownloadBytes);
        Assert.Equal(20_000, gitRecord.TotalUploadBytes);
        Assert.False(gitRecord.IsActive);
        Assert.Equal(0, gitRecord.CurrentDownloadSpeed);
    }

    [Fact]
    public void GetRecords_ComputesPercentages_Accurately()
    {
        // Act: 75MB for process A, 25MB for process B => 75% and 25%
        _journal.RecordTraffic("streamer.exe", null, null, 75_000_000, 0, 0, 0, true);
        _journal.RecordTraffic("downloader.exe", null, null, 25_000_000, 0, 0, 0, true);

        var records = _journal.GetRecords(TrafficTimeframe.Session, SpeedUnit.MBps, sortBy: "Total");

        // Assert
        Assert.Equal(2, records.Count);
        Assert.Equal("streamer.exe", records[0].ProcessName);
        Assert.Equal(75.0, Math.Round(records[0].PercentageOfTotal, 1));
        Assert.Equal("downloader.exe", records[1].ProcessName);
        Assert.Equal(25.0, Math.Round(records[1].PercentageOfTotal, 1));
    }

    [Fact]
    public void GetRecords_AppliesSearchFilter()
    {
        _journal.RecordTraffic("discord.exe", null, null, 100, 100, 0, 0, true);
        _journal.RecordTraffic("spotify.exe", null, null, 200, 200, 0, 0, true);
        _journal.RecordTraffic("steam.exe", null, null, 300, 300, 0, 0, true);

        var filtered = _journal.GetRecords(TrafficTimeframe.Session, SpeedUnit.Mbps, searchFilter: "spot");

        Assert.Single(filtered);
        Assert.Equal("spotify.exe", filtered[0].ProcessName);
    }

    [Fact]
    public void ExportToCsv_ProducesValidCsvFormat()
    {
        _journal.RecordTraffic("curl.exe", @"C:\tools\curl.exe", null, 1024, 512, 0, 0, false);

        string csv = _journal.ExportToCsv(TrafficTimeframe.Session);

        Assert.NotNull(csv);
        Assert.Contains("Application,Status,Download_Bytes,Upload_Bytes,Total_Bytes", csv);
        Assert.Contains("curl.exe", csv);
        Assert.Contains("1024", csv);
        Assert.Contains("512", csv);
        Assert.Contains("Closed", csv);
    }

    [Fact]
    public void ResetSession_ClearsActiveSession_Only()
    {
        _journal.RecordTraffic("browser.exe", null, null, 5000, 1000, 0, 0, true);
        Assert.NotEmpty(_journal.GetRecords(TrafficTimeframe.Session, SpeedUnit.Mbps));

        _journal.ResetSession();

        Assert.Empty(_journal.GetRecords(TrafficTimeframe.Session, SpeedUnit.Mbps));
    }

    [Fact]
    public void GetSummary_CalculatesAccurateTotals()
    {
        _journal.RecordTraffic("app1.exe", null, null, 4000, 1000, 0, 0, true);
        _journal.RecordTraffic("app2.exe", null, null, 6000, 2000, 0, 0, false);

        var summary = _journal.GetSummary(TrafficTimeframe.Session);

        Assert.Equal(10000, summary.TotalDownload);
        Assert.Equal(3000, summary.TotalUpload);
        Assert.Equal(13000, summary.TotalCombined);
        Assert.Equal(1, summary.ActiveCount);
        Assert.Equal(1, summary.ClosedCount);
    }

    [Fact]
    public void Uptime_UsesEarliestStartTime_FormatsClosedAndHistorical_AndExportsCsv()
    {
        var olderStart = DateTime.UtcNow.AddMinutes(-95);
        var newerStart = DateTime.UtcNow.AddMinutes(-10);

        // Newer start arrives first, then older start arrives for multi-PID process
        _journal.RecordTraffic("chrome.exe", null, null, 2000, 500, 0, 0, true, newerStart);
        _journal.RecordTraffic("chrome.exe", null, null, 1000, 200, 0, 0, true, olderStart);
        _journal.RecordTraffic("short.exe", null, null, 500, 100, 0, 0, true);

        _journal.UpdateActiveProcessList(
            new HashSet<string> { "chrome.exe" },
            new Dictionary<string, DateTime?> { ["chrome.exe"] = olderStart },
            elapsedActiveSeconds: 45);

        var session = _journal.GetRecords(TrafficTimeframe.Session, SpeedUnit.Mbps, sortBy: "uptime");
        Assert.Equal(2, session.Count);
        Assert.Equal("chrome.exe", session[0].ProcessName);
        Assert.StartsWith("1h 3", session[0].FormattedUptime);
        Assert.Equal("short.exe", session[1].ProcessName);
        Assert.Equal("—", session[1].FormattedUptime);

        var today = _journal.GetRecords(TrafficTimeframe.Today, SpeedUnit.Mbps);
        var todayChrome = today.Single(r => r.ProcessName == "chrome.exe");
        Assert.Equal("45s", todayChrome.FormattedUptime);

        string csv = _journal.ExportToCsv(TrafficTimeframe.Session);
        Assert.Contains("Uptime_Seconds,Formatted_Uptime", csv);
        Assert.Contains(session[0].FormattedUptime, csv);
    }

    [Fact]
    public void LoadHistory_WithoutActiveSecField_DefaultsUptimeToDash()
    {
        string todayKey = DateTime.UtcNow.ToString("yyyy-MM-dd");
        File.WriteAllText(_tempFile, $"{{\"Version\":1,\"Days\":{{\"{todayKey}\":{{\"legacy.exe\":{{\"Dl\":1024,\"Ul\":512}}}}}}}}");

        var reloaded = new TrafficJournalService(_tempFile);
        var today = reloaded.GetRecords(TrafficTimeframe.Today, SpeedUnit.Mbps);

        var item = Assert.Single(today);
        Assert.Equal("legacy.exe", item.ProcessName);
        Assert.Equal(0, item.ActiveSeconds);
        Assert.Equal("—", item.FormattedUptime);
    }

    [Fact]
    public void GetRecords_SupportsAllColumnSortKeysAscendingAndDescending()
    {
        var now = DateTime.UtcNow;
        _journal.RecordTraffic("zeta.exe", null, null, 100, 900, 0, 0, true, now.AddMinutes(-5));   // DL 100, UL 900, Total 1000, Uptime 5m
        _journal.RecordTraffic("Alpha.exe", null, null, 800, 100, 0, 0, true, now.AddMinutes(-20)); // DL 800, UL 100, Total 900, Uptime 20m
        _journal.RecordTraffic("mid.exe", null, null, 500, 200, 0, 0, false);                      // DL 500, UL 200, Total 700, Closed

        // Name (case-insensitive)
        var nameAsc = _journal.GetRecords(TrafficTimeframe.Session, SpeedUnit.Mbps, sortBy: "name", descending: false);
        Assert.Equal(new[] { "Alpha.exe", "mid.exe", "zeta.exe" }, nameAsc.Select(r => r.ProcessName).ToArray());

        var nameDesc = _journal.GetRecords(TrafficTimeframe.Session, SpeedUnit.Mbps, sortBy: "name", descending: true);
        Assert.Equal(new[] { "zeta.exe", "mid.exe", "Alpha.exe" }, nameDesc.Select(r => r.ProcessName).ToArray());

        // Download
        var dlDesc = _journal.GetRecords(TrafficTimeframe.Session, SpeedUnit.Mbps, sortBy: "download", descending: true);
        Assert.Equal(new[] { "Alpha.exe", "mid.exe", "zeta.exe" }, dlDesc.Select(r => r.ProcessName).ToArray());

        // Upload
        var ulDesc = _journal.GetRecords(TrafficTimeframe.Session, SpeedUnit.Mbps, sortBy: "upload", descending: true);
        Assert.Equal(new[] { "zeta.exe", "mid.exe", "Alpha.exe" }, ulDesc.Select(r => r.ProcessName).ToArray());

        // Total & Share
        var shareAsc = _journal.GetRecords(TrafficTimeframe.Session, SpeedUnit.Mbps, sortBy: "share", descending: false);
        Assert.Equal(new[] { "mid.exe", "Alpha.exe", "zeta.exe" }, shareAsc.Select(r => r.ProcessName).ToArray());

        // Uptime (descending & ascending both keep closed '—' rows at the bottom)
        var uptimeDesc = _journal.GetRecords(TrafficTimeframe.Session, SpeedUnit.Mbps, sortBy: "uptime", descending: true);
        Assert.Equal(new[] { "Alpha.exe", "zeta.exe", "mid.exe" }, uptimeDesc.Select(r => r.ProcessName).ToArray());

        var uptimeAsc = _journal.GetRecords(TrafficTimeframe.Session, SpeedUnit.Mbps, sortBy: "uptime", descending: false);
        Assert.Equal(new[] { "zeta.exe", "Alpha.exe", "mid.exe" }, uptimeAsc.Select(r => r.ProcessName).ToArray());
    }

    [Fact]
    public void UpdateActiveProcessList_RetainsEarliestStartTime_NormalizesNames_AndSummarizesHistorical()
    {
        var earliest = DateTime.UtcNow.AddHours(-2);
        var younger = DateTime.UtcNow.AddMinutes(-3);

        _journal.RecordTraffic("chrome.exe", null, null, 2000, 500, 0, 0, true, earliest);
        _journal.RecordTraffic("other.exe", null, null, 1000, 200, 0, 0, true, younger);

        // Pass un-normalized "chrome" and a newer child-PID start time
        _journal.UpdateActiveProcessList(
            new HashSet<string> { "chrome" },
            new Dictionary<string, DateTime?> { ["chrome"] = younger },
            elapsedActiveSeconds: 12);

        var session = _journal.GetRecords(TrafficTimeframe.Session, SpeedUnit.Mbps);
        var chrome = session.Single(r => r.ProcessName == "chrome.exe");
        var other = session.Single(r => r.ProcessName == "other.exe");

        Assert.True(chrome.IsActive);
        Assert.Equal(earliest, chrome.ProcessStartTimeUtc);
        Assert.Equal(12, chrome.ActiveSeconds);
        Assert.False(other.IsActive);

        var todaySummary = _journal.GetSummary(TrafficTimeframe.Today);
        var monthSummary = _journal.GetSummary(TrafficTimeframe.Month);
        Assert.Equal((3000L, 700L, 3700L, 1, 1), todaySummary);
        Assert.Equal((3000L, 700L, 3700L, 1, 1), monthSummary);
    }

    [Fact]
    public void ClearAllHistory_ClearsSessionAndDeletesPersistedFile()
    {
        _journal.RecordTraffic("browser.exe", null, null, 5000, 1000, 0, 0, true);
        _journal.SaveHistory();
        Assert.True(File.Exists(_tempFile));
        Assert.NotEmpty(_journal.GetRecords(TrafficTimeframe.Session, SpeedUnit.Mbps));
        Assert.NotEmpty(_journal.GetRecords(TrafficTimeframe.Today, SpeedUnit.Mbps));

        _journal.ClearAllHistory();

        Assert.Empty(_journal.GetRecords(TrafficTimeframe.Session, SpeedUnit.Mbps));
        Assert.Empty(_journal.GetRecords(TrafficTimeframe.Today, SpeedUnit.Mbps));
        Assert.False(File.Exists(_tempFile));

        var reloaded = new TrafficJournalService(_tempFile);
        Assert.Empty(reloaded.GetRecords(TrafficTimeframe.Today, SpeedUnit.Mbps));
        Assert.Empty(reloaded.GetRecords(TrafficTimeframe.Month, SpeedUnit.Mbps));
    }
}
