using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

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
    private StackPanel? _headerActionButtons;
    private Button? _btnRunActiveCard;
    private Button? _btnStopBatch;
    private Button? _btnClearActiveCard;
    private bool _settingsLoaded;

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
        SettingsTab.IsSelected ? null : (IsFileToolsSelected ? DocumentTools : MediaTools);

    private void EnsureHeaderButtons()
    {
        if (_btnRunActiveCard != null) return;
        ProcessingTabs.ApplyTemplate();
        _headerActionButtons = ProcessingTabs.Template.FindName("HeaderActionButtons", ProcessingTabs) as StackPanel;
        _btnRunActiveCard = ProcessingTabs.Template.FindName("BtnRunActiveCard", ProcessingTabs) as Button;
        _btnStopBatch = ProcessingTabs.Template.FindName("BtnStopBatch", ProcessingTabs) as Button;
        _btnClearActiveCard = ProcessingTabs.Template.FindName("BtnClearActiveCard", ProcessingTabs) as Button;
    }

    private void SyncHeaderActions()
    {
        EnsureHeaderButtons();
        var tab = ActiveTab;
        if (_headerActionButtons != null)
            _headerActionButtons.Visibility = tab == null ? Visibility.Collapsed : Visibility.Visible;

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
        if (!ReferenceEquals(e.Source, ProcessingTabs)) return;
        SyncHeaderActions();
        if (SettingsTab.IsSelected && !_settingsLoaded)
        {
            _settingsLoaded = true;
            _ = RefreshFfmpegStatusAsync(false);
            _ = RefreshDocumentEngineStatusAsync(false);
        }
    }

    private async void BtnRunActiveCard_Click(object sender, RoutedEventArgs e)
    {
        if (ActiveTab is { } tab) await tab.RunActiveCardAsync();
    }

    private void BtnStopBatch_Click(object sender, RoutedEventArgs e) => ActiveTab?.StopBatch();

    private void BtnClearActiveCard_Click(object sender, RoutedEventArgs e) => ActiveTab?.ClearActiveCard();

    private void BtnOpenLastOutput_Click(object sender, RoutedEventArgs e) => ActiveTab?.OpenLastOutput();

    private async void BtnRefreshFfmpeg_Click(object sender, RoutedEventArgs e) => await RefreshFfmpegStatusAsync(true);

    private async void BtnBrowseFfmpeg_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Chọn tệp ffmpeg.exe",
            Filter = "FFmpeg Executable (ffmpeg.exe)|ffmpeg.exe|All Files (*.*)|*.*"
        };

        if (dlg.ShowDialog() == true && File.Exists(dlg.FileName))
        {
            MediaTools.Service.SetManualFfmpegPath(dlg.FileName);
            await RefreshFfmpegStatusAsync(true);
        }
    }

    private async Task RefreshFfmpegStatusAsync(bool force)
    {
        var status = await MediaTools.Service.GetFFmpegStatusAsync(force);
        TxtFfmpegPathInfo.Text = status.isAvailable
            ? $"Đang sử dụng: {status.path}"
            : "Không tìm thấy ffmpeg.exe trong PATH hoặc thư mục ứng dụng. Nhấn nút bên cạnh để chỉ định thủ công.";
    }

    private async void BtnRefreshEngine_Click(object sender, RoutedEventArgs e) => await RefreshDocumentEngineStatusAsync(true);

    private async void BtnBrowseLibreOffice_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Chọn tệp soffice.exe (LibreOffice)",
            Filter = "LibreOffice (soffice.exe)|soffice.exe|All Files (*.*)|*.*"
        };

        if (dlg.ShowDialog() == true && File.Exists(dlg.FileName))
        {
            DocumentTools.Service.SetManualLibreOfficePath(dlg.FileName);
            await RefreshDocumentEngineStatusAsync(true);
        }
    }

    private async Task RefreshDocumentEngineStatusAsync(bool force)
    {
        var status = await DocumentTools.Service.GetEngineStatusAsync(force);
        TxtWordEngineInfo.Text = status.IsWordAvailable
            ? "Microsoft Word (COM): Sẵn sàng ✓"
            : "Microsoft Word (COM): Chưa cài đặt";

        TxtLibreOfficePathInfo.Text = status.IsLibreOfficeAvailable
            ? $"LibreOffice (soffice.exe): Sẵn sàng ✓ ({status.LibreOfficePath})"
            : "LibreOffice (soffice.exe): Không tìm thấy trong PATH hoặc Program Files.";
    }

    internal bool IsFileToolsSelected => FileToolsTab.IsSelected;

    internal void ImportMedia(string path)
    {
        ProcessingTabs.SelectedItem = MediaTab;
        MediaTools.ImportExternalFiles(new[] { path });
        MediaTools.ScrollToTop();
    }
}
