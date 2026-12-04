using InternetMeter.Models;

namespace InternetMeter.Services;

/// <summary>
/// Checks for newer published releases of InternetMeter.
/// </summary>
public interface IUpdateCheckService
{
    Task<UpdateCheckResult> CheckForUpdatesAsync(string currentVersion, CancellationToken cancellationToken = default);
}
