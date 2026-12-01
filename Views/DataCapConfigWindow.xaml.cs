using System.Windows;
using System.Windows.Input;
using InternetMeter.Common;
using InternetMeter.Models;
using InternetMeter.Services;
using InternetMeter.ViewModels;

namespace InternetMeter.Views;

public partial class DataCapConfigWindow : Window
{
    private readonly DataCapConfigViewModel _viewModel;

    public ThemeTokens Theme => _viewModel.Theme;

    public DataCapConfigWindow(
        ISettingsService settingsService,
        IDataCapService dataCapService,
        ThemePalette theme = ThemePalette.EmeraldSky)
    {
        _viewModel = new DataCapConfigViewModel(settingsService, dataCapService, theme);
        _viewModel.RequestClose += Close;
        DataContext = _viewModel;

        InitializeComponent();
    }

    public void SetTheme(ThemePalette theme) => _viewModel.SetTheme(theme);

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
}
