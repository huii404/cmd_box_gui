using CMD_BOX_GUI.Core;
using CMD_BOX_GUI.Services;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace CMD_BOX_GUI.UI.Views;

public partial class TrimVideoWindow : Window
{
    private readonly MediaService _media;
    private readonly string _source;
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _preview;
    private double _duration;
    private int _index = -1;
    private double WidthForTime => Math.Max(1, Track.ActualWidth - LeftMarker.Width - RightMarker.Width);
    internal List<VideoSegment> Segments { get; }
    internal bool Join => Mode.SelectedIndex == 1;

    internal TrimVideoWindow(MediaService media, IReadOnlyList<string> files, VideoSegment[] segments, bool join)
    {
        InitializeComponent();
        _media = media;
        _source = files[0];
        Segments = [.. segments];
        SourceName.Text = Path.GetFileName(_source);
        SourceName.ToolTip = _source;
        Mode.SelectedIndex = join ? 1 : 0;
        Hint.Text = (files.Count > 1
            ? $"Dùng mốc của video đầu cho {files.Count} tệp. Bỏ qua tệp nếu có đoạn bắt đầu ngoài video. "
            : "") + "Stream Copy có thể lệch mốc theo khung hình chính.";
        Closed += (_, _) => { _lifetime.Cancel(); _lifetime.Dispose(); };
    }

    private async void LoadVideo(object sender, RoutedEventArgs e)
    {
        var ct = _lifetime.Token;
        try
        {
            var ffmpeg = await _media.GetFFmpegStatusAsync();
            if (!ffmpeg.isAvailable) { PreviewStatus.Text = "Chọn FFmpeg trong Cấu hình media."; return; }
            (_duration, _) = await _media.ProbeMediaInfoAsync(_source, ffmpeg.path, ct);
            ct.ThrowIfCancellationRequested();
            if (!double.IsFinite(_duration) || _duration <= 0)
            {
                PreviewStatus.Text = "Không đọc được thời lượng video.";
                return;
            }
            Duration.Text = VideoSegment.Time(_duration);
            Segments.RemoveAll(s => s.Start >= _duration);
            if (Segments.Count == 0) Segments.Add(new(0, Math.Min(15, _duration)));
            for (int i = 0; i < Segments.Count; i++)
            {
                Segments[i] = Segments[i] with { End = Segments[i].UntilEnd ? _duration : Math.Min(_duration, Segments[i].End) };
                Clips.Items.Add(new TextBlock());
            }
            Editor.IsEnabled = Timeline.IsEnabled = Apply.IsEnabled = true;
            Clips.SelectedIndex = 0;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex)
        {
            PreviewStatus.Text = "Không thể mở video.";
            Logger.Warning($"[Media] {ex.Message}");
        }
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
        var segment = Segments[_index];
        From.Text = $"Từ  {VideoSegment.Time(segment.Start)}";
        To.Text = $"Đến  {VideoSegment.Time(segment.End)}";
        SpanLabel.Text = $"Dài {segment.Length:0.##} giây";
        Total.Text = $"{Segments.Count} đoạn  ·  {VideoSegment.Time(Segments.Sum(s => s.Length))}";
        double x = WidthForTime * segment.Start / _duration;
        Canvas.SetLeft(LeftMarker, x);
        Canvas.SetLeft(RangeBar, x + LeftMarker.Width);
        RangeBar.Width = WidthForTime * segment.Length / _duration;
        Canvas.SetLeft(RightMarker, x + LeftMarker.Width + RangeBar.Width);
        Remove.IsEnabled = Segments.Count > 1;
        for (int i = 0; i < Segments.Count; i++)
            ((TextBlock)Clips.Items[i]).Text = $"{i + 1:D2}  {Segments[i]}";
    }

    private void ResizeTrack(object sender, SizeChangedEventArgs e) => RenderRange();

    private void MoveMarker(bool start, double time, bool untilEnd = false)
    {
        if (_index < 0) return;
        var s = Segments[_index];
        double gap = Math.Min(_duration, 0.01);
        time = Math.Round(time, 2);
        var next = start
            ? s with { Start = Math.Clamp(time, 0, Math.Max(0, s.End - gap)) }
            : s with { End = Math.Clamp(time, Math.Min(_duration, s.Start + gap), _duration), UntilEnd = untilEnd };
        if (next == s) return;
        Segments[_index] = next;
        RenderRange();
        Preview(start ? next.Start : next.End);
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
        var s = Segments[_index];
        bool start = t < (s.Start + s.End) / 2;
        (start ? LeftMarker : RightMarker).Focus();
        MoveMarker(start, t);
    }

    private void Nudge(object sender, KeyEventArgs e)
    {
        if (_index < 0 || e.Key is not (Key.Left or Key.Right)) return;
        var s = Segments[_index];
        bool start = sender == LeftMarker;
        MoveMarker(start, (start ? s.Start : s.End) + (e.Key == Key.Left ? -0.1 : 0.1));
        e.Handled = true;
    }

    private void ToEnd(object sender, RoutedEventArgs e) => MoveMarker(false, _duration, true);

    private void AddSegment(object sender, RoutedEventArgs e)
    {
        double start = Segments[^1].End;
        if (start >= _duration) start = 0;
        Segments.Add(new(start, Math.Min(start + 15, _duration)));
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
