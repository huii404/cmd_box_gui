using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace CMD_BOX_GUI.Services
{
    public static class ThemeService
    {
        public static bool IsDarkMode { get; private set; } = true;

        private static readonly Dictionary<string, Color> DarkPalette = new()
        {
            { "BgPrimary", (Color)ColorConverter.ConvertFromString("#1E1E1E") },
            { "BgSecondary", (Color)ColorConverter.ConvertFromString("#252526") },
            { "ActivityBarActiveBorder", (Color)ColorConverter.ConvertFromString("#007ACC") },

            { "EditorTabBg", (Color)ColorConverter.ConvertFromString("#2D2D2D") },
            { "EditorTabActiveBg", (Color)ColorConverter.ConvertFromString("#1E1E1E") },
            { "EditorTabBorder", (Color)ColorConverter.ConvertFromString("#252526") },

            { "StatusBarBg", (Color)ColorConverter.ConvertFromString("#007ACC") },
            { "StatusBarFg", (Color)ColorConverter.ConvertFromString("#FFFFFF") },

            { "BgCard", (Color)ColorConverter.ConvertFromString("#252526") },
            { "BgCardHover", (Color)ColorConverter.ConvertFromString("#2A2D2E") },
            { "BgInput", (Color)ColorConverter.ConvertFromString("#3C3C3C") },

            { "BorderSubtle", (Color)ColorConverter.ConvertFromString("#3C3C3C") },
            { "BorderActive", (Color)ColorConverter.ConvertFromString("#007ACC") },

            { "TextPrimary", (Color)ColorConverter.ConvertFromString("#CCCCCC") },
            { "TextSecondary", (Color)ColorConverter.ConvertFromString("#969696") },
            { "TextMuted", (Color)ColorConverter.ConvertFromString("#6A737D") },

            { "AccentPrimary", (Color)ColorConverter.ConvertFromString("#0E639C") },
            { "AccentPrimaryHover", (Color)ColorConverter.ConvertFromString("#1177BB") },
            { "AccentSuccess", (Color)ColorConverter.ConvertFromString("#89D185") },
            { "AccentWarning", (Color)ColorConverter.ConvertFromString("#CCA700") },
            { "AccentDanger", (Color)ColorConverter.ConvertFromString("#F14C4C") },
            { "AccentCyan", (Color)ColorConverter.ConvertFromString("#4FC1FF") },

            { "TerminalBg", (Color)ColorConverter.ConvertFromString("#181818") },
            { "TerminalText", (Color)ColorConverter.ConvertFromString("#4EC9B0") }
        };

        private static readonly Dictionary<string, Color> LightPalette = new()
        {
            // Màu nền chính: Xám sáng dịu mắt #EAECEF (giảm chói, êm mắt)
            { "BgPrimary", (Color)ColorConverter.ConvertFromString("#EAECEF") },
            // Sidebar và Header: Xám bạc nhẹ #E1E4E8
            { "BgSecondary", (Color)ColorConverter.ConvertFromString("#E1E4E8") },
            { "ActivityBarActiveBorder", (Color)ColorConverter.ConvertFromString("#0969DA") },

            { "EditorTabBg", (Color)ColorConverter.ConvertFromString("#D7DBE0") },
            { "EditorTabActiveBg", (Color)ColorConverter.ConvertFromString("#F3F4F6") },
            { "EditorTabBorder", (Color)ColorConverter.ConvertFromString("#C9CFD6") },

            { "StatusBarBg", (Color)ColorConverter.ConvertFromString("#0969DA") },
            { "StatusBarFg", (Color)ColorConverter.ConvertFromString("#FFFFFF") },

            // Khối Cards & Panels: Trắng dịu #F2F4F7 nổi nhẹ trên nền xám với viền mềm #CFD5DC
            { "BgCard", (Color)ColorConverter.ConvertFromString("#F2F4F7") },
            { "BgCardHover", (Color)ColorConverter.ConvertFromString("#E6E9EE") },
            { "BgInput", (Color)ColorConverter.ConvertFromString("#E4E7EC") },

            { "BorderSubtle", (Color)ColorConverter.ConvertFromString("#CFD5DC") },
            { "BorderActive", (Color)ColorConverter.ConvertFromString("#0969DA") },

            // Chữ: Đen than chì tự nhiên #1F2328 dễ đọc, không gây mỏi mắt
            { "TextPrimary", (Color)ColorConverter.ConvertFromString("#1F2328") },
            { "TextSecondary", (Color)ColorConverter.ConvertFromString("#57606A") },
            { "TextMuted", (Color)ColorConverter.ConvertFromString("#6E7781") },

            { "AccentPrimary", (Color)ColorConverter.ConvertFromString("#0969DA") },
            { "AccentPrimaryHover", (Color)ColorConverter.ConvertFromString("#0858B8") },
            { "AccentSuccess", (Color)ColorConverter.ConvertFromString("#1A7F37") },
            { "AccentWarning", (Color)ColorConverter.ConvertFromString("#9A6700") },
            { "AccentDanger", (Color)ColorConverter.ConvertFromString("#CF222E") },
            { "AccentCyan", (Color)ColorConverter.ConvertFromString("#0969DA") },

            { "TerminalBg", (Color)ColorConverter.ConvertFromString("#E3E6EA") },
            { "TerminalText", (Color)ColorConverter.ConvertFromString("#1F2328") }
        };

        /// <summary>
        /// Khởi tạo đảm bảo các SolidColorBrush trong Application.Current.Resources không bị Freeze
        /// </summary>
        public static void Initialize()
        {
            // Đọc cài đặt đã lưu từ file config.json
            bool savedTheme = SettingsService.Current.IsDarkMode;
            SetTheme(savedTheme, saveSetting: false);
        }

        /// <summary>
        /// Chuyển đổi giữa chế độ Sáng và Tối, tự động cập nhật bảng màu trên toàn bộ ứng dụng
        /// </summary>
        public static void SetTheme(bool darkMode, bool saveSetting = true)
        {
            IsDarkMode = darkMode;
            if (saveSetting)
            {
                SettingsService.UpdateTheme(darkMode);
            }

            var palette = darkMode ? DarkPalette : LightPalette;

            if (Application.Current?.Resources == null) return;

            foreach (var kvp in palette)
            {
                if (Application.Current.Resources[kvp.Key] is SolidColorBrush brush && !brush.IsFrozen)
                {
                    brush.Color = kvp.Value;
                }
                else
                {
                    // Nếu brush chưa tồn tại hoặc bị frozen, gán brush mới có thể chỉnh sửa
                    Application.Current.Resources[kvp.Key] = new SolidColorBrush(kvp.Value);
                }
            }
        }

        public static void ToggleTheme()
        {
            SetTheme(!IsDarkMode, saveSetting: true);
        }
    }
}
