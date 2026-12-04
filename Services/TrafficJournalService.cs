using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows.Media;
using InternetMeter.Models;

namespace InternetMeter.Services;

public class TrafficJournalService : ITrafficJournalService
{
    private class ProcessDailyUsage
    {
        public long Dl { get; set; }
        public long Ul { get; set; }
        public long ActiveSec { get; set; }
    }

    private class HistoryStorageModel
    {
        public int Version { get; set; } = 1;
        public Dictionary<string, Dictionary<string, ProcessDailyUsage>> Days { get; set; } = new();
    }

    private readonly object _lock = new();
    private readonly Dictionary<string, ProcessUsageRecord> _sessionRecords = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (string? ExePath, ImageSource? Icon)> _metadataCache = new(StringComparer.OrdinalIgnoreCase);
    private HistoryStorageModel _history = new();

    private readonly string _historyFilePath;
    private DateTime _lastSaveTime = DateTime.UtcNow;

    public TrafficJournalService(string? customFilePath = null)
    {
        if (!string.IsNullOrEmpty(customFilePath))
        {
            _historyFilePath = customFilePath;
        }
        else
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var dir = Path.Combine(appData, "InternetMeter");
            Directory.CreateDirectory(dir);
            _historyFilePath = Path.Combine(dir, "usage_history.json");
        }

