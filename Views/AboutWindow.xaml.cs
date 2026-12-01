using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using InternetMeter.Common;
using InternetMeter.Models;
using InternetMeter.ViewModels;

namespace InternetMeter.Views;

public partial class AboutWindow : Window, INotifyPropertyChanged
{
    public const string GitHubRepositoryUrl = "https://github.com/iamlexxx/InternetMeter";

    private bool _isKernelTrackingActive;

    public event PropertyChangedEventHandler? PropertyChanged;

    public ThemeTokens Theme { get; private set; }

    public string AppVersionText => $"v{MainViewModel.CurrentVersion}";

    public bool IsKernelTrackingActive => _isKernelTrackingActive;

    public string TrackingSpecText => _isKernelTrackingActive
        ? "Kernel ETW Active (TCP/UDP, Admin)"
        : "Standard Mode (Restart as Admin for ETW)";

    public AboutWindow(ThemePalette theme = ThemePalette.EmeraldSky, bool isKernelTrackingActive = false)
    {
        Theme = ThemeManager.GetTokens(theme);
        _isKernelTrackingActive = isKernelTrackingActive;
        DataContext = this;

        InitializeComponent();
    }

    public void SetTheme(ThemePalette theme)
    {
        Theme = ThemeManager.GetTokens(theme);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Theme)));
    }

    public void SetKernelTrackingActive(bool isActive)
    {
        if (_isKernelTrackingActive == isActive) return;
        _isKernelTrackingActive = isActive;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsKernelTrackingActive)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TrackingSpecText)));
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
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = GitHubRepositoryUrl,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to launch GitHub URL: {ex.Message}");
        }
    }
}
