using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using CMD_BOX_GUI.Core;
using CMD_BOX_GUI.Models;
using CMD_BOX_GUI.Services;

namespace CMD_BOX_GUI.UI.Views
{
    public partial class OptimizerView : UserControl
    {
        private readonly OptimizerService _optimizer = new();
        private readonly ObservableCollection<SystemServiceItem> _unneededServices = new();
        private readonly System.ComponentModel.ICollectionView _servicesView;
        private bool _isDataLoaded = false;
        private bool _isRunning;

        public OptimizerView()
        {
            InitializeComponent();
            _servicesView = System.Windows.Data.CollectionViewSource.GetDefaultView(_unneededServices);
            _servicesView.Filter = FilterServices;
            DgServices.ItemsSource = _servicesView;
        }

        private async void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            UpdateDriveInfo();
            if (!_isDataLoaded && !_isRunning)
            {
                await RunOperationAsync("Đang tải dữ liệu tối ưu...", async () =>
                {
                    await RefreshJunkSizesAsync();
                    await RefreshServicesAsync();
                    _isDataLoaded = true;
                    return "Sẵn sàng";
                });
            }
        }

        private async Task RefreshJunkSizesAsync()
        {
            var summary = await _optimizer.ScanJunkSizesAsync();
            TxtSizeQuick.Text = SystemCore.FormatBytes(summary.QuickCleanBytes);
            TxtSizePro.Text = SystemCore.FormatBytes(summary.DeepCleanProBytes);
            TxtSizeWindowsOld.Text = SystemCore.FormatBytes(summary.WindowsOldBytes);
            TxtSizeDev.Text = SystemCore.FormatBytes(summary.DevCacheBytes);
            TxtSizeBrowser.Text = SystemCore.FormatBytes(summary.BrowserCacheBytes);
        }

        private async void BtnScanJunkSizes_Click(object sender, RoutedEventArgs e)
        {
            await RunOperationAsync("Đang quét dung lượng rác...", async () =>
            {
                await RefreshJunkSizesAsync();
                return "Đã cập nhật dung lượng rác.";
            });
        }

        private async Task RefreshServicesAsync()
        {
            var services = await Task.Run(() => OptimizerService.GetUnneededServicesList());
            _unneededServices.Clear();
            foreach (var svc in services)
            {
                _unneededServices.Add(svc);
            }
            _servicesView.Refresh();
        }

        private bool FilterServices(object obj)
        {
            if (obj is not SystemServiceItem item) return false;

            if (CmbServicesRiskFilter?.SelectedIndex == 1 && item.RiskLevel != "Safe") return false;
            if (CmbServicesRiskFilter?.SelectedIndex == 2 && item.RiskLevel == "Safe") return false;

            return true;
        }

