using System.Windows;

namespace CMD_BOX_GUI.UI.Dialogs;

public partial class EnhanceSettingsWindow : Window
{
    public bool UseDenoise => Denoise.IsChecked == true;
    public int ColorStrength => AutoColor.IsChecked == true ? 60 : 0;

    public EnhanceSettingsWindow(int color, bool denoise = false)
    {
        InitializeComponent();
        Denoise.IsChecked = denoise;
        AutoColor.IsChecked = color > 0;
    }

    private void Apply(object sender, RoutedEventArgs e) => DialogResult = true;
}
