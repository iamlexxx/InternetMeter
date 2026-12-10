using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using InternetMeter.Common;
using InternetMeter.Models;
using InternetMeter.Services;

namespace InternetMeter.Views;

public partial class UsageReportWindow : Window, INotifyPropertyChanged
{
    private readonly ITrafficJournalService _journal;
    private readonly SpeedUnit _unit;
    private readonly bool _isKernelTrackingActive;
    private readonly Action? _onRestartAsAdmin;
    private readonly Action? _onHistoryCleared;
    private readonly DispatcherTimer _refreshTimer;
    private TrafficTimeframe _currentTimeframe = TrafficTimeframe.Session;
    private string _currentSortBy = "total";
    private bool _sortDescending = true;

    private static readonly SolidColorBrush InactiveTabBg = System.Windows.Media.Brushes.Transparent;

    public event PropertyChangedEventHandler? PropertyChanged;

    public ThemeTokens Theme { get; private set; }

    public UsageReportWindow(
        ITrafficJournalService journal,
        SpeedUnit unit,
        bool isKernelTrackingActive = false,
        Action? onRestartAsAdmin = null,
        ThemePalette theme = ThemePalette.EmeraldSky,
        Action? onHistoryCleared = null)
    {
        _journal = journal;
        _unit = unit;
        _isKernelTrackingActive = isKernelTrackingActive;
        _onRestartAsAdmin = onRestartAsAdmin;
        _onHistoryCleared = onHistoryCleared;
        Theme = ThemeManager.GetTokens(theme);
        DataContext = this;

        _refreshTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _refreshTimer.Tick += RefreshTimer_Tick;

        InitializeComponent();
        UpdateTabStyles();
        Loaded += UsageReportWindow_Loaded;
        Closed += UsageReportWindow_Closed;
    }

