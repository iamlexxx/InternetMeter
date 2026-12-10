using System.Windows.Media;

namespace InternetMeter.Models;

public enum TrafficTimeframe
{
    Session,
    Today,
    Month,
    Year
}

public class ProcessUsageRecord
{
    public string ProcessName { get; set; } = string.Empty;
    public long TotalDownloadBytes { get; set; }
    public long TotalUploadBytes { get; set; }
    public long CombinedBytes => TotalDownloadBytes + TotalUploadBytes;

    public double CurrentDownloadSpeed { get; set; }
    public double CurrentUploadSpeed { get; set; }

    public string FormattedTotalDownload { get; set; } = "0 B";
    public string FormattedTotalUpload { get; set; } = "0 B";
    public string FormattedTotal { get; set; } = "0 B";

    public string FormattedTotalDownloadValue { get; set; } = "0";
    public string FormattedTotalDownloadUnit { get; set; } = "B";
    public string FormattedTotalUploadValue { get; set; } = "0";
    public string FormattedTotalUploadUnit { get; set; } = "B";
    public string FormattedTotalValue { get; set; } = "0";
    public string FormattedTotalUnit { get; set; } = "B";

    public string FormattedCurrentDownload { get; set; } = "0 B/s";
    public string FormattedCurrentUpload { get; set; } = "0 B/s";

    public double PercentageOfTotal { get; set; }
    public double DownloadSharePercent { get; set; }
    public double UploadSharePercent { get; set; }
    public double RemainingSharePercent { get; set; } = 100.0;
    public bool IsActive { get; set; } = true;

    public string? ExecutablePath { get; set; }
    public bool HasExecutableLocation => !string.IsNullOrEmpty(ExecutablePath);
    public string AccessibleStatusLabel => $"{ProcessName} ({(IsActive ? "Active" : "Closed")})";
    public ImageSource? Icon { get; set; }

    public DateTime FirstSeenUtc { get; set; } = DateTime.UtcNow;
    public DateTime LastActiveUtc { get; set; } = DateTime.UtcNow;

    public DateTime? ProcessStartTimeUtc { get; set; }
    public long ActiveSeconds { get; set; }
    public string FormattedUptime { get; set; } = "—";
    public string? UptimeTooltip { get; set; }
}

