using System;
using System.Diagnostics;
using System.IO;
using CMD_BOX_GUI.Core;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace CMD_BOX_GUI.UI.Views;

internal interface IProcessingActions
{
    string RunButtonText { get; }
    string RunButtonToolTip { get; }
    bool IsBusy { get; }
    bool IsStopping { get; }
    Task RunActiveCardAsync();
    void StopBatch();
    void ClearActiveCard();
    string OutputDirectory { get; }
}

public partial class ProcessingActions : UserControl
{
    private IProcessingActions? _owner;

    public ProcessingActions() => InitializeComponent();

    internal void Attach(IProcessingActions owner)
    {
        _owner = owner;
        Refresh();
    }

    internal void Refresh()
    {
        if (_owner is not { } owner) return;
        RunButton.Content = owner.RunButtonText;
        RunButton.ToolTip = owner.RunButtonToolTip;
        RunButton.Visibility = owner.IsBusy ? Visibility.Collapsed : Visibility.Visible;
        StopButton.Visibility = owner.IsBusy ? Visibility.Visible : Visibility.Collapsed;
        StopButton.IsEnabled = !owner.IsStopping;
        ClearButton.IsEnabled = !owner.IsBusy;
    }

    private async void Run_Click(object sender, RoutedEventArgs e)
    {
        if (_owner != null) await _owner.RunActiveCardAsync();
    }

    private void Stop_Click(object sender, RoutedEventArgs e) => _owner?.StopBatch();
    private void Clear_Click(object sender, RoutedEventArgs e) => _owner?.ClearActiveCard();
    private void Open_Click(object sender, RoutedEventArgs e)
    {
        if (_owner is null) return;
        string target = _owner.OutputDirectory;
        if (!Directory.Exists(target))
        {
            MessageBox.Show("Không tìm thấy thư mục xuất.", "Thông báo", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Logger.Error($"Không mở được thư mục xuất: {ex.Message}");
        }
    }
}
