using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace InternetMeter.Services;

/// <summary>
/// Captures accurate per-process TCP/UDP send and receive byte counts using native Win32 ETW
/// (<c>Microsoft-Windows-Kernel-Network</c>) with zero third-party dependencies.
/// </summary>
public sealed class EtwNetworkMonitorService : IEtwNetworkMonitor
{
    private const string SessionName = "InternetMeter_NetworkTrace";
    private static Guid KernelNetworkProviderGuid = new("7dd42a49-5329-4832-8dfd-43d979153a88");

    private const uint WNODE_FLAG_TRACED_GUID = 0x00020000;
    private const uint EVENT_TRACE_REAL_TIME_MODE = 0x00000100;
    private const uint EVENT_TRACE_CONTROL_STOP = 1;
    private const uint EVENT_CONTROL_CODE_ENABLE_PROVIDER = 1;
    private const byte TRACE_LEVEL_INFORMATION = 4;
    private const ulong KERNEL_NETWORK_KEYWORD_IPV4 = 0x10;
    private const ulong KERNEL_NETWORK_KEYWORD_IPV6 = 0x20;

    private const uint PROCESS_TRACE_MODE_REAL_TIME = 0x00000100;
    private const uint PROCESS_TRACE_MODE_EVENT_RECORD = 0x10000000;
    private static readonly ulong InvalidTraceHandle = unchecked((ulong)-1);

    private const uint ERROR_SUCCESS = 0;
    private const uint ERROR_ACCESS_DENIED = 5;
    private const uint ERROR_ALREADY_EXISTS = 183;

    private readonly object _sync = new();
    private readonly byte[] _eventCopyBuffer = new byte[40];
    private Dictionary<int, (long Rx, long Tx)> _accumulated = new();
    private Dictionary<int, (long Rx, long Tx)> _spareBuffer = new();

    private ulong _sessionHandle;
    private ulong _traceHandle = InvalidTraceHandle;
    private IntPtr _propertiesPtr = IntPtr.Zero;
    private IntPtr _loggerNamePtr = IntPtr.Zero;
    private Thread? _traceThread;
    private volatile bool _running;

    private EventRecordCallback? _eventRecordDelegate;
    private EventTraceBufferCallback? _bufferDelegate;

    public bool IsRunning => _running;

    public bool IsElevated => CheckIsAdministrator();

    public string? LastError { get; private set; }

    public static bool CheckIsAdministrator()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    public bool Start()
    {
        if (_running) return true;

        LastError = null;

        try
        {
            // Clean up any orphaned session left by an unexpected termination
            StopExistingSession(SessionName);

            _propertiesPtr = AllocateTraceProperties(SessionName, out uint totalSize);
            uint status = StartTraceW(out _sessionHandle, SessionName, _propertiesPtr);
            if (status == ERROR_ALREADY_EXISTS)
            {
                StopExistingSession(SessionName);
                FreePropertiesBuffer();
                _propertiesPtr = AllocateTraceProperties(SessionName, out totalSize);
                status = StartTraceW(out _sessionHandle, SessionName, _propertiesPtr);
            }

            if (status != ERROR_SUCCESS)
            {
                LastError = status == ERROR_ACCESS_DENIED
                    ? "Administrator privileges are required for Kernel ETW tracking."
                    : $"StartTrace failed with Win32 error {status}.";
                FreePropertiesBuffer();
                return false;
            }

            ulong keywords = KERNEL_NETWORK_KEYWORD_IPV4 | KERNEL_NETWORK_KEYWORD_IPV6;
            uint enableStatus = EnableTraceEx2(
                _sessionHandle,
                ref KernelNetworkProviderGuid,
                EVENT_CONTROL_CODE_ENABLE_PROVIDER,
                TRACE_LEVEL_INFORMATION,
                keywords,
                0,
                0,
                IntPtr.Zero);

            if (enableStatus != ERROR_SUCCESS)
            {
                LastError = $"EnableTraceEx2 failed with Win32 error {enableStatus}.";
                StopSessionHandle();
                FreePropertiesBuffer();
                return false;
            }

            _eventRecordDelegate = OnEventRecord;
            _bufferDelegate = OnBufferCallback;
            _loggerNamePtr = Marshal.StringToHGlobalUni(SessionName);

            var logfile = new EVENT_TRACE_LOGFILEW
            {
                LoggerName = _loggerNamePtr,
                ProcessTraceMode = PROCESS_TRACE_MODE_REAL_TIME | PROCESS_TRACE_MODE_EVENT_RECORD,
                EventRecordCallback = Marshal.GetFunctionPointerForDelegate(_eventRecordDelegate),
                BufferCallback = Marshal.GetFunctionPointerForDelegate(_bufferDelegate)
            };

            _traceHandle = OpenTraceW(ref logfile);
            if (_traceHandle == InvalidTraceHandle)
            {
                int err = Marshal.GetLastWin32Error();
                LastError = $"OpenTrace failed with Win32 error {err}.";
                CleanupNativeResources();
                return false;
            }

            _running = true;
            _traceThread = new Thread(ProcessTraceLoop)
            {
                IsBackground = true,
                Name = "InternetMeter.EtwNetworkTrace"
            };
            _traceThread.Start(_traceHandle);
            return true;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            CleanupNativeResources();
            return false;
        }
    }

