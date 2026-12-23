using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CMD_BOX_GUI.Services;
using Microsoft.Win32;

namespace CMD_BOX_GUI.UI.Dialogs;

public partial class CollageImagesWindow : Window
{
    private readonly MediaService _media;
    private readonly string _filter;
    private readonly Dictionary<string, BitmapSource?> _thumbCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, CollageCellTransform> _transforms = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _previewCts;
    private bool _ready;
    private readonly bool _video;

    // Preview geometry for cell hit-testing & pan/zoom
    private int _previewCols;
    private int _previewRows;
    private int _previewCellSize;
    private int _previewGap;
    private List<string> _previewPaths = [];
    private List<BitmapSource?> _previewThumbs = [];

    // Pan state
    private int _panCellIndex = -1;
    private Point _panStartPoint;
    private CollageCellTransform _panStartTransform;

    internal List<string> Files { get; }
    internal CollageOptions Options { get; private set; } = new();

    internal CollageImagesWindow(MediaService media, IEnumerable<string> files, string filter, bool video, CollageOptions? initial = null)
    {
        InitializeComponent();
        _media = media;
        _filter = filter;
        Files = [.. files];
        FileListOrder.Attach(Queue, Files, Up, Down, Remove, RefreshList);
        _video = video;
        if (_video) Title = "Ghép khung video";
        if (initial != null) ApplyInitialOptions(initial);
        Closed += (_, _) => _previewCts?.Cancel();
        Loaded += (_, _) =>
        {
            _ready = true;
            RefreshList(0);
        };
    }

    private void ApplyInitialOptions(CollageOptions opt)
    {
        string gridTag = opt.Columns > 0 && opt.Rows > 0 ? $"{opt.Columns}x{opt.Rows}" : "0x0";
        bool matched = false;
        foreach (ComboBoxItem item in CmbLayout.Items)
        {
            if (Equals(item.Tag, gridTag))
            {
                CmbLayout.SelectedItem = item;
                matched = true;
                break;
            }
        }
        if (!matched && opt.Columns > 0 && opt.Rows > 0)
        {
            CmbLayout.SelectedIndex = CmbLayout.Items.Count - 1;
            TxtCols.Text = opt.Columns.ToString();
            TxtRows.Text = opt.Rows.ToString();
            PanelCustomGrid.Visibility = Visibility.Visible;
        }

    }

    private CollageCellTransform GetTransform(string path) =>
        _transforms.TryGetValue(path, out var tf) ? tf : CollageCellTransform.Identity;

