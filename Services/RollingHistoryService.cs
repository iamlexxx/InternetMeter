using System.IO;
using System.Text;
using InternetMeter.Models;

namespace InternetMeter.Services;

public class RollingHistoryService : IRollingHistoryService
{
    public const int DefaultCapacity = 86400; // 24 hours at 1 Hz
    private const int BinaryFormatVersion = 1;
    private static readonly byte[] MagicBytes = Encoding.ASCII.GetBytes("IMBH");
    private static readonly TimeSpan AutoSaveInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan MaxLoadedAge = TimeSpan.FromHours(24);

    private readonly int _capacity;
    private readonly BandwidthSample?[] _buffer;
    private int _head = 0;
    private int _count = 0;
    private readonly object _lock = new();
    private readonly object _saveLock = new();
    private readonly string? _filePath;
    private DateTime _lastSaveUtc = DateTime.UtcNow;
    private int _saveInFlight;

    public int Capacity => _capacity;
    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _count;
            }
        }
    }

    public event Action<BandwidthSample>? SampleRecorded;

    public RollingHistoryService(
        int capacity = DefaultCapacity,
        bool enablePersistence = false,
        string? customFilePath = null)
    {
        _capacity = capacity > 0 ? capacity : DefaultCapacity;
        _buffer = new BandwidthSample?[_capacity];

        if (!string.IsNullOrWhiteSpace(customFilePath))
        {
            _filePath = customFilePath;
        }
        else if (enablePersistence)
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var dir = Path.Combine(appData, "InternetMeter");
            Directory.CreateDirectory(dir);
            _filePath = Path.Combine(dir, "bandwidth_timeline.bin");
        }

        if (_filePath != null)
        {
            LoadFromDisk();
        }
    }

    public void RecordSample(DateTime timestamp, double downloadSpeedBytes, double uploadSpeedBytes, string? topProcessName, double topProcessSpeedBytes)
    {
        var sample = new BandwidthSample(timestamp, downloadSpeedBytes, uploadSpeedBytes, topProcessName, topProcessSpeedBytes);
        bool shouldTriggerBackgroundSave = false;

        lock (_lock)
        {
            _buffer[_head] = sample;
            _head = (_head + 1) % _capacity;
            if (_count < _capacity)
            {
                _count++;
            }

            if (_filePath != null && (DateTime.UtcNow - _lastSaveUtc) >= AutoSaveInterval && Interlocked.CompareExchange(ref _saveInFlight, 1, 0) == 0)
            {
                _lastSaveUtc = DateTime.UtcNow;
                shouldTriggerBackgroundSave = true;
            }
        }

        if (shouldTriggerBackgroundSave)
        {
            _ = Task.Run(() =>
            {
                try
                {
                    var snapshot = GetAllSamples();
                    WriteSnapshotToDisk(snapshot);
                }
                finally
                {
                    Interlocked.Exchange(ref _saveInFlight, 0);
                }
            });
        }

        SampleRecorded?.Invoke(sample);
    }

    public IReadOnlyList<BandwidthSample> GetAllSamples()
    {
        lock (_lock)
        {
            if (_count == 0) return Array.Empty<BandwidthSample>();

            var result = new List<BandwidthSample>(_count);
            int start = (_head - _count + _capacity) % _capacity;
            for (int i = 0; i < _count; i++)
            {
                int index = (start + i) % _capacity;
                var s = _buffer[index];
                if (s != null)
                {
                    result.Add(s);
                }
            }
            return result;
        }
    }

    public IReadOnlyList<BandwidthSample> GetSamples(TimeSpan duration)
    {
        lock (_lock)
        {
            if (_count == 0) return Array.Empty<BandwidthSample>();
            if (duration <= TimeSpan.Zero) return Array.Empty<BandwidthSample>();

            int newestIndex = (_head - 1 + _capacity) % _capacity;
            var newest = _buffer[newestIndex];
            if (newest == null) return Array.Empty<BandwidthSample>();

            DateTime cutoff = newest.Timestamp - duration;
            int start = (_head - _count + _capacity) % _capacity;

            // Find the first index inside [start .. start + _count - 1] with Timestamp > cutoff
            int firstIncludedOffset = _count;
            for (int i = _count - 1; i >= 0; i--)
            {
                int index = (start + i) % _capacity;
                var s = _buffer[index];
                if (s == null || s.Timestamp <= cutoff)
                {
                    break;
                }
                firstIncludedOffset = i;
            }

            int takeCount = _count - firstIncludedOffset;
            if (takeCount <= 0) return Array.Empty<BandwidthSample>();

            var result = new List<BandwidthSample>(takeCount);
            for (int i = firstIncludedOffset; i < _count; i++)
            {
                int index = (start + i) % _capacity;
                var s = _buffer[index];
                if (s != null)
                {
                    result.Add(s);
                }
            }
            return result;
        }
    }

    public void Save()
    {
        if (_filePath == null) return;
        var snapshot = GetAllSamples();
        WriteSnapshotToDisk(snapshot);
    }

    public void Clear()
    {
        lock (_lock)
        {
            Array.Clear(_buffer, 0, _capacity);
            _head = 0;
            _count = 0;
            _lastSaveUtc = DateTime.UtcNow;
        }

        if (_filePath != null)
        {
            lock (_saveLock)
            {
                try
                {
                    if (File.Exists(_filePath)) File.Delete(_filePath);
                    string tmpPath = _filePath + ".tmp";
                    if (File.Exists(tmpPath)) File.Delete(tmpPath);
                }
                catch
                {
                    // Ignore transient file lock issues
                }
            }
        }
    }

    private void WriteSnapshotToDisk(IReadOnlyList<BandwidthSample> snapshot)
    {
        if (_filePath == null) return;

        lock (_saveLock)
        {
            try
            {
                string? dir = Path.GetDirectoryName(_filePath);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                string tmpPath = _filePath + ".tmp";
                using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536))
                using (var bw = new BinaryWriter(fs, Encoding.UTF8, leaveOpen: false))
                {
                    bw.Write(MagicBytes);
                    bw.Write(BinaryFormatVersion);
                    bw.Write(snapshot.Count);

                    foreach (var s in snapshot)
                    {
                        bw.Write(s.Timestamp.ToUniversalTime().Ticks);
                        bw.Write(s.DownloadSpeedBytes);
                        bw.Write(s.UploadSpeedBytes);
                        bw.Write(s.TopProcessSpeedBytes);
                        bw.Write(s.TopProcessName ?? string.Empty);
                    }
                }

                File.Move(tmpPath, _filePath, overwrite: true);
            }
            catch
            {
                // Silently ignore transient IO lock issues
            }
        }
    }

    private void LoadFromDisk()
    {
        if (_filePath == null || !File.Exists(_filePath)) return;

        lock (_saveLock)
        {
            try
            {
                using var fs = new FileStream(_filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536);
                using var br = new BinaryReader(fs, Encoding.UTF8, leaveOpen: false);

                if (fs.Length < 12) return;

                byte[] magic = br.ReadBytes(4);
                if (magic.Length != 4 || !magic.AsSpan().SequenceEqual(MagicBytes)) return;

                int version = br.ReadInt32();
                if (version != BinaryFormatVersion) return;

                int count = br.ReadInt32();
                if (count <= 0) return;

                DateTime minAllowedUtc = DateTime.UtcNow - MaxLoadedAge;
                var loaded = new List<BandwidthSample>(Math.Min(count, _capacity));

                for (int i = 0; i < count && fs.Position < fs.Length; i++)
                {
                    long ticksUtc = br.ReadInt64();
                    double dl = br.ReadDouble();
                    double ul = br.ReadDouble();
                    double topSpeed = br.ReadDouble();
                    string topName = br.ReadString();

                    if (ticksUtc < DateTime.MinValue.Ticks || ticksUtc > DateTime.MaxValue.Ticks)
                    {
                        continue;
                    }

                    var utc = new DateTime(ticksUtc, DateTimeKind.Utc);
                    if (utc < minAllowedUtc)
                    {
                        continue;
                    }

                    loaded.Add(new BandwidthSample(
                        utc.ToLocalTime(),
                        dl,
                        ul,
                        string.IsNullOrEmpty(topName) ? null : topName,
                        topSpeed));
                }

                int skip = Math.Max(0, loaded.Count - _capacity);
                lock (_lock)
                {
                    for (int i = skip; i < loaded.Count; i++)
                    {
                        _buffer[_head] = loaded[i];
                        _head = (_head + 1) % _capacity;
                        if (_count < _capacity)
                        {
                            _count++;
                        }
                    }
                }
            }
            catch
            {
                // Corrupt or incompatible timeline file; start clean
            }
        }
    }
}

