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
    private readonly System.Windows.Threading.DispatcherTimer _notchHoverExpandTimer;
    private readonly System.Windows.Threading.DispatcherTimer _notchHoverCollapseTimer;
    private bool _isNotchPinnedOpen;
    private bool _isNotchAnimating;
    private bool _isNotchDragging;
    private bool _isFloatingWidgetDragging;
    private int _notchAnimationGeneration;
    private System.Windows.Point? _notchMouseDownPoint;
    private WidgetDisplayMode _lastAppliedMode;
    private bool _isApplyingModeLayout;
    private bool _suppressNextModeChangedApply;

    public MainWindow(MainViewModel viewModel)
    {
        _viewModel = viewModel;
        DataContext = _viewModel;
        InitializeComponent();
        MainContextMenu.DataContext = _viewModel;
        _lastAppliedMode = _viewModel.DisplayMode;

        _notchHoverExpandTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(140)
        };
        _notchHoverExpandTimer.Tick += (_, _) =>
        {
            _notchHoverExpandTimer.Stop();
            if (_viewModel.IsNotchMode && _viewModel.NotchExpandOnHover && !_viewModel.IsGhostMode && !_isNotchDragging && WidgetCard.IsMouseOver)
            {
                SetNotchExpanded(true, animate: true);
            }
        };

        _notchHoverCollapseTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(280)
        };
        _notchHoverCollapseTimer.Tick += (_, _) =>
        {
            _notchHoverCollapseTimer.Stop();
            if (_viewModel.IsNotchMode && !_isNotchPinnedOpen && !MainContextMenu.IsOpen && !WidgetCard.IsMouseOver && !_isNotchDragging)
            {
                SetNotchExpanded(false, animate: true);
            }
        };

        _viewModel.RequestResetPosition += ResetToTopRight;
        _viewModel.RequestOpenUsageReport += OpenUsageReport;
        _viewModel.RequestOpenAnalytics += OpenAnalyticsWindow;
        _viewModel.RequestOpenDataCapConfig += OpenDataCapConfig;
        _viewModel.RequestOpenAbout += OpenAboutWindow;
        _viewModel.RequestRestartAsAdmin += RestartAsAdmin;
        _viewModel.RequestConfirmAdminForProcessInspector += ConfirmAdminForProcessInspector;
        _viewModel.QuotaToastRequested += OnQuotaToastRequested;
        _viewModel.GhostModeChanged += OnGhostModeChanged;
        _viewModel.DisplayModeChanged += OnDisplayModeChanged;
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
                NativeMethods.DOCK_HOTKEY_ID,
                NativeMethods.MOD_CONTROL | NativeMethods.MOD_SHIFT | NativeMethods.MOD_NOREPEAT,
                NativeMethods.VK_D);

            NativeMethods.RegisterHotKey(
                hwnd,
                NativeMethods.NOTCH_HOTKEY_ID,
                NativeMethods.MOD_CONTROL | NativeMethods.MOD_SHIFT | NativeMethods.MOD_NOREPEAT,
                NativeMethods.VK_N);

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
            if (hotkeyId == NativeMethods.DOCK_HOTKEY_ID)
            {
                _viewModel.ToggleCompactMode();
                handled = true;
                return IntPtr.Zero;
            }
            if (hotkeyId == NativeMethods.NOTCH_HOTKEY_ID)
            {
                _viewModel.ToggleNotchMode();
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
        if (!_viewModel.IsNotchMode)
        {
            RestoreSavedCoordinatesForMode(_viewModel.DisplayMode);
        }

        ApplyDisplayMode(_viewModel.DisplayMode, animate: false);

        PopulateAdaptersMenu();
        EnsureWithinWorkingArea();
        ReassertTopmost();
    }

    private void MainWindow_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_viewModel.IsNotchMode || _isNotchDragging || _isFloatingWidgetDragging)
        {
            return;
        }

        EnsureWithinWorkingArea();
        ReassertTopmost();
    }

    private void MainWindow_Deactivated(object? sender, EventArgs e)
    {
        ReassertTopmost();

        if (_viewModel.IsNotchMode && _isNotchPinnedOpen && !MainContextMenu.IsOpen && !_isAdminPromptOpen)
        {
            _isNotchPinnedOpen = false;
            if (!WidgetCard.IsMouseOver || !_viewModel.NotchExpandOnHover)
            {
                SetNotchExpanded(false, animate: true);
            }
        }
    }

    private void MainWindow_LocationChanged(object? sender, EventArgs e)
    {
        if (!IsLoaded || WindowState != WindowState.Normal) return;

        if (_isNotchDragging && _viewModel.IsNotchMode)
        {
            var (cardLeft, cardTop, cardCenterX) = GetCurrentNotchCardScreenMetrics();
            UpdateNotchDragPreviewAt(cardLeft, cardTop, cardCenterX);
            return;
        }

        if (_isFloatingWidgetDragging && !_viewModel.IsNotchMode)
        {
            double width = GetCurrentWindowSize().width;
            UpdateFloatingDragPreviewAt(Left, Top, width);
            return;
        }

        if (!_viewModel.IsNotchMode && !_isApplyingModeLayout)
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
        if (_viewModel.IsNotchMode)
        {
            CenterNotchOnActiveMonitor();
            return;
        }

        var workArea = GetCurrentWorkArea();
        var (w, _) = GetCurrentWindowSize();
        Left = workArea.Right - w - 24;
        Top = workArea.Top + 24;
        _viewModel.SaveWindowCoordinates(Left, Top);
    }

    private void WidgetCard_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_viewModel.IsNotchMode || _viewModel.IsGhostMode || !_viewModel.NotchExpandOnHover || _isNotchDragging)
        {
            return;
        }

        if (_isNotchAnimating && !_viewModel.IsNotchExpanded)
        {
            return;
        }

        _notchHoverCollapseTimer.Stop();
        if (!_viewModel.IsNotchExpanded)
        {
            _notchHoverExpandTimer.Stop();
            _notchHoverExpandTimer.Start();
        }
    }

    private void WidgetCard_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_viewModel.IsNotchMode || _isNotchDragging)
        {
            return;
        }

        _notchHoverExpandTimer.Stop();
        if (_isNotchPinnedOpen || MainContextMenu.IsOpen)
        {
            return;
        }

        if (_viewModel.IsNotchExpanded)
        {
            _notchHoverCollapseTimer.Stop();
            _notchHoverCollapseTimer.Start();
        }
    }

    private void WidgetCard_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_viewModel.IsNotchMode)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                _notchMouseDownPoint = e.GetPosition(this);
            }
            return;
        }

        if (e.ClickCount == 2)
        {
            _viewModel.ToggleCompactMode();
            e.Handled = true;
            return;
        }

        if (e.ButtonState == MouseButtonState.Pressed)
        {
            _isFloatingWidgetDragging = !_viewModel.IsNotchMode;
            try
            {
                DragMove();
            }
            finally
            {
                _isFloatingWidgetDragging = false;
                _viewModel.IsFloatingDragNotchPreview = false;
            }

            if (!_viewModel.IsNotchMode)
            {
                double droppedWidth = GetCurrentWindowSize().width;
                if (HandleFloatingDropAt(Left, Top, droppedWidth))
                {
                    return;
                }
            }
            ApplyEdgeSnapping();
            EnsureWithinWorkingArea();
            ReassertTopmost();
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

    private (double cardLeft, double cardTop, double cardCenterX) GetCurrentNotchCardScreenMetrics()
    {
        double scale = _viewModel.UiScale > 0 ? _viewModel.UiScale : 1.0;
        var cardOrigin = WidgetCard.TransformToAncestor(this).Transform(new System.Windows.Point(0, 0));
        double cardLeft = Left + cardOrigin.X;
        double cardTop = Top + cardOrigin.Y;
        double cardScaledWidth = (WidgetCard.ActualWidth > 0 ? WidgetCard.ActualWidth : 150.0) * scale;
        double cardCenterX = cardLeft + (cardScaledWidth / 2.0);
        return (cardLeft, cardTop, cardCenterX);
    }

    private void WidgetCard_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_viewModel.IsNotchMode || !_notchMouseDownPoint.HasValue || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var current = e.GetPosition(this);
        var start = _notchMouseDownPoint.Value;
        if (Math.Abs(current.X - start.X) > SystemParameters.MinimumHorizontalDragDistance ||
            Math.Abs(current.Y - start.Y) > SystemParameters.MinimumVerticalDragDistance)
        {
            _notchMouseDownPoint = null;
            _isNotchDragging = true;
            _notchHoverExpandTimer.Stop();
            _notchHoverCollapseTimer.Stop();

            try
            {
                DragMove();
            }
            finally
            {
                _isNotchDragging = false;
            }

            var (droppedCardLeft, droppedCardTop, droppedCardCenterX) = GetCurrentNotchCardScreenMetrics();
            _viewModel.IsNotchDragCompactPreview = false;

            HandleNotchDropAt(droppedCardLeft, droppedCardTop, droppedCardCenterX);
        }
    }

    private void WidgetCard_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_viewModel.IsNotchMode || !_notchMouseDownPoint.HasValue)
        {
            return;
        }

        _notchMouseDownPoint = null;
        _notchHoverExpandTimer.Stop();
        _notchHoverCollapseTimer.Stop();

        if (!_viewModel.IsNotchExpanded)
        {
            _isNotchPinnedOpen = true;
            SetNotchExpanded(true, animate: true);
        }
        else if (_isNotchPinnedOpen)
        {
            _isNotchPinnedOpen = false;
            SetNotchExpanded(false, animate: true);
        }
        else
        {
            _isNotchPinnedOpen = true;
        }
    }

    private void NotchCollapseButton_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        _notchMouseDownPoint = null;
        _isNotchPinnedOpen = false;
        _notchHoverExpandTimer.Stop();
        _notchHoverCollapseTimer.Stop();
        SetNotchExpanded(false, animate: true);
    }

    private Rect ConvertScreenWorkingAreaToDips(Forms.Screen screen)
    {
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

    private Rect GetCurrentWorkArea()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            try
            {
                return ConvertScreenWorkingAreaToDips(Forms.Screen.FromHandle(hwnd));
            }
            catch
            {
                // Fallback to system primary work area
            }
        }
        return SystemParameters.WorkArea;
    }

    private (Rect workArea, string? deviceName) GetNotchTargetWorkArea()
    {
        string? savedDeviceName = _viewModel.GetSavedNotchMonitor();
        try
        {
            Forms.Screen? targetScreen = null;
            if (!string.IsNullOrWhiteSpace(savedDeviceName))
            {
                targetScreen = Forms.Screen.AllScreens.FirstOrDefault(s =>
                    string.Equals(s.DeviceName, savedDeviceName, StringComparison.OrdinalIgnoreCase));
            }

            if (targetScreen == null)
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                targetScreen = hwnd != IntPtr.Zero ? Forms.Screen.FromHandle(hwnd) : Forms.Screen.PrimaryScreen;
            }

            if (targetScreen != null)
            {
                return (ConvertScreenWorkingAreaToDips(targetScreen), targetScreen.DeviceName);
            }
        }
        catch
        {
            // Fallback to current work area
        }

        return (GetCurrentWorkArea(), savedDeviceName);
    }

    private readonly record struct NotchPlacement(
        Rect WorkArea,
        string? DeviceName,
        double HostWindowWidth,
        double HostWindowHeight,
        double HostLeft,
        double HostTop,
        double RestingUnscaledWidth,
        double ExpandedUnscaledWidth,
        double RestingTranslateX,
        double ExpandedTranslateX);

    private NotchPlacement ComputeNotchPlacement()
    {
        var (workArea, deviceName) = GetNotchTargetWorkArea();
        double scale = _viewModel.UiScale > 0 ? _viewModel.UiScale : 1.0;

        NotchRestingBar.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        NotchExpandedContent.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));

        double restingUnscaledWidth = NotchRestingBar.DesiredSize.Width + 26.0;
        double expandedUnscaledWidth = Math.Max(restingUnscaledWidth, Math.Max(304.0, NotchExpandedContent.DesiredSize.Width) + 26.0);

        double restingScaledWidth = restingUnscaledWidth * scale;
        double expandedScaledWidth = expandedUnscaledWidth * scale;
        double hostWindowWidth = Math.Min(workArea.Width, expandedScaledWidth + 16.0);
        double maxExpandedHeight = Math.Max(380.0, NotchRestingBar.DesiredSize.Height + NotchExpandedContent.DesiredSize.Height + 60.0);
        double hostWindowHeight = Math.Min(workArea.Height, maxExpandedHeight * scale);

        double? savedOffsetX = _viewModel.GetSavedNotchOffsetX();
        double restingScreenLeft = savedOffsetX.HasValue
            ? Math.Clamp(workArea.Left + savedOffsetX.Value, workArea.Left, Math.Max(workArea.Left, workArea.Right - restingScaledWidth))
            : workArea.Left + ((workArea.Width - restingScaledWidth) / 2.0);

        double restingCenterX = restingScreenLeft + (restingScaledWidth / 2.0);
        double hostLeft = Math.Clamp(restingCenterX - (hostWindowWidth / 2.0), workArea.Left, Math.Max(workArea.Left, workArea.Right - hostWindowWidth));
        double hostCenterX = hostLeft + (hostWindowWidth / 2.0);

        double restingTranslateX = restingCenterX - hostCenterX;
        double expandedTranslateX = 0.0;

        return new NotchPlacement(
            workArea,
            deviceName,
            hostWindowWidth,
            hostWindowHeight,
            hostLeft,
            workArea.Top,
            restingUnscaledWidth,
            expandedUnscaledWidth,
            restingTranslateX,
            expandedTranslateX);
    }

    internal const double NotchDetachThreshold = 48.0;
    internal const double CompactTopDockThreshold = 4.0;

    internal static bool ShouldDetachNotchToCompact(double cardTop, Rect workArea, double scale = 1.0)
    {
        double normalizedScale = scale > 0 ? scale : 1.0;
        return (cardTop - workArea.Top) > (NotchDetachThreshold * normalizedScale);
    }

    internal static bool ShouldDockToNotch(double windowTop, Rect workArea, double scale = 1.0)
    {
        double normalizedScale = scale > 0 ? scale : 1.0;
        return windowTop <= workArea.Top + (CompactTopDockThreshold * normalizedScale);
    }

    private (Rect workArea, string? deviceName) ResolveScreenAtPoint(double dipX, double dipY, string? fallbackDeviceName = null)
    {
        try
        {
            Forms.Screen? targetScreen = null;
            var source = PresentationSource.FromVisual(this);
            if (source?.CompositionTarget != null)
            {
                double dpiX = source.CompositionTarget.TransformToDevice.M11;
                double dpiY = source.CompositionTarget.TransformToDevice.M22;
                targetScreen = Forms.Screen.FromPoint(new System.Drawing.Point(
                    (int)Math.Round(dipX * dpiX),
                    (int)Math.Round(dipY * dpiY)));
            }
            else
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    targetScreen = Forms.Screen.FromHandle(hwnd);
                }
            }

            if (targetScreen != null)
            {
                return (ConvertScreenWorkingAreaToDips(targetScreen), targetScreen.DeviceName);
            }
        }
        catch
        {
            // Fallback below
        }

        return (GetCurrentWorkArea(), fallbackDeviceName);
    }

    private void SaveClampedNotchPosition(double centerX, Rect workArea, string? deviceName, double scale)
    {
        NotchRestingBar.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        double restingScaledWidth = (NotchRestingBar.DesiredSize.Width + 26.0) * scale;
        double clampedRestingLeft = Math.Clamp(
            centerX - (restingScaledWidth / 2.0),
            workArea.Left,
            Math.Max(workArea.Left, workArea.Right - restingScaledWidth));

        _viewModel.SaveNotchPosition(deviceName, clampedRestingLeft - workArea.Left);
    }

    private void SetDisplayModeWithoutAsyncApply(WidgetDisplayMode mode)
    {
        _suppressNextModeChangedApply = true;
        try
        {
            _viewModel.SetDisplayMode(mode);
        }
        finally
        {
            _suppressNextModeChangedApply = false;
        }
    }

    internal void UpdateNotchDragPreviewAt(
        double cardLeft,
        double cardTop,
        double cardCenterX,
        Rect? workAreaOverride = null)
    {
        if (!_viewModel.IsNotchMode) return;

        Rect workArea = workAreaOverride ?? ResolveScreenAtPoint(cardCenterX, cardTop + 10.0, _viewModel.GetSavedNotchMonitor()).workArea;
        double scale = _viewModel.UiScale > 0 ? _viewModel.UiScale : 1.0;
        bool shouldPreviewCompact = ShouldDetachNotchToCompact(cardTop, workArea, scale);

        if (shouldPreviewCompact && _viewModel.IsNotchExpanded)
        {
            _isNotchPinnedOpen = false;
            SetNotchExpanded(false, animate: false);
        }

        _viewModel.IsNotchDragCompactPreview = shouldPreviewCompact;
    }

    internal void UpdateFloatingDragPreviewAt(
        double windowLeft,
        double windowTop,
        double windowWidth,
        Rect? workAreaOverride = null)
    {
        if (_viewModel.IsNotchMode) return;

        double sampleY = windowTop + Math.Max(12.0, (ActualHeight > 0 ? ActualHeight : 26.0) / 2.0);
        double centerX = windowLeft + (windowWidth / 2.0);
        Rect workArea = workAreaOverride ?? ResolveScreenAtPoint(centerX, sampleY, _viewModel.GetSavedNotchMonitor()).workArea;
        double scale = _viewModel.UiScale > 0 ? _viewModel.UiScale : 1.0;

        _viewModel.IsFloatingDragNotchPreview = ShouldDockToNotch(windowTop, workArea, scale);
    }

    internal bool HandleNotchDropAt(
        double droppedCardLeft,
        double droppedCardTop,
        double droppedCardCenterX,
        Rect? workAreaOverride = null,
        string? deviceNameOverride = null)
    {
        var (resolvedWorkArea, resolvedDeviceName) = workAreaOverride.HasValue
            ? (workAreaOverride.Value, deviceNameOverride ?? _viewModel.GetSavedNotchMonitor())
            : ResolveScreenAtPoint(droppedCardCenterX, droppedCardTop + 10.0, _viewModel.GetSavedNotchMonitor());

        double scale = _viewModel.UiScale > 0 ? _viewModel.UiScale : 1.0;
        if (ShouldDetachNotchToCompact(droppedCardTop, resolvedWorkArea, scale))
        {
            TransitionNotchDragToCompactRibbon(droppedCardLeft, droppedCardTop, resolvedWorkArea);
            return true;
        }

        SaveClampedNotchPosition(droppedCardCenterX, resolvedWorkArea, resolvedDeviceName, scale);
        EnsureNotchHostWindow();
        ReassertTopmost();
        return false;
    }

    internal bool HandleFloatingDropAt(
        double droppedWindowLeft,
        double droppedWindowTop,
        double droppedWindowWidth,
        Rect? workAreaOverride = null,
        string? deviceNameOverride = null)
    {
        if (_viewModel.IsNotchMode) return false;

        double sampleY = droppedWindowTop + Math.Max(12.0, (ActualHeight > 0 ? ActualHeight : 26.0) / 2.0);
        double droppedCenterX = droppedWindowLeft + (droppedWindowWidth / 2.0);
        var (resolvedWorkArea, resolvedDeviceName) = workAreaOverride.HasValue
            ? (workAreaOverride.Value, deviceNameOverride ?? _viewModel.GetSavedNotchMonitor())
            : ResolveScreenAtPoint(droppedCenterX, sampleY, _viewModel.GetSavedNotchMonitor());

        double scale = _viewModel.UiScale > 0 ? _viewModel.UiScale : 1.0;
        if (!ShouldDockToNotch(droppedWindowTop, resolvedWorkArea, scale))
        {
            return false;
        }

        SaveClampedNotchPosition(droppedCenterX, resolvedWorkArea, resolvedDeviceName, scale);
        SetDisplayModeWithoutAsyncApply(WidgetDisplayMode.Notch);
        ApplyDisplayMode(WidgetDisplayMode.Notch, animate: false);
        return true;
    }

    private void TransitionNotchDragToCompactRibbon(double droppedCardLeft, double droppedCardTop, Rect workArea)
    {
        SetDisplayModeWithoutAsyncApply(WidgetDisplayMode.CompactRibbon);

        _lastAppliedMode = WidgetDisplayMode.CompactRibbon;
        ResetNotchVisualState();

        _isApplyingModeLayout = true;
        try
        {
            BeginAnimation(WidthProperty, null);
            BeginAnimation(HeightProperty, null);
            ClearValue(WidthProperty);
            ClearValue(HeightProperty);
            SizeToContent = SizeToContent.WidthAndHeight;
            if (IsLoaded)
            {
                UpdateLayout();
            }

            var (w, h) = GetCurrentWindowSize();
            double targetLeft = Math.Clamp(droppedCardLeft, workArea.Left, Math.Max(workArea.Left, workArea.Right - w));
            double targetTop = Math.Clamp(droppedCardTop, workArea.Top, Math.Max(workArea.Top, workArea.Bottom - h));
            Left = targetLeft;
            Top = targetTop;
        }
        finally
        {
            _isApplyingModeLayout = false;
        }

        _viewModel.SaveCompactCoordinates(Left, Top);
        ReassertTopmost();
    }

    internal void SetNotchHorizontalOffset(double? offsetX)
    {
        _viewModel.SaveNotchPosition(_viewModel.GetSavedNotchMonitor(), offsetX);
        if (_viewModel.IsNotchMode)
        {
            EnsureNotchHostWindow();
        }
    }

    private void CenterNotchOnActiveMonitor()
    {
        SetNotchHorizontalOffset(null);
        ReassertTopmost();
    }

    private void EnsureNotchHostWindow()
    {
        if (!_viewModel.IsNotchMode || WindowState != WindowState.Normal) return;

        var placement = ComputeNotchPlacement();
        if (!string.IsNullOrEmpty(placement.DeviceName) && string.IsNullOrEmpty(_viewModel.GetSavedNotchMonitor()))
        {
            _viewModel.SaveNotchPosition(placement.DeviceName, _viewModel.GetSavedNotchOffsetX());
        }

        bool wasApplying = _isApplyingModeLayout;
        _isApplyingModeLayout = true;
        try
        {
            BeginAnimation(WidthProperty, null);
            BeginAnimation(HeightProperty, null);
            SizeToContent = SizeToContent.Manual;
            Width = placement.HostWindowWidth;
            Height = placement.HostWindowHeight;
            Left = placement.HostLeft;
            Top = placement.HostTop;
            NotchTranslateTransform.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, null);
            NotchTranslateTransform.X = _viewModel.IsNotchExpanded ? placement.ExpandedTranslateX : placement.RestingTranslateX;
        }
        finally
        {
            _isApplyingModeLayout = wasApplying;
        }
    }

    private void RestoreSavedCoordinatesForMode(WidgetDisplayMode mode)
    {
        var (left, top) = mode == WidgetDisplayMode.CompactRibbon
            ? _viewModel.GetSavedCompactCoordinates()
            : _viewModel.GetSavedWindowCoordinates();

        if ((!left.HasValue || !top.HasValue || !IsOnScreen(left.Value, top.Value)) && mode == WidgetDisplayMode.CompactRibbon)
        {
            (left, top) = _viewModel.GetSavedWindowCoordinates();
        }

        bool wasApplying = _isApplyingModeLayout;
        _isApplyingModeLayout = true;
        try
        {
            if (left.HasValue && top.HasValue && IsOnScreen(left.Value, top.Value))
            {
                Left = left.Value;
                Top = top.Value;
            }
            else
            {
                ResetToTopRight();
            }
        }
        finally
        {
            _isApplyingModeLayout = wasApplying;
        }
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

        if (_viewModel.IsNotchMode)
        {
            if (!_isNotchDragging && !_isNotchAnimating)
            {
                EnsureNotchHostWindow();
            }
            return;
        }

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
            if (!_isApplyingModeLayout)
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
    }

    private void ApplyEdgeSnapping()
    {
        if (_viewModel.IsNotchMode) return;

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
            Text = $"InternetMeter v{MainViewModel.CurrentVersion} — by Lex",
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
        Dispatcher.InvokeAsync(() =>
        {
            if (isGhost && _viewModel.IsNotchMode && _viewModel.IsNotchExpanded)
            {
                _isNotchPinnedOpen = false;
                _notchHoverExpandTimer.Stop();
                _notchHoverCollapseTimer.Stop();
                SetNotchExpanded(false, animate: false);
            }
            ApplyGhostMode(isGhost, showNotification: true);
        });
    }

    private void OnUiScaleChanged(double scale)
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (_viewModel.IsNotchMode)
            {
                EnsureNotchHostWindow();
                ReassertTopmost();
                return;
            }

            ApplyDisplayMode(_viewModel.DisplayMode, animate: true);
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

        // Draw Concept 9D (IM Duplex) fallback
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
            new System.Drawing.PointF(24.75f, 22.25f)
        });
        g.DrawLines(dnPen, new[]
        {
            new System.Drawing.PointF(21.6f, 20.4f),
            new System.Drawing.PointF(25.0f, 23.3f),
            new System.Drawing.PointF(26.8f, 19.2f)
        });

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

        if (_viewModel.IsNotchMode && _viewModel.IsNotchExpanded && !_isNotchPinnedOpen && !WidgetCard.IsMouseOver)
        {
            _notchHoverCollapseTimer.Stop();
            _notchHoverCollapseTimer.Start();
        }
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

    private void MenuDisplayMode_Click(object sender, RoutedEventArgs e)
    {
        if (TryParseMenuEnum<WidgetDisplayMode>(sender, out var mode))
        {
            _viewModel.SetDisplayMode(mode);
            RefreshCheckedBinding(sender);
        }
    }

    private void MenuCenterNotch_Click(object sender, RoutedEventArgs e)
    {
        CenterNotchOnActiveMonitor();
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

    private void OnDisplayModeChanged(WidgetDisplayMode mode)
    {
        if (_suppressNextModeChangedApply) return;
        Dispatcher.InvokeAsync(() => ApplyDisplayMode(mode, animate: true));
    }

    private static System.Windows.Media.Animation.DoubleAnimation CreateEaseOutAnimation(double from, double to, int durationMs = 180)
    {
        return new System.Windows.Media.Animation.DoubleAnimation(from, to, TimeSpan.FromMilliseconds(durationMs))
        {
            EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
        };
    }

    private void ResetNotchVisualState()
    {
        _notchAnimationGeneration++;
        _notchHoverExpandTimer.Stop();
        _notchHoverCollapseTimer.Stop();
        _isNotchPinnedOpen = false;
        _isNotchAnimating = false;
        _isNotchDragging = false;
        _isFloatingWidgetDragging = false;
        _notchMouseDownPoint = null;
        _viewModel.IsNotchExpanded = false;
        _viewModel.IsNotchDragCompactPreview = false;
        _viewModel.IsFloatingDragNotchPreview = false;

        WidgetCard.BeginAnimation(WidthProperty, null);
        WidgetCard.ClearValue(WidthProperty);
        NotchTranslateTransform.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, null);
        NotchTranslateTransform.X = 0;
        NotchExpandedDrawer.BeginAnimation(HeightProperty, null);
        NotchExpandedDrawer.BeginAnimation(OpacityProperty, null);
        NotchExpandedDrawer.Visibility = Visibility.Collapsed;
        NotchExpandedDrawer.ClearValue(HeightProperty);
        NotchExpandedDrawer.Opacity = 0;
    }

    private void ApplyDisplayMode(WidgetDisplayMode mode, bool animate)
    {
        WidgetDisplayMode previousMode = _lastAppliedMode;
        _lastAppliedMode = mode;

        ResetNotchVisualState();

        if (mode == WidgetDisplayMode.Notch)
        {
            EnsureNotchHostWindow();
            ReassertTopmost();
            return;
        }

        _isApplyingModeLayout = true;
        try
        {
            BeginAnimation(HeightProperty, null);
            ClearValue(HeightProperty);
        }
        finally
        {
            _isApplyingModeLayout = false;
        }

        if (previousMode == WidgetDisplayMode.Notch && IsLoaded)
        {
            RestoreSavedCoordinatesForMode(mode);
        }

        ApplyCompactOrFullLayout(isCompact: mode == WidgetDisplayMode.CompactRibbon, animate: animate);
    }

    internal void SetNotchExpanded(bool expand, bool animate = true)
    {
        if (!_viewModel.IsNotchMode) return;
        if (expand == _viewModel.IsNotchExpanded && !_isNotchAnimating) return;

        int gen = ++_notchAnimationGeneration;
        if (expand)
        {
            ExpandNotch(animate, gen);
        }
        else
        {
            CollapseNotch(animate, gen);
        }
    }

    private void FinalizeNotchState(bool expanded)
    {
        _isNotchAnimating = false;
        var placement = ComputeNotchPlacement();
        NotchExpandedDrawer.BeginAnimation(HeightProperty, null);
        NotchExpandedDrawer.BeginAnimation(OpacityProperty, null);
        NotchExpandedDrawer.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        NotchExpandedDrawer.ClearValue(HeightProperty);
        NotchExpandedDrawer.Opacity = expanded ? 1.0 : 0.0;
        WidgetCard.BeginAnimation(WidthProperty, null);
        if (expanded)
        {
            WidgetCard.Width = placement.ExpandedUnscaledWidth;
        }
        else
        {
            WidgetCard.ClearValue(WidthProperty);
        }
        NotchTranslateTransform.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, null);
        NotchTranslateTransform.X = expanded ? placement.ExpandedTranslateX : placement.RestingTranslateX;

        if (!expanded && _viewModel.IsNotchMode && _viewModel.NotchExpandOnHover && !_viewModel.IsGhostMode && !_isNotchDragging && WidgetCard.IsMouseOver)
        {
            _notchHoverExpandTimer.Stop();
            _notchHoverExpandTimer.Start();
        }
    }

    private void BeginNotchTransition(
        double fromCardWidth,
        double toCardWidth,
        double fromTranslateX,
        double toTranslateX,
        double fromDrawerHeight,
        double toDrawerHeight,
        double fromOpacity,
        double toOpacity,
        int durationMs,
        int opacityDurationMs,
        bool targetExpanded,
        int generation)
    {
        _isNotchAnimating = true;
        WidgetCard.BeginAnimation(WidthProperty, null);
        WidgetCard.Width = fromCardWidth;
        NotchTranslateTransform.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, null);
        NotchTranslateTransform.X = fromTranslateX;
        NotchExpandedDrawer.BeginAnimation(HeightProperty, null);
        NotchExpandedDrawer.BeginAnimation(OpacityProperty, null);
        NotchExpandedDrawer.Visibility = Visibility.Visible;
        NotchExpandedDrawer.Height = fromDrawerHeight;
        NotchExpandedDrawer.Opacity = fromOpacity;

        var widthAnim = CreateEaseOutAnimation(fromCardWidth, toCardWidth, durationMs);
        var heightAnim = CreateEaseOutAnimation(fromDrawerHeight, toDrawerHeight, durationMs);
        var opacityAnim = CreateEaseOutAnimation(fromOpacity, toOpacity, opacityDurationMs);

        widthAnim.Completed += (_, _) =>
        {
            if (generation != _notchAnimationGeneration || !_viewModel.IsNotchMode || _viewModel.IsNotchExpanded != targetExpanded)
            {
                return;
            }
            FinalizeNotchState(expanded: targetExpanded);
        };

        WidgetCard.BeginAnimation(WidthProperty, widthAnim);
        if (Math.Abs(fromTranslateX - toTranslateX) > 0.05)
        {
            NotchTranslateTransform.BeginAnimation(
                System.Windows.Media.TranslateTransform.XProperty,
                CreateEaseOutAnimation(fromTranslateX, toTranslateX, durationMs));
        }
        NotchExpandedDrawer.BeginAnimation(HeightProperty, heightAnim);
        NotchExpandedDrawer.BeginAnimation(OpacityProperty, opacityAnim);
    }

    private void ExpandNotch(bool animate, int generation)
    {
        var placement = ComputeNotchPlacement();
        double startCardWidth = WidgetCard.ActualWidth > 0 ? WidgetCard.ActualWidth : placement.RestingUnscaledWidth;
        double startTranslateX = NotchTranslateTransform.X;
        double startDrawerHeight = NotchExpandedDrawer.Visibility == Visibility.Visible ? NotchExpandedDrawer.ActualHeight : 0.0;
        double startOpacity = NotchExpandedDrawer.Visibility == Visibility.Visible ? NotchExpandedDrawer.Opacity : 0.0;

        double targetDrawerHeight = Math.Max(110.0, NotchExpandedContent.DesiredSize.Height);
        double targetCardWidth = Math.Max(startCardWidth, placement.ExpandedUnscaledWidth);

        _viewModel.IsNotchExpanded = true;

        if (!animate || !IsLoaded || !IsVisible)
        {
            FinalizeNotchState(expanded: true);
            return;
        }

        BeginNotchTransition(
            startCardWidth, targetCardWidth,
            startTranslateX, placement.ExpandedTranslateX,
            startDrawerHeight, targetDrawerHeight,
            startOpacity, 1.0,
            durationMs: 200, opacityDurationMs: 160,
            targetExpanded: true, generation: generation);
    }

    private void CollapseNotch(bool animate, int generation)
    {
        var placement = ComputeNotchPlacement();
        double currentCardWidth = WidgetCard.ActualWidth > 0 ? WidgetCard.ActualWidth : placement.ExpandedUnscaledWidth;
        double currentTranslateX = NotchTranslateTransform.X;
        double startDrawerHeight = NotchExpandedDrawer.ActualHeight > 0
            ? NotchExpandedDrawer.ActualHeight
            : (NotchExpandedContent.DesiredSize.Height > 0 ? NotchExpandedContent.DesiredSize.Height : 160.0);
        double startOpacity = NotchExpandedDrawer.Opacity;

        _viewModel.IsNotchExpanded = false;

        if (!animate || !IsLoaded || !IsVisible)
        {
            FinalizeNotchState(expanded: false);
            return;
        }

        BeginNotchTransition(
            currentCardWidth, placement.RestingUnscaledWidth,
            currentTranslateX, placement.RestingTranslateX,
            startDrawerHeight, 0.0,
            startOpacity, 0.0,
            durationMs: 180, opacityDurationMs: 130,
            targetExpanded: false, generation: generation);
    }

    private void ApplyCompactOrFullLayout(bool isCompact, bool animate)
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

                var anim = CreateEaseOutAnimation(startWidth, targetWidth);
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
            var anim = CreateEaseOutAnimation(startWidth, fullTargetWidth);
            anim.Completed += (s, e) =>
            {
                if (_viewModel?.IsFullMode == true)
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
        _notchHoverExpandTimer.Stop();
        _notchHoverCollapseTimer.Stop();
        _viewModel.DisplayModeChanged -= OnDisplayModeChanged;
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            NativeMethods.UnregisterHotKey(hwnd, NativeMethods.GHOST_HOTKEY_ID);
            NativeMethods.UnregisterHotKey(hwnd, NativeMethods.INSPECTOR_HOTKEY_ID);
            NativeMethods.UnregisterHotKey(hwnd, NativeMethods.DOCK_HOTKEY_ID);
            NativeMethods.UnregisterHotKey(hwnd, NativeMethods.NOTCH_HOTKEY_ID);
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