        private void CmbServicesRiskFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            _servicesView?.Refresh();
        }

        private async void BtnRefreshServices_Click(object sender, RoutedEventArgs e)
        {
            await RunOperationAsync("Đang đọc trạng thái dịch vụ...", async () =>
            {
                await RefreshServicesAsync();
                return "Đã cập nhật trạng thái dịch vụ.";
            });
        }

        // ================= SUB-TAB SWITCHING LOGIC =================

        private void TabOpt_Click(object sender, RoutedEventArgs e)
        {
            if (PnlOptGeneral == null || PnlOptServices == null) return;

            PnlOptGeneral.Visibility = TabOptGeneral.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            PnlOptServices.Visibility = TabOptServices.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        }

        // ================= SERVICE ACTIONS =================

        private async void BtnToggleSingleService_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is SystemServiceItem item)
            {
                await RunOperationAsync($"Đang đặt service [{item.ServiceName}] sang [{item.TargetStartupMode}]...", async () =>
                {
                    int exitCode = await _optimizer.ApplyServiceStartupModeAsync(item.ServiceName, item.TargetStartupMode);
                    OptimizerService.RefreshServiceStatus(item);
                    if (exitCode != 0 || item.CurrentStartupMode != item.TargetStartupMode)
                        return $"Không thể hoàn tất thay đổi cho service [{item.ServiceName}] (mã thoát: {exitCode}).";

                    TelemetryDbService.RecordUsage("opt_services", "Quản Lý Dịch Vụ", "Optimizer", $"{item.ServiceName} ➔ {item.TargetStartupMode}");
                    return $"Đã áp dụng [{item.TargetStartupMode}] cho service [{item.ServiceName}]!";
                });
            }
        }

        private async void BtnDisableAllSelectedServices_Click(object sender, RoutedEventArgs e)
        {
            if (_isRunning) return;

            var servicesToApply = _unneededServices
                .Where(s => s.TargetStartupMode != s.CurrentStartupMode)
                .ToList();

            if (servicesToApply.Count == 0)
            {
                MessageBox.Show("Tất cả dịch vụ đã ở đúng chế độ mục tiêu bạn chọn!", "Thông báo", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var confirm = MessageBox.Show(
                $"Áp dụng chế độ khởi động mục tiêu cho {servicesToApply.Count} dịch vụ đã thay đổi?\n(Gom toàn bộ lệnh chạy 1 lần duy nhất).",
                "Xác nhận áp dụng Services",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (confirm != MessageBoxResult.Yes) return;

            await RunOperationAsync($"Đang áp dụng cấu hình cho {servicesToApply.Count} dịch vụ...", async () =>
            {
                int exitCode = await _optimizer.ApplyServicesStartupBatchAsync(servicesToApply.Select(s => (s.ServiceName, s.TargetStartupMode)));

                foreach (var svc in _unneededServices)
                {
                    OptimizerService.RefreshServiceStatus(svc);
                }
                int appliedCount = servicesToApply.Count(s => s.CurrentStartupMode == s.TargetStartupMode);
                if (exitCode != 0 || appliedCount != servicesToApply.Count)
                {
                    string status = $"Đã xác nhận cấu hình mục tiêu cho {appliedCount}/{servicesToApply.Count} dịch vụ (mã thoát: {exitCode}).";
                    MessageBox.Show(status, "Kết quả áp dụng", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return status;
                }

                TelemetryDbService.RecordUsage("opt_services", "Quản Lý Dịch Vụ", "Optimizer", $"Áp dụng {servicesToApply.Count} dịch vụ");
                string success = $"Đã áp dụng thành công cấu hình cho {servicesToApply.Count} dịch vụ!";
                MessageBox.Show(success, "Thành công", MessageBoxButton.OK, MessageBoxImage.Information);
                return success;
            });
        }

        private void BtnRefreshDrive_Click(object sender, RoutedEventArgs e)
        {
            UpdateDriveInfo();
        }

        private void UpdateDriveInfo()
        {
            try
            {
                long freeBytes = OptimizerService.GetDriveFreeSpace("C:\\");
                var drive = new System.IO.DriveInfo("C:\\");
                long totalBytes = drive.TotalSize;
                double percentFree = (double)freeBytes / totalBytes * 100.0;
                TxtDriveFree.Text = $"Ổ C: Trống {SystemCore.FormatBytes(freeBytes)} / {SystemCore.FormatBytes(totalBytes)} ({percentFree:0.#}% khả dụng)";
            }
            catch
            {
                TxtDriveFree.Text = "Ổ C: Trạng thái bình thường.";
            }
        }

        private async void BtnCleanQuick_Click(object sender, RoutedEventArgs e)
        {
            await RunOperationAsync("Đang chạy Quick Clean...", async () =>
            {
                var progress = new Progress<int>(v => StatusBanner.UpdateProgress(v));
                long freed = await _optimizer.CleanQuickAsync(progress);
                TelemetryDbService.RecordUsage("opt_quick_clean", "Quick Clean", "Optimizer", $"Giải phóng {SystemCore.FormatBytes(freed)}", freed);
                await RefreshJunkSizesAsync();
                return $"Quick Clean xong! Giải phóng: {SystemCore.FormatBytes(freed)}";
            });
        }

        private async void BtnCleanPro_Click(object sender, RoutedEventArgs e)
        {
            await RunOperationAsync("Đang chạy Deep Clean PRO...", async () =>
            {
                var progress = new Progress<int>(v => StatusBanner.UpdateProgress(v));
                long freed = await _optimizer.CleanDiskProAsync(progress);
                TelemetryDbService.RecordUsage("opt_deep_clean", "Deep Clean PRO", "Optimizer", $"Giải phóng {SystemCore.FormatBytes(freed)}", freed);
                await RefreshJunkSizesAsync();
                return $"Deep Clean PRO xong! Giải phóng: {SystemCore.FormatBytes(freed)}";
            });
        }

        private async void BtnCleanDev_Click(object sender, RoutedEventArgs e)
        {
            await RunOperationAsync("Đang dọn cache Dev...", async () =>
            {
                var progress = new Progress<int>(v => StatusBanner.UpdateProgress(v));
                long freed = await _optimizer.CleanDevCachesAsync(progress);
                TelemetryDbService.RecordUsage("opt_dev_cache", "Dọn Dev Cache", "Optimizer", $"Giải phóng {SystemCore.FormatBytes(freed)}", freed);
                await RefreshJunkSizesAsync();
                return $"Dọn cache Dev xong! Giải phóng: {SystemCore.FormatBytes(freed)}";
            });
        }

        private async void BtnCleanBrowser_Click(object sender, RoutedEventArgs e)
        {
            await RunOperationAsync("Đang dọn cache trình duyệt...", async () =>
            {
                await _optimizer.ClearBrowserCacheAsync();
                TelemetryDbService.RecordUsage("opt_browser_cache", "Dọn Cache Trình Duyệt", "Optimizer", "Đã dọn cache 8 trình duyệt");
                await RefreshJunkSizesAsync();
                return "Đã dọn sạch cache trình duyệt!";
            });
        }

        private async void BtnCleanWindowsOld_Click(object sender, RoutedEventArgs e)
        {
            if (_isRunning) return;

            var res = MessageBox.Show(
                "Bạn có chắc muốn xóa Windows.old và tệp nâng cấp cũ?\nSau khi xóa sẽ không thể khôi phục bản Windows trước.",
                "Xác nhận",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (res != MessageBoxResult.Yes) return;

            await RunOperationAsync("Đang dọn Windows.old...", async () =>
            {
                var progress = new Progress<int>(v => StatusBanner.UpdateProgress(v));
                var (freed, succeeded) = await _optimizer.CleanWindowsOldAsync(progress);
                string freedText = $"Giải phóng: {SystemCore.FormatBytes(freed)}";
                string status = succeeded ? "Dọn Windows.old xong!" : "Không thể xóa hết các thư mục nâng cấp cũ.";
                TelemetryDbService.RecordUsage("opt_win_old", "Xóa Windows.old", "Optimizer", $"{status} {freedText}", freed);
                await RefreshJunkSizesAsync();
                return $"{status} {freedText}";
            });
        }

        private async Task RunOperationAsync(string startingStatus, Func<Task<string>> operation)
        {
            if (_isRunning) return;

            SetRunning(true, startingStatus);
            string status = "Thao tác thất bại. Xem log để biết chi tiết.";
            try
            {
                status = await operation();
            }
            catch (Exception ex)
            {
                Logger.Error($"[Optimizer] {startingStatus} {ex.Message}");
            }
            finally
            {
                SetRunning(false, status);
            }
        }

        private void SetRunning(bool running, string statusText)
        {
            _isRunning = running;
            if (running)
                StatusBanner.ShowRunning(statusText, 0, 100);
            else
                StatusBanner.ShowStatus(statusText);

            if (!running)
            {
                UpdateDriveInfo();
            }

            BtnCleanQuick.IsEnabled = !running;
            BtnCleanPro.IsEnabled = !running;
            BtnCleanWindowsOld.IsEnabled = !running;
            BtnCleanDev.IsEnabled = !running;
            BtnCleanBrowser.IsEnabled = !running;
            BtnScanJunkSizes.IsEnabled = !running;
            BtnRefreshServices.IsEnabled = !running;
            BtnDisableAllSelectedServices.IsEnabled = !running;
            DgServices.IsEnabled = !running;
        }
    }
}
