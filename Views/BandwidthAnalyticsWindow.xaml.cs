using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using InternetMeter.Common;
using InternetMeter.Models;
using InternetMeter.Services;
using InternetMeter.ViewModels;
using WpfMouseEventArgs = System.Windows.Input.MouseEventArgs;
using WpfKeyEventArgs = System.Windows.Input.KeyEventArgs;
using MediaColor = System.Windows.Media.Color;
using WpfPoint = System.Windows.Point;
using WpfSize = System.Windows.Size;

namespace InternetMeter.Views;

public partial class BandwidthAnalyticsWindow : Window
{
    private readonly BandwidthAnalyticsViewModel _viewModel;
    private readonly DispatcherTimer _exportNoticeTimer;
    private double? _hoverNormalizedX;

    private static readonly SolidColorBrush InactiveTabBg = System.Windows.Media.Brushes.Transparent;

    public BandwidthAnalyticsWindow(BandwidthAnalyticsViewModel viewModel)
    {
        _viewModel = viewModel;
        DataContext = _viewModel;

        InitializeComponent();

        _exportNoticeTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(3)
        };
        _exportNoticeTimer.Tick += (s, e) =>
        {
            ExportNoticeText.Visibility = Visibility.Collapsed;
            _exportNoticeTimer.Stop();
        };

        _viewModel.RequestRedraw += OnRequestRedraw;
        _viewModel.CsvExportCompleted += OnCsvExportCompleted;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;

