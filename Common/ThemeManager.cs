using System.Windows.Media;
using InternetMeter.Models;

namespace InternetMeter.Common;

public static class ThemeManager
{
    private static readonly Dictionary<ThemePalette, ThemeTokens> Palettes = new()
    {
        [ThemePalette.EmeraldSky] = new ThemeTokens(
            Name: "Emerald & Sky",
            DownloadColorHex: "#10B981",     // Vibrant Emerald
            UploadColorHex: "#38BDF8",       // Sky Blue
            AccentGlowHex: "#6366F1",        // Indigo
            CardBackgroundHex: "#0D0F18",    // OLED Dark Slate
            CardBorderHex: "#1E2436",        // Subtle Border
            TextSecondaryHex: "#94A3B8",     // Slate
            PrimaryActionBgHex: "#10B981",
            PrimaryActionFgHex: "#0D0F18"),

        [ThemePalette.CyberpunkNeon] = new ThemeTokens(
            Name: "Cyberpunk Neon",
            DownloadColorHex: "#F43F5E",     // Hot Magenta / Neon Rose
            UploadColorHex: "#06B6D4",       // Electric Cyan
            AccentGlowHex: "#A855F7",        // Neon Purple
            CardBackgroundHex: "#0B0C16",    // Midnight Void
            CardBorderHex: "#271B38",        // Deep Violet Border
            TextSecondaryHex: "#A1A1AA",     // Zinc
            PrimaryActionBgHex: "#F43F5E",
            PrimaryActionFgHex: "#0B0C16"),

        [ThemePalette.MonochromeStealth] = new ThemeTokens(
            Name: "Monochrome Stealth",
            DownloadColorHex: "#F8FAFC",     // Pure Crisp White
            UploadColorHex: "#94A3B8",       // Muted Slate Silver
            AccentGlowHex: "#E2E8F0",        // Light Slate
            CardBackgroundHex: "#090A0F",    // Pitch Carbon
            CardBorderHex: "#222530",        // Low-key Border
            TextSecondaryHex: "#8494AB",     // Accessible Slate (>= 5.7:1)
            PrimaryActionBgHex: "#F8FAFC",
            PrimaryActionFgHex: "#090A0F"),

        [ThemePalette.SolarAmber] = new ThemeTokens(
            Name: "Solar Amber",
            DownloadColorHex: "#F59E0B",     // Amber
            UploadColorHex: "#EAB308",       // Golden Sun
            AccentGlowHex: "#F97316",        // Solar Orange
            CardBackgroundHex: "#14100D",    // Smoked Obsidian
            CardBorderHex: "#332214",        // Warm Bronze Border
            TextSecondaryHex: "#A8A29E",     // Stone
            PrimaryActionBgHex: "#F59E0B",
            PrimaryActionFgHex: "#14100D"),

        [ThemePalette.Light] = new ThemeTokens(
            Name: "Light (Daylight)",
            DownloadColorHex: "#059669",     // Emerald 600
            UploadColorHex: "#0284C7",       // Sky 600
            AccentGlowHex: "#4F46E5",        // Indigo 600
            CardBackgroundHex: "#F8FAFC",    // Slate 50
            CardBorderHex: "#CBD5E1",        // Slate 300
            TextSecondaryHex: "#475569",     // Slate 600
            TextPrimaryHex: "#0F172A",       // Slate 900
            TextMutedHex: "#526074",         // Accessible Muted Slate (>= 5.0:1)
            SurfaceElevatedHex: "#F1F5F9",   // Slate 100
            SurfaceSubtleHex: "#E2E8F0",     // Slate 200
            SurfaceBorderHex: "#CBD5E1",     // Slate 300
            DividerHex: "#E2E8F0",           // Slate 200
            ControlHoverHex: "#140F172A",    // Subtle dark hover tint
            ControlPressedHex: "#240F172A",  // Pressed tint
            ProgressTrackHex: "#E2E8F0",     // Slate 200
            ProcessNameHex: "#1E293B",       // Slate 800
            SegmentActiveBgHex: "#DBEAFE",   // Blue 100
            SegmentActiveFgHex: "#1D4ED8",   // Blue 700
            UnitBadgeTextHex: "#0369A1",     // Sky 700 (>= 4.8:1 on Subtle/Elevated)
            PanelBackgroundHex: "#F1F5F9",   // Slate 100
            ControlsBarHex: "#F8FAFC",       // Slate 50
            InputBackgroundHex: "#FFFFFF",   // Pure White
            PlotBackgroundHex: "#FFFFFF",    // Pure White
            GridLineHex: "#E2E8F0",          // Slate 200
            AlternatingRowHex: "#F1F5F9",    // Slate 100
            RowSelectedBgHex: "#DBEAFE",     // Blue 100
            RowSelectedFgHex: "#0F172A",     // Slate 900
            ActionButtonBgHex: "#FFFFFF",    // Pure White
            ActionButtonBorderHex: "#CBD5E1",// Slate 300
            ActionButtonHoverHex: "#E2E8F0", // Slate 200
            ActionButtonPressedHex: "#CBD5E1",// Slate 300
            ActiveBadgeBgHex: "#DCFCE7",     // Green 100
            ActiveBadgeFgHex: "#15803D",     // Green 700
            ClosedBadgeBgHex: "#E2E8F0",     // Slate 200
            TooltipBgHex: "#FFFFFF",         // Pure White
            TooltipBorderHex: "#CBD5E1",     // Slate 300
            TabActiveBgHex: "#4F46E5",       // Indigo 600
            TabActiveFgHex: "#FFFFFF",       // Pure White
            StatusOptimalHex: "#065F46",     // Emerald 800 (>= 6.2:1)
            StatusInfoHex: "#0369A1",        // Sky 700 (>= 4.8:1)
            StatusGradeBHex: "#4338CA",      // Indigo 700 (>= 6.4:1)
            StatusWarningHex: "#92400E",     // Amber 800 (>= 5.7:1)
            StatusCriticalHex: "#BE123C",    // Rose 700 (>= 5.1:1)
            StatusExceededHex: "#B91C1C",    // Red 700 (>= 5.2:1)
            StatusOfflineHex: "#475569",     // Slate 600 (>= 6.1:1)
            PrimaryActionBgHex: "#047857",   // Emerald 700 (>= 5.4:1 with White)
            PrimaryActionFgHex: "#FFFFFF",
            ReadableDownloadHex: "#047857",  // Emerald 700 for small text
            ReadableUploadHex: "#0369A1")    // Sky 700 for small text
    };

    public static ThemeTokens GetTokens(ThemePalette palette)
    {
        return Palettes.TryGetValue(palette, out var tokens) ? tokens : Palettes[ThemePalette.EmeraldSky];
    }
}

