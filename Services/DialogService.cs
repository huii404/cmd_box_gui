using System.Windows;

namespace CMD_BOX_GUI.Services;

internal static class DialogService
{
    internal static bool Show(DependencyObject source, Window dialog)
    {
        dialog.Owner = Window.GetWindow(source);
        return dialog.ShowDialog() == true;
    }
}
