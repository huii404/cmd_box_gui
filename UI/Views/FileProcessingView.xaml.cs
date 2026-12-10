using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace CMD_BOX_GUI.UI.Views;

internal interface IFileProcessingTab
{
    string RunButtonText { get; }
    string RunButtonToolTip { get; }
    bool IsBusy { get; }
    bool IsStopping { get; }
    event Action? ActionStateChanged;
    Task RunActiveCardAsync();
    void StopBatch();
    void ClearActiveCard();
    void OpenLastOutput();
}

public partial class FileProcessingView : UserControl
{
    private Button? _btnRunActiveCard;
    private Button? _btnStopBatch;
    private Button? _btnClearActiveCard;

    public FileProcessingView()
    {
        InitializeComponent();
        MediaTools.ActionStateChanged += SyncHeaderActions;
        DocumentTools.ActionStateChanged += SyncHeaderActions;
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        SyncHeaderActions();
    }

    private IFileProcessingTab? ActiveTab =>
        IsFileToolsSelected ? DocumentTools : MediaTools;

    private void EnsureHeaderButtons()
    {
        if (_btnRunActiveCard != null) return;
        ProcessingTabs.ApplyTemplate();
        _btnRunActiveCard = ProcessingTabs.Template.FindName("BtnRunActiveCard", ProcessingTabs) as Button;
        _btnStopBatch = ProcessingTabs.Template.FindName("BtnStopBatch", ProcessingTabs) as Button;
        _btnClearActiveCard = ProcessingTabs.Template.FindName("BtnClearActiveCard", ProcessingTabs) as Button;
    }

    private void SyncHeaderActions()
    {
        EnsureHeaderButtons();
        var tab = ActiveTab;
        if (tab == null || _btnRunActiveCard == null || _btnStopBatch == null || _btnClearActiveCard == null) return;

        _btnRunActiveCard.Content = tab.RunButtonText;
        _btnRunActiveCard.ToolTip = tab.RunButtonToolTip;
        _btnRunActiveCard.Visibility = tab.IsBusy ? Visibility.Collapsed : Visibility.Visible;
        _btnStopBatch.Visibility = tab.IsBusy ? Visibility.Visible : Visibility.Collapsed;
        _btnStopBatch.IsEnabled = tab.IsBusy && !tab.IsStopping;
        _btnClearActiveCard.IsEnabled = !tab.IsBusy;
    }

    private void ProcessingTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ReferenceEquals(e.Source, ProcessingTabs))
            SyncHeaderActions();
    }

    private async void BtnRunActiveCard_Click(object sender, RoutedEventArgs e)
    {
        if (ActiveTab is { } tab) await tab.RunActiveCardAsync();
    }

    private void BtnStopBatch_Click(object sender, RoutedEventArgs e) => ActiveTab?.StopBatch();

    private void BtnClearActiveCard_Click(object sender, RoutedEventArgs e) => ActiveTab?.ClearActiveCard();

    private void BtnOpenLastOutput_Click(object sender, RoutedEventArgs e) => ActiveTab?.OpenLastOutput();

    internal bool IsFileToolsSelected => FileToolsTab.IsSelected;

    internal void ImportMedia(string path)
    {
        ProcessingTabs.SelectedItem = MediaTab;
        MediaTools.ImportExternalFiles(new[] { path });
        MediaTools.ScrollToTop();
    }
}
