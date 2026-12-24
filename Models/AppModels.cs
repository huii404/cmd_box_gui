using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace CMD_BOX_GUI.Models
{
    public class AppSettings
    {
        public bool IsDarkMode { get; set; } = true;
        public string SkinId { get; set; } = "dark";
        public double TerminalFontSize { get; set; } = 12;
        public Dictionary<string, string> Hotkeys { get; set; } = CreateDefaultHotkeys();
        public DateTime LastSavedTime { get; set; } = DateTime.Now;

        public static Dictionary<string, string> CreateDefaultHotkeys() => new(StringComparer.OrdinalIgnoreCase)
        {
            ["toggle_autoclick"] = "F6",
            ["toggle_spamtext"] = "F7",
            ["toggle_theme"] = "Ctrl+Shift+T",
            ["toggle_terminal"] = "Ctrl+J",
            ["toggle_sidebar"] = "Ctrl+B"
        };
    }

    public class WorkspaceTabItem : INotifyPropertyChanged
    {
        public string Id { get; set; } = string.Empty;
        public string Icon { get; set; } = "📄";

        private string _title = string.Empty;
        public string Title
        {
            get => _title;
            set { _title = value; OnPropertyChanged(); }
        }

        public string ToolTipText { get; set; } = string.Empty;
        public System.Windows.UIElement? Content { get; set; }

        private bool _isSelected;
        public bool IsSelected
        {
            get => _isSelected;
            set { _isSelected = value; OnPropertyChanged(); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public enum ServiceStartupMode
    {
        Automatic,
        AutomaticDelayed,
        Manual,
        Disabled,
        Unknown
    }

    public class ServiceStartupModeOption
    {
        public ServiceStartupMode Mode { get; init; }
        public string DisplayName { get; init; } = string.Empty;
    }

    public class SystemServiceItem : INotifyPropertyChanged
    {
        public static IReadOnlyList<ServiceStartupModeOption> StartupModeOptions { get; } = new[]
        {
            new ServiceStartupModeOption { Mode = ServiceStartupMode.Disabled, DisplayName = "🛑 Disabled (Tắt)" },
            new ServiceStartupModeOption { Mode = ServiceStartupMode.Manual, DisplayName = "✋ Manual (Thủ công)" },
            new ServiceStartupModeOption { Mode = ServiceStartupMode.Automatic, DisplayName = "⚡ Auto (Tự động)" },
            new ServiceStartupModeOption { Mode = ServiceStartupMode.AutomaticDelayed, DisplayName = "⏳ Auto Delayed (Trễ)" }
        };

        public string ServiceName { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string Category { get; set; } = "Chung";
        public string Description { get; set; } = string.Empty;
        public string Impact { get; set; } = "Tiết kiệm RAM / CPU";
        public string RiskLevel { get; set; } = "Safe"; // "Safe", "Moderate", "Complex"

        public string RiskDotToolTip => RiskLevel switch
        {
            "Safe" => "An toàn (Chấm xanh)",
            "Moderate" => "Cần cân nhắc (Chấm đỏ)",
            _ => "Ảnh hưởng hệ thống (Chấm đỏ)"
        };

        private ServiceStartupMode _currentStartupMode = ServiceStartupMode.Manual;
        public ServiceStartupMode CurrentStartupMode
        {
            get => _currentStartupMode;
            set
            {
                _currentStartupMode = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(StatusText));
            }
        }

        private ServiceStartupMode _targetStartupMode = ServiceStartupMode.Disabled;
        public ServiceStartupMode TargetStartupMode
        {
            get => _targetStartupMode;
            set
            {
                _targetStartupMode = value;
                OnPropertyChanged();
            }
        }

        public string StatusText => _currentStartupMode switch
        {
            ServiceStartupMode.Disabled => "🛑 Disabled",
            ServiceStartupMode.Manual => "✋ Manual",
            ServiceStartupMode.Automatic => "⚡ Auto",
            ServiceStartupMode.AutomaticDelayed => "⏳ Auto (Delayed)",
            _ => "❓ Không rõ"
        };

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public class JunkScanSummary
    {
        public long QuickCleanBytes { get; set; }
        public long DeepCleanProBytes { get; set; }
        public long WindowsOldBytes { get; set; }
        public long DevCacheBytes { get; set; }
        public long BrowserCacheBytes { get; set; }
        public int DetectedBrowserCount { get; set; }
    }
}
