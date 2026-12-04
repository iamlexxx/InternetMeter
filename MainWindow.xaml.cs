using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using InternetMeter.Common;
using InternetMeter.Models;
using InternetMeter.ViewModels;
using Forms = System.Windows.Forms;

namespace InternetMeter;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private Forms.NotifyIcon? _notifyIcon;
    private Views.UsageReportWindow? _reportWindow;
    private Views.BandwidthAnalyticsWindow? _analyticsWindow;
    private Views.AboutWindow? _aboutWindow;
    private bool _openedFromTray;
    private bool _isAdminPromptOpen;

    public MainWindow(MainViewModel viewModel)
    {
        _viewModel = viewModel;
        DataContext = _viewModel;
        InitializeComponent();
        MainContextMenu.DataContext = _viewModel;

        _viewModel.RequestResetPosition += ResetToTopRight;
        _viewModel.RequestOpenUsageReport += OpenUsageReport;
        _viewModel.RequestOpenAnalytics += OpenAnalyticsWindow;
        _viewModel.RequestOpenDataCapConfig += OpenDataCapConfig;
        _viewModel.RequestOpenAbout += OpenAboutWindow;
        _viewModel.RequestRestartAsAdmin += RestartAsAdmin;
        _viewModel.RequestConfirmAdminForProcessInspector += ConfirmAdminForProcessInspector;
        _viewModel.QuotaToastRequested += OnQuotaToastRequested;
        _viewModel.GhostModeChanged += OnGhostModeChanged;
        _viewModel.CompactModeToggled += OnCompactModeToggled;
        _viewModel.UiScaleChanged += OnUiScaleChanged;
        _viewModel.ThemeChanged += OnThemeChanged;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;

        Loaded += MainWindow_Loaded;
        SizeChanged += MainWindow_SizeChanged;
        LocationChanged += MainWindow_LocationChanged;
        Deactivated += MainWindow_Deactivated;
        Closed += MainWindow_Closed;

        SetupSystemTray();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var source = PresentationSource.FromVisual(this) as HwndSource;
        source?.AddHook(WndProc);

        if (NativeMethods.WM_SHOW_INTERNET_METER != 0)
        {
            NativeMethods.ChangeWindowMessageFilter(NativeMethods.WM_SHOW_INTERNET_METER, NativeMethods.MSGFLT_ADD);
        }

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            NativeMethods.RegisterHotKey(
                hwnd,
                NativeMethods.GHOST_HOTKEY_ID,
                NativeMethods.MOD_CONTROL | NativeMethods.MOD_SHIFT | NativeMethods.MOD_NOREPEAT,
                NativeMethods.VK_G);

            NativeMethods.RegisterHotKey(
                hwnd,
                NativeMethods.INSPECTOR_HOTKEY_ID,
                NativeMethods.MOD_CONTROL | NativeMethods.MOD_SHIFT | NativeMethods.MOD_NOREPEAT,
                NativeMethods.VK_P);

            NativeMethods.RegisterHotKey(
                hwnd,
                NativeMethods.REPORT_HOTKEY_ID,
                NativeMethods.MOD_CONTROL | NativeMethods.MOD_SHIFT | NativeMethods.MOD_NOREPEAT,
                NativeMethods.VK_R);

            NativeMethods.RegisterHotKey(
                hwnd,
                NativeMethods.DOCK_HOTKEY_ID,
                NativeMethods.MOD_CONTROL | NativeMethods.MOD_SHIFT | NativeMethods.MOD_NOREPEAT,
                NativeMethods.VK_D);

            NativeMethods.RegisterHotKey(
                hwnd,
                NativeMethods.ANALYTICS_HOTKEY_ID,
                NativeMethods.MOD_CONTROL | NativeMethods.MOD_SHIFT | NativeMethods.MOD_NOREPEAT,
                NativeMethods.VK_A);

            if (_viewModel.IsGhostMode)
            {
                ApplyGhostMode(true, showNotification: false);
            }
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY)
        {
            int hotkeyId = wParam.ToInt32();
            if (hotkeyId == NativeMethods.GHOST_HOTKEY_ID)
            {
                _viewModel.IsGhostMode = !_viewModel.IsGhostMode;
                handled = true;
                return IntPtr.Zero;
            }
            if (hotkeyId == NativeMethods.INSPECTOR_HOTKEY_ID)
            {
                _viewModel.IsProcessInspectorExpanded = !_viewModel.IsProcessInspectorExpanded;
                handled = true;
                return IntPtr.Zero;
            }
            if (hotkeyId == NativeMethods.REPORT_HOTKEY_ID)
            {
                OpenUsageReport();
                handled = true;
                return IntPtr.Zero;
            }
            if (hotkeyId == NativeMethods.DOCK_HOTKEY_ID)
            {
                _viewModel.ToggleCompactMode();
                handled = true;
                return IntPtr.Zero;
            }
            if (hotkeyId == NativeMethods.ANALYTICS_HOTKEY_ID)
            {
                OpenAnalyticsWindow();
                handled = true;
                return IntPtr.Zero;
            }
        }

        if (msg == NativeMethods.WM_SHOW_INTERNET_METER)
        {
            Dispatcher.InvokeAsync(() =>
            {
                if (Visibility != Visibility.Visible)
                {
                    Visibility = Visibility.Visible;
                }
                if (WindowState == WindowState.Minimized)
                {
                    WindowState = WindowState.Normal;
                }
                Activate();
                Topmost = _viewModel.AlwaysOnTop;
            });
            handled = true;
        }
        return IntPtr.Zero;
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        var (left, top) = _viewModel.GetSavedWindowCoordinates();
        if (left.HasValue && top.HasValue && IsOnScreen(left.Value, top.Value))
        {
            Left = left.Value;
            Top = top.Value;
        }
        else
        {
            ResetToTopRight();
        }

        ApplyCompactMode(_viewModel.IsCompactMode, animate: false);

        PopulateAdaptersMenu();
        EnsureWithinWorkingArea();
        ReassertTopmost();
    }

    private void MainWindow_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        EnsureWithinWorkingArea();
        ReassertTopmost();
    }

    private void MainWindow_Deactivated(object? sender, EventArgs e)
    {
        ReassertTopmost();
    }

    private void MainWindow_LocationChanged(object? sender, EventArgs e)
    {
        if (IsLoaded && WindowState == WindowState.Normal)
        {
            if (_viewModel.IsCompactMode)
            {
                _viewModel.SaveCompactCoordinates(Left, Top);
            }
            else
            {
                _viewModel.SaveWindowCoordinates(Left, Top);
            }
        }
    }

    private bool IsOnScreen(double left, double top)
    {
        return left >= SystemParameters.VirtualScreenLeft &&
               left <= SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 100 &&
               top >= SystemParameters.VirtualScreenTop &&
               top <= SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 60;
    }

    private void ResetToTopRight()
    {
        var workArea = GetCurrentWorkArea();
        var (w, _) = GetCurrentWindowSize();
        Left = workArea.Right - w - 24;
        Top = workArea.Top + 24;
        _viewModel.SaveWindowCoordinates(Left, Top);
    }

    private void WidgetCard_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            _viewModel.ToggleCompactMode();
            e.Handled = true;
            return;
        }

        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
            ApplyEdgeSnapping();
            EnsureWithinWorkingArea();
            ReassertTopmost();
            _viewModel.SaveWindowCoordinates(Left, Top);
        }
    }

    private Rect GetCurrentWorkArea()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            try
            {
                var screen = Forms.Screen.FromHandle(hwnd);
                var wa = screen.WorkingArea;
                var source = PresentationSource.FromVisual(this);
                if (source?.CompositionTarget != null)
                {
                    double dpiX = source.CompositionTarget.TransformToDevice.M11;
                    double dpiY = source.CompositionTarget.TransformToDevice.M22;
                    return new Rect(wa.Left / dpiX, wa.Top / dpiY, wa.Width / dpiX, wa.Height / dpiY);
                }
                return new Rect(wa.Left, wa.Top, wa.Width, wa.Height);
            }
            catch
            {
                // Fallback to system primary work area
            }
        }
        return SystemParameters.WorkArea;
    }

    private (double width, double height) GetCurrentWindowSize()
    {
        double w = ActualWidth > 0 ? ActualWidth : (!double.IsNaN(Width) && Width > 0 ? Width : FullWidth);
        double h = ActualHeight > 0 ? ActualHeight : (!double.IsNaN(Height) && Height > 0 ? Height : 0);
        return (w, h);
    }

    private void EnsureWithinWorkingArea()
    {
        if (!IsLoaded || WindowState != WindowState.Normal) return;

        var workArea = GetCurrentWorkArea();
        var (w, h) = GetCurrentWindowSize();

        if (double.IsNaN(w) || w <= 0 || double.IsNaN(h) || h <= 0) return;

        double currentLeft = Left;
        double currentTop = Top;

        // Never allow widget to sink below the bottom taskbar boundary
        if (currentTop + h > workArea.Bottom)
        {
            currentTop = workArea.Bottom - h;
        }

        // Never allow widget to clip above top screen edge
        if (currentTop < workArea.Top)
        {
            currentTop = workArea.Top;
        }

        // Never allow widget to extend past right screen edge
        if (currentLeft + w > workArea.Right)
        {
            currentLeft = workArea.Right - w;
        }

        // Never allow widget to go past left screen edge
        if (currentLeft < workArea.Left)
        {
            currentLeft = workArea.Left;
        }

        if (Math.Abs(Left - currentLeft) > 0.5 || Math.Abs(Top - currentTop) > 0.5)
        {
            Left = currentLeft;
            Top = currentTop;
            _viewModel.SaveWindowCoordinates(Left, Top);
        }
    }

    private void ApplyEdgeSnapping()
    {
        var workArea = GetCurrentWorkArea();
        const double snapDistance = 24.0;
        var (w, h) = GetCurrentWindowSize();

        double newLeft = Left;
        double newTop = Top;

        // Snap Left edge
        if (Left < workArea.Left + 8 || Math.Abs(Left - (workArea.Left + 8)) <= snapDistance)
            newLeft = workArea.Left + 8;
        // Snap Right edge
        else if ((Left + w) > workArea.Right - 8 || Math.Abs((Left + w) - (workArea.Right - 8)) <= snapDistance)
            newLeft = workArea.Right - w - 8;

        // Snap Top edge
        if (Top < workArea.Top + 8 || Math.Abs(Top - (workArea.Top + 8)) <= snapDistance)
            newTop = workArea.Top + 8;
        // Snap Bottom edge (Sits cleanly on top of the Taskbar boundary)
        else if ((Top + h) > workArea.Bottom || Math.Abs((Top + h) - workArea.Bottom) <= snapDistance)
            newTop = workArea.Bottom - h;

        Left = newLeft;
        Top = newTop;
    }

    private void ReassertTopmost()
    {
        if (!_viewModel.AlwaysOnTop) return;
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            NativeMethods.SetWindowPos(
                hwnd,
                NativeMethods.HWND_TOPMOST,
                0, 0, 0, 0,
                NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
        }
    }

    private void AdapterButton_Click(object sender, RoutedEventArgs e)
    {
        PopulateAdaptersMenu();
        if (WidgetCard.ContextMenu != null)
        {
            WidgetCard.ContextMenu.IsOpen = true;
            Dispatcher.InvokeAsync(() => AdaptersMenu.IsSubmenuOpen = true, System.Windows.Threading.DispatcherPriority.Input);
        }
    }

    private static void ToggleElementToolTip(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is FrameworkElement fe && fe.ToolTip is System.Windows.Controls.ToolTip tt)
        {
            tt.PlacementTarget = fe;
            tt.IsOpen = !tt.IsOpen;
        }
    }

    private void PingBadge_Click(object sender, RoutedEventArgs e) =>
        ToggleElementToolTip(sender, e);

    private void CompactPingBadge_Click(object sender, RoutedEventArgs e) =>
        ToggleElementToolTip(sender, e);

    private void SetupSystemTray()
    {
        _notifyIcon = new Forms.NotifyIcon
        {
            Text = "InternetMeter v2.0.0 — by Lex",
            Visible = true,
            Icon = GenerateTrayIcon()
        };

        _notifyIcon.DoubleClick += (s, e) => ToggleWidgetVisibility();

        _notifyIcon.MouseUp += (s, e) =>
        {
            if (e.Button == Forms.MouseButtons.Right)
            {
                Dispatcher.InvokeAsync(OpenTrayContextMenu);
            }
        };
    }

    private void ToggleWidgetVisibility()
    {
        if (Visibility == Visibility.Visible)
        {
            Visibility = Visibility.Hidden;
        }
        else
        {
            Visibility = Visibility.Visible;
            if (WindowState == WindowState.Minimized)
            {
                WindowState = WindowState.Normal;
            }
            Activate();
            ReassertTopmost();
        }
    }

    private void OpenTrayContextMenu()
    {
        _openedFromTray = true;
        TrayShowHideMenuItem.Header = Visibility == Visibility.Visible ? "Hide Widget" : "Show Widget";
        TrayShowHideMenuItem.Visibility = Visibility.Visible;
        TrayTopSeparator.Visibility = Visibility.Visible;

        MainContextMenu.PlacementTarget = null;
        MainContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
        MainContextMenu.IsOpen = true;

        if (PresentationSource.FromVisual(MainContextMenu) is HwndSource popupSource && popupSource.Handle != IntPtr.Zero)
        {
            NativeMethods.SetForegroundWindow(popupSource.Handle);
        }
    }

    private void MenuTrayShowHide_Click(object sender, RoutedEventArgs e)
    {
        ToggleWidgetVisibility();
    }

    private void OnGhostModeChanged(bool isGhost)
    {
        Dispatcher.InvokeAsync(() => ApplyGhostMode(isGhost, showNotification: true));
    }

    private void OnUiScaleChanged(double scale)
    {
        Dispatcher.InvokeAsync(() =>
        {
            ApplyCompactMode(_viewModel.IsCompactMode, animate: true);
            EnsureWithinWorkingArea();
            ReassertTopmost();
        });
    }

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.CurrentUnit))
        {
            Dispatcher.InvokeAsync(() =>
            {
                if (_analyticsWindow != null && _analyticsWindow.IsLoaded)
                {
                    _analyticsWindow.SetUnit(_viewModel.CurrentUnit);
                }
            });
        }
    }

    private void OnThemeChanged(ThemePalette theme)
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (_analyticsWindow != null && _analyticsWindow.IsLoaded)
            {
                _analyticsWindow.SetTheme(theme);
            }
            if (_reportWindow != null && _reportWindow.IsLoaded)
            {
                _reportWindow.SetTheme(theme);
            }
            if (_aboutWindow != null && _aboutWindow.IsLoaded)
            {
                _aboutWindow.SetTheme(theme);
            }
        });
    }

    private void ApplyGhostMode(bool enabled, bool showNotification)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        NativeMethods.SetClickThrough(hwnd, enabled);

        if (enabled && showNotification)
        {
            _notifyIcon?.ShowBalloonTip(
                2000,
                "InternetMeter Ghost Mode Active",
                "Clicks pass cleanly through widget to underlying windows.\nPress Ctrl+Shift+G or click tray icon to exit.",
                Forms.ToolTipIcon.Info);
        }
    }

    private static System.Drawing.Icon GenerateTrayIcon()
    {
        try
        {
            var uri = new Uri("pack://application:,,,/Resources/InternetMeter.ico");
            var streamInfo = System.Windows.Application.GetResourceStream(uri);
            if (streamInfo != null)
            {
                using (streamInfo.Stream)
                {
                    return new System.Drawing.Icon(streamInfo.Stream, 32, 32);
                }
            }
        }
        catch
        {
            // Fallback to GDI+ drawing below if pack URI is unavailable
        }

        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        // Draw Concept 9D (IM Echo Duplex) fallback
        using var backBrush = new SolidBrush(Color.FromArgb(13, 15, 24));
        g.FillRectangle(backBrush, 2, 2, 28, 28);

        using var upPen = new Pen(Color.FromArgb(56, 189, 248), 2.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        g.DrawLine(upPen, 8, 22, 8, 9);
        g.DrawLine(upPen, 5, 12, 8, 8);
        g.DrawLine(upPen, 11, 12, 8, 8);

        using var dnPen = new Pen(Color.FromArgb(16, 185, 129), 2.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        g.DrawLines(dnPen, new[]
        {
            new System.Drawing.PointF(13f, 19f),
            new System.Drawing.PointF(15.5f, 9f),
            new System.Drawing.PointF(19f, 16.5f),
            new System.Drawing.PointF(22f, 11f),
            new System.Drawing.PointF(24.5f, 22.5f)
        });
        g.DrawLine(dnPen, 22, 20, 24.5f, 24);
        g.DrawLine(dnPen, 27, 20, 24.5f, 24);

        return System.Drawing.Icon.FromHandle(bmp.GetHicon());
    }

    private void ContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        if (!_openedFromTray)
        {
            TrayShowHideMenuItem.Visibility = Visibility.Collapsed;
            TrayTopSeparator.Visibility = Visibility.Collapsed;
            MainContextMenu.PlacementTarget = WidgetCard;
        }

        PopulateAdaptersMenu();

        if (_openedFromTray && PresentationSource.FromVisual(MainContextMenu) is HwndSource popupSource && popupSource.Handle != IntPtr.Zero)
        {
            NativeMethods.SetForegroundWindow(popupSource.Handle);
        }
    }

    private void ContextMenu_Closed(object sender, RoutedEventArgs e)
    {
        _openedFromTray = false;
        TrayShowHideMenuItem.Visibility = Visibility.Collapsed;
        TrayTopSeparator.Visibility = Visibility.Collapsed;
        MainContextMenu.PlacementTarget = WidgetCard;
    }

    private void AdaptersMenu_Click(object sender, RoutedEventArgs e)
    {
        AdaptersMenu.IsSubmenuOpen = !AdaptersMenu.IsSubmenuOpen;
    }

    private void PopulateAdaptersMenu()
    {
        _viewModel.ReloadAdapters();
        AdaptersMenu.Items.Clear();

        foreach (var adapter in _viewModel.Adapters)
        {
            var item = new MenuItem
            {
                Header = adapter.Name,
                IsCheckable = true,
                StaysOpenOnClick = true,
                IsChecked = adapter.Id == _viewModel.SelectedAdapterId,
                Tag = adapter.Id
            };
            item.Click += (s, ev) =>
            {
                if (s is MenuItem clicked && clicked.Tag is string id)
                {
                    _viewModel.SetAdapter(id);
                    foreach (var child in AdaptersMenu.Items)
                    {
                        if (child is MenuItem mi)
                        {
                            mi.IsChecked = Equals(mi.Tag, id);
                        }
                    }
                }
            };
            AdaptersMenu.Items.Add(item);
        }

        if (AdaptersMenu.Items.Count == 0)
        {
            AdaptersMenu.Items.Add(new MenuItem { Header = "All Sources (Default)", IsEnabled = false });
        }
    }

    private static void RefreshCheckedBinding(object sender)
    {
        if (sender is MenuItem mi)
        {
            System.Windows.Data.BindingOperations.GetBindingExpression(mi, MenuItem.IsCheckedProperty)?.UpdateTarget();
        }
    }

    private static bool TryParseMenuDouble(object sender, out double value)
    {
        value = 0;
        return sender is MenuItem mi
            && double.TryParse(mi.Tag?.ToString(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out value);
    }

    private static bool TryParseMenuEnum<TEnum>(object sender, out TEnum value) where TEnum : struct
    {
        value = default;
        return sender is MenuItem mi && Enum.TryParse(mi.Tag?.ToString(), out value);
    }

    private void MenuUnit_Click(object sender, RoutedEventArgs e)
    {
        if (TryParseMenuEnum<SpeedUnit>(sender, out var unit))
        {
            _viewModel.SetUnit(unit);
            RefreshCheckedBinding(sender);
        }
    }

    private void MenuTheme_Click(object sender, RoutedEventArgs e)
    {
        if (TryParseMenuEnum<ThemePalette>(sender, out var palette))
        {
            _viewModel.SetTheme(palette);
            RefreshCheckedBinding(sender);
        }
    }

    private void MenuScale_Click(object sender, RoutedEventArgs e)
    {
        if (TryParseMenuDouble(sender, out double scale))
        {
            _viewModel.SetScale(scale);
            RefreshCheckedBinding(sender);
        }
    }

    private void MenuOpacity_Click(object sender, RoutedEventArgs e)
    {
        if (TryParseMenuDouble(sender, out double opacity))
        {
            _viewModel.SetOpacity(opacity);
            SetCurrentValue(OpacityProperty, _viewModel.CurrentOpacity);
            RefreshCheckedBinding(sender);
        }
    }

    public void ConfirmAdminForProcessInspector()
    {
        if (_isAdminPromptOpen) return;
        _isAdminPromptOpen = true;

        Dispatcher.InvokeAsync(() =>
        {
            try
            {
                bool hasVisibleOwner = IsVisible;
                var prompt = new Views.AdminPromptWindow(_viewModel.CurrentTheme)
                {
                    WindowStartupLocation = hasVisibleOwner ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                    Owner = hasVisibleOwner ? this : null
                };

                if (prompt.ShowDialog() == true)
                {
                    _viewModel.ConfirmProcessInspectorAdminRestart();
                }
            }
            finally
            {
                _isAdminPromptOpen = false;
            }
        });
    }

    public void RestartAsAdmin()
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (!App.RelaunchAsAdministrator())
            {
                _viewModel.CancelPendingProcessInspectorExpansion();
            }
        });
    }

    private void ShowOrActivateWindow<TWindow>(ref TWindow? windowField, Func<TWindow> factory, Action<TWindow>? onReuse = null)
        where TWindow : Window
    {
        if (windowField == null || !windowField.IsLoaded)
        {
            windowField = factory();
            windowField.Owner = this;
            windowField.Show();
        }
        else
        {
            onReuse?.Invoke(windowField);
            if (windowField.WindowState == WindowState.Minimized)
            {
                windowField.WindowState = WindowState.Normal;
            }
            windowField.Activate();
        }
    }

    public void OpenUsageReport()
    {
        Dispatcher.InvokeAsync(() => ShowOrActivateWindow(ref _reportWindow, () => new Views.UsageReportWindow(
            _viewModel.Journal,
            _viewModel.CurrentUnit,
            _viewModel.IsKernelTrackingActive,
            RestartAsAdmin,
            _viewModel.CurrentTheme,
            OnUsageHistoryClearedFromReport)));
    }

    private void OnUsageHistoryClearedFromReport()
    {
        _viewModel.ClearUsageHistory();
        if (_analyticsWindow != null && _analyticsWindow.IsLoaded)
        {
            _analyticsWindow.RefreshData();
        }
    }

    public void OpenAnalyticsWindow()
    {
        Dispatcher.InvokeAsync(() => ShowOrActivateWindow(
            ref _analyticsWindow,
            () => new Views.BandwidthAnalyticsWindow(
                new BandwidthAnalyticsViewModel(_viewModel.RollingHistory, _viewModel.CurrentUnit, _viewModel.CurrentTheme)),
            win =>
            {
                win.SetTheme(_viewModel.CurrentTheme);
                win.SetUnit(_viewModel.CurrentUnit);
                win.RefreshData();
            }));
    }

    public void OpenDataCapConfig()
    {
        Dispatcher.InvokeAsync(() =>
        {
            var win = new Views.DataCapConfigWindow(_viewModel.SettingsService, _viewModel.DataCapService, _viewModel.CurrentTheme)
            {
                Owner = this
            };
            win.ShowDialog();
            _viewModel.SyncSettingsFromDisk();
            _viewModel.EvaluateDataCap();
        });
    }

    public void OpenAboutWindow()
    {
        Dispatcher.InvokeAsync(() => ShowOrActivateWindow(
            ref _aboutWindow,
            () => new Views.AboutWindow(_viewModel.CurrentTheme, _viewModel.IsKernelTrackingActive),
            win =>
            {
                win.SetTheme(_viewModel.CurrentTheme);
                win.SetKernelTrackingActive(_viewModel.IsKernelTrackingActive);
            }));
    }

    private void OnQuotaToastRequested(QuotaAlertNotification n)
    {
        Dispatcher.InvokeAsync(() =>
        {
            var icon = n.Level switch
            {
                QuotaAlertLevel.Exceeded100 => Forms.ToolTipIcon.Error,
                QuotaAlertLevel.Critical95 => Forms.ToolTipIcon.Warning,
                _ => Forms.ToolTipIcon.Info
            };

            _notifyIcon?.ShowBalloonTip(4000, n.Title, n.Message, icon);
        });
    }

    private void DataCapPanel_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            e.Handled = true;
            OpenDataCapConfig();
            return;
        }

        ToggleElementToolTip(sender, e);
    }

    private void DataCapPanel_Click(object sender, RoutedEventArgs e)
    {
        OpenDataCapConfig();
    }

    private void MenuResetAllData_Click(object sender, RoutedEventArgs e)
    {
        var result = System.Windows.MessageBox.Show(
            this,
            "Are you sure you want to delete all saved usage history, clear crash logs, and reset all InternetMeter settings to their defaults?\n\nThis action cannot be undone.",
            "Reset All Saved Data",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result == MessageBoxResult.Yes)
        {
            _viewModel.ResetAllSavedData(clearCrashLogs: true);
            if (_reportWindow != null && _reportWindow.IsLoaded)
            {
                _reportWindow.RefreshData();
            }
            if (_analyticsWindow != null && _analyticsWindow.IsLoaded)
            {
                _analyticsWindow.RefreshData();
            }
        }
    }

    private void MenuDataCap_Click(object sender, RoutedEventArgs e)
    {
        if (TryParseMenuDouble(sender, out double gb))
        {
            _viewModel.SetDataCapPreset(gb);
            RefreshCheckedBinding(sender);
        }
    }

    private const double FullWidth = 242.0;
    private const double CompactWidth = 168.0;

    private void OnCompactModeToggled(bool isCompact)
    {
        Dispatcher.InvokeAsync(() => ApplyCompactMode(isCompact, animate: true));
    }

    private static System.Windows.Media.Animation.DoubleAnimation CreateWidthAnimation(double fromWidth, double toWidth)
    {
        return new System.Windows.Media.Animation.DoubleAnimation(fromWidth, toWidth, TimeSpan.FromMilliseconds(180))
        {
            EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
        };
    }

    private void ApplyCompactMode(bool isCompact, bool animate)
    {
        double scale = _viewModel?.UiScale > 0 ? _viewModel.UiScale : 1.0;

        if (isCompact)
        {
            if (animate && IsLoaded && IsVisible)
            {
                double startWidth = ActualWidth > 0 ? ActualWidth : FullWidth * scale;
                BeginAnimation(WidthProperty, null);
                Width = startWidth;
                SizeToContent = SizeToContent.Height;

                WidgetCard.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
                double targetWidth = WidgetCard.DesiredSize.Width;
                if (double.IsNaN(targetWidth) || targetWidth <= 0)
                {
                    targetWidth = CompactWidth * scale;
                }

                var anim = CreateWidthAnimation(startWidth, targetWidth);
                anim.Completed += (s, e) =>
                {
                    if (_viewModel?.IsCompactMode == true)
                    {
                        BeginAnimation(WidthProperty, null);
                        ClearValue(WidthProperty);
                        SizeToContent = SizeToContent.WidthAndHeight;
                    }
                    EnsureWithinWorkingArea();
                    ReassertTopmost();
                };
                BeginAnimation(WidthProperty, anim);
            }
            else
            {
                BeginAnimation(WidthProperty, null);
                ClearValue(WidthProperty);
                SizeToContent = SizeToContent.WidthAndHeight;
                EnsureWithinWorkingArea();
                ReassertTopmost();
            }
            return;
        }

        double fullTargetWidth = FullWidth * scale;
        var workArea = GetCurrentWorkArea();
        if (Top + (240 * scale) > workArea.Bottom)
        {
            Top = Math.Max(workArea.Top + 8, workArea.Bottom - (260 * scale));
        }
        if (Left + fullTargetWidth > workArea.Right)
        {
            Left = Math.Max(workArea.Left + 8, workArea.Right - fullTargetWidth - 8);
        }

        SizeToContent = SizeToContent.Height;

        if (animate && IsLoaded && IsVisible)
        {
            double startWidth = ActualWidth > 0 ? ActualWidth : fullTargetWidth;
            BeginAnimation(WidthProperty, null);
            Width = startWidth;
            var anim = CreateWidthAnimation(startWidth, fullTargetWidth);
            anim.Completed += (s, e) =>
            {
                if (_viewModel?.IsCompactMode == false)
                {
                    BeginAnimation(WidthProperty, null);
                    Width = fullTargetWidth;
                }
                EnsureWithinWorkingArea();
                ReassertTopmost();
            };
            BeginAnimation(WidthProperty, anim);
        }
        else
        {
            BeginAnimation(WidthProperty, null);
            Width = fullTargetWidth;
            EnsureWithinWorkingArea();
            ReassertTopmost();
        }
    }

    private void MainWindow_Closed(object? sender, EventArgs e)
    {
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            NativeMethods.UnregisterHotKey(hwnd, NativeMethods.GHOST_HOTKEY_ID);
            NativeMethods.UnregisterHotKey(hwnd, NativeMethods.INSPECTOR_HOTKEY_ID);
            NativeMethods.UnregisterHotKey(hwnd, NativeMethods.REPORT_HOTKEY_ID);
            NativeMethods.UnregisterHotKey(hwnd, NativeMethods.DOCK_HOTKEY_ID);
            NativeMethods.UnregisterHotKey(hwnd, NativeMethods.ANALYTICS_HOTKEY_ID);
        }

        if (_reportWindow != null && _reportWindow.IsLoaded)
        {
            _reportWindow.Close();
            _reportWindow = null;
        }

        if (_analyticsWindow != null && _analyticsWindow.IsLoaded)
        {
            _analyticsWindow.Close();
            _analyticsWindow = null;
        }

        if (_notifyIcon != null)
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _notifyIcon = null;
        }
    }
}
