using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using CMD_BOX_GUI.Core;
using CMD_BOX_GUI.Services;

namespace CMD_BOX_GUI.UI.Views
{
    public partial class UtilitiesView : UserControl
    {
        private readonly UtilityService _utility = new();

        private int SpamDelayMs =>
            int.TryParse(TxtSpamDelay.Text, out int delay) && delay >= 0 ? delay : 200;

        public UtilitiesView()
        {
            InitializeComponent();
        }

        private async void BtnGetCurrentMousePos_Click(object sender, RoutedEventArgs e)
        {
            BtnGetCurrentMousePos.IsEnabled = false;
            for (int i = 3; i > 0; i--)
            {
                BtnGetCurrentMousePos.Content = $"Lấy vị trí trong {i}s...";
                await Task.Delay(1000);
            }

            if (NativeMethods.GetCursorPos(out var p))
            {
                TxtClickX.Text = p.X.ToString();
                TxtClickY.Text = p.Y.ToString();
                Logger.Success($"[AutoClick] Tọa độ đã lưu: ({p.X}, {p.Y})");
            }
            BtnGetCurrentMousePos.Content = "📍 Lấy Tọa Độ (3s)";
            BtnGetCurrentMousePos.IsEnabled = true;
        }

        private async void BtnStartAutoClick_Click(object sender, RoutedEventArgs e)
        {
            if (!int.TryParse(TxtClickX.Text, out int x) || !int.TryParse(TxtClickY.Text, out int y)) return;
            if (!int.TryParse(TxtClickCount.Text, out int count) || count <= 0) count = 100;
            if (!int.TryParse(TxtClickDelay.Text, out int delay) || delay < 0) delay = 100;

            BtnStartAutoClick.IsEnabled = false;
            try
            {
                TelemetryDbService.RecordUsage("util_autoclick", "Auto Clicker", "Tiện Ích", $"({x}, {y}) × {count} lần");
                await _utility.StartAutoClickAsync(x, y, count, delay);
            }
            finally { BtnStartAutoClick.IsEnabled = true; }
        }

        private void BtnStopAutoClick_Click(object sender, RoutedEventArgs e)
        {
            _utility.StopAutoClick();
        }

        private async void BtnStartSpam_Click(object sender, RoutedEventArgs e)
        {
            string content = TxtSpamContent.Text;
            if (string.IsNullOrEmpty(content)) return;
            if (!int.TryParse(TxtSpamCount.Text, out int count) || count <= 0) count = 10;
            int delay = SpamDelayMs;

            BtnStartSpam.IsEnabled = false;
            try
            {
                TelemetryDbService.RecordUsage("util_spam_text", "Gửi Lặp Văn Bản", "Tiện Ích", $"{count} lần");
                await _utility.SpamTextAsync(content, count, delay);
            }
            finally { BtnStartSpam.IsEnabled = true; }
        }

        private void BtnStopSpam_Click(object sender, RoutedEventArgs e) => _utility.StopSpamText();

        private async void BtnAutoPasteLines_Click(object sender, RoutedEventArgs e)
        {
            string content = TxtSpamContent.Text;
            if (string.IsNullOrEmpty(content)) return;

            BtnAutoPasteLines.IsEnabled = false;
            try
            {
                TelemetryDbService.RecordUsage("util_auto_paste", "Dán Từng Dòng", "Tiện Ích", "Dán nhiều dòng");
                await _utility.AutoPasteMultiLinesAsync(content, SpamDelayMs);
            }
            finally { BtnAutoPasteLines.IsEnabled = true; }
        }
    }
}
