using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using InternetMeter.Common;
using InternetMeter.Models;

namespace InternetMeter.Services;

public class ProcessNetworkService : IProcessNetworkService, IDisposable
{
    private record ProcessSnapshot(ulong ReadBytes, ulong WriteBytes, long TimestampTicks);
    private record CachedMetadata(string Name, ImageSource? Icon, string? ExePath, DateTime? StartTimeUtc, long CachedAtTicks);
    private record ProcessCandidate(int Pid, string Name, ImageSource? Icon, string? ExePath, double DlSpeed, double UlSpeed);

    private readonly Dictionary<int, ProcessSnapshot> _snapshots = new();
    private readonly Dictionary<int, CachedMetadata> _metadataCache = new();
    private readonly Stopwatch _stopwatch = Stopwatch.StartNew();
    private readonly List<ProcessCandidate> _latestCandidates = new();
    private readonly IEtwNetworkMonitor _etwMonitor;
    private readonly Func<int, (string Name, ImageSource? Icon, string? ExePath)>? _customMetadataResolver;
    private readonly Func<int, DateTime?>? _customStartTimeResolver;
    private long _lastEtwTicks;
    private long _lastActiveTicks;
    private double _activeSecondsAccumulator;

    public ITrafficJournalService Journal { get; }
    public bool IsKernelTrackingActive => _etwMonitor.IsRunning;
    public bool IsElevated => _etwMonitor.IsElevated;

    public ProcessNetworkService(
        ITrafficJournalService? journal = null,
        IEtwNetworkMonitor? etwMonitor = null,
        Func<int, (string Name, ImageSource? Icon, string? ExePath)>? metadataResolver = null,
        Func<int, DateTime?>? startTimeResolver = null)
    {
        Journal = journal ?? new TrafficJournalService();
        _etwMonitor = etwMonitor ?? new EtwNetworkMonitorService();
        _customMetadataResolver = metadataResolver;
        _customStartTimeResolver = startTimeResolver;
        _lastEtwTicks = _stopwatch.ElapsedTicks;
        _lastActiveTicks = _lastEtwTicks;

        // Automatically activate kernel ETW when privileges allow
        _etwMonitor.Start();
    }

    public void UpdateTraffic(
        long systemDeltaDlBytes,
        long systemDeltaUlBytes,
        double systemDlRate,
        double systemUlRate)
    {
        long nowTicks = _stopwatch.ElapsedTicks;

        if (_etwMonitor.IsRunning)
        {
            UpdateTrafficFromEtw(nowTicks, systemDeltaDlBytes, systemDeltaUlBytes);
            return;
        }

        UpdateTrafficFallback(nowTicks, systemDeltaDlBytes, systemDeltaUlBytes);
    }

    private long ConsumeElapsedActiveSeconds(long nowTicks)
    {
        double dt = (nowTicks - _lastActiveTicks) / (double)Stopwatch.Frequency;
        _lastActiveTicks = nowTicks;
        if (dt <= 0) return 0;

        _activeSecondsAccumulator += Math.Min(dt, 10.0);
        long wholeSeconds = (long)_activeSecondsAccumulator;
        if (wholeSeconds > 0)
        {
            _activeSecondsAccumulator -= wholeSeconds;
        }
        return wholeSeconds;
    }

    private static void TrackEarliestStartTime(
        IDictionary<string, DateTime?> earliestStartTimes,
        string name,
        DateTime? startTimeUtc)
    {
        if (!startTimeUtc.HasValue) return;
        if (!earliestStartTimes.TryGetValue(name, out var existing) || !existing.HasValue || startTimeUtc.Value < existing.Value)
        {
            earliestStartTimes[name] = startTimeUtc.Value;
        }
    }

