using System.Windows;

namespace CMD_BOX_GUI.UI.Dialogs;

public partial class EnhanceSettingsWindow : Window
{
    public bool UseDenoise => Denoise.IsChecked == true;
    public bool AutoColorEnabled => AutoColor.IsChecked == true;

    public EnhanceSettingsWindow(bool autoColor, bool denoise = false)
    {
        InitializeComponent();
        Denoise.IsChecked = denoise;
        AutoColor.IsChecked = autoColor;
    }

    private void Apply(object sender, RoutedEventArgs e) => DialogResult = true;
}
