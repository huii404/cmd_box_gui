using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using CMD_BOX_GUI.Core;
using CMD_BOX_GUI.Services;
using Microsoft.Data.Sqlite;

namespace CMD_BOX_GUI.UI.Views
{
    public partial class ReviewView : UserControl
    {
        public ReviewView()
        {
            InitializeComponent();
        }

        private void ReviewView_Loaded(object sender, RoutedEventArgs e)
        {
            RefreshData();
        }

        private void TabReview_Click(object sender, RoutedEventArgs e)
        {
            if (PnlReviewOverview == null || PnlReviewHistory == null) return;

            PnlReviewOverview.Visibility = TabReviewOverview.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            PnlReviewHistory.Visibility = TabReviewHistory.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        }

        public void RefreshData()
        {
            string userName = string.IsNullOrWhiteSpace(Environment.UserName) ? "CMD User" : Environment.UserName;
            string machineName = string.IsNullOrWhiteSpace(Environment.MachineName) ? "localhost" : Environment.MachineName;

            TxtProfileName.Text = userName;
            TxtProfileHandle.Text = $"@{machineName.ToLowerInvariant()}";
            TxtMachineInfo.Text = machineName;

            var appVer = Assembly.GetExecutingAssembly().GetName().Version;
            TxtAppVersion.Text = appVer != null ? $"v{appVer.Major}.{appVer.Minor}.{appVer.Build}" : "v1.2.2";

            ReviewDashboardData data;
            try
            {
                data = TelemetryDbService.GetDashboardData();
            }
            catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
            {
                TxtDbPath.Text = "Lỗi đọc SQLite";
                TxtDbPath.ToolTip = ex.Message;
                Logger.Error($"[Review SQL] Không thể đọc dữ liệu thống kê SQLite. {ex.Message}");
                return;
            }

            TxtTotalUses.Text = data.TotalUses.ToString("N0");
            TxtTotalFreed.Text = SystemCore.FormatBytes(data.TotalBytesFreed);
            TxtLastActivity.Text = data.LastActivityTime;

            TxtDbPath.Text = Path.GetFileName(data.DatabasePath);
            TxtDbPath.ToolTip = data.DatabasePath;

            UpdateProfileRank(data.TotalUses, data.TotalBytesFreed, data.Features.Count > 0 ? data.TopFeatureName : null);

            IcFeatureStats.ItemsSource = data.Features;
            TxtFeatureCount.Text = $"{data.Features.Count} tính năng";
            TxtEmptyFeatures.Visibility = data.Features.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            IcRecentLogs.ItemsSource = data.RecentLogs;
            TxtLogCount.Text = $"{data.RecentLogs.Count} hoạt động";
            TxtEmptyLogs.Visibility = data.RecentLogs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void UpdateProfileRank(int totalUses, long bytesFreed, string? topFeature)
        {
            (string badge, string avatar, string levelTitle, int nextTarget, string bio) = totalUses switch
            {
                >= 100 => ("👑 Chúa Tể CMD", "🧙‍♂️", "Cấp 4 • Huyền Thoại Hệ Thống", 250,
                    $"Đã luyện thành thạo {totalUses:N0} chiêu thức. Máy chạy mượt như lụa!"),
                >= 30 => ("⚡ Pháp Sư Windows", "⚡", "Cấp 3 • Pháp Sư Hệ Thống", 100,
                    topFeature != null
                        ? $"Fan cứng của \"{topFeature}\" • Đam mê tối ưu Windows ✨"
                        : "Đam mê tối ưu Windows & dọn dẹp hệ thống ✨"),
                >= 10 => ("🔧 Thợ Máy Chăm Chỉ", "🛠️", "Cấp 2 • Thợ Máy Hệ Thống", 30,
                    $"Đã giải phóng {SystemCore.FormatBytes(bytesFreed)} rác và vẫn đang tiếp tục!"),
                _ => ("🌱 Tân Binh Hệ Thống", "🧑‍💻", "Cấp 1 • Tân Binh", 10,
                    "Đam mê dọn rác, tối ưu Windows & bấm nút cho đỡ buồn tay ✨")
            };

            TxtRankBadge.Text = badge;
            TxtAvatarEmoji.Text = avatar;
            TxtLevelTitle.Text = levelTitle;
            TxtProfileBio.Text = bio;

            double progress = Math.Min(100.0, Math.Round((double)totalUses / nextTarget * 100.0, 1));
            PbLevelProgress.Value = progress;
            int remaining = Math.Max(0, nextTarget - totalUses);
            TxtLevelHint.Text = remaining == 0
                ? "Đã chạm mốc tối đa hiện tại!"
                : $"Còn {remaining} lượt chạy nữa để lên cấp tiếp theo";
        }

        private void BtnRefresh_Click(object sender, RoutedEventArgs e)
        {
            RefreshData();
        }

        private void BtnResetStats_Click(object sender, RoutedEventArgs e)
        {
            var confirm = MessageBox.Show(
                "Bạn có chắc muốn xóa toàn bộ dữ liệu thống kê sử dụng trong SQLite?",
                "Xác nhận đặt lại",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (confirm != MessageBoxResult.Yes) return;

            try
            {
                TelemetryDbService.ClearAllStats();
            }
            catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
            {
                TxtDbPath.Text = "Lỗi đặt lại SQLite";
                Logger.Error($"[Review SQL] Không thể đặt lại dữ liệu thống kê SQLite. {ex.Message}");
                return;
            }

            Logger.Info("[Review SQL] Đã đặt lại toàn bộ dữ liệu thống kê.");
            RefreshData();
        }
    }
}
