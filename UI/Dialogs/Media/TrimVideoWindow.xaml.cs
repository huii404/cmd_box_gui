using CMD_BOX_GUI.Core;
using CMD_BOX_GUI.Services;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace CMD_BOX_GUI.UI.Dialogs;

public partial class TrimVideoWindow : Window
{
    private readonly MediaService _media;
    private readonly string[] _files;
    private string _source = "";
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _preview;
    private CancellationTokenSource? _probe;
    private readonly Dictionary<string, double> _durations = new();
    private double _duration;
    private int _index = -1;
    private readonly Dictionary<string, int> _lastSelection = new();
    private double WidthForTime => Math.Max(1, Track.ActualWidth - LeftMarker.Width - RightMarker.Width);
    internal Dictionary<string, List<VideoSegment>> Plans { get; }
    private List<VideoSegment> Segments => Plans[_source];
    internal HashSet<string> JoinedFiles { get; }
    internal bool StartNow { get; private set; }

    internal TrimVideoWindow(MediaService media, IReadOnlyList<string> files,
        IEnumerable<string> joinedFiles, Dictionary<string, VideoSegment[]> overrides, string? previewPath)
    {
        InitializeComponent();
        _media = media;
        _files = files.ToArray();
        _initialIndex = Math.Max(0, Array.IndexOf(_files, previewPath));

        Plans = overrides.ToDictionary(k => k.Key, k => k.Value.ToList(), StringComparer.OrdinalIgnoreCase);
        JoinedFiles = new(joinedFiles, StringComparer.OrdinalIgnoreCase);
        if (files.Count == 1)
        {
            SingleName.Text = Path.GetFileName(files[0]);
            SingleName.Visibility = Visibility.Visible;
        }
        Sources.ItemsSource = _files.Select((path, i) => $"{i + 1}. {Path.GetFileName(path)}").ToArray();
        Sources.Visibility = Navigation.Visibility = CopyAll.Visibility = files.Count > 1 ? Visibility.Visible : Visibility.Collapsed;

        Sources.IsEnabled = files.Count > 1;
        Apply.Content = files.Count > 1 ? $"Cắt {files.Count} video" : "Cắt ngay";
        Closed += (_, _) => { _lifetime.Cancel(); _lifetime.Dispose(); };
    }

    private readonly int _initialIndex;
    private void LoadVideo(object sender, RoutedEventArgs e) => Sources.SelectedIndex = _initialIndex;
    private void Previous_Click(object sender, RoutedEventArgs e) => Sources.SelectedIndex--;
    private void Next_Click(object sender, RoutedEventArgs e) => Sources.SelectedIndex++;

    private async void SourceChanged(object sender, SelectionChangedEventArgs e)
    {
        int i = Sources.SelectedIndex;
        if (i < 0) return;
        _probe?.Cancel();
        _preview?.Cancel();
        using var request = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _probe = request;
        var ct = request.Token;
        if (_index >= 0) _lastSelection[_source] = _index;
        _index = -1;
        _source = _files[i];

        Sources.ToolTip = _source;
        Previous.IsEnabled = i > 0;
        Next.IsEnabled = i + 1 < _files.Length;
        Position.Text = $"{i + 1} / {_files.Length}";
        Frame.Source = null;
        Clips.Items.Clear();
        _duration = 0;
        Join.IsChecked = JoinedFiles.Contains(_source);
        Split.IsChecked = Join.IsChecked != true;

        OutputMode.Visibility = SegmentPanel.Visibility = Visibility.Collapsed;
        Duration.Text = Total.Text = From.Text = To.Text = SpanLabel.Text = Hint.Text = "";
        Editor.IsEnabled = Timeline.IsEnabled = Apply.IsEnabled = false;
        Timeline.Visibility = Visibility.Hidden;
        PreviewStatus.Text = "Đang đọc video…";

        try
        {
            if (!_durations.TryGetValue(_source, out double duration))
            {
                var ffmpeg = await _media.GetFFmpegStatusAsync();
                ct.ThrowIfCancellationRequested();
                if (!ffmpeg.isAvailable) { PreviewStatus.Text = "Chọn FFmpeg trong Cấu hình media."; return; }
                (duration, _) = await _media.ProbeMediaInfoAsync(_source, ffmpeg.path, ct);
                ct.ThrowIfCancellationRequested();
                if (!double.IsFinite(duration) || duration <= 0)
                {
                    PreviewStatus.Text = "Không đọc được thời lượng video.";
                    return;
                }
                _durations[_source] = duration;
            }
            _duration = duration;
            Duration.Text = VideoSegment.Time(duration);
            Timeline.Visibility = Visibility.Visible;
            Editor.IsEnabled = Timeline.IsEnabled = Apply.IsEnabled = true;
            Plans.TryAdd(_source, [new(0, Math.Min(15, duration))]);
            RefreshSegments();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (ct.IsCancellationRequested) return;
            PreviewStatus.Text = "Không thể mở video.";
            Logger.Warning($"[Media] {ex.Message}");
        }
        finally { if (_probe == request) _probe = null; }
    }

