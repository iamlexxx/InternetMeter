namespace InternetMeter.Models;

/// <summary>
/// Outcome of checking GitHub Releases for a newer InternetMeter version.
/// </summary>
public enum UpdateCheckStatus
{
    UpToDate,
    UpdateAvailable,
    NoReleasePublished,
    Error
}

/// <summary>
/// Result returned by <see cref="Services.IUpdateCheckService"/>.
/// </summary>
public sealed record UpdateCheckResult(
    UpdateCheckStatus Status,
    string CurrentVersion,
    string? LatestVersion = null,
    string? ReleaseUrl = null,
    string? ErrorMessage = null);