    private void UpdateTrafficFromEtw(long nowTicks, long systemDeltaDlBytes, long systemDeltaUlBytes)
    {
        double dt = Math.Max(0.1, (nowTicks - _lastEtwTicks) / (double)Stopwatch.Frequency);
        _lastEtwTicks = nowTicks;
        long elapsedActiveSeconds = ConsumeElapsedActiveSeconds(nowTicks);

        var etwDeltas = _etwMonitor.DrainTrafficDeltas();
        var activePids = NativeMethods.GetActiveNetworkPids();
        var activeNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var earliestStartTimes = new Dictionary<string, DateTime?>(StringComparer.OrdinalIgnoreCase);

        long totalEtwRx = 0;
        long totalEtwTx = 0;
        foreach (var kv in etwDeltas)
        {
            totalEtwRx += kv.Value.ReceivedBytes;
            totalEtwTx += kv.Value.SentBytes;
        }

        _latestCandidates.Clear();

        foreach (var kv in etwDeltas)
        {
            int pid = kv.Key;
            long rawRx = kv.Value.ReceivedBytes;
            long rawTx = kv.Value.SentBytes;

            long calibratedRx = CalibrateEtwDelta(rawRx, totalEtwRx, systemDeltaDlBytes);
            long calibratedTx = CalibrateEtwDelta(rawTx, totalEtwTx, systemDeltaUlBytes);
            double dlSpeed = calibratedRx / dt;
            double ulSpeed = calibratedTx / dt;

            var (name, icon, exePath, startTimeUtc) = ResolveMetadata(pid, nowTicks);
            activeNames.Add(name);
            TrackEarliestStartTime(earliestStartTimes, name, startTimeUtc);

            Journal.RecordTraffic(name, exePath, icon, calibratedRx, calibratedTx, dlSpeed, ulSpeed, true, startTimeUtc);

            if (dlSpeed > 100 || ulSpeed > 100)
            {
                _latestCandidates.Add(new ProcessCandidate(pid, name, icon, exePath, dlSpeed, ulSpeed));
            }
        }

        // Keep processes with idle open sockets marked active in the journal
        foreach (int pid in activePids)
        {
            if (pid > 0)
            {
                var (name, _, _, startTimeUtc) = ResolveMetadata(pid, nowTicks);
                activeNames.Add(name);
                TrackEarliestStartTime(earliestStartTimes, name, startTimeUtc);
            }
        }

        Journal.UpdateActiveProcessList(activeNames, earliestStartTimes, elapsedActiveSeconds);
        PruneMetadataCache(activePids, etwDeltas);
    }

    private static long CalibrateEtwDelta(long rawDelta, long totalEtwDelta, long systemDeltaBytes)
    {
        if (systemDeltaBytes <= 0 || rawDelta <= 0) return 0;
        if (totalEtwDelta <= systemDeltaBytes) return rawDelta;

        double share = (double)rawDelta / totalEtwDelta;
        return (long)Math.Round(systemDeltaBytes * share);
    }

