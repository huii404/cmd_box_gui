using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using CMD_BOX_GUI.Core;
using CMD_BOX_GUI.Services;
using Microsoft.Data.Sqlite;

namespace CMD_BOX_GUI.UI.Views
{
    public partial class ProfileView : UserControl
    {
        public ProfileView()
        {
            InitializeComponent();
            Unloaded += (_, _) =>
            {
                _refreshVersion++;
                _check?.Cancel();
            };
        }

        private AppUpdateService.Release? _release;
        private DateTime _lastCheck;
        private CancellationTokenSource? _download;
        private CancellationTokenSource? _check;
        private bool _installed;

        private async void ProfileView_Loaded(object sender, RoutedEventArgs e)
        {
            var refresh = RefreshDataAsync();
            TxtVersion.Text = $"v{AppUpdateService.Current}";
            if (DateTime.UtcNow - _lastCheck >= TimeSpan.FromHours(1))
                await CheckForUpdateAsync();
            await refresh;
        }

        private async void Check_Click(object sender, RoutedEventArgs e) => await CheckForUpdateAsync();

        private async Task CheckForUpdateAsync()
        {
            if (!BtnCheck.IsEnabled || _installed) return;
            BtnCheck.IsEnabled = false;
            BtnInstall.Visibility = Visibility.Collapsed;
            TxtUpdateStatus.Text = "Đang kiểm tra GitHub…";
            using var check = _check = new CancellationTokenSource();
            _lastCheck = DateTime.UtcNow;
            try
            {
                _release = await AppUpdateService.CheckAsync(check.Token);
                if (_release == null) TxtUpdateStatus.Text = "Chưa tìm thấy bản phát hành.";
                else if (_release.Version <= AppUpdateService.Current)
                    TxtUpdateStatus.Text = $"Không có bản mới hơn · GitHub v{_release.Version}";
                else
                {
                    bool install = AppUpdateService.CanInstall && _release.Digest != null;
                    TxtUpdateStatus.Text = $"Có bản mới v{_release.Version}" +
                        (install ? $" · {SystemCore.FormatBytes(_release.Size)}" : " · Tải thủ công từ GitHub");
                    BtnInstall.Content = install ? "Tải và cập nhật" : "Mở trang tải";
                    BtnInstall.Visibility = Visibility.Visible;
                }
            }
            catch (OperationCanceledException) when (check.IsCancellationRequested)
            {
                _lastCheck = default;
                TxtUpdateStatus.Text = "Đã dừng kiểm tra.";
            }
            catch (Exception ex)
            {
                TxtUpdateStatus.Text = "Không kiểm tra được. Thử lại sau.";
                Logger.Warning($"[Update] {ex.Message}");
            }
            finally { _check = null; BtnCheck.IsEnabled = true; }
        }

        private void Release_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                    _release?.Page ?? AppUpdateService.ReleasesPage) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Logger.Warning($"[Update] {ex.Message}");
                TxtUpdateStatus.Text = "Không mở được trình duyệt.";
            }
        }

        private async void Install_Click(object sender, RoutedEventArgs e)
        {
            if (_download != null) { _download.Cancel(); return; }
            if (_release is not { } release || _installed) return;
            if (!AppUpdateService.CanInstall || release.Digest == null)
            {
                Release_Click(sender, e);
                return;
            }
            if (MessageBox.Show(Window.GetWindow(this),
                $"Tải v{release.Version} từ GitHub và thay tệp ứng dụng?\nBản cũ sẽ được sao lưu bên cạnh ứng dụng. Mở lại ứng dụng để dùng bản mới.",
                "Cập nhật ứng dụng", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;

            using var download = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            _download = download;
            BtnCheck.IsEnabled = false;
            BtnInstall.Content = "Hủy tải";
            UpdateProgress.Value = 0;
            UpdateProgress.Visibility = Visibility.Visible;
            TxtUpdateStatus.Text = $"Đang tải v{release.Version}…";
            try
            {
                var progress = new Progress<int>(value =>
                {
                    if (_download != download) return;
                    UpdateProgress.Value = value;
                    if (value == 100) TxtUpdateStatus.Text = "Đang kiểm tra gói cập nhật…";
                });
                await Task.Run(() => AppUpdateService.InstallAsync(release, progress, download.Token));
                _installed = true;
                BtnInstall.Visibility = Visibility.Collapsed;
                TxtUpdateStatus.Text = $"Đã cài v{release.Version}. Hãy mở lại ứng dụng.";
            }
            catch (OperationCanceledException) { TxtUpdateStatus.Text = "Đã hủy hoặc hết thời gian tải."; }
            catch (Exception ex)
            {
                Logger.Warning($"[Update] {ex.Message}");
                TxtUpdateStatus.Text = "Cập nhật thất bại. Xem log hoặc tải từ GitHub.";
            }
            finally
            {
                _download = null;
                BtnCheck.IsEnabled = !_installed;
                BtnInstall.Content = "Thử lại";
                UpdateProgress.Visibility = Visibility.Collapsed;
            }
        }

        private int _refreshVersion;

        private async Task RefreshDataAsync()
        {
            int version = ++_refreshVersion;
            string userName = string.IsNullOrWhiteSpace(Environment.UserName) ? "CMD User" : Environment.UserName;
            string machineName = string.IsNullOrWhiteSpace(Environment.MachineName) ? "localhost" : Environment.MachineName;

            TxtProfileName.Text = userName;
            TxtProfileHandle.Text = $"@{machineName.ToLowerInvariant()}";

            ReviewDashboardData data;
            try
            {
                data = await TelemetryDbService.GetDashboardDataAsync();
                if (version != _refreshVersion || !IsLoaded) return;
            }
            catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
            {
                Logger.Error($"[Review SQL] Không thể đọc dữ liệu thống kê SQLite. {ex.Message}");
                return;
            }

            TxtTotalUses.Text = data.TotalUses.ToString("N0");
            TxtTotalFreed.Text = SystemCore.FormatBytes(data.TotalBytesFreed);

            IcRecentLogs.ItemsSource = data.RecentLogs;
            TxtEmptyLogs.Visibility = data.RecentLogs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }


        private async void BtnRefresh_Click(object sender, RoutedEventArgs e) => await RefreshDataAsync();

        private async void BtnResetStats_Click(object sender, RoutedEventArgs e)
        {
            var confirm = MessageBox.Show(
                "Bạn có chắc muốn xóa toàn bộ dữ liệu thống kê sử dụng trong SQLite?",
                "Xác nhận đặt lại",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (confirm != MessageBoxResult.Yes) return;

            try
            {
                await TelemetryDbService.ClearAllStatsAsync();
            }
            catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
            {
                Logger.Error($"[Review SQL] Không thể đặt lại dữ liệu thống kê SQLite. {ex.Message}");
                return;
            }

            Logger.Info("[Review SQL] Đã đặt lại toàn bộ dữ liệu thống kê.");
            if (IsLoaded) await RefreshDataAsync();
        }
    }
}