    private void ModeChanged(object sender, RoutedEventArgs e)
    {
        if (Join.IsChecked == true) JoinedFiles.Add(_source);
        else JoinedFiles.Remove(_source);
        UpdateSpanLabel();
    }

    private void UpdateSpanLabel()
    {
        if (_index < 0 || _duration <= 0) return;
        string output = Segments.Count == 1 ? "1 tệp" : JoinedFiles.Contains(_source)
            ? "Nối thành 1 tệp" : $"Xuất riêng {Segments.Count} tệp";
        SpanLabel.Text = $"{VisibleRange(Segments[_index]).Length:0.##} giây · {output}";
    }

    private void CopyTimes(object sender, RoutedEventArgs e)
    {
        if (Plans.Any(p => !StringComparer.OrdinalIgnoreCase.Equals(p.Key, _source) && !p.Value.SequenceEqual(Segments)) &&
            MessageBox.Show(this, "Thay mốc cắt của các video khác? Cách xuất vẫn giữ riêng.",
                "Áp mốc cho tất cả", MessageBoxButton.YesNo, MessageBoxImage.Question,
                MessageBoxResult.No) != MessageBoxResult.Yes) return;

        foreach (var file in _files)
        {
            if (StringComparer.OrdinalIgnoreCase.Equals(file, _source)) continue;
            Plans[file] = [.. Segments];
            _lastSelection.Remove(file);
        }
        Hint.Text = $"Đã áp mốc cho {_files.Length} video";
    }

    private void RefreshSegments()
    {
        Clips.Items.Clear();
        int count = Segments.Count;
        for (int i = 0; i < count; i++) Clips.Items.Add(new TextBlock());
        Clips.SelectedIndex = Math.Min(_lastSelection.GetValueOrDefault(_source), count - 1);
        Clips.ScrollIntoView(Clips.SelectedItem);
    }

    private VideoSegment VisibleRange(VideoSegment s) => s.ForPreview(_duration);

    private void RunNow(object sender, RoutedEventArgs e)
    {
        StartNow = true;
        DialogResult = true;
    }

    private void SelectSegment(object sender, SelectionChangedEventArgs e)
    {
        _index = Clips.SelectedIndex;
        if (_index < 0) return;
        RenderRange();
        Preview(Segments[_index].Start);
    }

    private void RenderRange()
    {
        if (_index < 0 || _duration <= 0) return;
        var segment = VisibleRange(Segments[_index]);
        From.Text = $"Từ  {VideoSegment.Time(segment.Start)}";
        To.Text = $"Đến  {VideoSegment.Time(segment.End)}";
        UpdateSpanLabel();
        Total.Text = $"{Segments.Count} đoạn  ·  {VideoSegment.Time(Segments.Sum(s => VisibleRange(s).Length))}";
        double x = WidthForTime * segment.Start / _duration;
        Canvas.SetLeft(LeftMarker, x);
        Canvas.SetLeft(RangeBar, x + LeftMarker.Width);
        RangeBar.Width = WidthForTime * segment.Length / _duration;
        Canvas.SetLeft(RightMarker, x + LeftMarker.Width + RangeBar.Width);
        Hint.Text = Segments.Any(s => s.Start >= _duration) ? "Có đoạn ngoài thời lượng" : "";
        OutputMode.Visibility = SegmentPanel.Visibility = Segments.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        Remove.IsEnabled = Segments.Count > 1;
        Add.IsEnabled = NextGap() != null;
        Add.ToolTip = Add.IsEnabled ? "Thêm vào khoảng trống" : "Thu ngắn đoạn để tạo khoảng trống";
        ToolTipService.SetShowOnDisabled(Add, true);
        for (int i = 0; i < Segments.Count; i++)
            ((TextBlock)Clips.Items[i]).Text = Segments[i].Start >= _duration
                ? $"{i + 1:D2}  Ngoài thời lượng" : $"{i + 1:D2}  {VisibleRange(Segments[i])}";
    }

    private void ResizeTrack(object sender, SizeChangedEventArgs e) => RenderRange();

