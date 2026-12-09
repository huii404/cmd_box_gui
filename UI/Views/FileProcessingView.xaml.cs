using System.Windows;
using System.Windows.Controls;

namespace CMD_BOX_GUI.UI.Views;

public partial class FileProcessingView : UserControl
{
    public FileProcessingView()
    {
        InitializeComponent();
        AttachHeaderActions(MediaTab, MediaTools.SharedActions);
        AttachHeaderActions(FileToolsTab, DocumentTools.SharedActions);
    }

    private static void AttachHeaderActions(TabItem tab, DockPanel actions)
    {
        ((Panel)actions.Parent).Children.Remove(actions);
        actions.Margin = new Thickness(0);
        tab.Tag = actions;
    }

    internal bool IsFileToolsSelected => FileToolsTab.IsSelected;

    internal void ImportMedia(string path)
    {
        ProcessingTabs.SelectedItem = MediaTab;
        MediaTools.ImportExternalFiles(new[] { path });
        MediaTools.ScrollToTop();
    }
}
