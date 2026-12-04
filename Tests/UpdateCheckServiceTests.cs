using System.Net;
using System.Net.Http;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using InternetMeter.Models;
using InternetMeter.Services;
using InternetMeter.Views;
using Xunit;

namespace InternetMeter.Tests;

public class UpdateCheckServiceTests
{
    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

        public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(_responder(request));
        }
    }

    private sealed class FakeUpdateCheckService : IUpdateCheckService
    {
        private readonly UpdateCheckResult _result;

        public FakeUpdateCheckService(UpdateCheckResult result)
        {
            _result = result;
        }

        public Task<UpdateCheckResult> CheckForUpdatesAsync(string currentVersion, CancellationToken cancellationToken = default) =>
            Task.FromResult(_result);
    }

    [Theory]
    [InlineData("v2.1.0", "2.0.0", "2.1.0")]
    [InlineData("2.0.1", "2.0.0", "2.0.1")]
    [InlineData("v2.0.0.1", "2.0.0", "2.0.0.1")]
    public async Task CheckForUpdatesAsync_NewerReleaseTag_ReturnsUpdateAvailable(
        string remoteTag,
        string currentVersion,
        string expectedLatest)
    {
        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                $$"""{"tag_name":"{{remoteTag}}","html_url":"https://github.com/iamlexxx/InternetMeter/releases/tag/{{remoteTag}}"}""",
                Encoding.UTF8,
                "application/json")
        });

        var service = new UpdateCheckService(handler);
        var result = await service.CheckForUpdatesAsync(currentVersion);

        Assert.Equal(UpdateCheckStatus.UpdateAvailable, result.Status);
        Assert.Equal(expectedLatest, result.LatestVersion);
        Assert.Equal($"https://github.com/iamlexxx/InternetMeter/releases/tag/{remoteTag}", result.ReleaseUrl);
    }

    [Theory]
    [InlineData("v2.0.0", "2.0.0")]
    [InlineData("2.0", "2.0.0")]
    [InlineData("v1.9.5", "2.0.0")]
    public async Task CheckForUpdatesAsync_SameOrOlderReleaseTag_ReturnsUpToDate(string remoteTag, string currentVersion)
    {
        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                $$"""{"tag_name":"{{remoteTag}}","html_url":"https://github.com/iamlexxx/InternetMeter/releases/tag/{{remoteTag}}"}""",
                Encoding.UTF8,
                "application/json")
        });

        var service = new UpdateCheckService(handler);
        var result = await service.CheckForUpdatesAsync(currentVersion);

        Assert.Equal(UpdateCheckStatus.UpToDate, result.Status);
    }

    [Fact]
    public async Task CheckForUpdatesAsync_UntrustedUrl_FallsBackToDefaultReleasesPage()
    {
        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                """{"tag_name":"v2.1.0","html_url":"http://untrusted.example.com/release"}""",
                Encoding.UTF8,
                "application/json")
        });

        var service = new UpdateCheckService(handler);
        var result = await service.CheckForUpdatesAsync("2.0.0");

        Assert.Equal(UpdateCheckStatus.UpdateAvailable, result.Status);
        Assert.Equal(UpdateCheckService.DefaultReleasesPageUrl, result.ReleaseUrl);
    }

    [Fact]
    public async Task CheckForUpdatesAsync_HttpNotFound_ReturnsNoReleasePublished()
    {
        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        var service = new UpdateCheckService(handler);

        var result = await service.CheckForUpdatesAsync("2.0.0");

        Assert.Equal(UpdateCheckStatus.NoReleasePublished, result.Status);
        Assert.Equal(UpdateCheckService.DefaultReleasesPageUrl, result.ReleaseUrl);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData((HttpStatusCode)429)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task CheckForUpdatesAsync_ErrorStatusCodes_ReturnsError(HttpStatusCode statusCode)
    {
        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(statusCode));
        var service = new UpdateCheckService(handler);

        var result = await service.CheckForUpdatesAsync("2.0.0");

        Assert.Equal(UpdateCheckStatus.Error, result.Status);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
    }

    [Fact]
    public async Task CheckForUpdatesAsync_NetworkExceptionOrMalformedJson_ReturnsError()
    {
        var throwingHandler = new StubHttpMessageHandler(_ => throw new HttpRequestException("Offline"));
        var offlineResult = await new UpdateCheckService(throwingHandler).CheckForUpdatesAsync("2.0.0");

        Assert.Equal(UpdateCheckStatus.Error, offlineResult.Status);
        Assert.False(string.IsNullOrWhiteSpace(offlineResult.ErrorMessage));

        var badJsonHandler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{not-json", Encoding.UTF8, "application/json")
        });
        var badJsonResult = await new UpdateCheckService(badJsonHandler).CheckForUpdatesAsync("2.0.0");

        Assert.Equal(UpdateCheckStatus.Error, badJsonResult.Status);
        Assert.False(string.IsNullOrWhiteSpace(badJsonResult.ErrorMessage));
    }

    [Fact]
    public void AboutWindow_CheckForUpdates_UpdateAvailable_ShowsStatusAndDownloadButton()
    {
        RunOnStaAsync(async () =>
        {
            var fake = new FakeUpdateCheckService(new UpdateCheckResult(
                UpdateCheckStatus.UpdateAvailable,
                "2.0.0",
                LatestVersion: "2.1.0",
                ReleaseUrl: "https://github.com/iamlexxx/InternetMeter/releases/tag/v2.1.0"));

            var win = new AboutWindow(ThemePalette.EmeraldSky, isKernelTrackingActive: false, fake)
            {
                ShowActivated = false,
                Opacity = 0,
                Left = -10000,
                Top = -10000
            };

            try
            {
                win.Show();
                await win.CheckForUpdatesAsync();
                FlushDispatcher();

                Assert.True(win.IsUpdateAvailable);
                Assert.True(win.CanCheckForUpdates);
                Assert.Equal("Update available: v2.1.0", win.UpdateStatusText);
                Assert.Equal(Visibility.Visible, win.DownloadReleaseButton.Visibility);
            }
            finally
            {
                win.Close();
                FlushDispatcher();
            }
        });
    }

    [Fact]
    public void AboutWindow_CheckForUpdates_UpToDate_ShowsUpToDateAndHidesDownloadButton()
    {
        RunOnStaAsync(async () =>
        {
            var fake = new FakeUpdateCheckService(new UpdateCheckResult(
                UpdateCheckStatus.UpToDate,
                "2.0.0",
                LatestVersion: "2.0.0",
                ReleaseUrl: "https://github.com/iamlexxx/InternetMeter/releases/tag/v2.0.0"));

            var win = new AboutWindow(ThemePalette.Light, isKernelTrackingActive: true, fake)
            {
                ShowActivated = false,
                Opacity = 0,
                Left = -10000,
                Top = -10000
            };

            try
            {
                win.Show();
                await win.CheckForUpdatesAsync();
                FlushDispatcher();

                Assert.False(win.IsUpdateAvailable);
                Assert.True(win.CanCheckForUpdates);
                Assert.Equal("You're up to date (v2.0.0).", win.UpdateStatusText);
                Assert.Equal(Visibility.Collapsed, win.DownloadReleaseButton.Visibility);
            }
            finally
            {
                win.Close();
                FlushDispatcher();
            }
        });
    }

    private static void RunOnStaAsync(Func<Task> action)
    {
        Exception? threadException = null;
        var thread = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
            var frame = new DispatcherFrame();
            var task = action();
            task.ContinueWith(t =>
            {
                if (t.IsFaulted)
                {
                    threadException = t.Exception?.GetBaseException();
                }
                frame.Continue = false;
            }, TaskScheduler.Default);
            Dispatcher.PushFrame(frame);
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (threadException != null)
        {
            throw threadException;
        }
    }

    private static void FlushDispatcher()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(
            DispatcherPriority.Background,
            new DispatcherOperationCallback(_ =>
            {
                frame.Continue = false;
                return null;
            }),
            null);
        Dispatcher.PushFrame(frame);
    }
}