    public void Stop()
    {
        if (!_running && _sessionHandle == 0 && _traceHandle == InvalidTraceHandle)
            return;

        _running = false;
        CleanupNativeResources();

        if (_traceThread != null && _traceThread.IsAlive)
        {
            _traceThread.Join(1500);
        }
        _traceThread = null;
    }

    public IReadOnlyDictionary<int, (long ReceivedBytes, long SentBytes)> DrainTrafficDeltas()
    {
        Dictionary<int, (long Rx, long Tx)> drained;
        lock (_sync)
        {
            if (_accumulated.Count == 0)
            {
                return EmptyDeltas;
            }

            drained = _accumulated;
            _spareBuffer.Clear();
            _accumulated = _spareBuffer;
            _spareBuffer = drained;
        }

        return drained;
    }

    private static readonly IReadOnlyDictionary<int, (long ReceivedBytes, long SentBytes)> EmptyDeltas =
        new Dictionary<int, (long ReceivedBytes, long SentBytes)>();

    private void ProcessTraceLoop(object? state)
    {
        if (state is not ulong handle || handle == InvalidTraceHandle) return;

        try
        {
            ulong[] handles = [handle];
            ProcessTrace(handles, 1, IntPtr.Zero, IntPtr.Zero);
        }
        catch
        {
            // Session stopped or disposed
        }
        finally
        {
            _running = false;
        }
    }

    private uint OnBufferCallback(IntPtr logfilePtr)
    {
        return _running ? 1u : 0u;
    }

    private void OnEventRecord(IntPtr eventRecordPtr)
    {
        if (!_running || eventRecordPtr == IntPtr.Zero) return;

        var record = Marshal.PtrToStructure<EVENT_RECORD>(eventRecordPtr);
        if (record.UserData == IntPtr.Zero || record.UserDataLength < 16) return;

        ushort eventId = record.EventHeader.EventDescriptor.Id;
        int copyLen = Math.Min((int)record.UserDataLength, _eventCopyBuffer.Length);
        Marshal.Copy(record.UserData, _eventCopyBuffer, 0, copyLen);
        var span = new ReadOnlySpan<byte>(_eventCopyBuffer, 0, copyLen);
        if (!TryParseKernelNetworkEvent(eventId, span, out int pid, out long rx, out long tx))
        {
            return;
        }

        lock (_sync)
        {
            ref var entry = ref CollectionsMarshal.GetValueRefOrAddDefault(_accumulated, pid, out _);
            entry.Rx += rx;
            entry.Tx += tx;
        }
    }

    /// <summary>
    /// Parses a <c>Microsoft-Windows-Kernel-Network</c> event payload (TCP/UDP IPv4/IPv6 Send/Recv)
    /// and excludes loopback traffic.
    /// </summary>
    internal static bool TryParseKernelNetworkEvent(
        ushort eventId,
        ReadOnlySpan<byte> userData,
        out int pid,
        out long receivedBytes,
        out long sentBytes)
    {
        pid = 0;
        receivedBytes = 0;
        sentBytes = 0;

        bool isSend;
        bool isIpv6;

        switch (eventId)
        {
            case 10: // TCPv4 Send
            case 42: // UDPv4 Send
                isSend = true;
                isIpv6 = false;
                break;
            case 11: // TCPv4 Recv
            case 43: // UDPv4 Recv
                isSend = false;
                isIpv6 = false;
                break;
            case 26: // TCPv6 Send
            case 58: // UDPv6 Send
                isSend = true;
                isIpv6 = true;
                break;
            case 27: // TCPv6 Recv
            case 59: // UDPv6 Recv
                isSend = false;
                isIpv6 = true;
                break;
            default:
                return false;
        }

        int minLength = isIpv6 ? 40 : 16;
        if (userData.Length < minLength) return false;

        uint rawPid = BinaryPrimitives.ReadUInt32LittleEndian(userData.Slice(0, 4));
        uint size = BinaryPrimitives.ReadUInt32LittleEndian(userData.Slice(4, 4));
        if (rawPid == 0 || rawPid > int.MaxValue || size == 0) return false;

        // Exclude loopback traffic so counts stay aligned with NetworkService (which skips Loopback adapters)
        if (!isIpv6)
        {
            if (userData[8] == 127 || userData[12] == 127)
            {
                return false;
            }
        }
        else
        {
            if (IsIpv6Loopback(userData.Slice(8, 16)) || IsIpv6Loopback(userData.Slice(24, 16)))
            {
                return false;
            }
        }

        pid = (int)rawPid;
        if (isSend)
        {
            sentBytes = size;
        }
        else
        {
            receivedBytes = size;
        }
        return true;
    }

