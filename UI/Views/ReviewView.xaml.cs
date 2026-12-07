using System.IO;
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
            ReviewDashboardData data;
            try
            {
                data = TelemetryDbService.GetDashboardData();
            }
            catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
            {
                TxtDbPath.Text = "Không thể đọc dữ liệu thống kê SQLite.";
                Logger.Error($"[Review SQL] {TxtDbPath.Text} {ex.Message}");
                return;
            }

            TxtTotalUses.Text = data.TotalUses.ToString("N0");
            TxtTotalFreed.Text = SystemCore.FormatBytes(data.TotalBytesFreed);
            TxtLastActivity.Text = data.LastActivityTime;
            TxtDbPath.Text = $"SQLite DB: {data.DatabasePath}";

            IcFeatureStats.ItemsSource = data.Features;
            TxtEmptyFeatures.Visibility = data.Features.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            DgRecentLogs.ItemsSource = data.RecentLogs;
            TxtLogCount.Text = $"{data.RecentLogs.Count} bản ghi";
            TxtEmptyLogs.Visibility = data.RecentLogs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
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
                TxtDbPath.Text = "Không thể đặt lại dữ liệu thống kê SQLite.";
                Logger.Error($"[Review SQL] {TxtDbPath.Text} {ex.Message}");
                return;
            }

            Logger.Info("[Review SQL] Đã đặt lại toàn bộ dữ liệu thống kê.");
            RefreshData();
        }
    }
}
