using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using InternetMeter.Common;
using InternetMeter.Models;
using InternetMeter.Services;
using InternetMeter.ViewModels;

namespace InternetMeter.Views;

public partial class AboutWindow : Window, INotifyPropertyChanged
{
    public const string GitHubRepositoryUrl = "https://github.com/iamlexxx/InternetMeter";

    private readonly IUpdateCheckService _updateCheckService;
    private ThemePalette _currentPalette;
    private bool _isKernelTrackingActive;
    private AboutDetailsWindow? _detailsWindow;
    private bool _isCheckingForUpdates;
    private UpdateCheckResult? _lastUpdateResult;
    private string _updateStatusText = "Click \"Check for Updates\" to check GitHub Releases.";
    private CancellationTokenSource? _updateCheckCts;

    public event PropertyChangedEventHandler? PropertyChanged;

    public ThemeTokens Theme { get; private set; }

    public string AppVersionText => $"v{MainViewModel.CurrentVersion}";

    public string CurrentVersionSummaryText => $"Installed version: {AppVersionText}";

    public bool IsKernelTrackingActive => _isKernelTrackingActive;

    public bool IsCheckingForUpdates
    {
        get => _isCheckingForUpdates;
        private set
        {
            if (_isCheckingForUpdates == value) return;
            _isCheckingForUpdates = value;
            OnPropertyChanged(nameof(IsCheckingForUpdates));
            OnPropertyChanged(nameof(CanCheckForUpdates));
            OnPropertyChanged(nameof(UpdateCheckButtonText));
            OnPropertyChanged(nameof(UpdateStatusBrush));
        }
    }

    public bool CanCheckForUpdates => !_isCheckingForUpdates;

    public string UpdateCheckButtonText => _isCheckingForUpdates ? "Checking…" : "Check for Updates";

    public bool IsUpdateAvailable => _lastUpdateResult?.Status == UpdateCheckStatus.UpdateAvailable;

    public string UpdateStatusText
    {
        get => _updateStatusText;
        private set
        {
            if (string.Equals(_updateStatusText, value, StringComparison.Ordinal)) return;
            _updateStatusText = value;
            OnPropertyChanged(nameof(UpdateStatusText));
        }
    }

    public System.Windows.Media.Brush UpdateStatusBrush
    {
        get
        {
            if (_isCheckingForUpdates || _lastUpdateResult == null)
            {
                return Theme.TextMutedBrush;
            }

            return _lastUpdateResult.Status switch
            {
                UpdateCheckStatus.UpToDate => Theme.StatusOptimalBrush,
                UpdateCheckStatus.UpdateAvailable => Theme.StatusInfoBrush,
                UpdateCheckStatus.NoReleasePublished => Theme.StatusWarningBrush,
                UpdateCheckStatus.Error => Theme.StatusWarningBrush,
                _ => Theme.TextMutedBrush
            };
        }
    }

    public AboutWindow(
        ThemePalette theme = ThemePalette.EmeraldSky,
        bool isKernelTrackingActive = false,
        IUpdateCheckService? updateCheckService = null)
    {
        _currentPalette = theme;
        Theme = ThemeManager.GetTokens(theme);
        _isKernelTrackingActive = isKernelTrackingActive;
        _updateCheckService = updateCheckService ?? new UpdateCheckService();
        DataContext = this;

        InitializeComponent();
    }

    public void SetTheme(ThemePalette theme)
    {
        _currentPalette = theme;
        Theme = ThemeManager.GetTokens(theme);
        OnPropertyChanged(nameof(Theme));
        OnPropertyChanged(nameof(UpdateStatusBrush));
        if (_detailsWindow != null && _detailsWindow.IsLoaded)
        {
            _detailsWindow.SetTheme(theme);
        }
    }

    public void SetKernelTrackingActive(bool isActive)
    {
        if (_isKernelTrackingActive == isActive) return;
        _isKernelTrackingActive = isActive;
        OnPropertyChanged(nameof(IsKernelTrackingActive));
        if (_detailsWindow != null && _detailsWindow.IsLoaded)
        {
            _detailsWindow.SetKernelTrackingActive(isActive);
        }
    }

    private async void CheckUpdatesButton_Click(object sender, RoutedEventArgs e)
    {
        await CheckForUpdatesAsync();
    }

    internal async Task CheckForUpdatesAsync()
    {
        if (_isCheckingForUpdates) return;

        _updateCheckCts?.Cancel();
        _updateCheckCts?.Dispose();
        var cts = new CancellationTokenSource();
        _updateCheckCts = cts;

        _lastUpdateResult = null;
        OnPropertyChanged(nameof(IsUpdateAvailable));
        IsCheckingForUpdates = true;
        UpdateStatusText = "Checking GitHub Releases…";

        try
        {
            var result = await _updateCheckService.CheckForUpdatesAsync(MainViewModel.CurrentVersion, cts.Token);
            if (cts.IsCancellationRequested) return;

            _lastUpdateResult = result;
            OnPropertyChanged(nameof(IsUpdateAvailable));
            OnPropertyChanged(nameof(UpdateStatusBrush));

            UpdateStatusText = result.Status switch
            {
                UpdateCheckStatus.UpToDate => $"You're up to date (v{result.LatestVersion ?? result.CurrentVersion}).",
                UpdateCheckStatus.UpdateAvailable => $"Update available: v{result.LatestVersion}",
                UpdateCheckStatus.NoReleasePublished => "No published releases found yet.",
                UpdateCheckStatus.Error => result.ErrorMessage ?? "Unable to check for updates.",
                _ => "Unable to check for updates."
            };
        }
        catch (OperationCanceledException)
        {
            // Window closed or check superseded
        }
        finally
        {
            if (ReferenceEquals(_updateCheckCts, cts))
            {
                _updateCheckCts = null;
            }
            cts.Dispose();
            IsCheckingForUpdates = false;
        }
    }

    private void DownloadReleaseButton_Click(object sender, RoutedEventArgs e)
    {
        string url = _lastUpdateResult?.ReleaseUrl ?? UpdateCheckService.DefaultReleasesPageUrl;
        OpenExternalUrl(url);
    }

    private void OpenDetailsButton_Click(object sender, RoutedEventArgs e)
    {
        _detailsWindow = new AboutDetailsWindow(_currentPalette, _isKernelTrackingActive)
        {
            Owner = this
        };
        _detailsWindow.ShowDialog();
        _detailsWindow = null;
    }

    private void Header_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
        }
    }

    private void GitHubButton_Click(object sender, RoutedEventArgs e)
    {
        OpenExternalUrl(GitHubRepositoryUrl);
    }

    private static void OpenExternalUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = uri.AbsoluteUri,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to launch URL '{uri.AbsoluteUri}': {ex.Message}");
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _updateCheckCts?.Cancel();
        _updateCheckCts?.Dispose();
        _updateCheckCts = null;
        base.OnClosed(e);
    }

    private void OnPropertyChanged(string propertyName)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
