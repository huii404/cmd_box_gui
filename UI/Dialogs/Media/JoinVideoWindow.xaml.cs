using CMD_BOX_GUI.Core;
using CMD_BOX_GUI.Services;
using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace CMD_BOX_GUI.UI.Dialogs;

public partial class JoinVideoWindow : Window
{
    private readonly MediaService _media;
    private readonly string _filter;
    internal List<string> Files { get; }
    private CancellationTokenSource? _preview;

    internal JoinVideoWindow(MediaService media, IEnumerable<string> files, string filter)
    {
        InitializeComponent();
        _media = media;
        _filter = filter;
        Files = [.. files];
        FileListOrder.Attach(Queue, Files, Up, Down, Remove, RefreshList);
        Closed += (_, _) => _preview?.Cancel();
        Loaded += (_, _) => RefreshList(0);
    }

    private void RefreshList(int selected)
    {
        Queue.Items.Clear();
        for (int i = 0; i < Files.Count; i++)
            Queue.Items.Add(new ListBoxItem
            {
                ToolTip = Files[i],
                Content = new TextBlock { Text = $"{i + 1:D2}   {Path.GetFileName(Files[i])}",
                    TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(6, 8, 6, 8) }
            });
        Queue.SelectedIndex = Math.Min(selected, Files.Count - 1);
        if (Queue.SelectedItem != null) Queue.ScrollIntoView(Queue.SelectedItem);
        Summary.Text = $"{Files.Count} video → 1 tệp";
        Run.IsEnabled = Files.Count >= 2;
        Remove.IsEnabled = Files.Count > 0;
        if (Files.Count == 0) Note.Text = "Thêm ít nhất hai video";
    }

    private async void SelectFile(object sender, SelectionChangedEventArgs e)
    {
        int i = Queue.SelectedIndex;
        Up.IsEnabled = i > 0;
        Down.IsEnabled = i >= 0 && i < Files.Count - 1;
        _preview?.Cancel();
        Frame.Source = null;
        if (i < 0) return;
        using var request = new CancellationTokenSource();
        _preview = request;
        Note.Text = "Đang đọc video…";
        try
        {
            string path = Files[i];
            await Task.Delay(120, request.Token);
            var image = await _media.ReadTrimFrameAsync(path, 0, request.Token);
            if (request.IsCancellationRequested) return;
            Frame.Source = image;
            Note.Text = image == null ? "Không có ảnh xem trước" : "";
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (request.IsCancellationRequested) return;
            Note.Text = "Không có ảnh xem trước";
            Logger.Warning($"[Nối video] {ex.Message}");
        }
        finally { if (_preview == request) _preview = null; }
    }

    private void AddFiles(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog { Filter = _filter, Multiselect = true };
        if (picker.ShowDialog(this) != true) return;
        int start = Files.Count;
        Files.AddRange(picker.FileNames.Where(MediaService.IsVideoFile).Except(Files, StringComparer.OrdinalIgnoreCase));
        if (Files.Count > start) RefreshList(start);
    }

    private void Confirm(object sender, RoutedEventArgs e) => DialogResult = true;
}
