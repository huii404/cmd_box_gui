using CMD_BOX_GUI.Core;
using CMD_BOX_GUI.Services;
using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace CMD_BOX_GUI.UI.Dialogs;

public partial class JoinVideoWindow : Window
{
    private readonly MediaService _media;
    private readonly string _filter;
    internal List<string> Files { get; }
    private CancellationTokenSource? _preview;
    private Point _origin;
    private ListBoxItem? _dragged;

    internal JoinVideoWindow(MediaService media, IEnumerable<string> files, string filter)
    {
        InitializeComponent();
        _media = media;
        _filter = filter;
        Files = [.. files];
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
        Files.AddRange(picker.FileNames.Where(MediaService.IsVideoFile).Except(Files, StringComparer.OrdinalIgnoreCase).ToArray());
        if (Files.Count > start) RefreshList(start);
    }

    private void ChangeOrder(int from, int to)
    {
        if (from < 0 || to < 0 || to >= Files.Count || from == to) return;
        string file = Files[from];
        Files.RemoveAt(from);
        Files.Insert(to, file);
        RefreshList(to);
    }

    private void MoveUp(object sender, RoutedEventArgs e) => ChangeOrder(Queue.SelectedIndex, Queue.SelectedIndex - 1);
    private void MoveDown(object sender, RoutedEventArgs e) => ChangeOrder(Queue.SelectedIndex, Queue.SelectedIndex + 1);
    private void RemoveFile(object sender, RoutedEventArgs e)
    {
        int i = Queue.SelectedIndex;
        if (i < 0) return;
        Files.RemoveAt(i);
        RefreshList(i);
    }

    private void BeginDrag(object sender, MouseButtonEventArgs e)
    {
        _origin = e.GetPosition(Queue);
        _dragged = ItemsControl.ContainerFromElement(Queue, e.OriginalSource as DependencyObject) as ListBoxItem;
    }

    private void DragFile(object sender, MouseEventArgs e)
    {
        if (_dragged == null || e.LeftButton != MouseButtonState.Pressed ||
            Math.Abs(e.GetPosition(Queue).Y - _origin.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        var item = _dragged;
        _dragged = null;
        DragDrop.DoDragDrop(Queue, item, DragDropEffects.Move);
    }

    private void DropFile(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(typeof(ListBoxItem)) is not ListBoxItem item) return;
        var target = ItemsControl.ContainerFromElement(Queue, e.OriginalSource as DependencyObject);
        ChangeOrder(Queue.Items.IndexOf(item), target == null ? Files.Count - 1 : Queue.Items.IndexOf(target));
    }

    private void Confirm(object sender, RoutedEventArgs e) => DialogResult = true;
}
