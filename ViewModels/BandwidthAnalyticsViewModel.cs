using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows.Input;
using System.Windows.Media;
using InternetMeter.Common;
using InternetMeter.Models;
using InternetMeter.Services;

namespace InternetMeter.ViewModels;

public class BandwidthAnalyticsViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly IRollingHistoryService _rollingHistory;
    private TimeSpan _selectedTimeframe = TimeSpan.FromMinutes(60);
    private SpeedUnit _currentUnit = SpeedUnit.MBps;
    private ThemePalette _currentTheme = ThemePalette.EmeraldSky;
    private bool _disposed;
    private DateTime _windowStart;
    private DateTime _windowEnd;

    private string _peakDownloadText = "↓ 0 B/s";
    private string _peakDownloadSubtext = "No peak recorded";
    private string _peakUploadText = "↑ 0 B/s";
    private string _peakUploadSubtext = "No peak recorded";
    private string _totalVolumeText = "0 B";
    private string _totalVolumeSubtext = "↓ 0 B · ↑ 0 B";
    private string _averageRateText = "0 B/s";
    private string _averageRateSubtext = "↓ 0 B/s · ↑ 0 B/s";
    private string _sampleCountText = "0 samples";

    private string _yAxisLabel100 = "10 MB/s";
    private string _yAxisLabel75 = "7.5 MB/s";
    private string _yAxisLabel50 = "5.0 MB/s";
    private string _yAxisLabel25 = "2.5 MB/s";
    private string _yAxisLabel0 = "0 MB/s";
    private double _maxYBytes = 10 * 1024 * 1024;

    private IReadOnlyList<BandwidthSample> _currentSamples = Array.Empty<BandwidthSample>();

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? RequestRedraw;
    public event Action<string>? CsvExportCompleted;

    public BandwidthAnalyticsViewModel(IRollingHistoryService rollingHistory, SpeedUnit unit, ThemePalette theme)
    {
        _rollingHistory = rollingHistory;
        _currentUnit = unit;
        _currentTheme = theme;

        ExportCsvCommand = new RelayCommand(ExportCsv);
        _rollingHistory.SampleRecorded += OnSampleRecorded;

        RefreshAnalytics();
    }

    private void OnSampleRecorded(BandwidthSample _)
    {
        if (_disposed) return;

        var app = System.Windows.Application.Current;
        if (app != null && !app.Dispatcher.CheckAccess())
        {
            app.Dispatcher.InvokeAsync(() =>
            {
                if (!_disposed) RefreshAnalytics();
            });
            return;
        }

        RefreshAnalytics();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _rollingHistory.SampleRecorded -= OnSampleRecorded;
    }

    public TimeSpan SelectedTimeframe
    {
        get => _selectedTimeframe;
        set
        {
            if (_selectedTimeframe != value)
            {
                _selectedTimeframe = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(Is5mActive));
                OnPropertyChanged(nameof(Is15mActive));
                OnPropertyChanged(nameof(Is30mActive));
                OnPropertyChanged(nameof(Is60mActive));
                OnPropertyChanged(nameof(Is6hActive));
                OnPropertyChanged(nameof(Is24hActive));
                RefreshAnalytics();
            }
        }
    }

    public bool Is5mActive => _selectedTimeframe.TotalMinutes == 5;
    public bool Is15mActive => _selectedTimeframe.TotalMinutes == 15;
    public bool Is30mActive => _selectedTimeframe.TotalMinutes == 30;
    public bool Is60mActive => _selectedTimeframe.TotalMinutes == 60;
    public bool Is6hActive => _selectedTimeframe.TotalHours == 6;
    public bool Is24hActive => _selectedTimeframe.TotalHours == 24;

    public SpeedUnit CurrentUnit
    {
        get => _currentUnit;
        set
        {
            if (_currentUnit != value)
            {
                _currentUnit = value;
                OnPropertyChanged();
                RefreshAnalytics();
            }
        }
    }

    public ThemePalette CurrentTheme
    {
        get => _currentTheme;
        set
        {
            if (_currentTheme != value)
            {
                _currentTheme = value;
                OnPropertyChanged();
                NotifyThemeProperties();
                RequestRedraw?.Invoke();
            }
        }
    }

    public ThemeTokens CurrentTokens => ThemeManager.GetTokens(CurrentTheme);
    public ThemeTokens Theme => CurrentTokens;
    public SolidColorBrush DownloadBrush => CurrentTokens.DownloadBrush;
    public SolidColorBrush UploadBrush => CurrentTokens.UploadBrush;
    public SolidColorBrush AccentGlowBrush => CurrentTokens.AccentGlowBrush;
    public SolidColorBrush CardBackgroundBrush => CurrentTokens.CardBackgroundBrush;
    public SolidColorBrush CardBorderBrush => CurrentTokens.CardBorderBrush;
    public SolidColorBrush TextSecondaryBrush => CurrentTokens.TextSecondaryBrush;
    public LinearGradientBrush DownloadAreaBrush => CurrentTokens.DownloadAreaBrush;
    public LinearGradientBrush UploadAreaBrush => CurrentTokens.UploadAreaBrush;

    private void NotifyThemeProperties()
    {
        OnPropertyChanged(nameof(CurrentTokens));
        OnPropertyChanged(nameof(Theme));
        OnPropertyChanged(nameof(DownloadBrush));
        OnPropertyChanged(nameof(UploadBrush));
        OnPropertyChanged(nameof(AccentGlowBrush));
        OnPropertyChanged(nameof(CardBackgroundBrush));
        OnPropertyChanged(nameof(CardBorderBrush));
        OnPropertyChanged(nameof(TextSecondaryBrush));
        OnPropertyChanged(nameof(DownloadAreaBrush));
        OnPropertyChanged(nameof(UploadAreaBrush));
    }

    public string PeakDownloadText
    {
        get => _peakDownloadText;
        private set => SetField(ref _peakDownloadText, value);
    }

    public string PeakDownloadSubtext
    {
        get => _peakDownloadSubtext;
        private set => SetField(ref _peakDownloadSubtext, value);
    }

    public string PeakUploadText
    {
        get => _peakUploadText;
        private set => SetField(ref _peakUploadText, value);
    }

    public string PeakUploadSubtext
    {
        get => _peakUploadSubtext;
        private set => SetField(ref _peakUploadSubtext, value);
    }

    public string TotalVolumeText
    {
        get => _totalVolumeText;
        private set => SetField(ref _totalVolumeText, value);
    }

    public string TotalVolumeSubtext
    {
        get => _totalVolumeSubtext;
        private set => SetField(ref _totalVolumeSubtext, value);
    }

    public string AverageRateText
    {
        get => _averageRateText;
        private set => SetField(ref _averageRateText, value);
    }

    public string AverageRateSubtext
    {
        get => _averageRateSubtext;
        private set => SetField(ref _averageRateSubtext, value);
    }

    public string SampleCountText
    {
        get => _sampleCountText;
        private set => SetField(ref _sampleCountText, value);
    }

    public string YAxisLabel100 { get => _yAxisLabel100; private set => SetField(ref _yAxisLabel100, value); }
    public string YAxisLabel75 { get => _yAxisLabel75; private set => SetField(ref _yAxisLabel75, value); }
    public string YAxisLabel50 { get => _yAxisLabel50; private set => SetField(ref _yAxisLabel50, value); }
    public string YAxisLabel25 { get => _yAxisLabel25; private set => SetField(ref _yAxisLabel25, value); }
    public string YAxisLabel0 { get => _yAxisLabel0; private set => SetField(ref _yAxisLabel0, value); }
    public double MaxYBytes { get => _maxYBytes; private set => SetField(ref _maxYBytes, value); }

    public IReadOnlyList<BandwidthSample> CurrentSamples => _currentSamples;

    public ICommand ExportCsvCommand { get; }

    public void SetTimeframe(TimeSpan timeframe)
    {
        SelectedTimeframe = timeframe;
    }

    public void RefreshAnalytics()
    {
        var rawSamples = _rollingHistory.GetSamples(_selectedTimeframe);
        if (rawSamples.Count > 0)
        {
            _windowEnd = rawSamples[^1].Timestamp;
            _windowStart = _windowEnd - _selectedTimeframe;
            _currentSamples = rawSamples.Where(s => s.Timestamp > _windowStart).ToList();
        }
        else
        {
            _windowEnd = DateTime.Now;
            _windowStart = _windowEnd - _selectedTimeframe;
            _currentSamples = Array.Empty<BandwidthSample>();
        }

        int count = _currentSamples.Count;
        string windowLabel = FormatWindowLabel(_selectedTimeframe);

        string unitLbl = UnitFormatter.GetUnitLabel(CurrentUnit);

        if (count == 0)
        {
            PeakDownloadText = $"↓ {UnitFormatter.FormatSpeed(0, CurrentUnit)} {unitLbl}";
            PeakDownloadSubtext = "No samples";
            PeakUploadText = $"↑ {UnitFormatter.FormatSpeed(0, CurrentUnit)} {unitLbl}";
            PeakUploadSubtext = "No samples";
            TotalVolumeText = UnitFormatter.FormatDataSize(0);
            TotalVolumeSubtext = "↓ 0 B · ↑ 0 B";
            AverageRateText = $"{UnitFormatter.FormatSpeed(0, CurrentUnit)} {unitLbl}";
            AverageRateSubtext = $"↓ 0 {unitLbl} · ↑ 0 {unitLbl}";
            SampleCountText = $"0 samples · Live ({windowLabel} window)";

            MaxYBytes = 1024 * 1024;
            UpdateYAxisLabels(MaxYBytes);
            RequestRedraw?.Invoke();
            return;
        }

        double peakDl = 0;
        BandwidthSample? peakDlSample = null;
        double peakUl = 0;
        BandwidthSample? peakUlSample = null;

        double sumDl = 0;
        double sumUl = 0;

        foreach (var s in _currentSamples)
        {
            sumDl += s.DownloadSpeedBytes;
            sumUl += s.UploadSpeedBytes;

            if (s.DownloadSpeedBytes >= peakDl)
            {
                peakDl = s.DownloadSpeedBytes;
                peakDlSample = s;
            }
            if (s.UploadSpeedBytes >= peakUl)
            {
                peakUl = s.UploadSpeedBytes;
                peakUlSample = s;
            }
        }

        PeakDownloadText = $"↓ {UnitFormatter.FormatSpeed(peakDl, CurrentUnit)} {unitLbl}";
        if (peakDlSample != null && peakDl > 0)
        {
            string app = !string.IsNullOrEmpty(peakDlSample.TopProcessName) ? $" ({peakDlSample.TopProcessName})" : "";
            PeakDownloadSubtext = $"at {peakDlSample.Timestamp:HH:mm:ss}{app}";
        }
        else
        {
            PeakDownloadSubtext = "Idle";
        }

        PeakUploadText = $"↑ {UnitFormatter.FormatSpeed(peakUl, CurrentUnit)} {unitLbl}";
        if (peakUlSample != null && peakUl > 0)
        {
            string app = !string.IsNullOrEmpty(peakUlSample.TopProcessName) ? $" ({peakUlSample.TopProcessName})" : "";
            PeakUploadSubtext = $"at {peakUlSample.Timestamp:HH:mm:ss}{app}";
        }
        else
        {
            PeakUploadSubtext = "Idle";
        }

        // Each sample is 1-second interval, so sum(bytes/sec) is approx total bytes transferred in this window
        long totalDlBytes = (long)sumDl;
        long totalUlBytes = (long)sumUl;
        TotalVolumeText = UnitFormatter.FormatDataSize(totalDlBytes + totalUlBytes);
        TotalVolumeSubtext = $"↓ {UnitFormatter.FormatDataSize(totalDlBytes)} · ↑ {UnitFormatter.FormatDataSize(totalUlBytes)}";

        double avgDl = sumDl / count;
        double avgUl = sumUl / count;
        AverageRateText = $"{UnitFormatter.FormatSpeed(avgDl + avgUl, CurrentUnit)} {unitLbl}";
        AverageRateSubtext = $"↓ {UnitFormatter.FormatSpeed(avgDl, CurrentUnit)} · ↑ {UnitFormatter.FormatSpeed(avgUl, CurrentUnit)} {unitLbl}";

        TimeSpan recordedSpan = _currentSamples[^1].Timestamp - _currentSamples[0].Timestamp;
        SampleCountText = recordedSpan < _selectedTimeframe - TimeSpan.FromSeconds(10)
            ? $"{count:N0} samples ({FormatRecordedSpan(recordedSpan)} recorded · {windowLabel} window)"
            : $"{count:N0} samples · Live ({windowLabel} window)";

        double maxObserved = Math.Max(peakDl, peakUl);
        MaxYBytes = CalculateNiceYMax(maxObserved);
        UpdateYAxisLabels(MaxYBytes);

        RequestRedraw?.Invoke();
    }

    private void UpdateYAxisLabels(double maxY)
    {
        string unitLbl = UnitFormatter.GetUnitLabel(CurrentUnit);
        YAxisLabel100 = $"{UnitFormatter.FormatSpeed(maxY, CurrentUnit)} {unitLbl}";
        YAxisLabel75 = $"{UnitFormatter.FormatSpeed(maxY * 0.75, CurrentUnit)} {unitLbl}";
        YAxisLabel50 = $"{UnitFormatter.FormatSpeed(maxY * 0.50, CurrentUnit)} {unitLbl}";
        YAxisLabel25 = $"{UnitFormatter.FormatSpeed(maxY * 0.25, CurrentUnit)} {unitLbl}";
        YAxisLabel0 = $"0 {unitLbl}";
    }

    public static double CalculateNiceYMax(double maxBytesPerSec)
    {
        if (maxBytesPerSec < 1024 * 64) return 1024 * 1024; // 1 MB/s floor
        
        // Target nice step
        double mbps = maxBytesPerSec / (1024 * 1024);
        double niceMb;
        if (mbps <= 1) niceMb = 1.0;
        else if (mbps <= 2) niceMb = 2.0;
        else if (mbps <= 5) niceMb = 5.0;
        else if (mbps <= 10) niceMb = 10.0;
        else if (mbps <= 25) niceMb = 25.0;
        else if (mbps <= 50) niceMb = 50.0;
        else if (mbps <= 100) niceMb = 100.0;
        else if (mbps <= 250) niceMb = 250.0;
        else if (mbps <= 500) niceMb = 500.0;
        else if (mbps <= 1000) niceMb = 1000.0;
        else
        {
            double magnitude = Math.Pow(10, Math.Floor(Math.Log10(mbps)));
            niceMb = Math.Ceiling((mbps * 1.1) / magnitude) * magnitude;
        }
        return niceMb * 1024 * 1024;
    }

    private static string FormatWindowLabel(TimeSpan timeframe)
    {
        return timeframe.TotalMinutes >= 60
            ? $"{(int)Math.Round(timeframe.TotalHours)}h"
            : $"{(int)Math.Round(timeframe.TotalMinutes)}m";
    }

    private static string FormatRecordedSpan(TimeSpan span)
    {
        if (span.TotalSeconds < 60)
        {
            return $"{Math.Max(1, (int)Math.Round(span.TotalSeconds))}s";
        }
        if (span.TotalHours >= 1)
        {
            int hours = (int)span.TotalHours;
            int remMins = span.Minutes;
            return remMins > 0 ? $"{hours}h {remMins}m" : $"{hours}h";
        }
        int mins = (int)span.TotalMinutes;
        int secs = span.Seconds;
        return secs > 0 ? $"{mins}m {secs}s" : $"{mins}m";
    }

    public double GetSampleNormalizedX(BandwidthSample sample)
    {
        double totalSeconds = _selectedTimeframe.TotalSeconds;
        if (totalSeconds <= 0) return 1.0;

        double offsetSeconds = (sample.Timestamp - _windowStart).TotalSeconds;
        return Math.Clamp(offsetSeconds / totalSeconds, 0.0, 1.0);
    }

    public BandwidthSample? GetSampleAt(double normalizedX)
    {
        if (_currentSamples.Count == 0) return null;

        double clampedX = Math.Clamp(normalizedX, 0.0, 1.0);
        DateTime targetTime = _windowStart + TimeSpan.FromSeconds(clampedX * _selectedTimeframe.TotalSeconds);

        // Do not snap across large empty regions before the first recorded sample or inside offline gaps
        TimeSpan gapTolerance = TimeSpan.FromSeconds(Math.Max(5.0, _selectedTimeframe.TotalSeconds * 0.01));
        if (targetTime < _currentSamples[0].Timestamp - gapTolerance)
        {
            return null;
        }

        BandwidthSample candidate;
        if (_currentSamples.Count == 1 || targetTime <= _currentSamples[0].Timestamp)
        {
            candidate = _currentSamples[0];
        }
        else if (targetTime >= _currentSamples[^1].Timestamp)
        {
            candidate = _currentSamples[^1];
        }
        else
        {
            int low = 0;
            int high = _currentSamples.Count - 1;
            while (low <= high)
            {
                int mid = low + ((high - low) / 2);
                DateTime midTime = _currentSamples[mid].Timestamp;
                if (midTime == targetTime)
                {
                    return _currentSamples[mid];
                }
                if (midTime < targetTime)
                {
                    low = mid + 1;
                }
                else
                {
                    high = mid - 1;
                }
            }

            if (low >= _currentSamples.Count)
            {
                candidate = _currentSamples[^1];
            }
            else if (high < 0)
            {
                candidate = _currentSamples[0];
            }
            else
            {
                var before = _currentSamples[high];
                var after = _currentSamples[low];
                candidate = (targetTime - before.Timestamp) <= (after.Timestamp - targetTime) ? before : after;
            }
        }

        return Math.Abs((candidate.Timestamp - targetTime).TotalSeconds) > gapTolerance.TotalSeconds
            ? null
            : candidate;
    }

    public string GenerateCsvContent()
    {
        var sb = new StringBuilder();
        sb.AppendLine("Timestamp,IsoUtcTime,DownloadBytesPerSec,UploadBytesPerSec,DownloadFormatted,UploadFormatted,TopProcess,TopProcessBytesPerSec");

        foreach (var s in _currentSamples)
        {
            string ts = s.Timestamp.ToString("yyyy-MM-dd HH:mm:ss");
            string iso = s.Timestamp.ToUniversalTime().ToString("o");
            string dlFmt = UnitFormatter.FormatSpeed(s.DownloadSpeedBytes, CurrentUnit).Replace(",", "");
            string ulFmt = UnitFormatter.FormatSpeed(s.UploadSpeedBytes, CurrentUnit).Replace(",", "");
            string proc = (s.TopProcessName ?? "").Replace("\"", "\"\"");
            sb.AppendLine($"{ts},{iso},{(long)s.DownloadSpeedBytes},{(long)s.UploadSpeedBytes},{dlFmt},{ulFmt},\"{proc}\",{(long)s.TopProcessSpeedBytes}");
        }

        return sb.ToString();
    }

    public void ExportCsv()
    {
        try
        {
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            if (!Directory.Exists(folder))
            {
                folder = Path.GetTempPath();
            }

            string filename = $"InternetMeter_Bandwidth_{DateTime.Now:yyyyMMdd_HHmmss}.csv";
            string fullPath = Path.Combine(folder, filename);

            string content = GenerateCsvContent();
            File.WriteAllText(fullPath, content, Encoding.UTF8);

            CsvExportCompleted?.Invoke(fullPath);
        }
        catch
        {
            // Silently handled or notified
        }
    }

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    protected bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }
}
