using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows.Media;
using InternetMeter.Models;
using Microsoft.Win32;

namespace InternetMeter.Services;

public class TrafficJournalService : ITrafficJournalService
{
    public const int RetentionDays = 365;
    private const double BackgroundSaveIntervalSeconds = 60.0;
    private static readonly JsonSerializerOptions CompactJsonOptions = new() { WriteIndented = false };
    private static readonly Lazy<IReadOnlyDictionary<string, string>> InstalledExeIndex = new(BuildInstalledExeIndex);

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
        public Dictionary<string, string>? ExePaths { get; set; }
    }

    private readonly object _lock = new();
    private readonly object _saveFileLock = new();
    private readonly Dictionary<string, ProcessUsageRecord> _sessionRecords = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (string? ExePath, ImageSource? Icon)> _metadataCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _attemptedIconResolution = new(StringComparer.OrdinalIgnoreCase);
    private HistoryStorageModel _history = new();

    private readonly string _historyFilePath;
    private DateTime _lastSaveTime = DateTime.UtcNow;
    private int _backgroundSaveQueued;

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
                _metadataCache.TryGetValue(normalizedName, out var existingMeta);
                string? resolvedPath = !string.IsNullOrEmpty(exePath) ? exePath : existingMeta.ExePath;
                ImageSource? resolvedIcon = icon ?? existingMeta.Icon;
                _metadataCache[normalizedName] = (resolvedPath, resolvedIcon);

                if (!string.IsNullOrEmpty(resolvedPath))
                {
                    _history.ExePaths ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    _history.ExePaths[normalizedName] = resolvedPath;

                    if (resolvedIcon == null)
                    {
                        _attemptedIconResolution.Remove(normalizedName);
                    }
                }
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
                if ((DateTime.UtcNow - _lastSaveTime).TotalSeconds >= BackgroundSaveIntervalSeconds)
                {
                    EnqueueBackgroundSaveLocked();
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

                if ((DateTime.UtcNow - _lastSaveTime).TotalSeconds >= BackgroundSaveIntervalSeconds)
                {
                    EnqueueBackgroundSaveLocked();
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
        List<ProcessUsageRecord> result;
        List<(string ProcessName, string? KnownPath)>? pendingIcons = null;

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
                double dlShare = grandTotal > 0 ? (r.TotalDownloadBytes / (double)grandTotal) * 100.0 : 0.0;
                double ulShare = grandTotal > 0 ? (r.TotalUploadBytes / (double)grandTotal) * 100.0 : 0.0;
                r.DownloadSharePercent = dlShare;
                r.UploadSharePercent = ulShare;
                r.PercentageOfTotal = dlShare + ulShare;
                r.RemainingSharePercent = Math.Max(0.0, 100.0 - r.PercentageOfTotal);

                var (dlVal, dlUnit) = UnitFormatter.FormatDataSizeParts(r.TotalDownloadBytes);
                var (ulVal, ulUnit) = UnitFormatter.FormatDataSizeParts(r.TotalUploadBytes);
                var (totVal, totUnit) = UnitFormatter.FormatDataSizeParts(r.CombinedBytes);

                r.FormattedTotalDownloadValue = dlVal;
                r.FormattedTotalDownloadUnit = dlUnit;
                r.FormattedTotalDownload = $"{dlVal} {dlUnit}";

                r.FormattedTotalUploadValue = ulVal;
                r.FormattedTotalUploadUnit = ulUnit;
                r.FormattedTotalUpload = $"{ulVal} {ulUnit}";

                r.FormattedTotalValue = totVal;
                r.FormattedTotalUnit = totUnit;
                r.FormattedTotal = $"{totVal} {totUnit}";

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

            result = sorted.ToList();
            foreach (var r in result)
            {
                if (r.Icon == null && _attemptedIconResolution.Add(r.ProcessName))
                {
                    pendingIcons ??= new List<(string, string?)>();
                    pendingIcons.Add((r.ProcessName, r.ExecutablePath));
                }
            }
        }

        if (pendingIcons != null)
        {
            ResolveAndApplyIcons(result, pendingIcons);
        }

        return result;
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
            _metadataCache.Clear();
            _attemptedIconResolution.Clear();
            _history = new HistoryStorageModel();
            _lastSaveTime = DateTime.UtcNow;

            lock (_saveFileLock)
            {
                try
                {
                    if (File.Exists(_historyFilePath))
                    {
                        File.Delete(_historyFilePath);
                    }
                    string tempPath = _historyFilePath + ".tmp";
                    if (File.Exists(tempPath))
                    {
                        File.Delete(tempPath);
                    }
                }
                catch
                {
                    SaveHistoryInternal();
                }
            }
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

    public int GetTrackedDayCount(TrafficTimeframe timeframe)
    {
        if (timeframe == TrafficTimeframe.Session)
        {
            return 1;
        }

        lock (_lock)
        {
            var (todayStr, monthPrefix, rollingYearCutoff) = GetDateFilterBounds();
            int count = _history.Days.Keys.Count(dayKey =>
                IsDayIncluded(dayKey, timeframe, todayStr, monthPrefix, rollingYearCutoff));
            return Math.Max(1, count);
        }
    }

    public void SaveHistory()
    {
        lock (_lock)
        {
            SaveHistoryInternal();
        }
    }

    private void EnqueueBackgroundSaveLocked()
    {
        _lastSaveTime = DateTime.UtcNow;
        if (Interlocked.Exchange(ref _backgroundSaveQueued, 1) == 1)
        {
            return;
        }

        var snapshot = CreateHistorySnapshotLocked();
        _ = Task.Run(() =>
        {
            try
            {
                WriteHistoryToDisk(snapshot);
            }
            finally
            {
                Interlocked.Exchange(ref _backgroundSaveQueued, 0);
            }
        });
    }

    private HistoryStorageModel CreateHistorySnapshotLocked()
    {
        var clone = new HistoryStorageModel
        {
            Version = _history.Version,
            Days = new Dictionary<string, Dictionary<string, ProcessDailyUsage>>(_history.Days.Count)
        };

        foreach (var (dayKey, dayDict) in _history.Days)
        {
            var clonedDay = new Dictionary<string, ProcessDailyUsage>(dayDict.Count, StringComparer.OrdinalIgnoreCase);
            foreach (var (appName, usage) in dayDict)
            {
                clonedDay[appName] = new ProcessDailyUsage
                {
                    Dl = usage.Dl,
                    Ul = usage.Ul,
                    ActiveSec = usage.ActiveSec
                };
            }
            clone.Days[dayKey] = clonedDay;
        }

        if (_history.ExePaths != null && _history.ExePaths.Count > 0)
        {
            clone.ExePaths = new Dictionary<string, string>(_history.ExePaths, StringComparer.OrdinalIgnoreCase);
        }

        return clone;
    }

    private void SaveHistoryInternal()
    {
        var snapshot = CreateHistorySnapshotLocked();
        WriteHistoryToDisk(snapshot);
        _lastSaveTime = DateTime.UtcNow;
    }

    private void WriteHistoryToDisk(HistoryStorageModel model)
    {
        lock (_saveFileLock)
        {
            try
            {
                string? dir = Path.GetDirectoryName(_historyFilePath);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                string json = JsonSerializer.Serialize(model, CompactJsonOptions);
                string tempPath = _historyFilePath + ".tmp";
                File.WriteAllText(tempPath, json);
                File.Move(tempPath, _historyFilePath, overwrite: true);
            }
            catch
            {
                // Silently absorb transient file lock issues
            }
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
                        HydrateMetadataFromHistoryLocked();
                    }
                }
            }
            catch
            {
                _history = new HistoryStorageModel();
            }
        }
    }

    private void HydrateMetadataFromHistoryLocked()
    {
        if (_history.ExePaths == null) return;
        if (_history.ExePaths.Comparer != StringComparer.OrdinalIgnoreCase)
        {
            _history.ExePaths = new Dictionary<string, string>(_history.ExePaths, StringComparer.OrdinalIgnoreCase);
        }

        foreach (var (name, path) in _history.ExePaths)
        {
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(path)) continue;
            if (!_metadataCache.TryGetValue(name, out var existing) || string.IsNullOrEmpty(existing.ExePath))
            {
                _metadataCache[name] = (path, existing.Icon);
                _attemptedIconResolution.Remove(name);
            }
        }
    }

    private void ResolveAndApplyIcons(
        List<ProcessUsageRecord> records,
        List<(string ProcessName, string? KnownPath)> pending)
    {
        var resolved = new Dictionary<string, (string? ExePath, ImageSource? Icon)>(StringComparer.OrdinalIgnoreCase);
        string[]? pathDirs = null;

        foreach (var (processName, knownPath) in pending)
        {
            string? exePath = !string.IsNullOrWhiteSpace(knownPath)
                ? knownPath
                : TryResolveExecutablePathFromEnvironment(processName, ref pathDirs);

            ImageSource? icon = ProcessNetworkService.TryExtractIconFromFile(exePath);
            if (!string.IsNullOrEmpty(exePath) || icon != null)
            {
                resolved[processName] = (exePath, icon);
            }
        }

        if (resolved.Count == 0)
            return;

        foreach (var r in records)
        {
            if (resolved.TryGetValue(r.ProcessName, out var meta))
            {
                if (string.IsNullOrEmpty(r.ExecutablePath) && !string.IsNullOrEmpty(meta.ExePath))
                {
                    r.ExecutablePath = meta.ExePath;
                }
                if (r.Icon == null && meta.Icon != null)
                {
                    r.Icon = meta.Icon;
                }
            }
        }

        lock (_lock)
        {
            foreach (var (name, meta) in resolved)
            {
                _metadataCache.TryGetValue(name, out var existing);
                string? finalPath = !string.IsNullOrEmpty(existing.ExePath) ? existing.ExePath : meta.ExePath;
                ImageSource? finalIcon = existing.Icon ?? meta.Icon;
                _metadataCache[name] = (finalPath, finalIcon);

                if (!string.IsNullOrEmpty(finalPath))
                {
                    _history.ExePaths ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    _history.ExePaths.TryAdd(name, finalPath);
                }

                if (_sessionRecords.TryGetValue(name, out var sessionRec))
                {
                    if (string.IsNullOrEmpty(sessionRec.ExecutablePath) && !string.IsNullOrEmpty(finalPath))
                    {
                        sessionRec.ExecutablePath = finalPath;
                    }
                    if (sessionRec.Icon == null && finalIcon != null)
                    {
                        sessionRec.Icon = finalIcon;
                    }
                }
            }
        }
    }

    private static string? TryResolveExecutablePathFromEnvironment(string processName, ref string[]? pathDirs)
    {
        if (string.IsNullOrWhiteSpace(processName) ||
            !processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
            processName.Contains('/') ||
            processName.Contains('\\') ||
            string.Equals(processName, "System.exe", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(processName, "Idle.exe", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string? hit = TryReadAppPath(RegistryHive.CurrentUser, RegistryView.Default, processName)
            ?? TryReadAppPath(RegistryHive.LocalMachine, RegistryView.Registry64, processName)
            ?? TryReadAppPath(RegistryHive.LocalMachine, RegistryView.Registry32, processName)
            ?? TryNormalizeExistingExe(Path.Combine(Environment.SystemDirectory, processName))
            ?? TryNormalizeExistingExe(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), processName));

        if (hit != null)
            return hit;

        pathDirs ??= (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (string dir in pathDirs)
        {
            if (string.IsNullOrWhiteSpace(dir)) continue;
            try
            {
                hit = TryNormalizeExistingExe(Path.Combine(dir.Trim('"'), processName));
                if (hit != null) return hit;
            }
            catch
            {
                // Ignore invalid PATH directory segment
            }
        }

        return InstalledExeIndex.Value.TryGetValue(processName, out string? indexedPath) && File.Exists(indexedPath)
            ? indexedPath
            : null;
    }

    private static string? TryReadAppPath(RegistryHive hive, RegistryView view, string processName)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var key = baseKey.OpenSubKey($@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\{processName}");
            return TryNormalizeExistingExe(key?.GetValue(null) as string);
        }
        catch
        {
            return null;
        }
    }

    private static IReadOnlyDictionary<string, string> BuildInstalledExeIndex()
    {
        var index = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var extraRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        IndexUninstallRegistry(RegistryHive.CurrentUser, RegistryView.Default, index, extraRoots);
        IndexUninstallRegistry(RegistryHive.LocalMachine, RegistryView.Registry64, index, extraRoots);
        IndexUninstallRegistry(RegistryHive.LocalMachine, RegistryView.Registry32, index, extraRoots);

        var scanTargets = new List<(string? Dir, int MaxDepth, bool SkipReparsePoints)>
        {
            (Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), 3, true),
            (Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), 3, true)
        };

        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(localAppData))
        {
            scanTargets.Add((Path.Combine(localAppData, "Programs"), 2, true));
            scanTargets.Add((localAppData, 1, true));
            scanTargets.Add((Path.Combine(localAppData, "Microsoft", "WindowsApps"), 0, false));
        }

        foreach (string dir in extraRoots)
        {
            scanTargets.Add((dir, 1, true));
        }

        foreach (var (dir, maxDepth, skipReparsePoints) in scanTargets)
        {
            IndexExecutablesInDirectory(dir, maxDepth, skipReparsePoints, index);
        }

        return index;
    }

    private static void IndexUninstallRegistry(
        RegistryHive hive,
        RegistryView view,
        Dictionary<string, string> index,
        HashSet<string> extraRoots)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var uninstall = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
            if (uninstall == null) return;

            foreach (string subKeyName in uninstall.GetSubKeyNames())
            {
                try
                {
                    using var appKey = uninstall.OpenSubKey(subKeyName);
                    if (appKey == null) continue;

                    string? exeFromIcon = TryNormalizeExistingExe(appKey.GetValue("DisplayIcon") as string);
                    if (exeFromIcon != null)
                    {
                        index.TryAdd(Path.GetFileName(exeFromIcon), exeFromIcon);
                    }

                    if (appKey.GetValue("InstallLocation") is string rawDir && !string.IsNullOrWhiteSpace(rawDir))
                    {
                        string cleanedDir = Environment.ExpandEnvironmentVariables(rawDir.Trim()).Trim('"').TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                        if (cleanedDir.Length > 3 && Directory.Exists(cleanedDir) && !IsBroadSystemDirectory(cleanedDir))
                        {
                            extraRoots.Add(cleanedDir);
                        }
                    }
                }
                catch
                {
                    // Skip inaccessible uninstall entry
                }
            }
        }
        catch
        {
            // Skip inaccessible registry hive
        }
    }

    private static bool IsBroadSystemDirectory(string dir)
    {
        string normalized = dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return string.Equals(normalized, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, Environment.SystemDirectory, StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), StringComparison.OrdinalIgnoreCase);
    }

    internal static void IndexExecutablesInDirectory(
        string? rootDir,
        int maxDepth,
        bool skipReparsePoints,
        Dictionary<string, string> index)
    {
        if (string.IsNullOrWhiteSpace(rootDir) || !Directory.Exists(rootDir))
            return;

        try
        {
            var options = new EnumerationOptions
            {
                IgnoreInaccessible = true,
                RecurseSubdirectories = maxDepth > 0,
                MaxRecursionDepth = maxDepth,
                ReturnSpecialDirectories = false,
                AttributesToSkip = skipReparsePoints
                    ? FileAttributes.ReparsePoint | FileAttributes.System
                    : FileAttributes.System
            };

            foreach (string exePath in Directory.EnumerateFiles(rootDir, "*.exe", options))
            {
                string fileName = Path.GetFileName(exePath);
                if (!string.IsNullOrEmpty(fileName))
                {
                    index.TryAdd(fileName, exePath);
                }
            }
        }
        catch
        {
            // Skip unreadable install roots
        }
    }

    internal static string? TryNormalizeExistingExe(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        try
        {
            string candidate = Environment.ExpandEnvironmentVariables(raw.Trim()).Trim('"');
            int commaIdx = candidate.LastIndexOf(',');
            if (commaIdx > 0 && int.TryParse(candidate.AsSpan(commaIdx + 1).Trim(), out _))
            {
                candidate = candidate[..commaIdx].Trim().Trim('"');
            }

            if (candidate.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(candidate))
                return candidate;
        }
        catch
        {
            // Ignore invalid path characters
        }

        return null;
    }

    private void PruneOldHistory()
    {
        // Keep up to 365 rolling days (1 year)
        var cutoff = DateTime.UtcNow.AddDays(-RetentionDays).ToString("yyyy-MM-dd");
        var keysToRemove = _history.Days.Keys.Where(k => string.CompareOrdinal(k, cutoff) < 0).ToList();
        foreach (var key in keysToRemove)
        {
            _history.Days.Remove(key);
        }
    }

    private static (string TodayStr, string MonthPrefix, string RollingYearCutoff) GetDateFilterBounds()
    {
        DateTime nowUtc = DateTime.UtcNow;
        return (
            nowUtc.ToString("yyyy-MM-dd"),
            nowUtc.ToString("yyyy-MM"),
            nowUtc.AddDays(-RetentionDays).ToString("yyyy-MM-dd")
        );
    }

    private static bool IsDayIncluded(
        string dayKey,
        TrafficTimeframe timeframe,
        string todayStr,
        string monthPrefix,
        string rollingYearCutoff) => timeframe switch
        {
            TrafficTimeframe.Today => dayKey == todayStr,
            TrafficTimeframe.Month => dayKey.StartsWith(monthPrefix, StringComparison.Ordinal),
            TrafficTimeframe.Year => string.CompareOrdinal(dayKey, rollingYearCutoff) >= 0,
            _ => true
        };

    private List<ProcessUsageRecord> AggregateHistoricalRecords(TrafficTimeframe timeframe)
    {
        var result = new Dictionary<string, ProcessUsageRecord>(StringComparer.OrdinalIgnoreCase);
        var (todayStr, monthPrefix, rollingYearCutoff) = GetDateFilterBounds();

        foreach (var (dayKey, dayDict) in _history.Days)
        {
            if (!IsDayIncluded(dayKey, timeframe, todayStr, monthPrefix, rollingYearCutoff)) continue;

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