    private void UpdateTrafficFallback(long nowTicks, long systemDeltaDlBytes, long systemDeltaUlBytes)
    {
        long elapsedActiveSeconds = ConsumeElapsedActiveSeconds(nowTicks);
        var activePids = NativeMethods.GetActiveNetworkPids();
        var rawDeltas = new List<(int Pid, ulong DeltaRead, ulong DeltaWrite, double Dt, ulong ReadBytes, ulong WriteBytes)>();
        var activeNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var earliestStartTimes = new Dictionary<string, DateTime?>(StringComparer.OrdinalIgnoreCase);

        foreach (int pid in activePids)
        {
            if (pid <= 0) continue;

            if (NativeMethods.TryGetProcessIoBytes(pid, out ulong readBytes, out ulong writeBytes))
            {
                if (_snapshots.TryGetValue(pid, out var prev))
                {
                    double dt = (nowTicks - prev.TimestampTicks) / (double)Stopwatch.Frequency;
                    if (dt >= 0.25)
                    {
                        ulong deltaRead = readBytes >= prev.ReadBytes ? readBytes - prev.ReadBytes : 0;
                        ulong deltaWrite = writeBytes >= prev.WriteBytes ? writeBytes - prev.WriteBytes : 0;

                        rawDeltas.Add((pid, deltaRead, deltaWrite, dt, readBytes, writeBytes));
                    }
                }
                else
                {
                    _snapshots[pid] = new ProcessSnapshot(readBytes, writeBytes, nowTicks);
                    var (name, _, _, startTimeUtc) = ResolveMetadata(pid, nowTicks);
                    activeNames.Add(name);
                    TrackEarliestStartTime(earliestStartTimes, name, startTimeUtc);
                }
            }
        }

        // Aggregate raw process deltas to calibrate against NIC physical traffic
        ulong totalRawRead = 0;
        ulong totalRawWrite = 0;
        foreach (var item in rawDeltas)
        {
            totalRawRead += item.DeltaRead;
            totalRawWrite += item.DeltaWrite;
        }

        _latestCandidates.Clear();
        long attributedDl = 0;
        long attributedUl = 0;

        foreach (var item in rawDeltas)
        {
            _snapshots[item.Pid] = new ProcessSnapshot(item.ReadBytes, item.WriteBytes, nowTicks);

            var (name, icon, exePath, startTimeUtc) = ResolveMetadata(item.Pid, nowTicks);
            activeNames.Add(name);
            TrackEarliestStartTime(earliestStartTimes, name, startTimeUtc);

            // Calibrate Download: local disk reads (file copies, cached assets) filtered out
            ulong calibratedDeltaRead;
            double calibratedDlSpeed;
            if (systemDeltaDlBytes <= 0)
            {
                calibratedDeltaRead = 0;
                calibratedDlSpeed = 0;
            }
            else if (totalRawRead <= (ulong)systemDeltaDlBytes)
            {
                calibratedDeltaRead = item.DeltaRead;
                calibratedDlSpeed = item.Dt > 0 ? calibratedDeltaRead / item.Dt : 0;
            }
            else
            {
                double share = totalRawRead > 0 ? (double)item.DeltaRead / totalRawRead : 0;
                calibratedDeltaRead = (ulong)Math.Round((double)systemDeltaDlBytes * share);
                calibratedDlSpeed = item.Dt > 0 ? calibratedDeltaRead / item.Dt : 0;
            }

            // Calibrate Upload: local disk writes (browser disk cache, sqlite, leveldb) filtered out
            ulong calibratedDeltaWrite;
            double calibratedUlSpeed;
            if (systemDeltaUlBytes <= 0)
            {
                calibratedDeltaWrite = 0;
                calibratedUlSpeed = 0;
            }
            else if (totalRawWrite <= (ulong)systemDeltaUlBytes)
            {
                calibratedDeltaWrite = item.DeltaWrite;
                calibratedUlSpeed = item.Dt > 0 ? calibratedDeltaWrite / item.Dt : 0;
            }
            else
            {
                double share = totalRawWrite > 0 ? (double)item.DeltaWrite / totalRawWrite : 0;
                calibratedDeltaWrite = (ulong)Math.Round((double)systemDeltaUlBytes * share);
                calibratedUlSpeed = item.Dt > 0 ? calibratedDeltaWrite / item.Dt : 0;
            }

            attributedDl += (long)calibratedDeltaRead;
            attributedUl += (long)calibratedDeltaWrite;

            // Record true calibrated network traffic to persistent & session journal
            Journal.RecordTraffic(name, exePath, icon, (long)calibratedDeltaRead, (long)calibratedDeltaWrite, calibratedDlSpeed, calibratedUlSpeed, true, startTimeUtc);

            if (calibratedDlSpeed > 100 || calibratedUlSpeed > 100)
            {
                _latestCandidates.Add(new ProcessCandidate(item.Pid, name, icon, exePath, calibratedDlSpeed, calibratedUlSpeed));
            }
        }

        // Track Winsock/kernel traffic that non-Admin IO counters cannot observe
        long unattributedDl = Math.Max(0, systemDeltaDlBytes - attributedDl);
        long unattributedUl = Math.Max(0, systemDeltaUlBytes - attributedUl);
        if (unattributedDl > 4096 || unattributedUl > 4096)
        {
            const string unattributedName = "System / Unattributed (Needs Admin)";
            activeNames.Add(unattributedName);
            Journal.RecordTraffic(unattributedName, null, null, unattributedDl, unattributedUl, unattributedDl, unattributedUl, true);
        }

        // Inform journal of currently active processes
        Journal.UpdateActiveProcessList(activeNames, earliestStartTimes, elapsedActiveSeconds);

        // Cleanup stale PID snapshots
        if (_snapshots.Count > 250)
        {
            var staleKeys = _snapshots.Keys.Where(k => !activePids.Contains(k)).ToList();
            foreach (var k in staleKeys)
            {
                _snapshots.Remove(k);
                _metadataCache.Remove(k);
            }
        }
    }