        Loaded += BandwidthAnalyticsWindow_Loaded;
        SizeChanged += BandwidthAnalyticsWindow_SizeChanged;
        Closed += BandwidthAnalyticsWindow_Closed;
    }

    public void SetTheme(ThemePalette theme)
    {
        _viewModel.CurrentTheme = theme;
        UpdateTabStyles();
    }

    public void SetUnit(SpeedUnit unit)
    {
        _viewModel.CurrentUnit = unit;
    }

    public void RefreshData()
    {
        _viewModel.RefreshAnalytics();
    }

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(BandwidthAnalyticsViewModel.CurrentTheme))
        {
            Dispatcher.InvokeAsync(UpdateTabStyles);
        }
    }

    private void BandwidthAnalyticsWindow_Loaded(object sender, RoutedEventArgs e)
    {
        UpdateTabStyles();
        UpdateXAxisLabels();
        RedrawCanvas();
    }

    private void BandwidthAnalyticsWindow_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        RedrawCanvas();
    }

    private void BandwidthAnalyticsWindow_Closed(object? sender, EventArgs e)
    {
        _viewModel.RequestRedraw -= OnRequestRedraw;
        _viewModel.CsvExportCompleted -= OnCsvExportCompleted;
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _exportNoticeTimer.Stop();
        _viewModel.Dispose();
    }

    private void OnRequestRedraw()
    {
        Dispatcher.InvokeAsync(() =>
        {
            RedrawCanvas();
            if (_hoverNormalizedX.HasValue)
            {
                UpdateHoverOverlay(_hoverNormalizedX.Value);
            }
        });
    }

    private void OnCsvExportCompleted(string filePath)
    {
        Dispatcher.InvokeAsync(() =>
        {
            ExportNoticeText.Text = "Saved to Downloads!";
            ExportNoticeText.Visibility = Visibility.Visible;
            _exportNoticeTimer.Stop();
            _exportNoticeTimer.Start();

            try
            {
                if (File.Exists(filePath))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "explorer.exe",
                        Arguments = $"/select,\"{filePath}\"",
                        UseShellExecute = true
                    });
                }
            }
            catch
            {
                // Silently ignore explorer launch failure
            }
        });
    }

    private void RedrawCanvas()
    {
        double w = GraphCanvas.ActualWidth;
        double h = GraphCanvas.ActualHeight;

        if (w <= 0 || h <= 0) return;

        var samples = _viewModel.CurrentSamples;
        int count = samples.Count;

        if (count < 2)
        {
            DownloadPath.Data = null;
            DownloadAreaPath.Data = null;
            UploadPath.Data = null;
            UploadAreaPath.Data = null;
            return;
        }

        double maxY = _viewModel.MaxYBytes > 0 ? _viewModel.MaxYBytes : 1024 * 1024;
        const double maxGapSeconds = 10.0;
        bool useBucketing = count > Math.Max(400, (int)Math.Ceiling(w * 2));

        var dlLineGeom = new StreamGeometry();
        var dlAreaGeom = new StreamGeometry();
        var ulLineGeom = new StreamGeometry();
        var ulAreaGeom = new StreamGeometry();

        using (var ctxDlLine = dlLineGeom.Open())
        using (var ctxDlArea = dlAreaGeom.Open())
        using (var ctxUlLine = ulLineGeom.Open())
        using (var ctxUlArea = ulAreaGeom.Open())
        {
            int segStart = 0;
            for (int i = 1; i <= count; i++)
            {
                bool isGapOrEnd = i == count || (samples[i].Timestamp - samples[i - 1].Timestamp).TotalSeconds > maxGapSeconds;
                if (!isGapOrEnd) continue;

                int segLen = i - segStart;
                if (segLen >= 2)
                {
                    if (useBucketing)
                    {
                        DrawBucketedSegment(samples, segStart, segLen, w, h, maxY, isDownload: true, ctxDlLine, ctxDlArea);
                        DrawBucketedSegment(samples, segStart, segLen, w, h, maxY, isDownload: false, ctxUlLine, ctxUlArea);
                    }
                    else
                    {
                        DrawDirectSegment(samples, segStart, segLen, w, h, maxY, isDownload: true, ctxDlLine, ctxDlArea);
                        DrawDirectSegment(samples, segStart, segLen, w, h, maxY, isDownload: false, ctxUlLine, ctxUlArea);
                    }
                }

                segStart = i;
            }
        }

        dlLineGeom.Freeze();
        dlAreaGeom.Freeze();
        ulLineGeom.Freeze();
        ulAreaGeom.Freeze();

        DownloadPath.Data = dlLineGeom;
        DownloadAreaPath.Data = dlAreaGeom;
        UploadPath.Data = ulLineGeom;
        UploadAreaPath.Data = ulAreaGeom;
    }

    private void DrawDirectSegment(
        IReadOnlyList<BandwidthSample> samples,
        int start,
        int length,
        double w,
        double h,
        double maxY,
        bool isDownload,
        StreamGeometryContext lineCtx,
        StreamGeometryContext areaCtx)
    {
        double firstX = w * _viewModel.GetSampleNormalizedX(samples[start]);
        double firstVal = isDownload ? samples[start].DownloadSpeedBytes : samples[start].UploadSpeedBytes;
        double firstY = h * (1.0 - Math.Clamp(firstVal / maxY, 0.0, 1.0));

        lineCtx.BeginFigure(new WpfPoint(firstX, firstY), isFilled: false, isClosed: false);
        areaCtx.BeginFigure(new WpfPoint(firstX, h), isFilled: true, isClosed: true);
        areaCtx.LineTo(new WpfPoint(firstX, firstY), isStroked: true, isSmoothJoin: true);

        double lastX = firstX;
        for (int idx = 1; idx < length; idx++)
        {
            var s = samples[start + idx];
            double x = w * _viewModel.GetSampleNormalizedX(s);
            double val = isDownload ? s.DownloadSpeedBytes : s.UploadSpeedBytes;
            double y = h * (1.0 - Math.Clamp(val / maxY, 0.0, 1.0));

            lineCtx.LineTo(new WpfPoint(x, y), isStroked: true, isSmoothJoin: true);
            areaCtx.LineTo(new WpfPoint(x, y), isStroked: true, isSmoothJoin: true);
            lastX = x;
        }

        areaCtx.LineTo(new WpfPoint(lastX, h), isStroked: true, isSmoothJoin: true);
    }

    private void DrawBucketedSegment(
        IReadOnlyList<BandwidthSample> samples,
        int start,
        int length,
        double w,
        double h,
        double maxY,
        bool isDownload,
        StreamGeometryContext lineCtx,
        StreamGeometryContext areaCtx)
    {
        bool started = false;
        double lastX = 0;

        int currentBucket = -1;
        double minY = 0; // Highest throughput in bucket (topmost Y)
        double maxBucketY = 0; // Lowest throughput in bucket (bottommost Y)
        double minYX = 0;
        double maxYX = 0;
        int minYIdx = 0;
        int maxYIdx = 0;

        void FlushBucket()
        {
            if (currentBucket < 0) return;

            if (minYIdx == maxYIdx || Math.Abs(minY - maxBucketY) < 0.5)
            {
                EmitPoint(minYX, minY);
            }
            else if (minYIdx < maxYIdx)
            {
                EmitPoint(minYX, minY);
                EmitPoint(maxYX, maxBucketY);
            }
            else
            {
                EmitPoint(maxYX, maxBucketY);
                EmitPoint(minYX, minY);
            }
        }

        void EmitPoint(double x, double y)
        {
            if (!started)
            {
                lineCtx.BeginFigure(new WpfPoint(x, y), isFilled: false, isClosed: false);
                areaCtx.BeginFigure(new WpfPoint(x, h), isFilled: true, isClosed: true);
                areaCtx.LineTo(new WpfPoint(x, y), isStroked: true, isSmoothJoin: true);
                started = true;
            }
            else
            {
                lineCtx.LineTo(new WpfPoint(x, y), isStroked: true, isSmoothJoin: true);
                areaCtx.LineTo(new WpfPoint(x, y), isStroked: true, isSmoothJoin: true);
            }
            lastX = x;
        }

        for (int idx = 0; idx < length; idx++)
        {
            var s = samples[start + idx];
            double x = w * _viewModel.GetSampleNormalizedX(s);
            double val = isDownload ? s.DownloadSpeedBytes : s.UploadSpeedBytes;
            double y = h * (1.0 - Math.Clamp(val / maxY, 0.0, 1.0));
            int bucket = (int)Math.Floor(x);

            if (bucket != currentBucket)
            {
                FlushBucket();
                currentBucket = bucket;
                minY = y;
                maxBucketY = y;
                minYX = x;
                maxYX = x;
                minYIdx = idx;
                maxYIdx = idx;
            }
            else
            {
                if (y < minY)
                {
                    minY = y;
                    minYX = x;
                    minYIdx = idx;
                }
                if (y > maxBucketY)
                {
                    maxBucketY = y;
                    maxYX = x;
                    maxYIdx = idx;
                }
            }
        }

        FlushBucket();

        if (started)
        {
            areaCtx.LineTo(new WpfPoint(lastX, h), isStroked: true, isSmoothJoin: true);
        }
    }

    private void PlotCanvas_MouseMove(object sender, WpfMouseEventArgs e)
    {
        double w = GraphCanvas.ActualWidth;
        double h = GraphCanvas.ActualHeight;

        if (w <= 0 || h <= 0) return;

        WpfPoint mousePos = e.GetPosition(GraphCanvas);
        double mouseX = Math.Clamp(mousePos.X, 0, w);
        double normalizedX = mouseX / w;
        _hoverNormalizedX = normalizedX;

        UpdateHoverOverlay(normalizedX);
    }

    private void UpdateHoverOverlay(double normalizedX)
    {
        double w = GraphCanvas.ActualWidth;
        double h = GraphCanvas.ActualHeight;

        if (w <= 0 || h <= 0)
        {
            HideHoverOverlay();
            return;
        }

        var sample = _viewModel.GetSampleAt(normalizedX);
        if (sample == null)
        {
            HideHoverOverlay();
            return;
        }

        double sampleX = Math.Clamp(w * _viewModel.GetSampleNormalizedX(sample), 0, w);
        double maxY = _viewModel.MaxYBytes > 0 ? _viewModel.MaxYBytes : 1024 * 1024;
        double dlY = h * (1.0 - Math.Clamp(sample.DownloadSpeedBytes / maxY, 0.0, 1.0));
        double ulY = h * (1.0 - Math.Clamp(sample.UploadSpeedBytes / maxY, 0.0, 1.0));

        // Position Crosshair at exact sample timestamp coordinate
        CrosshairLine.X1 = sampleX;
        CrosshairLine.X2 = sampleX;
        CrosshairLine.Y1 = 0;
        CrosshairLine.Y2 = h;
        CrosshairLine.Visibility = Visibility.Visible;

        // Position Dots
        Canvas.SetLeft(DlDot, sampleX - 4);
        Canvas.SetTop(DlDot, dlY - 4);
        DlDot.Visibility = Visibility.Visible;

        Canvas.SetLeft(UlDot, sampleX - 4);
        Canvas.SetTop(UlDot, ulY - 4);
        UlDot.Visibility = Visibility.Visible;

        // Update Tooltip with explicit units
        string unitLbl = UnitFormatter.GetUnitLabel(_viewModel.CurrentUnit);
        TooltipTimeText.Text = sample.Timestamp.ToString("HH:mm:ss");
        TooltipDlText.Text = $"↓ {UnitFormatter.FormatSpeed(sample.DownloadSpeedBytes, _viewModel.CurrentUnit)} {unitLbl}";
        TooltipUlText.Text = $"↑ {UnitFormatter.FormatSpeed(sample.UploadSpeedBytes, _viewModel.CurrentUnit)} {unitLbl}";

        if (!string.IsNullOrEmpty(sample.TopProcessName) && sample.TopProcessSpeedBytes > 0)
        {
            string formattedProc = UnitFormatter.FormatSpeed(sample.TopProcessSpeedBytes, _viewModel.CurrentUnit);
            string procDisplay = (formattedProc is "0.00" or "0.0" or "0") && _viewModel.CurrentUnit != SpeedUnit.KBps
                ? $"{UnitFormatter.FormatSpeed(sample.TopProcessSpeedBytes, SpeedUnit.KBps)} KB/s"
                : $"{formattedProc} {unitLbl}";

            TooltipAppText.Text = $"{sample.TopProcessName} ({procDisplay})";
            TooltipAppText.Visibility = Visibility.Visible;
        }
        else
        {
            TooltipAppText.Text = "System / Idle";
            TooltipAppText.Visibility = Visibility.Visible;
        }

        // Measure tooltip for clamping
        TooltipBorder.Measure(new WpfSize(double.PositiveInfinity, double.PositiveInfinity));
        double ttW = TooltipBorder.DesiredSize.Width > 0 ? TooltipBorder.DesiredSize.Width : 180;
        double ttH = TooltipBorder.DesiredSize.Height > 0 ? TooltipBorder.DesiredSize.Height : 70;

        double ttX = sampleX + 14;
        if (ttX + ttW > w - 8)
        {
            ttX = sampleX - ttW - 14;
        }
        if (ttX < 8) ttX = 8;

        double ttY = Math.Min(dlY, ulY) - ttH - 12;
        if (ttY < 8)
        {
            ttY = Math.Max(dlY, ulY) + 12;
        }
        if (ttY + ttH > h - 8)
        {
            ttY = h - ttH - 8;
        }

        Canvas.SetLeft(TooltipBorder, ttX);
        Canvas.SetTop(TooltipBorder, ttY);
        TooltipBorder.Visibility = Visibility.Visible;
    }

    private void PlotCanvas_MouseLeave(object sender, WpfMouseEventArgs e)
    {
        _hoverNormalizedX = null;
        HideHoverOverlay();
    }

    private void HideHoverOverlay()
    {
        CrosshairLine.Visibility = Visibility.Collapsed;
        DlDot.Visibility = Visibility.Collapsed;
        UlDot.Visibility = Visibility.Collapsed;
        TooltipBorder.Visibility = Visibility.Collapsed;
    }

    private void UpdateTabStyles()
    {
        var tokens = _viewModel.CurrentTokens;
        var activeBg = tokens.TabActiveBgBrush;
        var activeFg = tokens.TabActiveFgBrush;
        var inactiveFg = tokens.TextSecondaryBrush;

        Tab5mBtn.Background = _viewModel.Is5mActive ? activeBg : InactiveTabBg;
        Tab5mBtn.Foreground = _viewModel.Is5mActive ? activeFg : inactiveFg;

        Tab15mBtn.Background = _viewModel.Is15mActive ? activeBg : InactiveTabBg;
        Tab15mBtn.Foreground = _viewModel.Is15mActive ? activeFg : inactiveFg;

        Tab30mBtn.Background = _viewModel.Is30mActive ? activeBg : InactiveTabBg;
        Tab30mBtn.Foreground = _viewModel.Is30mActive ? activeFg : inactiveFg;

        Tab60mBtn.Background = _viewModel.Is60mActive ? activeBg : InactiveTabBg;
        Tab60mBtn.Foreground = _viewModel.Is60mActive ? activeFg : inactiveFg;

        Tab6hBtn.Background = _viewModel.Is6hActive ? activeBg : InactiveTabBg;
        Tab6hBtn.Foreground = _viewModel.Is6hActive ? activeFg : inactiveFg;

        Tab24hBtn.Background = _viewModel.Is24hActive ? activeBg : InactiveTabBg;
        Tab24hBtn.Foreground = _viewModel.Is24hActive ? activeFg : inactiveFg;
    }

    private void UpdateXAxisLabels()
    {
        if (_viewModel.Is5mActive)
        {
            XAxisStartLabel.Text = "-5m";
            XAxisQuarterLabel.Text = "-3m45s";
            XAxisMidLabel.Text = "-2m30s";
            XAxisThreeQuarterLabel.Text = "-1m15s";
        }
        else if (_viewModel.Is15mActive)
        {
            XAxisStartLabel.Text = "-15m";
            XAxisQuarterLabel.Text = "-11m";
            XAxisMidLabel.Text = "-7m";
            XAxisThreeQuarterLabel.Text = "-3m";
        }
        else if (_viewModel.Is30mActive)
        {
            XAxisStartLabel.Text = "-30m";
            XAxisQuarterLabel.Text = "-22m";
            XAxisMidLabel.Text = "-15m";
            XAxisThreeQuarterLabel.Text = "-7m";
        }
        else if (_viewModel.Is60mActive)
        {
            XAxisStartLabel.Text = "-60m";
            XAxisQuarterLabel.Text = "-45m";
            XAxisMidLabel.Text = "-30m";
            XAxisThreeQuarterLabel.Text = "-15m";
        }
        else if (_viewModel.Is6hActive)
        {
            XAxisStartLabel.Text = "-6h";
            XAxisQuarterLabel.Text = "-4h30m";
            XAxisMidLabel.Text = "-3h";
            XAxisThreeQuarterLabel.Text = "-1h30m";
        }
        else
        {
            XAxisStartLabel.Text = "-24h";
            XAxisQuarterLabel.Text = "-18h";
            XAxisMidLabel.Text = "-12h";
            XAxisThreeQuarterLabel.Text = "-6h";
        }
    }

    private void SelectTimeframe(TimeSpan timeframe)
    {
        _viewModel.SetTimeframe(timeframe);
        UpdateTabStyles();
        UpdateXAxisLabels();
        RedrawCanvas();
    }

    private void Tab5m_Click(object sender, RoutedEventArgs e) => SelectTimeframe(TimeSpan.FromMinutes(5));
    private void Tab15m_Click(object sender, RoutedEventArgs e) => SelectTimeframe(TimeSpan.FromMinutes(15));
    private void Tab30m_Click(object sender, RoutedEventArgs e) => SelectTimeframe(TimeSpan.FromMinutes(30));
    private void Tab60m_Click(object sender, RoutedEventArgs e) => SelectTimeframe(TimeSpan.FromMinutes(60));
    private void Tab6h_Click(object sender, RoutedEventArgs e) => SelectTimeframe(TimeSpan.FromHours(6));
    private void Tab24h_Click(object sender, RoutedEventArgs e) => SelectTimeframe(TimeSpan.FromHours(24));

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void Window_KeyDown(object sender, WpfKeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
        }
    }
}
