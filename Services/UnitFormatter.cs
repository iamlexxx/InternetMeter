using InternetMeter.Models;

namespace InternetMeter.Services;

public static class UnitFormatter
{
    public static string GetUnitLabel(SpeedUnit unit) => unit switch
    {
        SpeedUnit.KBps => "KB/s",
        SpeedUnit.MBps => "MB/s",
        SpeedUnit.Kbps => "Kbps",
        SpeedUnit.Mbps => "Mbps",
        _ => "Mbps"
    };

    public static string FormatSpeed(double bytesPerSecond, SpeedUnit unit)
    {
        if (bytesPerSecond < 0) bytesPerSecond = 0;

        return unit switch
        {
            SpeedUnit.KBps => (bytesPerSecond / 1024.0).ToString("F1"),
            SpeedUnit.MBps => (bytesPerSecond / (1024.0 * 1024.0)).ToString("F2"),
            SpeedUnit.Kbps => ((bytesPerSecond * 8.0) / 1000.0).ToString("F0"),
            SpeedUnit.Mbps => ((bytesPerSecond * 8.0) / 1_000_000.0).ToString("F2"),
            _ => ((bytesPerSecond * 8.0) / 1_000_000.0).ToString("F2")
        };
    }

    public static (string Value, string Unit) FormatDataSizeParts(long bytes)
    {
        if (bytes < 0) bytes = 0;

        const double kb = 1024.0;
        const double mb = kb * 1024.0;
        const double gb = mb * 1024.0;
        const double tb = gb * 1024.0;

        return bytes switch
        {
            < 1024 => (bytes.ToString(), "B"),
            < 1024 * 1024 => ((bytes / kb).ToString("F1"), "KB"),
            < 1024 * 1024 * 1024 => ((bytes / mb).ToString("F1"), "MB"),
            < 1024L * 1024 * 1024 * 1024 => ((bytes / gb).ToString("F2"), "GB"),
            _ => ((bytes / tb).ToString("F2"), "TB")
        };
    }

    public static string FormatDataSize(long bytes)
    {
        var (value, unit) = FormatDataSizeParts(bytes);
        return $"{value} {unit}";
    }

    public static string FormatUptime(long totalSeconds)
    {
        if (totalSeconds <= 0) return "—";
        return FormatUptime(TimeSpan.FromSeconds(totalSeconds));
    }

    public static string FormatUptime(TimeSpan? duration)
    {
        if (duration is null || duration.Value.TotalSeconds < 1) return "—";

        var ts = duration.Value;
        if (ts.TotalMinutes < 1) return $"{(int)ts.TotalSeconds}s";
        if (ts.TotalHours < 1) return $"{ts.Minutes}m {ts.Seconds:D2}s";
        if (ts.TotalDays < 1) return $"{(int)ts.TotalHours}h {ts.Minutes:D2}m";
        return $"{(int)ts.TotalDays}d {ts.Hours}h";
    }
}

