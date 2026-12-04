using System.Windows.Media;
using MediaColor = System.Windows.Media.Color;
using MediaColorConverter = System.Windows.Media.ColorConverter;

namespace InternetMeter.Models;

public enum ThemePalette
{
    EmeraldSky,
    CyberpunkNeon,
    MonochromeStealth,
    SolarAmber,
    Light
}

public record ThemeTokens(
    string Name,
    string DownloadColorHex,
    string UploadColorHex,
    string AccentGlowHex,
    string CardBackgroundHex,
    string CardBorderHex,
    string TextSecondaryHex,
    string TextPrimaryHex = "#F8FAFC",
    string TextMutedHex = "#8494AB",
    string SurfaceElevatedHex = "#161824",
    string SurfaceSubtleHex = "#1AFFFFFF",
    string SurfaceBorderHex = "#293046",
    string DividerHex = "#1AFFFFFF",
    string ControlHoverHex = "#25FFFFFF",
    string ControlPressedHex = "#35FFFFFF",
    string ProgressTrackHex = "#161B2E",
    string ProcessNameHex = "#E2E8F0",
    string SegmentActiveBgHex = "#312E81",
    string SegmentActiveFgHex = "#A5B4FC",
    string UnitBadgeTextHex = "#38BDF8",
    string PanelBackgroundHex = "#121522",
    string ControlsBarHex = "#0F121F",
    string InputBackgroundHex = "#161A2B",
    string PlotBackgroundHex = "#090B12",
    string GridLineHex = "#161B29",
    string AlternatingRowHex = "#111420",
    string RowSelectedBgHex = "#1E253B",
    string RowSelectedFgHex = "#FFFFFF",
    string ActionButtonBgHex = "#1E2337",
    string ActionButtonBorderHex = "#2A3047",
    string ActionButtonHoverHex = "#2A3047",
    string ActionButtonPressedHex = "#0F172A",
    string ActiveBadgeBgHex = "#142823",
    string ActiveBadgeFgHex = "#10B981",
    string ClosedBadgeBgHex = "#1E2337",
    string TooltipBgHex = "#161928",
    string TooltipBorderHex = "#334155",
    string TabActiveBgHex = "#4F46E5",
    string TabActiveFgHex = "#FFFFFF",
    string StatusOptimalHex = "#10B981",
    string StatusInfoHex = "#38BDF8",
    string StatusGradeBHex = "#818CF8",
    string StatusWarningHex = "#F59E0B",
    string StatusCriticalHex = "#FB7185",
    string StatusExceededHex = "#F87171",
    string StatusOfflineHex = "#94A3B8",
    string PrimaryActionBgHex = "#10B981",
    string PrimaryActionFgHex = "#0D0F18",
    string? ReadableDownloadHex = null,
    string? ReadableUploadHex = null)
{
    public MediaColor DownloadColor => (MediaColor)MediaColorConverter.ConvertFromString(DownloadColorHex);
    public MediaColor UploadColor => (MediaColor)MediaColorConverter.ConvertFromString(UploadColorHex);
    public MediaColor AccentGlowColor => (MediaColor)MediaColorConverter.ConvertFromString(AccentGlowHex);
    public MediaColor CardBackgroundColor => (MediaColor)MediaColorConverter.ConvertFromString(CardBackgroundHex);
    public MediaColor CardBorderColor => (MediaColor)MediaColorConverter.ConvertFromString(CardBorderHex);
    public MediaColor TextSecondaryColor => (MediaColor)MediaColorConverter.ConvertFromString(TextSecondaryHex);

    public SolidColorBrush DownloadBrush => CreateFrozenBrush(DownloadColor);
    public SolidColorBrush UploadBrush => CreateFrozenBrush(UploadColor);
    public SolidColorBrush AccentGlowBrush => CreateFrozenBrush(AccentGlowColor);
    public SolidColorBrush CardBackgroundBrush => CreateFrozenBrush(CardBackgroundColor);
    public SolidColorBrush CardBorderBrush => CreateFrozenBrush(CardBorderColor);
    public SolidColorBrush TextSecondaryBrush => CreateFrozenBrush(TextSecondaryColor);
    public SolidColorBrush TextPrimaryBrush => CreateFrozenBrushFromHex(TextPrimaryHex);
    public SolidColorBrush TextMutedBrush => CreateFrozenBrushFromHex(TextMutedHex);
    public SolidColorBrush SurfaceElevatedBrush => CreateFrozenBrushFromHex(SurfaceElevatedHex);
    public SolidColorBrush SurfaceSubtleBrush => CreateFrozenBrushFromHex(SurfaceSubtleHex);
    public SolidColorBrush SurfaceBorderBrush => CreateFrozenBrushFromHex(SurfaceBorderHex);
    public SolidColorBrush DividerBrush => CreateFrozenBrushFromHex(DividerHex);
    public SolidColorBrush ControlHoverBrush => CreateFrozenBrushFromHex(ControlHoverHex);
    public SolidColorBrush ControlPressedBrush => CreateFrozenBrushFromHex(ControlPressedHex);
    public SolidColorBrush ProgressTrackBrush => CreateFrozenBrushFromHex(ProgressTrackHex);
    public SolidColorBrush ProcessNameBrush => CreateFrozenBrushFromHex(ProcessNameHex);
    public SolidColorBrush SegmentActiveBgBrush => CreateFrozenBrushFromHex(SegmentActiveBgHex);
    public SolidColorBrush SegmentActiveFgBrush => CreateFrozenBrushFromHex(SegmentActiveFgHex);
    public SolidColorBrush UnitBadgeTextBrush => CreateFrozenBrushFromHex(UnitBadgeTextHex);
    public SolidColorBrush PanelBackgroundBrush => CreateFrozenBrushFromHex(PanelBackgroundHex);
    public SolidColorBrush ControlsBarBrush => CreateFrozenBrushFromHex(ControlsBarHex);
    public SolidColorBrush InputBackgroundBrush => CreateFrozenBrushFromHex(InputBackgroundHex);
    public SolidColorBrush PlotBackgroundBrush => CreateFrozenBrushFromHex(PlotBackgroundHex);
    public SolidColorBrush GridLineBrush => CreateFrozenBrushFromHex(GridLineHex);
    public SolidColorBrush AlternatingRowBrush => CreateFrozenBrushFromHex(AlternatingRowHex);
    public SolidColorBrush RowSelectedBgBrush => CreateFrozenBrushFromHex(RowSelectedBgHex);
    public SolidColorBrush RowSelectedFgBrush => CreateFrozenBrushFromHex(RowSelectedFgHex);
    public SolidColorBrush ActionButtonBgBrush => CreateFrozenBrushFromHex(ActionButtonBgHex);
    public SolidColorBrush ActionButtonBorderBrush => CreateFrozenBrushFromHex(ActionButtonBorderHex);
    public SolidColorBrush ActionButtonHoverBrush => CreateFrozenBrushFromHex(ActionButtonHoverHex);
    public SolidColorBrush ActionButtonPressedBrush => CreateFrozenBrushFromHex(ActionButtonPressedHex);
    public SolidColorBrush ActiveBadgeBgBrush => CreateFrozenBrushFromHex(ActiveBadgeBgHex);
    public SolidColorBrush ActiveBadgeFgBrush => CreateFrozenBrushFromHex(ActiveBadgeFgHex);
    public SolidColorBrush ClosedBadgeBgBrush => CreateFrozenBrushFromHex(ClosedBadgeBgHex);
    public SolidColorBrush TooltipBgBrush => CreateFrozenBrushFromHex(TooltipBgHex);
    public SolidColorBrush TooltipBorderBrush => CreateFrozenBrushFromHex(TooltipBorderHex);
    public SolidColorBrush TabActiveBgBrush => CreateFrozenBrushFromHex(TabActiveBgHex);
    public SolidColorBrush TabActiveFgBrush => CreateFrozenBrushFromHex(TabActiveFgHex);
    public SolidColorBrush StatusOptimalBrush => CreateFrozenBrushFromHex(StatusOptimalHex);
    public SolidColorBrush StatusInfoBrush => CreateFrozenBrushFromHex(StatusInfoHex);
    public SolidColorBrush StatusGradeBBrush => CreateFrozenBrushFromHex(StatusGradeBHex);
    public SolidColorBrush StatusWarningBrush => CreateFrozenBrushFromHex(StatusWarningHex);
    public SolidColorBrush StatusCriticalBrush => CreateFrozenBrushFromHex(StatusCriticalHex);
    public SolidColorBrush StatusExceededBrush => CreateFrozenBrushFromHex(StatusExceededHex);
    public SolidColorBrush StatusOfflineBrush => CreateFrozenBrushFromHex(StatusOfflineHex);
    public SolidColorBrush PrimaryActionBgBrush => CreateFrozenBrushFromHex(PrimaryActionBgHex);
    public SolidColorBrush PrimaryActionFgBrush => CreateFrozenBrushFromHex(PrimaryActionFgHex);
    public SolidColorBrush ReadableDownloadBrush => CreateFrozenBrushFromHex(ReadableDownloadHex ?? DownloadColorHex);
    public SolidColorBrush ReadableUploadBrush => CreateFrozenBrushFromHex(ReadableUploadHex ?? UploadColorHex);

    /// <summary>
    /// Maps canonical dark-palette status hex colors from telemetry/quota services
    /// to high-contrast equivalents for the active theme.
    /// </summary>
    public string ResolveStatusColorHex(string? canonicalHex)
    {
        if (string.IsNullOrWhiteSpace(canonicalHex))
        {
            return StatusOfflineHex;
        }

        return canonicalHex.Trim().ToUpperInvariant() switch
        {
            "#10B981" => StatusOptimalHex,
            "#38BDF8" => StatusInfoHex,
            "#818CF8" => StatusGradeBHex,
            "#F59E0B" => StatusWarningHex,
            "#F43F5E" => StatusCriticalHex,
            "#EF4444" => StatusExceededHex,
            "#64748B" or "#94A3B8" => StatusOfflineHex,
            _ => canonicalHex
        };
    }

    public LinearGradientBrush DownloadAreaBrush
    {
        get
        {
            var brush = new LinearGradientBrush
            {
                StartPoint = new System.Windows.Point(0, 0),
                EndPoint = new System.Windows.Point(0, 1)
            };
            brush.GradientStops.Add(new GradientStop(MediaColor.FromArgb((byte)(255 * 0.25), DownloadColor.R, DownloadColor.G, DownloadColor.B), 0.0));
            brush.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, DownloadColor.R, DownloadColor.G, DownloadColor.B), 1.0));
            brush.Freeze();
            return brush;
        }
    }

    public LinearGradientBrush UploadAreaBrush
    {
        get
        {
            var brush = new LinearGradientBrush
            {
                StartPoint = new System.Windows.Point(0, 0),
                EndPoint = new System.Windows.Point(0, 1)
            };
            brush.GradientStops.Add(new GradientStop(MediaColor.FromArgb((byte)(255 * 0.25), UploadColor.R, UploadColor.G, UploadColor.B), 0.0));
            brush.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, UploadColor.R, UploadColor.G, UploadColor.B), 1.0));
            brush.Freeze();
            return brush;
        }
    }

    private static SolidColorBrush CreateFrozenBrush(MediaColor c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private static SolidColorBrush CreateFrozenBrushFromHex(string hex)
    {
        return CreateFrozenBrush((MediaColor)MediaColorConverter.ConvertFromString(hex));
    }
}
