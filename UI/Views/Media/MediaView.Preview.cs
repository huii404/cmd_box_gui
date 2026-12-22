using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CMD_BOX_GUI.Core;
using CMD_BOX_GUI.Services;
using CMD_BOX_GUI.UI.Dialogs;
using Microsoft.Win32;

namespace CMD_BOX_GUI.UI.Views
{
    public partial class MediaView
    {
        // =========================================================================
        // 3. LIVE PREVIEW (ẢNH & VIDEO — KHÔNG HIỆN OVERLAY KÍCH THƯỚC)
        // =========================================================================

        private void LoadPreview(MediaQueueItem item)
        {
            if (!File.Exists(item.FullPath))
            {
                ClearPreview("Không tìm thấy tệp trên ổ đĩa.");
                return;
            }

            StopPreviewVideo();
            _currentPreviewPath = item.FullPath;

            if (item.IsVideo)
            {
                PreviewImage.Visibility = Visibility.Collapsed;
                PreviewImage.Source = null;
                PreviewEmptyState.Visibility = Visibility.Collapsed;
                VideoTransportBar.Visibility = Visibility.Visible;
                PreviewVideo.Visibility = Visibility.Visible;

                try
                {
                    PreviewVideo.Source = new Uri(item.FullPath);
                    PreviewVideo.Play();
                    PreviewVideo.Pause();
                    _isVideoPlaying = false;
                    BtnPlayPause.Content = "▶";
                    TxtVideoTimecode.Text = "00:00 / 00:00";
                    VideoSeekSlider.Value = 0;
                }
                catch (Exception ex)
                {
                    Logger.Warning($"[Media] Không thể xem trước video {item.FileName}: {ex.Message}");
                    ClearPreview("Không thể phát trực tiếp định dạng video này.");
                }
            }
            else
            {
                PreviewVideo.Visibility = Visibility.Collapsed;
                VideoTransportBar.Visibility = Visibility.Collapsed;

                try
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.DecodePixelWidth = 1280;
                    bmp.UriSource = new Uri(item.FullPath);
                    bmp.EndInit();
                    bmp.Freeze();

                    PreviewImage.Source = bmp;
                    PreviewImage.Visibility = Visibility.Visible;
                    PreviewEmptyState.Visibility = Visibility.Collapsed;
                }
                catch
                {
                    PreviewImage.Source = null;
                    PreviewImage.Visibility = Visibility.Collapsed;
                    PreviewEmptyState.Visibility = Visibility.Visible;
                    TxtPreviewEmptyIcon.Text = "🖼️";
                    TxtPreviewEmptyTitle.Text = item.FileName;
                    TxtPreviewEmptyDesc.Text = $"WPF không xem trước trực tiếp được định dạng {item.Badge} (vẫn xử lý bằng FFmpeg).";
                }
            }
        }

        private void ClearPreview(string? fallbackMessage = null)
        {
            StopPreviewVideo();
            _currentPreviewPath = null;
            PreviewImage.Source = null;
            PreviewImage.Visibility = Visibility.Collapsed;
            PreviewVideo.Visibility = Visibility.Collapsed;
            VideoTransportBar.Visibility = Visibility.Collapsed;
            PreviewEmptyState.Visibility = Visibility.Visible;
            TxtPreviewEmptyIcon.Text = "🎬";
            TxtPreviewEmptyTitle.Text = "Cách dùng";
            TxtPreviewEmptyDesc.Text = fallbackMessage ?? "1. Chọn ảnh  2. Bật Làm nét ảnh bên phải  3. Bấm Chạy phía trên.\nCài đặt mở khử nhiễu NAFNet và chỉnh màu.";
        }

        private void StopPreviewVideo()
        {
            _ranges = [];
            _isDraggingSeek = false;
            _videoTimer.Stop();
            _isVideoPlaying = false;
            try
            {
                PreviewVideo.Stop();
                PreviewVideo.Source = null;
            }
            catch (Exception error) { Logger.Warning($"[Media] Dừng xem trước: {error.Message}"); }
        }

        private void PreviewVideo_MediaOpened(object sender, RoutedEventArgs e) => RefreshVideoRanges();

