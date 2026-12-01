namespace InternetMeter.Services;

public interface IEtwNetworkMonitor : IDisposable
{
    bool IsRunning { get; }
    bool IsElevated { get; }
    string? LastError { get; }

    bool Start();
    void Stop();

    /// <summary>
    /// Atomically drains accumulated per-PID send/receive byte counts since the previous call.
    /// </summary>
    IReadOnlyDictionary<int, (long ReceivedBytes, long SentBytes)> DrainTrafficDeltas();
}
