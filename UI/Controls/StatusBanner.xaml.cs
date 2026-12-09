using System.Windows;
using System.Windows.Controls;

namespace CMD_BOX_GUI.UI.Controls
{
    public partial class StatusBanner : UserControl
    {
        public StatusBanner()
        {
            InitializeComponent();
        }

        public void ShowRunning(string statusText, double value = 0, double maximum = 100, bool isIndeterminate = false)
        {
            Visibility = Visibility.Visible;
            BtnDismiss.Visibility = Visibility.Collapsed;
            PbProgress.Visibility = Visibility.Visible;
            PbProgress.IsIndeterminate = isIndeterminate;
            PbProgress.Maximum = maximum <= 0 ? 100 : maximum;
            PbProgress.Value = value;
            TxtStatus.Text = statusText;
        }

        public void UpdateProgress(double value, string? statusText = null)
        {
            PbProgress.Value = value;
            if (statusText != null)
            {
                TxtStatus.Text = statusText;
            }
        }

        public void ShowStatus(string statusText)
        {
            Visibility = Visibility.Visible;
            PbProgress.Visibility = Visibility.Collapsed;
            PbProgress.IsIndeterminate = false;
            BtnDismiss.Visibility = Visibility.Visible;
            TxtStatus.Text = statusText;
        }

        public void SetRightStatus(string text, string? colorResourceKey = null)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                TxtRightStatus.Visibility = Visibility.Collapsed;
                return;
            }

            TxtRightStatus.Text = text;
            TxtRightStatus.Visibility = Visibility.Visible;
            if (!string.IsNullOrWhiteSpace(colorResourceKey))
            {
                TxtRightStatus.SetResourceReference(TextBlock.ForegroundProperty, colorResourceKey);
            }
            else
            {
                TxtRightStatus.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
            }
        }

        private void BtnDismiss_Click(object sender, RoutedEventArgs e)
        {
            Visibility = Visibility.Collapsed;
        }
    }
}