    private void PruneMetadataCache(HashSet<int> activePids, IReadOnlyDictionary<int, (long ReceivedBytes, long SentBytes)> etwDeltas)
    {
        if (_metadataCache.Count <= 250) return;

        var staleKeys = _metadataCache.Keys
            .Where(k => !activePids.Contains(k) && !etwDeltas.ContainsKey(k))
            .ToList();
        foreach (var k in staleKeys)
        {
            _metadataCache.Remove(k);
        }
    }

    public IReadOnlyList<ProcessTrafficInfo> GetTopProcesses(
        int maxCount,
        SpeedUnit unit,
        bool isTotalMode,
        double totalSystemDownloadBytes = 0,
        double totalSystemUploadBytes = 0)
    {
        if (maxCount <= 0) maxCount = 4;

        if (isTotalMode)
        {
            var records = Journal.GetRecords(TrafficTimeframe.Session, unit, sortBy: "Total", descending: true);
            var totalList = new List<ProcessTrafficInfo>();

            foreach (var r in records.Take(maxCount))
            {
                totalList.Add(new ProcessTrafficInfo
                {
                    ProcessId = 0,
                    ProcessName = r.ProcessName,
                    DownloadSpeedBytes = r.CurrentDownloadSpeed,
                    UploadSpeedBytes = r.CurrentUploadSpeed,
                    TotalBytes = r.CombinedBytes,
                    FormattedDownloadSpeed = r.FormattedCurrentDownload,
                    FormattedUploadSpeed = r.FormattedCurrentUpload,
                    FormattedTotalData = r.FormattedTotal,
                    PercentageOfTotal = r.PercentageOfTotal,
                    IsActive = r.IsActive,
                    ExecutablePath = r.ExecutablePath,
                    Icon = r.Icon,
                    DisplayValueMain = $"{r.FormattedTotal} ({r.PercentageOfTotal:F0}%)",
                    DisplayValueSecondary = r.IsActive ? "active" : "[closed]"
                });
            }

            return totalList;
        }

        if (_latestCandidates.Count == 0 && !isTotalMode)
        {
            long estDl = (long)totalSystemDownloadBytes;
            long estUl = (long)totalSystemUploadBytes;
            UpdateTraffic(estDl, estUl, totalSystemDownloadBytes, totalSystemUploadBytes);
        }

        if (_latestCandidates.Count == 0)
        {
            return Array.Empty<ProcessTrafficInfo>();
        }

        // Group by process name so multi-PID apps (like Brave or Discord) show as one combined row in Live mode
        var grouped = _latestCandidates
            .GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => new
            {
                Name = g.Key,
                FirstPid = g.First().Pid,
                Icon = g.First().Icon,
                ExePath = g.First().ExePath,
                DlSpeed = g.Sum(x => x.DlSpeed),
                UlSpeed = g.Sum(x => x.UlSpeed),
                TotalSpeed = g.Sum(x => x.DlSpeed + x.UlSpeed)
            })
            .OrderByDescending(g => g.TotalSpeed)
            .Take(maxCount)
            .ToList();

        double baseTotal = totalSystemDownloadBytes + totalSystemUploadBytes;
        if (baseTotal <= 0)
        {
            baseTotal = grouped.Sum(t => t.TotalSpeed);
        }