    private static bool IsIpv6Loopback(ReadOnlySpan<byte> addr)
    {
        if (addr.Length < 16 || addr[15] != 1) return false;
        for (int i = 0; i < 15; i++)
        {
            if (addr[i] != 0) return false;
        }
        return true;
    }

    private void CleanupNativeResources()
    {
        StopSessionHandle();

        if (_traceHandle != InvalidTraceHandle)
        {
            CloseTrace(_traceHandle);
            _traceHandle = InvalidTraceHandle;
        }

        if (_loggerNamePtr != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_loggerNamePtr);
            _loggerNamePtr = IntPtr.Zero;
        }

        FreePropertiesBuffer();
    }

    private void StopSessionHandle()
    {
        if (_sessionHandle != 0 && _propertiesPtr != IntPtr.Zero)
        {
            ControlTraceW(_sessionHandle, null, _propertiesPtr, EVENT_TRACE_CONTROL_STOP);
            _sessionHandle = 0;
        }
        else
        {
            StopExistingSession(SessionName);
            _sessionHandle = 0;
        }
    }

    private void FreePropertiesBuffer()
    {
        if (_propertiesPtr != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_propertiesPtr);
            _propertiesPtr = IntPtr.Zero;
        }
    }

    private static void StopExistingSession(string sessionName)
    {
        IntPtr ptr = AllocateTraceProperties(sessionName, out _);
        try
        {
            ControlTraceW(0, sessionName, ptr, EVENT_TRACE_CONTROL_STOP);
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    private static IntPtr AllocateTraceProperties(string sessionName, out uint totalSize)
    {
        int propsSize = Marshal.SizeOf<EVENT_TRACE_PROPERTIES>();
        int nameBytes = (sessionName.Length + 1) * 2;
        totalSize = (uint)(propsSize + nameBytes + 64);

        IntPtr ptr = Marshal.AllocHGlobal((int)totalSize);
        Marshal.Copy(new byte[totalSize], 0, ptr, (int)totalSize);

        var props = new EVENT_TRACE_PROPERTIES
        {
            Wnode = new WNODE_HEADER
            {
                BufferSize = totalSize,
                Flags = WNODE_FLAG_TRACED_GUID,
                ClientContext = 1
            },
            BufferSize = 64,
            MinimumBuffers = 4,
            MaximumBuffers = 64,
            LogFileMode = EVENT_TRACE_REAL_TIME_MODE,
            FlushTimer = 1,
            LoggerNameOffset = (uint)propsSize
        };

        Marshal.StructureToPtr(props, ptr, false);
        byte[] encoded = System.Text.Encoding.Unicode.GetBytes(sessionName + "\0");
        Marshal.Copy(encoded, 0, IntPtr.Add(ptr, propsSize), encoded.Length);

        return ptr;
    }

    public void Dispose()
    {
        Stop();
    }

    #region Win32 ETW Interop

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void EventRecordCallback(IntPtr eventRecord);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint EventTraceBufferCallback(IntPtr logfile);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern uint StartTraceW(out ulong traceHandle, string instanceName, IntPtr properties);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ControlTraceW(ulong traceHandle, string? instanceName, IntPtr properties, uint controlCode);

    [DllImport("advapi32.dll")]
    private static extern uint EnableTraceEx2(
        ulong traceHandle,
        ref Guid providerId,
        uint controlCode,
        byte level,
        ulong matchAnyKeyword,
        ulong matchAllKeyword,
        uint timeout,
        IntPtr enableParameters);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ulong OpenTraceW(ref EVENT_TRACE_LOGFILEW logfile);

    [DllImport("advapi32.dll")]
    private static extern uint ProcessTrace(ulong[] handleArray, uint handleCount, IntPtr startTime, IntPtr endTime);

    [DllImport("advapi32.dll")]
    private static extern uint CloseTrace(ulong traceHandle);

    [StructLayout(LayoutKind.Sequential)]
    private struct WNODE_HEADER
    {
        public uint BufferSize;
        public uint ProviderId;
        public ulong HistoricalContext;
        public long TimeStamp;
        public Guid Guid;
        public uint ClientContext;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EVENT_TRACE_PROPERTIES
    {
        public WNODE_HEADER Wnode;
        public uint BufferSize;
        public uint MinimumBuffers;
        public uint MaximumBuffers;
        public uint MaximumFileSize;
        public uint LogFileMode;
        public uint FlushTimer;
        public uint EnableFlags;
        public int AgeLimit;
        public uint NumberOfBuffers;
        public uint FreeBuffers;
        public uint EventsLost;
        public uint BuffersWritten;
        public uint LogBuffersLost;
        public uint RealTimeBuffersLost;
        public IntPtr LoggerThreadId;
        public uint LogFileNameOffset;
        public uint LoggerNameOffset;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EVENT_DESCRIPTOR
    {
        public ushort Id;
        public byte Version;
        public byte Channel;
        public byte Level;
        public byte Opcode;
        public ushort Task;
        public ulong Keyword;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EVENT_HEADER
    {
        public ushort Size;
        public ushort HeaderType;
        public ushort Flags;
        public ushort EventProperty;
        public uint ThreadId;
        public uint ProcessId;
        public long TimeStamp;
        public Guid ProviderId;
        public EVENT_DESCRIPTOR EventDescriptor;
        public ulong ProcessorTime;
        public Guid ActivityId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ETW_BUFFER_CONTEXT
    {
        public byte ProcessorNumber;
        public byte Alignment;
        public ushort LoggerId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EVENT_RECORD
    {
        public EVENT_HEADER EventHeader;
        public ETW_BUFFER_CONTEXT BufferContext;
        public ushort ExtendedDataCount;
        public ushort UserDataLength;
        public IntPtr ExtendedData;
        public IntPtr UserData;
        public IntPtr UserContext;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EVENT_TRACE_HEADER
    {
        public ushort Size;
        public ushort FieldTypeFlags;
        public uint VersionInfo;
        public uint ThreadId;
        public uint ProcessId;
        public long TimeStamp;
        public Guid Guid;
        public uint KernelTime;
        public uint UserTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EVENT_TRACE
    {
        public EVENT_TRACE_HEADER Header;
        public uint InstanceId;
        public uint ParentInstanceId;
        public Guid ParentGuid;
        public IntPtr MofData;
        public uint MofLength;
        public ETW_BUFFER_CONTEXT BufferContext;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEMTIME
    {
        public ushort Year;
        public ushort Month;
        public ushort DayOfWeek;
        public ushort Day;
        public ushort Hour;
        public ushort Minute;
        public ushort Second;
        public ushort Milliseconds;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct TIME_ZONE_INFORMATION
    {
        public int Bias;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string StandardName;
        public SYSTEMTIME StandardDate;
        public int StandardBias;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DaylightName;
        public SYSTEMTIME DaylightDate;
        public int DaylightBias;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TRACE_LOGFILE_HEADER
    {
        public uint BufferSize;
        public uint Version;
        public uint ProviderVersion;
        public uint NumberOfProcessors;
        public long EndTime;
        public uint TimerResolution;
        public uint MaximumFileSize;
        public uint LogFileMode;
        public uint BuffersWritten;
        public Guid LogInstanceGuid;
        public IntPtr LoggerName;
        public IntPtr LogFileName;
        public TIME_ZONE_INFORMATION TimeZone;
        public long BootTime;
        public long PerfFreq;
        public long StartTime;
        public uint ReservedFlags;
        public uint BuffersLost;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EVENT_TRACE_LOGFILEW
    {
        public IntPtr LogFileName;
        public IntPtr LoggerName;
        public long CurrentTime;
        public uint BuffersRead;
        public uint ProcessTraceMode;
        public EVENT_TRACE CurrentEvent;
        public TRACE_LOGFILE_HEADER LogfileHeader;
        public IntPtr BufferCallback;
        public uint BufferSize;
        public uint Filled;
        public uint EventsLost;
        public IntPtr EventRecordCallback;
        public uint IsKernelTrace;
        public IntPtr Context;
    }

    #endregion
}
