using System.Buffers.Binary;
using System.IO;
using InternetMeter.Models;
using InternetMeter.Services;
using Xunit;

namespace InternetMeter.Tests;

public class EtwNetworkMonitorTests
{
    private sealed class FakeEtwNetworkMonitor : IEtwNetworkMonitor
    {
        public bool IsRunning { get; set; }
        public bool IsElevated { get; set; }
        public string? LastError { get; set; }
        public Dictionary<int, (long ReceivedBytes, long SentBytes)> NextDeltas { get; set; } = new();

        public bool Start() => IsRunning;
        public void Stop() => IsRunning = false;
        public void Dispose() => IsRunning = false;

        public IReadOnlyDictionary<int, (long ReceivedBytes, long SentBytes)> DrainTrafficDeltas()
        {
            var result = new Dictionary<int, (long ReceivedBytes, long SentBytes)>(NextDeltas);
            NextDeltas.Clear();
            return result;
        }
    }

    private static byte[] BuildIpv4Payload(int pid, uint size, byte[] daddr, byte[] saddr)
    {
        byte[] buf = new byte[16];
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(0, 4), (uint)pid);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(4, 4), size);
        Array.Copy(daddr, 0, buf, 8, 4);
        Array.Copy(saddr, 0, buf, 12, 4);
        return buf;
    }

    private static byte[] BuildIpv6Payload(int pid, uint size, byte[] daddr, byte[] saddr)
    {
        byte[] buf = new byte[40];
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(0, 4), (uint)pid);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(4, 4), size);
        Array.Copy(daddr, 0, buf, 8, 16);
        Array.Copy(saddr, 0, buf, 24, 16);
        return buf;
    }

    [Theory]
    [InlineData((ushort)10, true)]  // TCPv4 Send
    [InlineData((ushort)11, false)] // TCPv4 Recv
    [InlineData((ushort)42, true)]  // UDPv4 Send
    [InlineData((ushort)43, false)] // UDPv4 Recv
    public void TryParseKernelNetworkEvent_Ipv4SendAndRecv_ParsesCorrectly(ushort eventId, bool expectSend)
    {
        byte[] payload = BuildIpv4Payload(4242, 65536, [1, 1, 1, 1], [192, 168, 1, 50]);

        bool ok = EtwNetworkMonitorService.TryParseKernelNetworkEvent(
            eventId, payload, out int pid, out long rx, out long tx);

        Assert.True(ok);
        Assert.Equal(4242, pid);
        if (expectSend)
        {
            Assert.Equal(0, rx);
            Assert.Equal(65536, tx);
        }
        else
        {
            Assert.Equal(65536, rx);
            Assert.Equal(0, tx);
        }
    }

    [Theory]
    [InlineData((ushort)26, true)]  // TCPv6 Send
    [InlineData((ushort)27, false)] // TCPv6 Recv
    [InlineData((ushort)58, true)]  // UDPv6 Send
    [InlineData((ushort)59, false)] // UDPv6 Recv
    public void TryParseKernelNetworkEvent_Ipv6SendAndRecv_ParsesCorrectly(ushort eventId, bool expectSend)
    {
        byte[] remote = [0x26, 0x06, 0x47, 0x00, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x11, 0x11];
        byte[] local = [0x20, 0x01, 0x0d, 0xb8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x05];
        byte[] payload = BuildIpv6Payload(8181, 32768, remote, local);

        bool ok = EtwNetworkMonitorService.TryParseKernelNetworkEvent(
            eventId, payload, out int pid, out long rx, out long tx);

        Assert.True(ok);
        Assert.Equal(8181, pid);
        Assert.Equal(expectSend ? 0 : 32768, rx);
        Assert.Equal(expectSend ? 32768 : 0, tx);
    }

    [Fact]
    public void TryParseKernelNetworkEvent_ExcludesLoopbackAndInvalidPayloads()
    {
        byte[] ipv4Loopback = BuildIpv4Payload(1234, 1048576, [127, 0, 0, 1], [127, 0, 0, 1]);
        Assert.False(EtwNetworkMonitorService.TryParseKernelNetworkEvent(11, ipv4Loopback, out _, out _, out _));

        byte[] ipv6Loopback = new byte[16];
        ipv6Loopback[15] = 1;
        byte[] ipv6Payload = BuildIpv6Payload(1234, 1048576, ipv6Loopback, ipv6Loopback);
        Assert.False(EtwNetworkMonitorService.TryParseKernelNetworkEvent(27, ipv6Payload, out _, out _, out _));

        byte[] valid = BuildIpv4Payload(1234, 1024, [8, 8, 8, 8], [10, 0, 0, 2]);
        Assert.False(EtwNetworkMonitorService.TryParseKernelNetworkEvent(12, valid, out _, out _, out _)); // Connect event
        Assert.False(EtwNetworkMonitorService.TryParseKernelNetworkEvent(11, valid.AsSpan(0, 8), out _, out _, out _)); // Truncated
    }

    [Fact]
    public void ProcessNetworkService_WithEtwActive_AttributesFullThroughputToProcess()
    {
        string tempJournal = Path.Combine(Path.GetTempPath(), $"etw_journal_{Guid.NewGuid():N}.json");
        try
        {
            var journal = new TrafficJournalService(tempJournal);
            var fakeEtw = new FakeEtwNetworkMonitor
            {
                IsRunning = true,
                IsElevated = true
            };

            using var service = new ProcessNetworkService(
                journal,
                fakeEtw,
                pid => pid == 777 ? ("Speedtest.exe", null, @"C:\Tools\Speedtest.exe") : ($"PID {pid}", null, null));

            Assert.True(service.IsKernelTrackingActive);
            Assert.True(service.IsElevated);

            const long dlBytes = 115_000_000; // ~920 Mbps in 1s
            const long ulBytes = 105_000_000; // ~840 Mbps in 1s
            fakeEtw.NextDeltas[777] = (dlBytes, ulBytes);

            service.UpdateTraffic(dlBytes + 2_000_000, ulBytes + 2_000_000, dlBytes + 2_000_000, ulBytes + 2_000_000);

            var records = journal.GetRecords(TrafficTimeframe.Session, SpeedUnit.Mbps);
            var speedtest = Assert.Single(records, r => r.ProcessName == "Speedtest.exe");
            Assert.Equal(dlBytes, speedtest.TotalDownloadBytes);
            Assert.Equal(ulBytes, speedtest.TotalUploadBytes);

            var top = service.GetTopProcesses(4, SpeedUnit.Mbps, isTotalMode: false, dlBytes, ulBytes);
            Assert.Contains(top, p => p.ProcessName == "Speedtest.exe" && p.DownloadSpeedBytes > 0);
        }
        finally
        {
            if (File.Exists(tempJournal)) File.Delete(tempJournal);
        }
    }

    [Fact]
    public void ProcessNetworkService_WithEtwActive_ScalesProportionallyWhenEtwExceedsNicDelta()
    {
        string tempJournal = Path.Combine(Path.GetTempPath(), $"etw_scale_{Guid.NewGuid():N}.json");
        try
        {
            var journal = new TrafficJournalService(tempJournal);
            var fakeEtw = new FakeEtwNetworkMonitor { IsRunning = true, IsElevated = true };

            using var service = new ProcessNetworkService(
                journal,
                fakeEtw,
                pid => pid == 1 ? ("AppA.exe", null, null) : ("AppB.exe", null, null));

            // Two apps transferred 150 MB total across adapters, selected NIC saw 100 MB
            fakeEtw.NextDeltas[1] = (100_000_000, 0);
            fakeEtw.NextDeltas[2] = (50_000_000, 0);

            service.UpdateTraffic(90_000_000, 0, 90_000_000, 0);

            var records = journal.GetRecords(TrafficTimeframe.Session, SpeedUnit.MBps);
            var appA = Assert.Single(records, r => r.ProcessName == "AppA.exe");
            var appB = Assert.Single(records, r => r.ProcessName == "AppB.exe");

            Assert.Equal(60_000_000, appA.TotalDownloadBytes);
            Assert.Equal(30_000_000, appB.TotalDownloadBytes);
        }
        finally
        {
            if (File.Exists(tempJournal)) File.Delete(tempJournal);
        }
    }

    [Fact]
    public void ProcessNetworkService_WhenNotElevated_RecordsUnattributedDelta()
    {
        string tempJournal = Path.Combine(Path.GetTempPath(), $"etw_fallback_{Guid.NewGuid():N}.json");
        try
        {
            var journal = new TrafficJournalService(tempJournal);
            var fakeEtw = new FakeEtwNetworkMonitor { IsRunning = false, IsElevated = false };

            using var service = new ProcessNetworkService(journal, fakeEtw);
            Assert.False(service.IsKernelTrackingActive);

            service.UpdateTraffic(50_000_000, 25_000_000, 50_000_000, 25_000_000);

            var summary = journal.GetSummary(TrafficTimeframe.Session);
            Assert.True(summary.TotalDownload >= 49_000_000);
            Assert.True(summary.TotalUpload >= 24_000_000);
        }
        finally
        {
            if (File.Exists(tempJournal)) File.Delete(tempJournal);
        }
    }
}