    private void MoveMarker(bool start, double time, bool untilEnd = false)
    {
        if (_index < 0) return;
        var s = VisibleRange(Segments[_index]);
        double gap = Math.Min(_duration, 0.01);
        time = Math.Round(time, 2);
        var next = start
            ? s with { Start = Math.Clamp(time, 0, Math.Max(0, s.End - gap)) }
            : s with { End = Math.Clamp(time, Math.Min(_duration, s.Start + gap), _duration), UntilEnd = untilEnd };

        if (next.Start >= _duration || next == Segments[_index]) return;
        Segments[_index] = next;
        RenderRange();
        Preview(start ? next.Start : next.End);
    }

    private void DragRange(object sender, DragDeltaEventArgs e)
    {
        if (_index < 0) return;
        var segment = VisibleRange(Segments[_index]);
        if (segment.Length <= 0) return;
        double start = Math.Clamp(Math.Round(segment.Start + e.HorizontalChange * _duration / WidthForTime, 2),
            0, Math.Max(0, _duration - segment.Length));
        if (start == segment.Start) return;
        Segments[_index] = new(start, Math.Round(start + segment.Length, 2));
        RenderRange();
        Preview(start);
    }

    private void DragMarker(object sender, DragDeltaEventArgs e)
    {
        var marker = (Thumb)sender;
        marker.Focus();
        bool start = marker == LeftMarker;
        double x = Canvas.GetLeft(marker) + e.HorizontalChange - (start ? 0 : LeftMarker.Width);
        MoveMarker(start, x * _duration / WidthForTime);
    }

    private void Seek(object sender, MouseButtonEventArgs e)
    {
        if (_index < 0 || e.Handled) return;
        double t = (e.GetPosition(Track).X - LeftMarker.Width) * _duration / WidthForTime;
        var s = VisibleRange(Segments[_index]);
        bool start = t < (s.Start + s.End) / 2;
        (start ? LeftMarker : RightMarker).Focus();
        MoveMarker(start, t);
    }

    private void Nudge(object sender, KeyEventArgs e)
    {
        if (_index < 0 || e.Key is not (Key.Left or Key.Right)) return;
        var s = VisibleRange(Segments[_index]);
        bool start = sender == LeftMarker;
        MoveMarker(start, (start ? s.Start : s.End) + (e.Key == Key.Left ? -0.1 : 0.1));
        e.Handled = true;
    }

    private void ToEnd(object sender, RoutedEventArgs e) => MoveMarker(false, _duration, true);

    private VideoSegment? NextGap()
    {
        // Chỉ sắp xếp khi tìm khoảng trống, giữ thứ tự xuất theo danh sách.
        double cursor = 0;
        VideoSegment? first = null;
        double after = VisibleRange(Segments[^1]).End;
        foreach (var range in Segments.Select(VisibleRange).OrderBy(s => s.Start)
                     .Append(new VideoSegment(_duration, _duration)))
        {
            if (range.Start >= cursor + 0.01)
            {
                var gap = new VideoSegment(cursor, Math.Min(cursor + 15, range.Start));
                if (cursor >= after) return gap;
                first ??= gap;
            }
            cursor = Math.Max(cursor, range.End);
        }
        return first;
    }

    private void AddSegment(object sender, RoutedEventArgs e)
    {
        if (_index < 0 || NextGap() is not { } gap) return;
        Segments.Add(gap);
        Clips.Items.Add(new TextBlock());
        Clips.SelectedIndex = Segments.Count - 1;
        Clips.ScrollIntoView(Clips.SelectedItem);
    }

    private void RemoveSegment(object sender, RoutedEventArgs e)
    {
        if (_index < 0 || Segments.Count <= 1) return;
        int i = _index;
        Clips.SelectedIndex = -1;
        Segments.RemoveAt(i);
        Clips.Items.RemoveAt(i);
        Clips.SelectedIndex = Math.Min(i, Segments.Count - 1);
    }

    private void ApplySegments(object sender, RoutedEventArgs e) => DialogResult = true;

    private async void Preview(double time)
    {
        _preview?.Cancel();
        using var request = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _preview = request;
        try
        {
            await Task.Delay(160, request.Token);
            var image = await _media.ReadTrimFrameAsync(_source, Math.Min(time, Math.Max(0, _duration - 0.1)), request.Token);
            request.Token.ThrowIfCancellationRequested();
            Frame.Source = image;
            PreviewStatus.Text = image == null ? "Không có ảnh xem trước" : "";
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (request.IsCancellationRequested) return;
            Frame.Source = null;
            PreviewStatus.Text = "Không có ảnh xem trước";
            Logger.Warning($"[Media] {ex.Message}");
        }
        finally { if (_preview == request) _preview = null; }
    }
}
