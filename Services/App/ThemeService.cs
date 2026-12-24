using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace CMD_BOX_GUI.Services
{
    public sealed record ThemeSkin(
        string Id,
        string Name,
        string Description,
        bool IsDark,
        Dictionary<string, Color> Palette)
    {
        public Color PreviewBg => Palette["BgPrimary"];
        public Color PreviewCard => Palette["BgCard"];
        public Color PreviewAccent => Palette["AccentCyan"];
        public Brush PreviewBgBrush => new SolidColorBrush(PreviewBg);
        public Brush PreviewCardBrush => new SolidColorBrush(PreviewCard);
        public Brush PreviewAccentBrush => new SolidColorBrush(PreviewAccent);
    }

    public static class ThemeService
    {
        public static bool IsDarkMode { get; private set; } = true;
        public static string CurrentSkinId { get; private set; } = "dark";
        public static event Action<ThemeSkin>? SkinChanged;

        private static Color Hex(string value) => (Color)ColorConverter.ConvertFromString(value);

        private static Dictionary<string, Color> MakePalette(
            string bgPrimary, string bgSecondary, string bgCard, string bgCardHover, string bgInput,
            string tabBg, string tabBorder, string borderSubtle, string activeBorder,
            string textPrimary, string textSecondary, string textMuted,
            string accentPrimary, string accentPrimaryHover, string accentSuccess, string accentDanger, string accentCyan,
            string statusBg, string statusFg, string terminalBg, string terminalText) => new()
        {
            ["BgPrimary"] = Hex(bgPrimary),
            ["BgSecondary"] = Hex(bgSecondary),
            ["ActivityBarActiveBorder"] = Hex(activeBorder),

            ["EditorTabBg"] = Hex(tabBg),
            ["EditorTabActiveBg"] = Hex(bgPrimary),
            ["EditorTabBorder"] = Hex(tabBorder),

            ["StatusBarBg"] = Hex(statusBg),
            ["StatusBarFg"] = Hex(statusFg),

            ["BgCard"] = Hex(bgCard),
            ["BgCardHover"] = Hex(bgCardHover),
            ["BgInput"] = Hex(bgInput),

            ["BorderSubtle"] = Hex(borderSubtle),
            ["BorderActive"] = Hex(activeBorder),

            ["TextPrimary"] = Hex(textPrimary),
            ["TextSecondary"] = Hex(textSecondary),
            ["TextMuted"] = Hex(textMuted),

            ["AccentPrimary"] = Hex(accentPrimary),
            ["AccentPrimaryHover"] = Hex(accentPrimaryHover),
            ["AccentSuccess"] = Hex(accentSuccess),
            ["AccentDanger"] = Hex(accentDanger),
            ["AccentCyan"] = Hex(accentCyan),

            ["TerminalBg"] = Hex(terminalBg),
            ["TerminalText"] = Hex(terminalText)
        };

        public static IReadOnlyList<ThemeSkin> Skins { get; } =
        [
            new("dark", "VS Code Dark", "Tối cổ điển, tương phản cân bằng", true, MakePalette(
                "#1E1E1E", "#252526", "#252526", "#2A2D2E", "#3C3C3C",
                "#2D2D2D", "#252526", "#3C3C3C", "#007ACC",
                "#CCCCCC", "#969696", "#6A737D",
                "#0E639C", "#1177BB", "#89D185", "#F14C4C", "#4FC1FF",
                "#007ACC", "#FFFFFF", "#181818", "#4EC9B0")),

            new("light", "Light Classic", "Sáng dịu mắt, dễ nhìn ban ngày", false, MakePalette(
                "#EAECEF", "#E1E4E8", "#F2F4F7", "#E6E9EE", "#E4E7EC",
                "#D7DBE0", "#C9CFD6", "#CFD5DC", "#0969DA",
                "#1F2328", "#57606A", "#6E7781",
                "#0969DA", "#0858B8", "#1A7F37", "#CF222E", "#0969DA",
                "#0969DA", "#FFFFFF", "#E3E6EA", "#1F2328")),

            new("catppuccin", "Catppuccin Mocha", "Tím trầm pastel ấm áp, dịu mắt", true, MakePalette(
                "#1E1E2E", "#181825", "#24273A", "#313244", "#363A4F",
                "#181825", "#313244", "#45475A", "#CBA6F7",
                "#CDD6F4", "#A6ADC8", "#7F849C",
                "#8839EF", "#9B5CF6", "#A6E3A1", "#F38BA8", "#CBA6F7",
                "#313244", "#CDD6F4", "#11111B", "#A6E3A1")),

            new("nord", "Nord Frost", "Xanh băng Bắc Âu, tối giản", true, MakePalette(
                "#2E3440", "#272C36", "#3B4252", "#434C5E", "#434C5E",
                "#272C36", "#3B4252", "#4C566A", "#88C0D0",
                "#ECEFF4", "#D8DEE9", "#8E99AD",
                "#5E81AC", "#6F94C2", "#A3BE8C", "#BF616A", "#88C0D0",
                "#3B4252", "#ECEFF4", "#242933", "#88C0D0")),

            new("dracula", "Dracula", "Tím đêm cá tính, điểm nhấn hồng", true, MakePalette(
                "#282A36", "#21222C", "#2F3241", "#383A4C", "#44475A",
                "#21222C", "#343746", "#44475A", "#BD93F9",
                "#F8F8F2", "#BFBFBF", "#7C82A0",
                "#6272A4", "#7686BC", "#50FA7B", "#FF5555", "#FF79C6",
                "#44475A", "#F8F8F2", "#1E1F29", "#50FA7B")),

            new("tokyo-night", "Tokyo Night", "Xanh đêm đô thị, hiện đại", true, MakePalette(
                "#1A1B26", "#16161E", "#24283B", "#292E42", "#2F3549",
                "#16161E", "#292E42", "#3B4261", "#7AA2F7",
                "#C0CAF5", "#9AA5CE", "#6A7296",
                "#3D59A1", "#4B6BBF", "#9ECE6A", "#F7768E", "#7DCFFF",
                "#24283B", "#C0CAF5", "#13141C", "#7DCFFF")),

            new("matrix", "Terminal Matrix", "Đen sâu & xanh lục kiểu hacker", true, MakePalette(
                "#0D110E", "#090D0A", "#121A14", "#18241B", "#1C291F",
                "#090D0A", "#1E3022", "#203825", "#00E676",
                "#D8F5DD", "#7FB58A", "#4A7553",
                "#1B5E20", "#2E7D32", "#00E676", "#FF5252", "#00E676",
                "#0F2914", "#B9F6CA", "#060906", "#00E676"))
        ];

        public static ThemeSkin CurrentSkin =>
            Skins.FirstOrDefault(s => s.Id.Equals(CurrentSkinId, StringComparison.OrdinalIgnoreCase)) ?? Skins[0];

        public static void Initialize()
        {
            string savedSkin = SettingsService.Current.SkinId;
            if (string.IsNullOrWhiteSpace(savedSkin) || !Skins.Any(s => s.Id.Equals(savedSkin, StringComparison.OrdinalIgnoreCase)))
                savedSkin = SettingsService.Current.IsDarkMode ? "dark" : "light";

            ApplySkin(savedSkin, saveSetting: false);
        }

        public static void ApplySkin(string skinId, bool saveSetting = true)
        {
            var skin = Skins.FirstOrDefault(s => s.Id.Equals(skinId, StringComparison.OrdinalIgnoreCase)) ?? Skins[0];
            CurrentSkinId = skin.Id;
            IsDarkMode = skin.IsDark;

            if (saveSetting)
                SettingsService.UpdateSkin(skin.Id, skin.IsDark);

            if (Application.Current?.Resources != null)
            {
                foreach (var kvp in skin.Palette)
                {
                    if (Application.Current.Resources[kvp.Key] is SolidColorBrush brush && !brush.IsFrozen)
                        brush.Color = kvp.Value;
                    else
                        Application.Current.Resources[kvp.Key] = new SolidColorBrush(kvp.Value);
                }
            }

            SkinChanged?.Invoke(skin);
        }

        public static void SetTheme(bool darkMode, bool saveSetting = true)
            => ApplySkin(darkMode ? "dark" : "light", saveSetting);

        public static void ToggleTheme()
            => SetTheme(!IsDarkMode, saveSetting: true);
    }
}