        LoadHistory();
    }

    public void RecordTraffic(
        string processName,
        string? exePath,
        ImageSource? icon,
        long deltaDownloadBytes,
        long deltaUploadBytes,
        double currentDlSpeed,
        double currentUlSpeed,
        bool isActive,
        DateTime? processStartTimeUtc = null)
    {
        if (string.IsNullOrWhiteSpace(processName)) return;

        string normalizedName = NormalizeProcessName(processName);

        lock (_lock)
        {
            // Cache metadata (path & icon)
            if (!string.IsNullOrEmpty(exePath) || icon != null)
            {
                _metadataCache[normalizedName] = (exePath, icon);
            }
            else if (_metadataCache.TryGetValue(normalizedName, out var cachedMeta))
            {
                exePath = cachedMeta.ExePath;
                icon = cachedMeta.Icon;
            }

            // Update Session Record
            if (!_sessionRecords.TryGetValue(normalizedName, out var record))
            {
                record = new ProcessUsageRecord
                {
                    ProcessName = normalizedName,
                    ExecutablePath = exePath,
                    Icon = icon,
                    FirstSeenUtc = DateTime.UtcNow
                };
                _sessionRecords[normalizedName] = record;
            }

            record.TotalDownloadBytes += deltaDownloadBytes;
            record.TotalUploadBytes += deltaUploadBytes;
            record.CurrentDownloadSpeed = currentDlSpeed;
            record.CurrentUploadSpeed = currentUlSpeed;
            record.IsActive = isActive;
            record.LastActiveUtc = DateTime.UtcNow;
            if (processStartTimeUtc.HasValue && (!record.ProcessStartTimeUtc.HasValue || processStartTimeUtc.Value < record.ProcessStartTimeUtc.Value))
            {
                record.ProcessStartTimeUtc = processStartTimeUtc.Value;
            }
            if (icon != null) record.Icon = icon;
            if (!string.IsNullOrEmpty(exePath)) record.ExecutablePath = exePath;

            // Update Persistent Daily History
            if (deltaDownloadBytes > 0 || deltaUploadBytes > 0)
            {
                var dayUsage = GetOrCreateTodayUsage(normalizedName);
                dayUsage.Dl += deltaDownloadBytes;
                dayUsage.Ul += deltaUploadBytes;

                // Throttled periodic save
                if ((DateTime.UtcNow - _lastSaveTime).TotalSeconds > 15)
                {
                    SaveHistoryInternal();
                }
            }
        }
    }

    private static string NormalizeProcessName(string processName)
    {
        string normalized = processName.Trim();
        if (!normalized.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            normalized += ".exe";
        }
        return normalized;
    }

    private ProcessDailyUsage GetOrCreateTodayUsage(string normalizedName)
    {
        string todayKey = DateTime.UtcNow.ToString("yyyy-MM-dd");
        if (!_history.Days.TryGetValue(todayKey, out var dayDict))
        {
            dayDict = new Dictionary<string, ProcessDailyUsage>(StringComparer.OrdinalIgnoreCase);
            _history.Days[todayKey] = dayDict;
        }

        if (!dayDict.TryGetValue(normalizedName, out var dayUsage))
        {
            dayUsage = new ProcessDailyUsage();
            dayDict[normalizedName] = dayUsage;
        }

        return dayUsage;
    }

    public void UpdateActiveProcessList(
        ISet<string> activeProcessNames,
        IReadOnlyDictionary<string, DateTime?>? activeStartTimes = null,
        long elapsedActiveSeconds = 0)
    {
        var normalizedActive = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string name in activeProcessNames)
        {
            if (!string.IsNullOrWhiteSpace(name))
            {
                normalizedActive.Add(NormalizeProcessName(name));
            }
        }

        Dictionary<string, DateTime?>? normalizedStarts = null;
        if (activeStartTimes != null && activeStartTimes.Count > 0)
        {
            normalizedStarts = new Dictionary<string, DateTime?>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in activeStartTimes)
            {
                if (!kv.Value.HasValue || string.IsNullOrWhiteSpace(kv.Key)) continue;
                string norm = NormalizeProcessName(kv.Key);
                if (!normalizedStarts.TryGetValue(norm, out var existing) || !existing.HasValue || kv.Value.Value < existing.Value)
                {
                    normalizedStarts[norm] = kv.Value.Value;
                }
            }
        }

        lock (_lock)
        {
            foreach (var kvp in _sessionRecords)
            {
                bool isActive = normalizedActive.Contains(kvp.Key);
                kvp.Value.IsActive = isActive;
                if (!isActive)
                {
                    kvp.Value.CurrentDownloadSpeed = 0;
                    kvp.Value.CurrentUploadSpeed = 0;
                }
                else
                {
                    if (elapsedActiveSeconds > 0)
                    {
                        kvp.Value.ActiveSeconds += elapsedActiveSeconds;
                    }

                    if (normalizedStarts != null &&
                        normalizedStarts.TryGetValue(kvp.Key, out var startUtc) &&
                        startUtc.HasValue &&
                        (!kvp.Value.ProcessStartTimeUtc.HasValue || startUtc.Value < kvp.Value.ProcessStartTimeUtc.Value))
                    {
                        kvp.Value.ProcessStartTimeUtc = startUtc.Value;
                    }
                }
            }

            if (elapsedActiveSeconds > 0)
            {
                foreach (string normalizedName in normalizedActive)
                {
                    if (_sessionRecords.ContainsKey(normalizedName))
                    {
                        GetOrCreateTodayUsage(normalizedName).ActiveSec += elapsedActiveSeconds;
                    }
                }

                if ((DateTime.UtcNow - _lastSaveTime).TotalSeconds > 15)
                {
                    SaveHistoryInternal();
                }
            }
        }
    }

    public IReadOnlyList<ProcessUsageRecord> GetRecords(
        TrafficTimeframe timeframe,
        SpeedUnit unit,
        string? searchFilter = null,
        string sortBy = "Total",
        bool descending = true)
    {
        lock (_lock)
        {
            List<ProcessUsageRecord> list;

            if (timeframe == TrafficTimeframe.Session)
            {
                list = _sessionRecords.Values.Select(CloneRecord).ToList();
            }
            else
            {
                list = AggregateHistoricalRecords(timeframe);
            }

            // Apply search filter
            if (!string.IsNullOrWhiteSpace(searchFilter))
            {
                string query = searchFilter.Trim();
                list = list.Where(r => r.ProcessName.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            // Compute percentage of total and formatted metrics
            DateTime nowUtc = DateTime.UtcNow;
            long grandTotal = list.Sum(r => r.CombinedBytes);
            foreach (var r in list)
            {
                r.PercentageOfTotal = grandTotal > 0 ? (r.CombinedBytes / (double)grandTotal) * 100.0 : 0.0;
                r.FormattedTotalDownload = UnitFormatter.FormatDataSize(r.TotalDownloadBytes);
                r.FormattedTotalUpload = UnitFormatter.FormatDataSize(r.TotalUploadBytes);
                r.FormattedTotal = UnitFormatter.FormatDataSize(r.CombinedBytes);
                r.FormattedCurrentDownload = UnitFormatter.FormatSpeed(r.CurrentDownloadSpeed, unit);
                r.FormattedCurrentUpload = UnitFormatter.FormatSpeed(r.CurrentUploadSpeed, unit);
                PopulateUptimeFormatting(r, timeframe, nowUtc);
            }

            // Sort
            IEnumerable<ProcessUsageRecord> sorted = sortBy.ToLowerInvariant() switch
            {
                "download" => descending
                    ? list.OrderByDescending(r => r.TotalDownloadBytes).ThenBy(r => r.ProcessName, StringComparer.OrdinalIgnoreCase)
                    : list.OrderBy(r => r.TotalDownloadBytes).ThenBy(r => r.ProcessName, StringComparer.OrdinalIgnoreCase),
                "upload" => descending
                    ? list.OrderByDescending(r => r.TotalUploadBytes).ThenBy(r => r.ProcessName, StringComparer.OrdinalIgnoreCase)
                    : list.OrderBy(r => r.TotalUploadBytes).ThenBy(r => r.ProcessName, StringComparer.OrdinalIgnoreCase),
                "name" => descending
                    ? list.OrderByDescending(r => r.ProcessName, StringComparer.OrdinalIgnoreCase)
                    : list.OrderBy(r => r.ProcessName, StringComparer.OrdinalIgnoreCase),
                "uptime" => descending
                    ? list.OrderByDescending(r => GetEffectiveUptimeSortSeconds(r, timeframe, nowUtc)).ThenBy(r => r.ProcessName, StringComparer.OrdinalIgnoreCase)
                    : list.OrderBy(r =>
                    {
                        double sec = GetEffectiveUptimeSortSeconds(r, timeframe, nowUtc);
                        return sec < 0 ? double.MaxValue : sec;
                    }).ThenBy(r => r.ProcessName, StringComparer.OrdinalIgnoreCase),
                "share" => descending
                    ? list.OrderByDescending(r => r.PercentageOfTotal).ThenByDescending(r => r.CombinedBytes).ThenBy(r => r.ProcessName, StringComparer.OrdinalIgnoreCase)
                    : list.OrderBy(r => r.PercentageOfTotal).ThenBy(r => r.CombinedBytes).ThenBy(r => r.ProcessName, StringComparer.OrdinalIgnoreCase),
                _ => descending
                    ? list.OrderByDescending(r => r.CombinedBytes).ThenBy(r => r.ProcessName, StringComparer.OrdinalIgnoreCase)
                    : list.OrderBy(r => r.CombinedBytes).ThenBy(r => r.ProcessName, StringComparer.OrdinalIgnoreCase)
            };

            return sorted.ToList();
        }
    }

    public (long TotalDownload, long TotalUpload, long TotalCombined, int ActiveCount, int ClosedCount) GetSummary(
        TrafficTimeframe timeframe)
    {
        lock (_lock)
        {
            IEnumerable<ProcessUsageRecord> records = timeframe == TrafficTimeframe.Session
                ? _sessionRecords.Values
                : AggregateHistoricalRecords(timeframe);

            long dl = 0;
            long ul = 0;
            int active = 0;
            int closed = 0;

            foreach (var r in records)
            {
                dl += r.TotalDownloadBytes;
                ul += r.TotalUploadBytes;
                if (r.IsActive) active++;
                else closed++;
            }

            return (dl, ul, dl + ul, active, closed);
        }
    }

    public (long TotalDownload, long TotalUpload, long TotalCombined) GetBillingCycleUsage(DateTime cycleStartUtc, DateTime cycleEndUtc)
    {
        lock (_lock)
        {
            long dl = 0;
            long ul = 0;

            string startDateStr = cycleStartUtc.Date.ToString("yyyy-MM-dd");
            string endDateStr = cycleEndUtc.Date.ToString("yyyy-MM-dd");

            foreach (var (dayKey, dayDict) in _history.Days)
            {
                if (string.CompareOrdinal(dayKey, startDateStr) >= 0 && string.CompareOrdinal(dayKey, endDateStr) <= 0)
                {
                    foreach (var usage in dayDict.Values)
                    {
                        dl += usage.Dl;
                        ul += usage.Ul;
                    }
                }
            }

            return (dl, ul, dl + ul);
        }
    }

    public IReadOnlyList<ProcessUsageRecord> GetBillingCycleRecords(DateTime cycleStartUtc, DateTime cycleEndUtc, SpeedUnit unit)
    {
        lock (_lock)
        {
            var result = new Dictionary<string, ProcessUsageRecord>(StringComparer.OrdinalIgnoreCase);
            string startDateStr = cycleStartUtc.Date.ToString("yyyy-MM-dd");
            string endDateStr = cycleEndUtc.Date.ToString("yyyy-MM-dd");

            foreach (var (dayKey, dayDict) in _history.Days)
            {
                if (string.CompareOrdinal(dayKey, startDateStr) >= 0 && string.CompareOrdinal(dayKey, endDateStr) <= 0)
                {
                    foreach (var (name, usage) in dayDict)
                    {
                        if (!result.TryGetValue(name, out var rec))
                        {
                            _metadataCache.TryGetValue(name, out var meta);
                            rec = new ProcessUsageRecord
                            {
                                ProcessName = name,
                                ExecutablePath = meta.ExePath,
                                Icon = meta.Icon,
                                IsActive = _sessionRecords.TryGetValue(name, out var sess) && sess.IsActive
                            };
                            result[name] = rec;
                        }

                        rec.TotalDownloadBytes += usage.Dl;
                        rec.TotalUploadBytes += usage.Ul;
                    }
                }
            }

            long totalAll = result.Values.Sum(r => r.CombinedBytes);
            foreach (var r in result.Values)
            {
                r.PercentageOfTotal = totalAll > 0 ? (double)r.CombinedBytes / totalAll * 100.0 : 0.0;
                r.FormattedTotalDownload = UnitFormatter.FormatSpeed(r.TotalDownloadBytes, unit) + " " + UnitFormatter.GetUnitLabel(unit);
                r.FormattedTotalUpload = UnitFormatter.FormatSpeed(r.TotalUploadBytes, unit) + " " + UnitFormatter.GetUnitLabel(unit);
                r.FormattedTotal = UnitFormatter.FormatSpeed(r.CombinedBytes, unit) + " " + UnitFormatter.GetUnitLabel(unit);
            }

            return result.Values.OrderByDescending(r => r.CombinedBytes).ToList();
        }
    }

    public void ResetSession()
    {
        lock (_lock)
        {
            _sessionRecords.Clear();
        }
    }

    public void ClearAllHistory()
    {
        lock (_lock)
        {
            _sessionRecords.Clear();
            _history = new HistoryStorageModel();
            try
            {
                if (File.Exists(_historyFilePath))
                {
                    File.Delete(_historyFilePath);
                }
            }
            catch
            {
                SaveHistoryInternal();
            }
            _lastSaveTime = DateTime.UtcNow;
        }
    }

    public string ExportToCsv(TrafficTimeframe timeframe)
    {
        var records = GetRecords(timeframe, SpeedUnit.MBps);
        var sb = new StringBuilder();
        sb.AppendLine("Application,Status,Download_Bytes,Upload_Bytes,Total_Bytes,Formatted_Download,Formatted_Upload,Formatted_Total,Share_Percent,Uptime_Seconds,Formatted_Uptime,First_Seen,Last_Active,Executable_Path");

        foreach (var r in records)
        {
            string status = r.IsActive ? "Active" : "Closed";
            string path = (r.ExecutablePath ?? string.Empty).Replace("\"", "\"\"");
            long uptimeSec = (long)Math.Max(0, GetEffectiveUptimeSortSeconds(r, timeframe, DateTime.UtcNow));
            sb.AppendLine($"\"{r.ProcessName}\",\"{status}\",{r.TotalDownloadBytes},{r.TotalUploadBytes},{r.CombinedBytes},\"{r.FormattedTotalDownload}\",\"{r.FormattedTotalUpload}\",\"{r.FormattedTotal}\",{r.PercentageOfTotal:F2}%,{uptimeSec},\"{r.FormattedUptime}\",{r.FirstSeenUtc:u},{r.LastActiveUtc:u},\"{path}\"");
        }

        return sb.ToString();
    }

    public void SaveHistory()
    {
        lock (_lock)
        {
            SaveHistoryInternal();
        }
    }

    private void SaveHistoryInternal()
    {
        try
        {
            string json = JsonSerializer.Serialize(_history, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_historyFilePath, json);
            _lastSaveTime = DateTime.UtcNow;
        }
        catch
        {
            // Silently absorb transient file lock issues
        }
    }

    private void LoadHistory()
    {
        lock (_lock)
        {
            try
            {
                if (File.Exists(_historyFilePath))
                {
                    string json = File.ReadAllText(_historyFilePath);
                    var data = JsonSerializer.Deserialize<HistoryStorageModel>(json);
                    if (data != null)
                    {
                        _history = data;
                        PruneOldHistory();
                    }
                }
            }
            catch
            {
                _history = new HistoryStorageModel();
            }
        }
    }

    private void PruneOldHistory()
    {
        // Keep up to 30 days
        var cutoff = DateTime.UtcNow.AddDays(-30).ToString("yyyy-MM-dd");
        var keysToRemove = _history.Days.Keys.Where(k => string.CompareOrdinal(k, cutoff) < 0).ToList();
        foreach (var key in keysToRemove)
        {
            _history.Days.Remove(key);
        }
    }

    private List<ProcessUsageRecord> AggregateHistoricalRecords(TrafficTimeframe timeframe)
    {
        var result = new Dictionary<string, ProcessUsageRecord>(StringComparer.OrdinalIgnoreCase);
        string todayStr = DateTime.UtcNow.ToString("yyyy-MM-dd");
        string monthPrefix = DateTime.UtcNow.ToString("yyyy-MM");

        foreach (var (dayKey, dayDict) in _history.Days)
        {
            bool include = timeframe switch
            {
                TrafficTimeframe.Today => dayKey == todayStr,
                TrafficTimeframe.Month => dayKey.StartsWith(monthPrefix, StringComparison.Ordinal),
                _ => true
            };

            if (!include) continue;

            foreach (var (name, usage) in dayDict)
            {
                if (!result.TryGetValue(name, out var rec))
                {
                    _metadataCache.TryGetValue(name, out var meta);
                    rec = new ProcessUsageRecord
                    {
                        ProcessName = name,
                        ExecutablePath = meta.ExePath,
                        Icon = meta.Icon,
                        IsActive = _sessionRecords.TryGetValue(name, out var sess) && sess.IsActive
                    };
                    result[name] = rec;
                }

                rec.TotalDownloadBytes += usage.Dl;
                rec.TotalUploadBytes += usage.Ul;
                rec.ActiveSeconds += usage.ActiveSec;
            }
        }

        return result.Values.ToList();
    }

    private static double GetEffectiveUptimeSortSeconds(ProcessUsageRecord r, TrafficTimeframe timeframe, DateTime nowUtc)
    {
        if (timeframe == TrafficTimeframe.Session)
        {
            if (!r.IsActive) return -1;
            if (r.ProcessStartTimeUtc.HasValue)
            {
                return Math.Max(0, (nowUtc - r.ProcessStartTimeUtc.Value).TotalSeconds);
            }
            return r.ActiveSeconds > 0
                ? r.ActiveSeconds
                : Math.Max(0, (nowUtc - r.FirstSeenUtc).TotalSeconds);
        }

        return r.ActiveSeconds;
    }

    private static void PopulateUptimeFormatting(ProcessUsageRecord r, TrafficTimeframe timeframe, DateTime nowUtc)
    {
        if (timeframe == TrafficTimeframe.Session)
        {
            if (r.IsActive)
            {
                if (r.ProcessStartTimeUtc.HasValue)
                {
                    var osUptime = nowUtc - r.ProcessStartTimeUtc.Value;
                    r.FormattedUptime = UnitFormatter.FormatUptime(osUptime);
                    string tracked = r.ActiveSeconds > 0 ? $" | Tracked active: {UnitFormatter.FormatUptime(r.ActiveSeconds)}" : string.Empty;
                    r.UptimeTooltip = $"Started: {r.ProcessStartTimeUtc.Value.ToLocalTime():g}{tracked}";
                }
                else
                {
                    long fallbackSec = r.ActiveSeconds > 0
                        ? r.ActiveSeconds
                        : Math.Max(1, (long)(nowUtc - r.FirstSeenUtc).TotalSeconds);
                    r.FormattedUptime = UnitFormatter.FormatUptime(fallbackSec);
                    r.UptimeTooltip = $"Tracked active: {r.FormattedUptime} (first seen {r.FirstSeenUtc.ToLocalTime():g})";
                }
            }
            else
            {
                r.FormattedUptime = "—";
                r.UptimeTooltip = r.ActiveSeconds > 0
                    ? $"Closed (tracked {UnitFormatter.FormatUptime(r.ActiveSeconds)}, last active {r.LastActiveUtc.ToLocalTime():g})"
                    : $"Closed (last active {r.LastActiveUtc.ToLocalTime():g})";
            }

            return;
        }

        r.FormattedUptime = UnitFormatter.FormatUptime(r.ActiveSeconds);
        r.UptimeTooltip = r.ActiveSeconds > 0
            ? $"Tracked active time in period: {r.FormattedUptime}"
            : "No active duration recorded";
    }

    private static ProcessUsageRecord CloneRecord(ProcessUsageRecord src)
    {
        return new ProcessUsageRecord
        {
            ProcessName = src.ProcessName,
            TotalDownloadBytes = src.TotalDownloadBytes,
            TotalUploadBytes = src.TotalUploadBytes,
            CurrentDownloadSpeed = src.CurrentDownloadSpeed,
            CurrentUploadSpeed = src.CurrentUploadSpeed,
            IsActive = src.IsActive,
            ExecutablePath = src.ExecutablePath,
            Icon = src.Icon,
            FirstSeenUtc = src.FirstSeenUtc,
            LastActiveUtc = src.LastActiveUtc,
            ProcessStartTimeUtc = src.ProcessStartTimeUtc,
            ActiveSeconds = src.ActiveSeconds
        };
    }
}

