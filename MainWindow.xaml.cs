using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using CMD_BOX_GUI.Core;
using CMD_BOX_GUI.Models;
using CMD_BOX_GUI.Services;
using CMD_BOX_GUI.UI.Views;
using Microsoft.Win32;

namespace CMD_BOX_GUI
{
    public partial class MainWindow : Window
    {
        private readonly OptimizerView _optimizerView = new();
        private UtilitiesView _utilitiesView => field ??= new();
        private MediaView _studioView => field ??= new();
        private FileToolsView _fileToolsView => field ??= new();
        private ReviewView _reviewView => field ??= new();
        private SettingsView _settingsView => field ??= CreateSettingsView();
        private readonly HotkeyService _hotkeyService = new();

        private readonly ObservableCollection<WorkspaceTabItem> _openTabs = new();
        private string _currentModule = "Optimizer";
        private WorkspaceTabItem? _activeTab;

        private bool _isSidebarOpen = false;
        private bool _isTerminalVisible = true;
        private bool _isTerminalExpanded = false;

        private readonly Queue<string> _logHistory = new();
        private readonly DispatcherTimer _logBatchTimer;
        private readonly DispatcherTimer _batteryTimer;
        private const int MaxLogLines = Logger.HistoryLimit;
        private readonly LogEntry?[] _recentLogs = new LogEntry?[MaxLogLines];

        private void MinimizeWindow_Click(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);

        private void ToggleMaximize_Click(object sender, RoutedEventArgs e)
        {
            if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
            else SystemCommands.MaximizeWindow(this);
        }

        private void CloseWindow_Click(object sender, RoutedEventArgs e) => SystemCommands.CloseWindow(this);

        public MainWindow()
        {
            InitializeComponent();

            TabStripItems.ItemsSource = _openTabs;

            TxtAppVersion.Text = GetAppVersionLabel();
            TxtTerminal.FontSize = Math.Clamp(SettingsService.Current.TerminalFontSize, 10, 20);
            ThemeService.SkinChanged += OnSkinChanged;
            UpdateThemeUIState();

            // Hiển thị module chính mặc định (System Optimizer) trực tiếp, không tạo thẻ tab
            SwitchToModule("Optimizer");

            // Timer batch update log chống lag giao diện
            _logBatchTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(50)
            };
            _logBatchTimer.Tick += FlushLogQueue;
            _logBatchTimer.Start();


            UpdateBatteryStatus();
            _batteryTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromSeconds(30)
            };
            _batteryTimer.Tick += (_, _) => UpdateBatteryStatus();
            _batteryTimer.Start();