        var results = new List<ProcessTrafficInfo>(grouped.Count);

        foreach (var item in grouped)
        {
            double pct = baseTotal > 0 ? Math.Min(100.0, (item.TotalSpeed / baseTotal) * 100.0) : 0;

            results.Add(new ProcessTrafficInfo
            {
                ProcessId = item.FirstPid,
                ProcessName = item.Name,
                DownloadSpeedBytes = item.DlSpeed,
                UploadSpeedBytes = item.UlSpeed,
                FormattedDownloadSpeed = UnitFormatter.FormatSpeed(item.DlSpeed, unit),
                FormattedUploadSpeed = UnitFormatter.FormatSpeed(item.UlSpeed, unit),
                PercentageOfTotal = pct,
                Icon = item.Icon,
                ExecutablePath = item.ExePath,
                IsActive = true,
                DisplayValueMain = $"↓ {UnitFormatter.FormatSpeed(item.DlSpeed, unit)}",
                DisplayValueSecondary = $"↑ {UnitFormatter.FormatSpeed(item.UlSpeed, unit)}"
            });
        }

        return results;
    }

    public void Reset()
    {
        _snapshots.Clear();
        _metadataCache.Clear();
        _latestCandidates.Clear();
        _etwMonitor.DrainTrafficDeltas();
        _lastEtwTicks = _stopwatch.ElapsedTicks;
        _lastActiveTicks = _lastEtwTicks;
        _activeSecondsAccumulator = 0;
    }

    public void Dispose()
    {
        _etwMonitor.Dispose();
    }

    private (string Name, ImageSource? Icon, string? ExePath, DateTime? StartTimeUtc) ResolveMetadata(int pid, long nowTicks)
    {
        if (_customMetadataResolver != null)
        {
            var custom = _customMetadataResolver(pid);
            DateTime? customStart = _customStartTimeResolver?.Invoke(pid);
            return (custom.Name, custom.Icon, custom.ExePath, customStart);
        }

        if (_metadataCache.TryGetValue(pid, out var cached))
        {
            double cacheAgeSec = (nowTicks - cached.CachedAtTicks) / (double)Stopwatch.Frequency;
            if (cacheAgeSec < 30.0)
            {
                return (cached.Name, cached.Icon, cached.ExePath, cached.StartTimeUtc);
            }
        }

        string name = $"PID {pid}";
        ImageSource? icon = null;
        string? exePath = null;
        DateTime? startTimeUtc = null;

        try
        {
            using var proc = Process.GetProcessById(pid);
            name = proc.ProcessName;
            if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                name += ".exe";
            }

            try
            {
                startTimeUtc = proc.StartTime.ToUniversalTime();
            }
            catch
            {
                // Protected/system process may restrict StartTime
            }

            try
            {
                exePath = proc.MainModule?.FileName;
                icon = TryExtractIconFromFile(exePath);
            }
            catch
            {
                // Protected process or 32/64 bit mismatch on MainModule
            }
        }
        catch
        {
            // Keep previously resolved name if the process exited between ETW event and tick
            if (cached != null)
            {
                _metadataCache[pid] = cached with { CachedAtTicks = nowTicks };
                return (cached.Name, cached.Icon, cached.ExePath, cached.StartTimeUtc);
            }
        }

        _metadataCache[pid] = new CachedMetadata(name, icon, exePath, startTimeUtc, nowTicks);
        return (name, icon, exePath, startTimeUtc);
    }

    internal static ImageSource? TryExtractIconFromFile(string? exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath))
            return null;

        try
        {
            if (!File.Exists(exePath))
                return null;

            using var sysIcon = Icon.ExtractAssociatedIcon(exePath);
            if (sysIcon == null)
                return null;

            var bmpSource = Imaging.CreateBitmapSourceFromHIcon(
                sysIcon.Handle,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            bmpSource.Freeze();
            return bmpSource;
        }
        catch
        {
            return null;
        }
    }
}
