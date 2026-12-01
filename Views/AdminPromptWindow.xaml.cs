using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using InternetMeter.Common;
using InternetMeter.Models;

namespace InternetMeter.Views;

public partial class AdminPromptWindow : Window, INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public ThemeTokens Theme { get; private set; }

    public AdminPromptWindow(ThemePalette theme = ThemePalette.EmeraldSky)
    {
        Theme = ThemeManager.GetTokens(theme);
        DataContext = this;

        InitializeComponent();
    }

    public void SetTheme(ThemePalette theme)
    {
        Theme = ThemeManager.GetTokens(theme);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Theme)));
    }

    private void Header_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void RestartAsAdmin_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
            Close();
        }
    }
}