    public void SetTheme(ThemePalette theme)
    {
        Theme = ThemeManager.GetTokens(theme);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Theme)));
        UpdateTabStyles();
    }

    public void RefreshData() => ReloadData();

    private void UsageReportWindow_Loaded(object sender, RoutedEventArgs e)
    {
        StandardModePanel.Visibility = _isKernelTrackingActive ? Visibility.Collapsed : Visibility.Visible;
        UpdateTabStyles();
        ReloadData();
        _refreshTimer.Start();
    }

    private void UsageReportWindow_Closed(object? sender, EventArgs e)
    {
        _refreshTimer.Stop();
        _refreshTimer.Tick -= RefreshTimer_Tick;
        Loaded -= UsageReportWindow_Loaded;
        Closed -= UsageReportWindow_Closed;
    }

    private void RefreshTimer_Tick(object? sender, EventArgs e)
    {
        ReloadData();
    }

    private void ReloadData()
    {
        ScrollViewer? scrollViewer = FindVisualChild<ScrollViewer>(RecordsGrid);
        double verticalOffset = scrollViewer?.VerticalOffset ?? 0;
        string? selectedProcessName = (RecordsGrid.SelectedItem as ProcessUsageRecord)?.ProcessName;

        string? query = SearchBox.Text?.Trim();
        var records = _journal.GetRecords(_currentTimeframe, _unit, query, sortBy: _currentSortBy, descending: _sortDescending);
        var summary = _journal.GetSummary(_currentTimeframe);

        RecordsGrid.ItemsSource = records;
        UpdateColumnSortIndicators();
        EmptyStateText.Visibility = records.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        if (!string.IsNullOrEmpty(selectedProcessName))
        {
            var match = records.FirstOrDefault(r => string.Equals(r.ProcessName, selectedProcessName, StringComparison.OrdinalIgnoreCase));
            if (match != null)
            {
                RecordsGrid.SelectedItem = match;
            }
        }

        if (verticalOffset > 0)
        {
            Dispatcher.InvokeAsync(() =>
            {
                FindVisualChild<ScrollViewer>(RecordsGrid)?.ScrollToVerticalOffset(verticalOffset);
            }, DispatcherPriority.Loaded);
        }

        var (totalVal, totalUnit) = UnitFormatter.FormatDataSizeParts(summary.TotalCombined);
        var (dlVal, dlUnit) = UnitFormatter.FormatDataSizeParts(summary.TotalDownload);
        var (ulVal, ulUnit) = UnitFormatter.FormatDataSizeParts(summary.TotalUpload);

        SummaryTotalValueText.Text = totalVal;
        SummaryTotalUnitText.Text = totalUnit;

        double dlShare = summary.TotalCombined > 0 ? (summary.TotalDownload / (double)summary.TotalCombined) * 100.0 : 0.0;
        double ulShare = summary.TotalCombined > 0 ? (summary.TotalUpload / (double)summary.TotalCombined) * 100.0 : 0.0;
        double emptyShare = Math.Max(0.0, 100.0 - (dlShare + ulShare));
        SummaryRatioDlCol.Width = new GridLength(dlShare, GridUnitType.Star);
        SummaryRatioUlCol.Width = new GridLength(ulShare, GridUnitType.Star);
        SummaryRatioEmptyCol.Width = new GridLength(emptyShare, GridUnitType.Star);

        SummaryDlValueText.Text = dlVal;
        SummaryDlUnitText.Text = dlUnit;
        SummaryDlPercentText.Text = summary.TotalCombined > 0 ? $"{dlShare:F1}%" : "0%";

        SummaryUlValueText.Text = ulVal;
        SummaryUlUnitText.Text = ulUnit;
        SummaryUlPercentText.Text = summary.TotalCombined > 0 ? $"{ulShare:F1}%" : "0%";

        bool showDailyAverage = (_currentTimeframe == TrafficTimeframe.Month || _currentTimeframe == TrafficTimeframe.Year);
        int trackedDays = showDailyAverage ? Math.Max(1, _journal.GetTrackedDayCount(_currentTimeframe)) : 1;
        if (showDailyAverage && trackedDays > 1 && summary.TotalCombined > 0)
        {
            SummaryDlAvgText.Text = $"~{UnitFormatter.FormatDataSize(summary.TotalDownload / trackedDays)} / day";
            SummaryUlAvgText.Text = $"~{UnitFormatter.FormatDataSize(summary.TotalUpload / trackedDays)} / day";
            SummaryDlAvgText.Visibility = Visibility.Visible;
            SummaryUlAvgText.Visibility = Visibility.Visible;
        }
        else
        {
            SummaryDlAvgText.Visibility = Visibility.Collapsed;
            SummaryUlAvgText.Visibility = Visibility.Collapsed;
        }

        SummaryAppsTotalText.Text = (summary.ActiveCount + summary.ClosedCount).ToString();
        SummaryAppsText.Text = $"{summary.ActiveCount} active · {summary.ClosedCount} closed";
    }

    private static T? FindVisualParent<T>(DependencyObject? child) where T : DependencyObject
    {
        while (child != null)
        {
            if (child is T typed)
            {
                return typed;
            }

            child = VisualTreeHelper.GetParent(child);
        }

        return null;
    }

    private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
    {
        int count = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T typed)
            {
                return typed;
            }

            var nested = FindVisualChild<T>(child);
            if (nested != null)
            {
                return nested;
            }
        }

        return null;
    }

    private void UpdateTabStyles()
    {
        var activeBg = Theme.TabActiveBgBrush;
        var activeFg = Theme.TabActiveFgBrush;
        var inactiveFg = Theme.TextSecondaryBrush;

        (System.Windows.Controls.Button Button, TrafficTimeframe Timeframe)[] tabs =
        [
            (TabSessionBtn, TrafficTimeframe.Session),
            (TabTodayBtn, TrafficTimeframe.Today),
            (TabMonthBtn, TrafficTimeframe.Month),
            (TabYearBtn, TrafficTimeframe.Year)
        ];

        foreach (var (button, timeframe) in tabs)
        {
            bool isSelected = _currentTimeframe == timeframe;
            button.Tag = isSelected ? "Active" : "Inactive";
            button.Background = isSelected ? activeBg : InactiveTabBg;
            button.Foreground = isSelected ? activeFg : inactiveFg;
        }
    }

    private void SelectTimeframe(TrafficTimeframe timeframe)
    {
        _currentTimeframe = timeframe;
        UpdateTabStyles();
        ReloadData();
    }

    private void TabSession_Click(object sender, RoutedEventArgs e) => SelectTimeframe(TrafficTimeframe.Session);

    private void TabToday_Click(object sender, RoutedEventArgs e) => SelectTimeframe(TrafficTimeframe.Today);

    private void TabMonth_Click(object sender, RoutedEventArgs e) => SelectTimeframe(TrafficTimeframe.Month);

    private void TabYear_Click(object sender, RoutedEventArgs e) => SelectTimeframe(TrafficTimeframe.Year);

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        bool hasText = !string.IsNullOrEmpty(SearchBox.Text);
        SearchPlaceholder.Visibility = hasText ? Visibility.Collapsed : Visibility.Visible;
        ClearSearchBtn.Visibility = hasText ? Visibility.Visible : Visibility.Collapsed;
        ReloadData();
    }

    private void ClearSearch_Click(object sender, RoutedEventArgs e)
    {
        SearchBox.Text = string.Empty;
        SearchBox.Focus();
    }

    private void RecordsGrid_Sorting(object sender, DataGridSortingEventArgs e)
    {
        e.Handled = true;

        string sortKey = MapSortMemberToJournalKey(e.Column.SortMemberPath);
        if (string.Equals(_currentSortBy, sortKey, StringComparison.OrdinalIgnoreCase))
        {
            _sortDescending = !_sortDescending;
        }
        else
        {
            _currentSortBy = sortKey;
            _sortDescending = !string.Equals(sortKey, "name", StringComparison.OrdinalIgnoreCase);
        }

        ReloadData();
    }

    private static string MapSortMemberToJournalKey(string? sortMemberPath) => sortMemberPath switch
    {
        nameof(ProcessUsageRecord.ProcessName) => "name",
        nameof(ProcessUsageRecord.ActiveSeconds) => "uptime",
        nameof(ProcessUsageRecord.TotalDownloadBytes) => "download",
        nameof(ProcessUsageRecord.TotalUploadBytes) => "upload",
        nameof(ProcessUsageRecord.PercentageOfTotal) => "share",
        _ => "total"
    };

    private void UpdateColumnSortIndicators()
    {
        var expectedDirection = _sortDescending ? ListSortDirection.Descending : ListSortDirection.Ascending;
        foreach (var column in RecordsGrid.Columns)
        {
            string key = MapSortMemberToJournalKey(column.SortMemberPath);
            column.SortDirection = string.Equals(key, _currentSortBy, StringComparison.OrdinalIgnoreCase)
                ? expectedDirection
                : null;
        }
    }

    private void RecordsGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (FindVisualParent<DataGridRow>(e.OriginalSource as DependencyObject) == null)
        {
            return;
        }

        OpenExecutableInExplorer(RecordsGrid.SelectedItem as ProcessUsageRecord);
    }

    private void OpenRowLocation_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ProcessUsageRecord record })
        {
            OpenExecutableInExplorer(record);
            e.Handled = true;
        }
    }

    private static void OpenExecutableInExplorer(ProcessUsageRecord? record)
    {
        if (record == null || string.IsNullOrEmpty(record.ExecutablePath))
        {
            return;
        }

        try
        {
            if (File.Exists(record.ExecutablePath))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{record.ExecutablePath}\"")
                {
                    UseShellExecute = true
                });
            }
        }
        catch
        {
            // Fallback or permission restricted
        }
    }

    private void ResetSession_Click(object sender, RoutedEventArgs e)
    {
        var result = System.Windows.MessageBox.Show(
            "Are you sure you want to reset the current session traffic data?\nHistorical daily records will not be deleted.",
            "Reset Current Session Data",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (result == MessageBoxResult.Yes)
        {
            _journal.ResetSession();
            ReloadData();
        }
    }

    private void ClearHistory_Click(object sender, RoutedEventArgs e)
    {
        var result = System.Windows.MessageBox.Show(
            "Are you sure you want to permanently delete all saved application traffic history (including Today, This Month, and 1 Year) and clear the current session?\n\nThis action cannot be undone.",
            "Clear All Usage History",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result == MessageBoxResult.Yes)
        {
            _journal.ClearAllHistory();
            _onHistoryCleared?.Invoke();
            ReloadData();
        }
    }

    private void ExportCsv_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Export Process Traffic Usage to CSV",
                Filter = "CSV Spreadsheet (*.csv)|*.csv|All Files (*.*)|*.*",
                FileName = $"InternetMeter_Usage_{_currentTimeframe}_{DateTime.Now:yyyyMMdd_HHmmss}.csv"
            };

            if (dlg.ShowDialog() == true)
            {
                string csvContent = _journal.ExportToCsv(_currentTimeframe);
                File.WriteAllText(dlg.FileName, csvContent, Encoding.UTF8);

                System.Windows.MessageBox.Show(
                    $"Report saved successfully to:\n{dlg.FileName}",
                    "Export Complete",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                $"Failed to export CSV:\n{ex.Message}",
                "Export Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void RestartAsAdmin_Click(object sender, RoutedEventArgs e)
    {
        _onRestartAsAdmin?.Invoke();
    }

    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
        }
        else if (e.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
        }
    }
}