        private void RefreshVideoRanges()
        {
            if (PreviewVideo.Source == null || !PreviewVideo.NaturalDuration.HasTimeSpan) return;
            double duration = PreviewVideo.NaturalDuration.TimeSpan.TotalSeconds;
            var item = _queueItems.FirstOrDefault(i => i.FullPath == _currentPreviewPath);
            VideoSegment[] ranges = item != null && item.AssignedTasks.Contains("trim_video")
                ? _trimPlans.GetValueOrDefault(item.FullPath, DefaultTrim)
                    .Select(s => s.ForPreview(duration)).Where(s => s.Length > 0).ToArray()
                : [new(0, duration)];
            if (_ranges.Length > 0 && _ranges.SequenceEqual(ranges)) return;
            PausePreview();
            _ranges = ranges;
            VideoSeekSlider.Maximum = ranges.Sum(s => s.Length);
            BtnPlayPause.IsEnabled = VideoSeekSlider.IsEnabled = ranges.Length > 0;
            SeekPreview(0);
        }

        // Thanh tua dùng thời gian cộng dồn, MediaElement dùng thời gian trên tệp nguồn.
        private void SeekPreview(double seconds)
        {
            _rangeIndex = 0;
            _elapsedBeforeRange = 0;
            while (_rangeIndex + 1 < _ranges.Length &&
                   seconds >= _elapsedBeforeRange + _ranges[_rangeIndex].Length)
                _elapsedBeforeRange += _ranges[_rangeIndex++].Length;
            if (_ranges.Length > 0)
                PreviewVideo.Position = TimeSpan.FromSeconds(_ranges[_rangeIndex].Start + (seconds - _elapsedBeforeRange));
            VideoSeekSlider.Value = seconds;
            ShowVideoTime(seconds);
        }

        private void ShowVideoTime(double seconds) =>
            TxtVideoTimecode.Text = $"{FormatDuration(TimeSpan.FromSeconds(seconds))} / {FormatDuration(TimeSpan.FromSeconds(VideoSeekSlider.Maximum))}";

        private void PreviewVideo_MediaEnded(object sender, RoutedEventArgs e)
        {
            if (_isVideoPlaying && _ranges.Length > 0) AdvancePreview();
        }

        private void AdvancePreview()
        {
            if (_rangeIndex + 1 < _ranges.Length)
            {
                SeekPreview(_elapsedBeforeRange + _ranges[_rangeIndex].Length);
                PreviewVideo.Play();
                return;
            }
            PausePreview();
            SeekPreview(0);
        }

        private void PreviewVideo_MediaFailed(object sender, ExceptionRoutedEventArgs e)
        {
            ClearPreview("Không thể phát trực tiếp định dạng video này (vẫn xử lý bình thường bằng FFmpeg).");
        }

        private void BtnPlayPause_Click(object sender, RoutedEventArgs e)
        {
            if (_ranges.Length == 0) return;
            if (_isVideoPlaying)
            {
                PausePreview();
            }
            else
            {
                PreviewVideo.Play();
                _videoTimer.Start();
                _isVideoPlaying = true;
                BtnPlayPause.Content = "⏸";
            }
        }

        private void BtnMute_Click(object sender, RoutedEventArgs e)
        {
            PreviewVideo.IsMuted = !PreviewVideo.IsMuted;
            BtnMute.Content = PreviewVideo.IsMuted ? "🔇" : "🔊";
        }

        private void VideoTimer_Tick(object? sender, EventArgs e)
        {
            if (_isDraggingSeek || _ranges.Length == 0) return;
            var range = _ranges[_rangeIndex];
            double position = PreviewVideo.Position.TotalSeconds;
            if (position >= range.End)
            {
                AdvancePreview();
                return;
            }
            double seconds = _elapsedBeforeRange + Math.Max(0, position - range.Start);
            VideoSeekSlider.Value = seconds;
            ShowVideoTime(seconds);
        }

        private void VideoSeekSlider_PreviewMouseDown(object sender, MouseButtonEventArgs e) => _isDraggingSeek = true;

        private void VideoSeekSlider_PreviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            _isDraggingSeek = false;
            if (_ranges.Length > 0) SeekPreview(VideoSeekSlider.Value);
        }

        private void VideoSeekSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_isDraggingSeek) ShowVideoTime(e.NewValue);
        }

        internal static string FormatDuration(TimeSpan ts) =>
            ts.TotalHours >= 1 ? $"{(int)ts.TotalHours:00}:{ts.Minutes:00}:{ts.Seconds:00}" : ts.ToString(@"mm\:ss");

        private static string FormatFileSize(long bytes)
        {
            if (bytes < 1024) return $"{bytes} B";
            double kb = bytes / 1024.0;
            if (kb < 1024) return $"{kb:0.#} KB";
            double mb = kb / 1024.0;
            if (mb < 1024) return $"{mb:0.#} MB";
            return $"{mb / 1024.0:0.##} GB";
        }

    }
}
