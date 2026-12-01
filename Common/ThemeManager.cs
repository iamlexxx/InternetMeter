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
            TextSecondaryHex: "#94A3B8"),    // Slate

        [ThemePalette.CyberpunkNeon] = new ThemeTokens(
            Name: "Cyberpunk Neon",
            DownloadColorHex: "#F43F5E",     // Hot Magenta / Neon Rose
            UploadColorHex: "#06B6D4",       // Electric Cyan
            AccentGlowHex: "#A855F7",        // Neon Purple
            CardBackgroundHex: "#0B0C16",    // Midnight Void
            CardBorderHex: "#271B38",        // Deep Violet Border
            TextSecondaryHex: "#A1A1AA"),    // Zinc

        [ThemePalette.MonochromeStealth] = new ThemeTokens(
            Name: "Monochrome Stealth",
            DownloadColorHex: "#F8FAFC",     // Pure Crisp White
            UploadColorHex: "#94A3B8",       // Muted Slate Silver
            AccentGlowHex: "#E2E8F0",        // Light Slate
            CardBackgroundHex: "#090A0F",    // Pitch Carbon
            CardBorderHex: "#222530",        // Low-key Border
            TextSecondaryHex: "#64748B"),    // Dim Slate

        [ThemePalette.SolarAmber] = new ThemeTokens(
            Name: "Solar Amber",
            DownloadColorHex: "#F59E0B",     // Amber
            UploadColorHex: "#EAB308",       // Golden Sun
            AccentGlowHex: "#F97316",        // Solar Orange
            CardBackgroundHex: "#14100D",    // Smoked Obsidian
            CardBorderHex: "#332214",        // Warm Bronze Border
            TextSecondaryHex: "#A8A29E"),    // Stone

        [ThemePalette.Light] = new ThemeTokens(
            Name: "Light (Daylight)",
            DownloadColorHex: "#059669",     // Emerald 600
            UploadColorHex: "#0284C7",       // Sky 600
            AccentGlowHex: "#4F46E5",        // Indigo 600
            CardBackgroundHex: "#F8FAFC",    // Slate 50
            CardBorderHex: "#CBD5E1",        // Slate 300
            TextSecondaryHex: "#475569",     // Slate 600
            TextPrimaryHex: "#0F172A",       // Slate 900
            TextMutedHex: "#64748B",         // Slate 500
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
            UnitBadgeTextHex: "#0284C7",     // Sky 600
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
            TabActiveFgHex: "#FFFFFF")       // Pure White
    };

    public static ThemeTokens GetTokens(ThemePalette palette)
    {
        return Palettes.TryGetValue(palette, out var tokens) ? tokens : Palettes[ThemePalette.EmeraldSky];
    }
}

