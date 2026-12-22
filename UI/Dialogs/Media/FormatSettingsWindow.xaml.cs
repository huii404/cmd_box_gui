using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace CMD_BOX_GUI.UI.Dialogs
{
    public partial class FormatSettingsWindow : Window
    {
        public bool IsAutoMode { get; private set; }
        public string ImageFormat { get; private set; }
        public string VideoFormat { get; private set; }
        public int QualityIndex { get; private set; }

        public FormatSettingsWindow(bool isAutoMode, string imageFormat, string videoFormat, int qualityIndex)
        {
            InitializeComponent();

            IsAutoMode = isAutoMode;
            ImageFormat = imageFormat;
            VideoFormat = videoFormat;
            QualityIndex = Math.Clamp(qualityIndex, 0, 2);

            RbAuto.IsChecked = IsAutoMode;
            RbCustom.IsChecked = !IsAutoMode;
            SelectByTag(CmbImage, ImageFormat);
            SelectByTag(CmbVideo, VideoFormat);
            CmbQuality.SelectedIndex = QualityIndex;
            UpdatePanelState();
        }

        private void Mode_Changed(object sender, RoutedEventArgs e) => UpdatePanelState();

        private void UpdatePanelState()
        {
            if (PnlCustom == null) return;
            bool isCustom = RbCustom?.IsChecked == true;
            PnlCustom.IsEnabled = isCustom;
            PnlCustom.Opacity = isCustom ? 1.0 : 0.6;
        }

        private void Reset_Click(object sender, RoutedEventArgs e)
        {
            RbAuto.IsChecked = true;
            CmbImage.SelectedIndex = 0;
            CmbVideo.SelectedIndex = 0;
            CmbQuality.SelectedIndex = 0;
            UpdatePanelState();
        }

        private void Apply_Click(object sender, RoutedEventArgs e)
        {
            IsAutoMode = RbAuto.IsChecked == true;
            ImageFormat = (CmbImage.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "auto";
            VideoFormat = (CmbVideo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? ".mp4";
            QualityIndex = Math.Max(0, CmbQuality.SelectedIndex);
            DialogResult = true;
        }

        private static void SelectByTag(ComboBox combo, string tag)
        {
            foreach (var item in combo.Items.OfType<ComboBoxItem>())
            {
                if (string.Equals(item.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase))
                {
                    combo.SelectedItem = item;
                    return;
                }
            }
            if (combo.Items.Count > 0) combo.SelectedIndex = 0;
        }
    }
}