            bool isAdmin = SystemCore.IsAdministrator();
            Logger.Info(isAdmin
                ? "CMD BOX GUI khởi động (Admin)."
                : "CMD BOX GUI khởi động (Standard User).");
        }

        private static string GetAppVersionLabel()
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return v != null ? $"CMD BOX GUI v{v.Major}.{v.Minor}.{v.Build}" : "CMD BOX GUI";
        }

        // ================= ĐIỀU HƯỚNG MODULE CHÍNH & TAB TỆP =================

        private void SwitchToModule(string moduleId)
        {
            _currentModule = moduleId;
            _activeTab = null;

            // Bỏ chọn tất cả các tab file nếu có
            foreach (var t in _openTabs) t.IsSelected = false;

            // Chuyển view trực tiếp vào MainContentHost
            MainContentHost.Content = moduleId switch
            {
                "Utilities" => _utilitiesView,
                "Studio" => _studioView,
                "Files" => _fileToolsView,
                "Review" or "Settings" => _settingsView,
                _ => _optimizerView
            };

            MainContentHost.Visibility = Visibility.Visible;

            // Đồng bộ trạng thái RadioButton trên Sidebar
            SyncSidebarSelection(moduleId);
            UpdateTabVisibility();
        }

        public void OpenFileInTab(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return;

            string fullPath = Path.GetFullPath(filePath);
            string tabId = $"file::{fullPath}";

            var existing = _openTabs.FirstOrDefault(t => t.Id.Equals(tabId, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                ActivateTab(existing);
                return;
            }

            string ext = Path.GetExtension(fullPath).ToLowerInvariant();
            string icon = MediaService.IsImageFile(fullPath) ? "🖼️"
                        : MediaService.IsVideoFile(fullPath) ? "🎬"
                        : (ext is ".bat" or ".cmd" or ".ps1") ? "⚡"
                        : "📄";

            var fileView = new FileTabView(
                fullPath,
                onSendToMedia: path =>
                {
                    SwitchToModule("Studio");
                    _studioView.ImportExternalFiles([path]);
                    _studioView.ScrollToTop();
                    Logger.Success($"🎬 Đã chuyển tệp [{Path.GetFileName(path)}] sang Studio.");
                });

            var tabRef = new WorkspaceTabItem
            {
                Id = tabId,
                Icon = icon,
                Title = Path.GetFileName(fullPath),
                ToolTipText = fullPath,
                Content = fileView
            };

            _openTabs.Add(tabRef);
            ActivateTab(tabRef);
            Logger.Info($"📂 Đã mở tệp vào Tab: {fullPath}");
        }

        private void ActivateTab(WorkspaceTabItem? tab)
        {
            _activeTab = tab;
            foreach (var t in _openTabs)
            {
                t.IsSelected = ReferenceEquals(t, tab);
            }

            if (tab != null)
            {
                MainContentHost.Content = tab.Content;
                MainContentHost.Visibility = Visibility.Visible;
                // Bỏ chọn nút RadioButton trên Sidebar vì đang xem tab file riêng biệt
                SyncSidebarSelection(null);
            }
            else
            {
                // Khi không còn tab file nào được chọn, tự động quay về Module chính đang chọn
                SwitchToModule(_currentModule);
            }

            UpdateTabVisibility();
        }

        private void CloseTab(WorkspaceTabItem? tab)
        {
            if (tab == null) return;
            int idx = _openTabs.IndexOf(tab);
            if (idx < 0) return;

            bool wasActive = ReferenceEquals(tab, _activeTab);
            _openTabs.RemoveAt(idx);

            if (wasActive)
            {
                if (_openTabs.Count > 0)
                {
                    int nextIdx = Math.Min(idx, _openTabs.Count - 1);
                    ActivateTab(_openTabs[nextIdx]);
                }
                else
                {
                    ActivateTab(null);
                }
            }
            else
            {
                UpdateTabVisibility();
            }
        }

        private void UpdateTabVisibility()
        {
            if (TabStripBorder != null)
            {
                // Thanh Tab Strip chỉ hiển thị khi có ít nhất 1 tệp được mở
                TabStripBorder.Visibility = _openTabs.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void SyncSidebarSelection(string? activeId)
        {
            if (NavOptimizer != null) NavOptimizer.IsChecked = string.Equals(activeId, "Optimizer", StringComparison.OrdinalIgnoreCase);
            if (NavUtilities != null) NavUtilities.IsChecked = string.Equals(activeId, "Utilities", StringComparison.OrdinalIgnoreCase);
            if (NavStudio != null) NavStudio.IsChecked = string.Equals(activeId, "Studio", StringComparison.OrdinalIgnoreCase);
            if (NavFiles != null) NavFiles.IsChecked = string.Equals(activeId, "Files", StringComparison.OrdinalIgnoreCase);
            if (NavSettings != null) NavSettings.IsChecked =
                string.Equals(activeId, "Settings", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(activeId, "Review", StringComparison.OrdinalIgnoreCase);
        }

        // ================= SỰ KIỆN TAB BAR & SIDEBAR =================

        private void SidebarModule_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement el && el.Tag is string moduleId)
            {
                SwitchToModule(moduleId);
            }
        }

        private void TabItem_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement el && el.DataContext is WorkspaceTabItem tab)
            {
                if (e.ChangedButton == MouseButton.Middle)
                {
                    CloseTab(tab);
                }
                else if (e.ChangedButton == MouseButton.Left)
                {
                    ActivateTab(tab);
                }
            }
        }

        private void BtnCloseTab_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if (sender is Button btn && btn.Tag is WorkspaceTabItem tab)
            {
                CloseTab(tab);
            }
        }

        // Thu gọn thanh module thành dải biểu tượng.
        private void BtnToggleSidebar_Click(object sender, RoutedEventArgs e)
        {
            _isSidebarOpen = !_isSidebarOpen;
            SidebarHeading.Visibility = _isSidebarOpen ? Visibility.Visible : Visibility.Collapsed;
            ColSidebar.Width = new GridLength(_isSidebarOpen ? 190 : 48);

            if (TxtStatusSidebar != null)
            {
                TxtStatusSidebar.Text = _isSidebarOpen ? "◧ Modules: Mở" : "◧ Modules: Đóng";
            }
        }

        // ================= SỰ KIỆN TOP DROPDOWN MENU & KÉO THẢ FILE =================

        private void MenuOpenAppFolder_Click(object sender, RoutedEventArgs e)
        {
            OpenFolderInExplorer(AppDomain.CurrentDomain.BaseDirectory, "thư mục ứng dụng");
        }

        private void MenuOpenDownloads_Click(object sender, RoutedEventArgs e)
        {
            string downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            OpenFolderInExplorer(downloads, "thư mục Tải xuống");
        }

        private void MenuOpenDataFolder_Click(object sender, RoutedEventArgs e)
        {
            string dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CMD_BOX_GUI");
            Directory.CreateDirectory(dataDir);
            OpenFolderInExplorer(dataDir, "thư mục dữ liệu SQLite");
        }

        private static void OpenFolderInExplorer(string path, string label)
        {
            try
            {
                if (!Directory.Exists(path))
                {
                    Logger.Warning($"Không tìm thấy {label}: {path}");
                    return;
                }
                Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Logger.Warning($"Không thể mở {label}: {ex.Message}");
            }
        }

        private void MenuExportLog_Click(object sender, RoutedEventArgs e)
        {
            var sfd = new SaveFileDialog
            {
                Title = "Xuất Log Terminal ra File",
                Filter = "Log File (*.log)|*.log|Text File (*.txt)|*.txt",
                FileName = $"cmd_box_log_{DateTime.Now:yyyyMMdd_HHmmss}.log"
            };

            if (sfd.ShowDialog() == true)
            {
                try
                {
                    File.WriteAllText(sfd.FileName, string.Concat(_logHistory), Encoding.UTF8);
                    Logger.Success($"Đã xuất log ra: {sfd.FileName}");
                }
                catch (Exception ex)
                {
                    Logger.Error($"Không thể lưu log: {ex.Message}");
                }
            }
        }

        private void MenuLaunchTaskManager_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = "taskmgr.exe", UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Logger.Warning($"Không thể mở Task Manager: {ex.Message}");
            }
        }

        private void MenuLaunchDeviceManager_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = "devmgmt.msc", UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Logger.Warning($"Không thể mở Device Manager: {ex.Message}");
            }
        }

        private void MenuLaunchNetworkConnections_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = "ncpa.cpl", UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Logger.Warning($"Không thể mở Network Connections: {ex.Message}");
            }
        }

        private void MenuLaunchServices_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = "services.msc", UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Logger.Warning($"Không thể mở Services: {ex.Message}");
            }
        }

        private void MenuLaunchRegedit_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = "regedit.exe", UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Logger.Warning($"Không thể mở Registry Editor: {ex.Message}");
            }
        }

        private async void MenuCmdIpConfig_Click(object sender, RoutedEventArgs e)
        {
            await RunTerminalCommandAsync("Cấu hình mạng (ipconfig /all)", "ipconfig.exe", "/all");
        }

        private async void MenuCmdNetstat_Click(object sender, RoutedEventArgs e)
        {
            await RunTerminalCommandAsync("Cổng mạng đang mở (netstat -ano)", "netstat.exe", "-ano");
        }

        private async void MenuCmdWifiProfiles_Click(object sender, RoutedEventArgs e)
        {
            await RunTerminalCommandAsync("Hồ sơ Wi-Fi đã lưu (netsh wlan)", "netsh.exe", "wlan show profiles");
        }

        private async Task RunTerminalCommandAsync(string label, string fileName, string arguments)
        {
            if (!_isTerminalVisible) ToggleTerminalVisibility();
            Logger.Info($"▶ Đang chạy: {label}...");
            await ProcessRunner.RunProcessAsync(fileName, arguments,
                line => { if (!string.IsNullOrWhiteSpace(line)) Logger.Info(line); },
                err => { if (!string.IsNullOrWhiteSpace(err)) Logger.Warning(err); });
        }

        private void MenuLaunchExternalCmd_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                Logger.Warning($"Không thể mở CMD ngoài: {ex.Message}");
            }
        }

        private void MenuLaunchExternalPowerShell_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                Logger.Warning($"Không thể mở PowerShell ngoài: {ex.Message}");
            }
        }

        private void Workspace_DragOver(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Copy;
                e.Handled = true;
            }
        }

        private void Workspace_Drop(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;

            if (MainContentHost.Content is FileToolsView fileView &&
                paths.Any(p => DocumentService.IsSupportedDocument(p) || Directory.Exists(p)))
            {
                fileView.ImportExternalFiles(paths);
                e.Handled = true;
                return;
            }

            foreach (var path in paths)
            {
                if (File.Exists(path))
                {
                    OpenFileInTab(path);
                }
                else if (Directory.Exists(path))
                {
                    string[] files;
                    try
                    {
                        files = Directory.EnumerateFiles(path).Take(10).ToArray();
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        Logger.Warning($"Không thể đọc thư mục đã thả '{path}': {ex.Message}");
                        continue;
                    }

                    foreach (var file in files) OpenFileInTab(file);
                }
            }
            e.Handled = true;
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (HandleSearchKey(e)) { e.Handled = true; return; }
            if (HotkeyService.Matches(e, "toggle_sidebar"))
            {
                BtnToggleSidebar_Click(this, new RoutedEventArgs());
                e.Handled = true;
                return;
            }
            if (HotkeyService.Matches(e, "toggle_terminal"))
            {
                ToggleTerminalVisibility();
                e.Handled = true;
                return;
            }
            if (HotkeyService.Matches(e, "toggle_theme"))
            {
                BtnToggleTheme_Click(this, new RoutedEventArgs());
                e.Handled = true;
                return;
            }
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.W)
            {
                if (_activeTab != null) CloseTab(_activeTab);
                e.Handled = true;
            }
        }

        // ================= QUẢN LÝ TERMINAL & THEME =================

        private void MenuToggleTerminal_Click(object sender, RoutedEventArgs e)
        {
            ToggleTerminalVisibility();
        }

        private void ToggleTerminalVisibility()
        {
            _isTerminalVisible = !_isTerminalVisible;
            if (_isTerminalVisible)
            {
                TerminalContainer.Visibility = Visibility.Visible;
                TerminalSplitter.Visibility = Visibility.Visible;
                RowSplitter.Height = new GridLength(2);
                RowTerminal.MinHeight = 85;
                RowTerminal.Height = new GridLength(_isTerminalExpanded ? 320 : 175);
            }
            else
            {
                TerminalContainer.Visibility = Visibility.Collapsed;
                TerminalSplitter.Visibility = Visibility.Collapsed;
                RowSplitter.Height = new GridLength(0);
                RowTerminal.MinHeight = 0;
                RowTerminal.Height = new GridLength(0);
            }

            if (TxtStatusTerminal != null)
            {
                TxtStatusTerminal.Text = _isTerminalVisible ? "⬓ Terminal: Hiện" : "⬓ Terminal: Ẩn";
            }
        }

        private void BtnToggleTerminalHeight_Click(object sender, RoutedEventArgs e)
        {
            if (!_isTerminalVisible) ToggleTerminalVisibility();
            _isTerminalExpanded = !_isTerminalExpanded;
            RowTerminal.Height = new GridLength(_isTerminalExpanded ? 320 : 175);
            BtnToggleTerminalHeight.Content = _isTerminalExpanded ? "🗗" : "🗖";
        }

        private void FlushLogQueue(object? sender, EventArgs e)
        {
            int drained = Logger.DrainLatest(_recentLogs);
            if (drained == 0) return;

            bool replace = _logHistory.Count + drained > MaxLogLines;
            while (_logHistory.Count + drained > MaxLogLines)
                _logHistory.Dequeue();

            var appended = replace ? null : new StringBuilder();
            for (int slot = 0; slot < drained; slot++)
            {
                string line = _recentLogs[slot] + Environment.NewLine;
                _recentLogs[slot] = null;
                _logHistory.Enqueue(line);
                appended?.Append(line);
            }

            if (replace) TxtTerminal.Text = string.Concat(_logHistory);
            else TxtTerminal.AppendText(appended!.ToString());
            TxtTerminal.ScrollToEnd();
        }

        private async void BtnStatusBattery_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new SaveFileDialog
            {
                Title = "Lưu báo cáo pin",
                Filter = "Báo cáo HTML (*.html)|*.html",
                FileName = $"battery-report-{DateTime.Now:yyyyMMdd-HHmm}.html",
                DefaultExt = ".html"
            };
            if (dialog.ShowDialog(this) != true) return;

            BtnStatusBattery.IsEnabled = false;
            try
            {
                if (!await UtilityService.ExportBatteryReportHtmlAsync(dialog.FileName)) return;
                TelemetryDbService.RecordUsage("util_battery_export", "Xuất Báo Cáo Pin", "Thanh trạng thái",
                    Path.GetFileName(dialog.FileName));
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{dialog.FileName}\"")
                    { UseShellExecute = true });
            }
            catch (Exception ex) { Logger.Error($"[Pin] {ex.Message}"); }
            finally { BtnStatusBattery.IsEnabled = true; }
        }

        private void UpdateBatteryStatus()
        {
            if (TxtStatusBattery == null) return;

            if (!NativeMethods.GetSystemPowerStatus(out var status) ||
                (status.BatteryFlag & 128) != 0 ||
                status.BatteryLifePercent > 100)
            {
                TxtStatusBattery.Text = "🔌 Nguồn AC";
                BtnStatusBattery.ToolTip = "Không phát hiện pin laptop · Thử xuất báo cáo HTML";
                return;
            }

            bool isCharging = status.ACLineStatus == 1;
            TxtStatusBattery.Text = isCharging
                ? $"⚡ Pin: {status.BatteryLifePercent}%"
                : $"🔋 Pin: {status.BatteryLifePercent}%";
            BtnStatusBattery.ToolTip = isCharging
                ? $"Pin laptop: {status.BatteryLifePercent}% (Đang cắm sạc) · Xuất báo cáo HTML"
                : $"Pin laptop: {status.BatteryLifePercent}% (Đang dùng pin) · Xuất báo cáo HTML";
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            UpdateWindowTitleBarTheme();
            _hotkeyService.Attach(this, OnGlobalHotkeyTriggered);
        }

        private SettingsView CreateSettingsView()
        {
            var view = new SettingsView(_reviewView, () => _studioView.MediaService, () => _fileToolsView.DocumentService);
            view.HotkeysChanged += () => _hotkeyService.ReloadGlobalHotkeys();
            view.TerminalFontSizeChanged += size => TxtTerminal.FontSize = size;
            return view;
        }

        private void OnGlobalHotkeyTriggered(string actionId)
        {
            Dispatcher.InvokeAsync(() =>
            {
                switch (actionId)
                {
                    case "toggle_autoclick":
                        _utilitiesView.ToggleAutoClick();
                        break;
                    case "toggle_spamtext":
                        _utilitiesView.ToggleSpamText();
                        break;
                }
            });
        }

        private void OnSkinChanged(ThemeSkin skin)
        {
            UpdateThemeUIState();
            UpdateWindowTitleBarTheme();
        }

        private void BtnToggleTheme_Click(object sender, RoutedEventArgs e)
        {
            ThemeService.ToggleTheme();
            UpdateThemeUIState();
            UpdateWindowTitleBarTheme();
            Logger.Info(ThemeService.IsDarkMode ? "Đã chuyển sang Giao diện Tối." : "Đã chuyển sang Giao diện Sáng.");
        }

        private void UpdateThemeUIState()
        {
            string icon = ThemeService.IsDarkMode ? "🌙" : "☀️";
            if (TxtTopThemeIcon != null) TxtTopThemeIcon.Text = icon;
        }

        private void UpdateWindowTitleBarTheme()
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;

            int useDark = ThemeService.IsDarkMode ? 1 : 0;
            if (NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int)) != 0)
            {
                NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref useDark, sizeof(int));
            }

            // Đồng bộ màu nền thanh tiêu đề Windows 11 với BgSecondary của Skin hiện tại (định dạng COLORREF 0x00BBGGRR)
            var bg = ThemeService.CurrentSkin.Palette["BgSecondary"];
            int captionColor = (bg.B << 16) | (bg.G << 8) | bg.R;
            NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_CAPTION_COLOR, ref captionColor, sizeof(int));
        }

        private void BtnClearLog_Click(object sender, RoutedEventArgs e)
        {
            Logger.ClearPending();
            _logHistory.Clear();
            TxtTerminal.Clear();
        }

        private void BtnCopyLog_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Clipboard.SetDataObject(string.Concat(_logHistory), false);
                Logger.Info("📋 Đã sao chép Log vào Clipboard!");
            }
            catch (Exception ex)
            {
                Logger.Warning($"Không thể truy cập Clipboard: {ex.Message}");
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            ThemeService.SkinChanged -= OnSkinChanged;
            _hotkeyService.Dispose();
            _batteryTimer.Stop();
            _logBatchTimer.Stop();
            base.OnClosed(e);
        }
    }
}
