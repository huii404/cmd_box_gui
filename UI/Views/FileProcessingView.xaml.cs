using System.Windows.Controls;

namespace CMD_BOX_GUI.UI.Views;

public partial class FileProcessingView : UserControl
{
    public FileProcessingView() => InitializeComponent();

    internal bool IsFileToolsSelected => FileToolsTab.IsSelected;

    internal void ImportMedia(string path)
    {
        ProcessingTabs.SelectedItem = MediaTab;
        MediaTools.ImportExternalFiles(new[] { path });
        MediaScrollViewer.ScrollToTop();
    }
}