    private CollageOptions BuildOptions()
    {
        int cols = 0, rows = 0;
        string tag = (CmbLayout.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "0x0";
        if (tag == "custom")
        {
            cols = int.TryParse(TxtCols.Text.Trim(), out int c) ? Math.Clamp(c, 1, 10) : 2;
            rows = int.TryParse(TxtRows.Text.Trim(), out int r) ? Math.Clamp(r, 1, 10) : 2;
        }
        else if (tag != "0x0")
        {
            var parts = tag.Split('x');
            if (parts.Length == 2 && int.TryParse(parts[0], out int c) && int.TryParse(parts[1], out int r))
            {
                cols = c;
                rows = r;
            }
        }

        var (effCols, effRows) = MediaService.ResolveCollageGrid(Files.Count, cols, rows);
        int used = Math.Min(Files.Count, effCols * effRows);
        var cellTransforms = new CollageCellTransform[used];
        for (int i = 0; i < used; i++)
            cellTransforms[i] = GetTransform(Files[i]);

        return new CollageOptions(cols, rows, _video ? 0 : 8, Colors.White, cellTransforms);
    }

    private void RefreshList(int selected)
    {
        Queue.Items.Clear();
        for (int i = 0; i < Files.Count; i++)
        {
            Queue.Items.Add(new ListBoxItem
            {
                ToolTip = Files[i],
                Content = new TextBlock
                {
                    Text = $"{i + 1:D2}   {Path.GetFileName(Files[i])}",
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(6, 7, 6, 7)
                }
            });
        }
        Queue.SelectedIndex = Math.Min(selected, Files.Count - 1);
        if (Queue.SelectedItem != null) Queue.ScrollIntoView(Queue.SelectedItem);
        Remove.IsEnabled = Files.Count > 0;
        Run.IsEnabled = Files.Count >= 1;
        UpdateSummaryAndPreview();
    }

    private void UpdateSummaryAndPreview()
    {
        if (!_ready) return;
        string tag = (CmbLayout.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "0x0";
        PanelCustomGrid.Visibility = tag == "custom" ? Visibility.Visible : Visibility.Collapsed;

        Options = BuildOptions();
        var (cols, rows) = MediaService.ResolveCollageGrid(Files.Count, Options.Columns, Options.Rows);
        int slots = cols * rows;

        string kind = _video ? "video" : "ảnh";
        Summary.Text = $"{Files.Count} {kind} → {cols}×{rows}" +
            (Files.Count > slots ? $" · Chỉ lấy {slots} tệp đầu" : "");
        FooterNote.Text = "Lăn để thu phóng · Kéo để căn · Nháy đúp đặt lại" +
            (_video ? " · MP4 theo clip ngắn nhất, tiếng ô đầu" : "");

        SchedulePreview(cols, rows, Options);
    }

    private async void SchedulePreview(int cols, int rows, CollageOptions opt)
    {
        _previewCts?.Cancel();
        if (Files.Count == 0)
        {
            PreviewCanvas.Source = null;
            _previewPaths = [];
            _previewThumbs = [];
            Note.Text = "Thêm ít nhất 1 tệp để xem trước khung ghép";
            return;
        }

        using var cts = new CancellationTokenSource();
        _previewCts = cts;
        var paths = Files.Take(cols * rows).ToList();
        Note.Text = "";

        try
        {
            await Task.Delay(50, cts.Token);
            var thumbs = new List<BitmapSource?>(paths.Count);
            foreach (string path in paths)
            {
                cts.Token.ThrowIfCancellationRequested();
                if (!_thumbCache.TryGetValue(path, out var bmp))
                {
                    bmp = _video
                        ? await _media.ReadTrimFrameAsync(path, 0, cts.Token, 520)
                        : await Task.Run(() => _media.LoadImageForPreview(path, 520), cts.Token);
                    cts.Token.ThrowIfCancellationRequested();
                    if (bmp != null) _thumbCache[path] = bmp;
                    else CMD_BOX_GUI.Core.Logger.Warning($"Không đọc được hình xem trước: {path}");
                }
                thumbs.Add(bmp);
            }

            if (cts.IsCancellationRequested) return;
            _previewCols = cols;
            _previewRows = rows;
            int maxSide = Math.Max(cols, rows);
            _previewCellSize = Math.Clamp(640 / maxSide, 60, 260);
            _previewGap = Math.Max(0, (int)Math.Round(opt.GapPx * (_previewCellSize / (double)MediaService.CollageImageSide(cols, rows, opt.GapPx))));
            _previewPaths = paths;
            _previewThumbs = thumbs;

            RenderPreviewNow(opt.EffectiveBackground);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { }
        catch (Exception ex)
        {
            CMD_BOX_GUI.Core.Logger.Warning(ex.Message);
            if (!cts.IsCancellationRequested)
                Note.Text = "Không tạo được ảnh xem trước";
        }
        finally
        {
            if (_previewCts == cts) _previewCts = null;
        }
    }

    private void RenderPreviewNow(Color bg)
    {
        if (_previewThumbs.Count == 0 || _previewCols <= 0 || _previewRows <= 0) return;
        var transforms = _previewPaths.Select(GetTransform).ToArray();
        PreviewCanvas.Source = MediaService.RenderCollageBitmap(
            _previewThumbs,
            _previewCols,
            _previewRows,
            _previewCellSize,
            _previewCellSize,
            _previewGap,
            bg,
            transforms);
    }

    private int HitTestPreviewCell(Point pos)
    {
        if (_previewCols <= 0 || _previewRows <= 0 || _previewPaths.Count == 0) return -1;
        double aw = PreviewCanvas.ActualWidth;
        double ah = PreviewCanvas.ActualHeight;
        if (aw <= 0 || ah <= 0) return -1;

        double totalW = _previewCols * _previewCellSize + (_previewCols + 1) * _previewGap;
        double totalH = _previewRows * _previewCellSize + (_previewRows + 1) * _previewGap;
        double px = pos.X / aw * totalW;
        double py = pos.Y / ah * totalH;

        int stride = _previewCellSize + _previewGap;
        int col = (int)Math.Floor((px - _previewGap) / stride);
        int row = (int)Math.Floor((py - _previewGap) / stride);
        if (col < 0 || col >= _previewCols || row < 0 || row >= _previewRows) return -1;

        double localX = px - (_previewGap + col * stride);
        double localY = py - (_previewGap + row * stride);
        if (localX < 0 || localX > _previewCellSize || localY < 0 || localY > _previewCellSize) return -1;

        int index = row * _previewCols + col;
        return index >= 0 && index < _previewPaths.Count ? index : -1;
    }

    private void Preview_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        int idx = HitTestPreviewCell(e.GetPosition(PreviewCanvas));
        if (idx < 0 || idx >= _previewPaths.Count || _previewThumbs[idx] == null) return;

        string path = _previewPaths[idx];
        var current = GetTransform(path);
        double delta = e.Delta > 0 ? 0.15 : -0.15;
        double newZoom = Math.Round(Math.Clamp(current.Zoom + delta, 1.0, 4.0), 2);
        var img = _previewThumbs[idx]!;
        var (maxPanX, maxPanY) = MediaService.ComputeMaxPanFraction(img.PixelWidth, img.PixelHeight, _previewCellSize, _previewCellSize, newZoom);
        double panX = Math.Clamp(current.PanX, -maxPanX, maxPanX);
        double panY = Math.Clamp(current.PanY, -maxPanY, maxPanY);

        _transforms[path] = new CollageCellTransform(newZoom, panX, panY);
        Options = BuildOptions();
        RenderPreviewNow(Options.EffectiveBackground);
        FooterNote.Text = $"Khung #{idx + 1} · Phóng to {newZoom:0.##}× (Nháy đúp để đặt lại)";
        e.Handled = true;
    }

    private void Preview_MouseDown(object sender, MouseButtonEventArgs e)
    {
        int idx = HitTestPreviewCell(e.GetPosition(PreviewCanvas));
        if (idx < 0 || idx >= _previewPaths.Count || _previewThumbs[idx] == null) return;

        string path = _previewPaths[idx];
        if (e.ClickCount == 2)
        {
            _transforms[path] = CollageCellTransform.Identity;
            Options = BuildOptions();
            RenderPreviewNow(Options.EffectiveBackground);
            FooterNote.Text = $"Khung #{idx + 1} · Đã đặt lại 1×";
            e.Handled = true;
            return;
        }

        _panCellIndex = idx;
        _panStartPoint = e.GetPosition(PreviewCanvas);
        _panStartTransform = GetTransform(path);
        PreviewCanvas.CaptureMouse();
        e.Handled = true;
    }

    private void Preview_MouseMove(object sender, MouseEventArgs e)
    {
        if (_panCellIndex < 0 || _panCellIndex >= _previewPaths.Count || e.LeftButton != MouseButtonState.Pressed) return;
        var img = _previewThumbs[_panCellIndex];
        if (img == null || PreviewCanvas.ActualWidth <= 0 || PreviewCanvas.ActualHeight <= 0) return;

        double totalW = _previewCols * _previewCellSize + (_previewCols + 1) * _previewGap;
        double totalH = _previewRows * _previewCellSize + (_previewRows + 1) * _previewGap;
        double renderedCellW = _previewCellSize / totalW * PreviewCanvas.ActualWidth;
        double renderedCellH = _previewCellSize / totalH * PreviewCanvas.ActualHeight;
        if (renderedCellW <= 0 || renderedCellH <= 0) return;

        Point pos = e.GetPosition(PreviewCanvas);
        double dxFrac = (pos.X - _panStartPoint.X) / renderedCellW;
        double dyFrac = (pos.Y - _panStartPoint.Y) / renderedCellH;

        var (maxPanX, maxPanY) = MediaService.ComputeMaxPanFraction(img.PixelWidth, img.PixelHeight, _previewCellSize, _previewCellSize, _panStartTransform.Zoom);
        double newPanX = Math.Clamp(_panStartTransform.PanX + dxFrac, -maxPanX, maxPanX);
        double newPanY = Math.Clamp(_panStartTransform.PanY + dyFrac, -maxPanY, maxPanY);

        _transforms[_previewPaths[_panCellIndex]] = new CollageCellTransform(_panStartTransform.Zoom, newPanX, newPanY);
        Options = BuildOptions();
        RenderPreviewNow(Options.EffectiveBackground);
    }

    private void Preview_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_panCellIndex < 0) return;
        _panCellIndex = -1;
        PreviewCanvas.ReleaseMouseCapture();
    }

    private void SelectFile(object sender, SelectionChangedEventArgs e)
    {
        int i = Queue.SelectedIndex;
        Up.IsEnabled = i > 0;
        Down.IsEnabled = i >= 0 && i < Files.Count - 1;
    }

    private void SettingsChanged(object sender, SelectionChangedEventArgs e) => UpdateSummaryAndPreview();
    private void CustomGridChanged(object sender, TextChangedEventArgs e) => UpdateSummaryAndPreview();

    private void AddFiles(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog { Filter = _filter, Multiselect = true };
        if (picker.ShowDialog(this) != true) return;
        int start = Files.Count;
        Files.AddRange(picker.FileNames.Where(p => _video ? MediaService.IsVideoFile(p) : MediaService.IsImageFile(p)).Except(Files, StringComparer.OrdinalIgnoreCase));
        if (Files.Count > start) RefreshList(start);
    }

    private void Confirm(object sender, RoutedEventArgs e)
    {
        Options = BuildOptions();
        DialogResult = true;
    }
}
