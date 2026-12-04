using System.IO;
using InternetMeter.ViewModels;
using Xunit;

namespace InternetMeter.Tests;

public class CrashLoggerTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _logPath;

    public CrashLoggerTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"im_crash_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _logPath = Path.Combine(_tempDir, "crash.log");
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            try { Directory.Delete(_tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void WriteCrashLog_CreatesFormattedEntryWithStackTraceAndMetadata()
    {
        Exception captured;
        try
        {
            throw new InvalidOperationException("Simulated HUD failure");
        }
        catch (Exception ex)
        {
            captured = ex;
        }

        App.WriteCrashLog("DispatcherUnhandledException", captured, isTerminating: true, customLogPath: _logPath);

        Assert.True(File.Exists(_logPath));
        string text = File.ReadAllText(_logPath);
        Assert.Contains($"InternetMeter {MainViewModel.CurrentVersion}", text);
        Assert.Contains("DispatcherUnhandledException (IsTerminating: True)", text);
        Assert.Contains("InvalidOperationException: Simulated HUD failure", text);
    }

    [Fact]
    public void WriteCrashLog_RotatesLog_WhenExceedingMaxSize()
    {
        File.WriteAllText(_logPath, new string('x', 520 * 1024));

        App.WriteCrashLog("AppDomain.UnhandledException", null, isTerminating: true, customLogPath: _logPath);

        Assert.True(File.Exists(_logPath + ".prev"));
        string latest = File.ReadAllText(_logPath);
        Assert.Contains("<non-Exception or null error object>", latest);
    }
}
