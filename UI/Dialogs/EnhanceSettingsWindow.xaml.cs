using System.Windows;

namespace CMD_BOX_GUI.UI.Dialogs;

public partial class EnhanceSettingsWindow : Window
{
    public bool UseDenoise => Denoise.IsChecked == true;
    public int ColorStrength => (int)Strength.Value;

    public EnhanceSettingsWindow(int color, bool denoise = false)
    {
        InitializeComponent();
        Denoise.IsChecked = denoise;
        Strength.Value = color > 0 ? color : 60;
        AutoColor.IsChecked = color > 0;
    }

    private void Apply(object sender, RoutedEventArgs e) => DialogResult = true;
}
