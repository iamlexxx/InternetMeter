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

    private ThemePalette _currentPalette;
    private bool _isKernelTrackingActive;
    private AboutDetailsWindow? _detailsWindow;

    public event PropertyChangedEventHandler? PropertyChanged;

    public ThemeTokens Theme { get; private set; }

    public string AppVersionText => $"v{MainViewModel.CurrentVersion}";

    public bool IsKernelTrackingActive => _isKernelTrackingActive;

    public AboutWindow(ThemePalette theme = ThemePalette.EmeraldSky, bool isKernelTrackingActive = false)
    {
        _currentPalette = theme;
        Theme = ThemeManager.GetTokens(theme);
        _isKernelTrackingActive = isKernelTrackingActive;
        DataContext = this;

        InitializeComponent();
    }

    public void SetTheme(ThemePalette theme)
    {
        _currentPalette = theme;
        Theme = ThemeManager.GetTokens(theme);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Theme)));
        if (_detailsWindow != null && _detailsWindow.IsLoaded)
        {
            _detailsWindow.SetTheme(theme);
        }
    }

    public void SetKernelTrackingActive(bool isActive)
    {
        if (_isKernelTrackingActive == isActive) return;
        _isKernelTrackingActive = isActive;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsKernelTrackingActive)));
        if (_detailsWindow != null && _detailsWindow.IsLoaded)
        {
            _detailsWindow.SetKernelTrackingActive(isActive);
        }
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
