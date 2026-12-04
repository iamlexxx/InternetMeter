using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using InternetMeter.Models;

namespace InternetMeter.Services;

/// <summary>
/// Queries the GitHub Releases API on demand to compare the running version against the latest published tag.
/// </summary>
public sealed class UpdateCheckService : IUpdateCheckService
{
    public const string LatestReleaseApiUrl = "https://api.github.com/repos/iamlexxx/InternetMeter/releases/latest";
    public const string DefaultReleasesPageUrl = "https://github.com/iamlexxx/InternetMeter/releases";

    private static readonly HttpClient SharedHttpClient = CreateHttpClient(handler: null);
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private readonly HttpClient _httpClient;

    public UpdateCheckService(HttpMessageHandler? httpMessageHandler = null)
    {
        _httpClient = httpMessageHandler != null
            ? CreateHttpClient(httpMessageHandler)
            : SharedHttpClient;
    }

    private static HttpClient CreateHttpClient(HttpMessageHandler? handler)
    {
        var client = handler != null ? new HttpClient(handler, disposeHandler: false) : new HttpClient();
        client.Timeout = TimeSpan.FromSeconds(10);
        client.DefaultRequestHeaders.UserAgent.Clear();
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("InternetMeter", InternetMeter.ViewModels.MainViewModel.CurrentVersion));
        client.DefaultRequestHeaders.Accept.Clear();
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(string currentVersion, CancellationToken cancellationToken = default)
    {
        string normalizedCurrentLabel = NormalizeVersionLabel(currentVersion);
        if (!TryParseNormalizedVersion(currentVersion, out var parsedCurrent))
        {
            return new UpdateCheckResult(
                UpdateCheckStatus.Error,
                normalizedCurrentLabel,
                ErrorMessage: "Invalid local application version.");
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApiUrl);
            using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return new UpdateCheckResult(
                    UpdateCheckStatus.NoReleasePublished,
                    normalizedCurrentLabel,
                    ReleaseUrl: DefaultReleasesPageUrl);
            }

            if (response.StatusCode == HttpStatusCode.Forbidden || (int)response.StatusCode == 429)
            {
                return new UpdateCheckResult(
                    UpdateCheckStatus.Error,
                    normalizedCurrentLabel,
                    ReleaseUrl: DefaultReleasesPageUrl,
                    ErrorMessage: "GitHub API rate limit reached. Try again later.");
            }

            if (!response.IsSuccessStatusCode)
            {
                return new UpdateCheckResult(
                    UpdateCheckStatus.Error,
                    normalizedCurrentLabel,
                    ErrorMessage: $"GitHub returned HTTP {(int)response.StatusCode}.");
            }

            string payload = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var release = JsonSerializer.Deserialize<GitHubReleaseDto>(payload, JsonOptions);

            if (release == null || string.IsNullOrWhiteSpace(release.TagName) ||
                !TryParseNormalizedVersion(release.TagName, out var parsedLatest))
            {
                return new UpdateCheckResult(
                    UpdateCheckStatus.Error,
                    normalizedCurrentLabel,
                    ErrorMessage: "Received an unexpected release response from GitHub.");
            }

            string latestLabel = NormalizeVersionLabel(release.TagName);
            string safeReleaseUrl = ResolveSafeReleaseUrl(release.HtmlUrl);

            if (parsedLatest > parsedCurrent)
            {
                return new UpdateCheckResult(
                    UpdateCheckStatus.UpdateAvailable,
                    normalizedCurrentLabel,
                    LatestVersion: latestLabel,
                    ReleaseUrl: safeReleaseUrl);
            }

            return new UpdateCheckResult(
                UpdateCheckStatus.UpToDate,
                normalizedCurrentLabel,
                LatestVersion: latestLabel,
                ReleaseUrl: safeReleaseUrl);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (TaskCanceledException)
        {
            return new UpdateCheckResult(
                UpdateCheckStatus.Error,
                normalizedCurrentLabel,
                ErrorMessage: "Update check timed out. Try again later.");
        }
        catch (HttpRequestException)
        {
            return new UpdateCheckResult(
                UpdateCheckStatus.Error,
                normalizedCurrentLabel,
                ErrorMessage: "Unable to reach GitHub. Check your internet connection.");
        }
        catch (JsonException)
        {
            return new UpdateCheckResult(
                UpdateCheckStatus.Error,
                normalizedCurrentLabel,
                ErrorMessage: "Received an unexpected release response from GitHub.");
        }
    }

    internal static string NormalizeVersionLabel(string? rawVersion)
    {
        if (string.IsNullOrWhiteSpace(rawVersion)) return "0.0.0";
        return rawVersion.Trim().TrimStart('v', 'V');
    }

    internal static bool TryParseNormalizedVersion(string? rawVersion, out Version normalized)
    {
        normalized = new Version(0, 0, 0, 0);
        if (string.IsNullOrWhiteSpace(rawVersion)) return false;

        string cleaned = NormalizeVersionLabel(rawVersion);
        int separatorIdx = cleaned.IndexOfAny(['-', '+']);
        string core = separatorIdx >= 0 ? cleaned[..separatorIdx] : cleaned;

        if (!Version.TryParse(core, out var parsed))
        {
            return false;
        }

        normalized = new Version(
            parsed.Major,
            parsed.Minor,
            Math.Max(0, parsed.Build),
            Math.Max(0, parsed.Revision));
        return true;
    }

    internal static string ResolveSafeReleaseUrl(string? rawUrl)
    {
        if (Uri.TryCreate(rawUrl, UriKind.Absolute, out var uri) &&
            string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase) &&
            uri.AbsolutePath.StartsWith("/iamlexxx/InternetMeter", StringComparison.OrdinalIgnoreCase))
        {
            return uri.AbsoluteUri;
        }

        return DefaultReleasesPageUrl;
    }

    private sealed class GitHubReleaseDto
    {
        [JsonPropertyName("tag_name")]
        public string? TagName { get; set; }

        [JsonPropertyName("html_url")]
        public string? HtmlUrl { get; set; }
    }
}
