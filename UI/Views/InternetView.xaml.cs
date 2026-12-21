using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CMD_BOX_GUI.Core;
using CMD_BOX_GUI.Services;
using Microsoft.Win32;

namespace CMD_BOX_GUI.UI.Views;

public partial class InternetView : UserControl
{
    private const string Tip = "Chọn nơi lưu khi thêm tệp. Số kết nối thực tế tùy kích thước tệp và máy chủ.";
    private readonly SemaphoreSlim _slot = new(1);
    private readonly HashSet<string> _pending = new(StringComparer.OrdinalIgnoreCase);

    public InternetView()
    {
        InitializeComponent();
        Hint.Text = Tip;
        RefreshHeading();
    }

    private void RefreshHeading()
    {
        Heading.Text = $"Hàng đợi  ·  {_pending.Count} tệp đang tải hoặc chờ";
        Empty.Visibility = Rows.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        for (int i = Rows.Children.Count - 1; i >= 0; i--)
            if (((FrameworkElement)Rows.Children[i]).Tag is null) Rows.Children.RemoveAt(i);
        RefreshHeading();
    }

    private void Url_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        Add_Click(sender, e);
    }

    private async void Add_Click(object sender, RoutedEventArgs e)
    {
        if (!Uri.TryCreate(Url.Text.Trim(), UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("http" or "https") || uri.UserInfo.Length != 0)
        {
            Hint.Text = "Hãy nhập liên kết HTTP hoặc HTTPS hợp lệ.";
            return;
        }
        string name = Path.GetFileName(Uri.UnescapeDataString(uri.AbsolutePath));
        if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            name = "download.bin";
        var dialog = new SaveFileDialog
        {
            Title = "Lưu tệp mới", FileName = name, OverwritePrompt = false,
            InitialDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        string path = dialog.FileName;
        if (File.Exists(path) || !_pending.Add(path))
        {
            Hint.Text = "Tên tệp đã tồn tại hoặc đang được tải. Hãy chọn tên khác.";
            return;
        }

        Hint.Text = Tip;
        Url.Clear();
        int streams = int.Parse((string)((ComboBoxItem)Streams.SelectedItem).Tag);
        using var cancel = new CancellationTokenSource();
        var row = new DockPanel { Margin = new Thickness(0, 6, 0, 12), Tag = path };
        var action = new Button { Content = "Hủy", MinWidth = 78, Margin = new Thickness(14, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center, Style = (Style)FindResource("SecondaryButton") };
        void Cancel(object s, RoutedEventArgs args) => cancel.Cancel();
        action.Click += Cancel;
        DockPanel.SetDock(action, Dock.Right);
        row.Children.Add(action);
        var details = new StackPanel();
        details.Children.Add(new TextBlock { Text = Path.GetFileName(path), ToolTip = path,
            TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = FontWeights.SemiBold });
        var bar = new ProgressBar { Height = 5, Margin = new Thickness(0, 6, 0, 4),
            Style = (Style)FindResource("FlatProgressBar") };
        var status = new TextBlock { Text = "Đang chờ", FontSize = 12, TextWrapping = TextWrapping.Wrap };
        status.SetResourceReference(ForegroundProperty, "TextMuted");
        details.Children.Add(bar);
        details.Children.Add(status);
        row.Children.Add(details);
        Rows.Children.Insert(0, row);
        RefreshHeading();
        try
        {
            await _slot.WaitAsync(cancel.Token);
            try
            {
                status.Text = "Đang kết nối…";
                var watch = Stopwatch.StartNew();
                var progress = new Progress<DownloadService.Status>(p =>
                {
                    if (row.Tag is null) return;
                    double mb = p.Bytes / 1048576d;
                    bar.Value = p.Total > 0 ? 100d * p.Bytes / p.Total.Value : 0;
                    string percent = p.Total > 0 ? $"{bar.Value:F1}%  ·  " : "";
                    status.Text = $"{percent}{mb:F2} MiB  ·  TB {mb / Math.Max(.01, watch.Elapsed.TotalSeconds):F2} MiB/s  ·  {p.Connections} kết nối";
                });
                await Task.Run(() => DownloadService.DownloadAsync(uri, path, streams, progress, cancel.Token));
            }
            finally { _slot.Release(); }
            bar.Value = 100;
            status.Text = "Hoàn tất";
            Logger.Success($"[Internet] Đã tải {path}");
            action.Content = "Mở vị trí";
            action.Click += (_, _) =>
            {
                try { Process.Start("explorer.exe", $"/select,\"{path}\""); }
                catch (Exception ex) { Logger.Error(ex.Message); }
            };
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            status.Text = "Đã hủy";
            action.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            status.Text = ex is OperationCanceledException ? "Kết nối bị gián đoạn." : ex.Message;
            Logger.Error($"[Internet] {status.Text}");
            action.Visibility = Visibility.Collapsed;
        }
        finally
        {
            action.Click -= Cancel;
            row.Tag = null;
            _pending.Remove(path);
            RefreshHeading();
        }
    }
}
