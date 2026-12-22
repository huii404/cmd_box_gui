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
using CMD_BOX_GUI.Core;
using CMD_BOX_GUI.Services;
using CMD_BOX_GUI.UI.Dialogs;

namespace CMD_BOX_GUI.UI.Views
{
    public partial class MediaView
    {
        internal void ScrollToTop() => CardScrollViewer.ScrollToTop();

        // =========================================================================
        // 5. THỰC THI PIPELINE THEO ĐÚNG THỨ TỰ BƯỚC (CHAIN → TEMP → OUTPUT)
        // =========================================================================

        public string RunButtonText
        {
            get
            {
                int ready = _queueItems.Count(i => i.AssignedTasks.Count > 0);
                return ready == 0 ? "▶ Chạy (0)" : $"▶ Chạy ({ready} tệp)";
            }
        }

        public string RunButtonToolTip => "Chạy tuần tự từng bước cho mỗi tệp đã gán tác vụ (xem tiến trình tại Terminal)";
        public bool IsBusy => _isRunning;
        public bool IsStopping => _isStopping;
        public event Action? ActionStateChanged;

        private void UpdateGlobalRunButton() => ActionStateChanged?.Invoke();

        public async Task RunActiveCardAsync()
        {
            if (_isRunning) return;

            if (_queueItems.Count == 0)
            {
                BtnAddFiles_Click(this, new RoutedEventArgs());
                if (_queueItems.Count == 0) return;
            }

            var activeItems = _queueItems.Where(i => i.AssignedTasks.Count > 0).ToList();
            if (activeItems.Count == 0)
            {
                Logger.Warning("[Media] Chưa có tệp nào được gán tác vụ. Hãy bật ít nhất 1 công tắc bên phải.");
                return;
            }

            await ExecutePerFilePipelinesAsync(activeItems);
        }

        private int _color;
        private bool _denoise;

        private void ConfigureEnhance(object sender, RoutedEventArgs e)
        {
            var dialog = new EnhanceSettingsWindow(_color, _denoise);
            if (!DialogService.Show(this, dialog)) return;
            _color = dialog.ColorStrength;
            _denoise = dialog.UseDenoise;
            EnhanceSettings.Content = $"AI 2× · {(_color > 0 ? "Tự động màu" : "Cài đặt")}";
        }

        private sealed record BatchOptions(int Color, bool Denoise, int Style, bool Auto, string Image,
            string Video, int Quality, int Count, string Frame,
            bool AudioMute, double AudioPercent, double VideoSpeed);

        private MediaPipeline.Job CreateJob(MediaQueueItem item, BatchOptions options, bool trimOnly)
        {
            var segments = _trimPlans.GetValueOrDefault(item.FullPath, DefaultTrim).ToArray();
            bool merge = _joinedFiles.Contains(item.FullPath);

            MediaPipeline.Step Bind(MediaTaskConfig task)
            {
                var (key, title, execute) = (task.Key, task.Title, task.ExecuteStepAsync);
                async Task<string[]> Run(string input, string target, CancellationToken ct)
                {
                    if (key == "trim_video")
                        return await _mediaService.ExportSegmentsAsync(input, segments, merge,
                            suffix => BuildUniqueOutputPath(target, input, suffix, Path.GetExtension(input)), ct);

                    if (execute == null) throw new InvalidOperationException($"Thiếu xử lý cho {title}.");
                    string? output = await execute(input, target, options, ct);
                    return string.IsNullOrEmpty(output) ? [] : [output];
                }

                return new(key, title, task.ShortLabel, task.IsChainable, task.FileFilter, Run);
            }

            MediaPipeline.Step[] steps = trimOnly ? [Bind(_tasks["trim_video"])]
                : item.AssignedTasks.Select(key => Bind(_tasks[key])).ToArray();
            return new(item.FullPath, steps, (status, busy) => Dispatcher.Invoke(() => item.SetStatus(status, busy)));
        }

        private async Task ExecutePerFilePipelinesAsync(List<MediaQueueItem> items, bool trimOnly = false)
        {
            if (_isRunning || items.Count == 0) return;
            var (audioMute, audioPercent) = ReadVideoAudioSettings();
            double videoSpeed = ReadVideoSpeedSetting();
            var options = new BatchOptions(_color, _denoise, CmbExifFrameStyle.SelectedIndex,
                _isAutoFormatMode, _customImageFormat, _customVideoFormat, _customFormatQuality,
                Math.Clamp((int)Math.Round(ParseDoubleOrDefault(TxtFrameCount.Text, 5)), 1, 200),
                (CmbFrameFormat.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? ".png",
                audioMute, audioPercent, videoSpeed);
            var jobs = items.Select(item => CreateJob(item, options, trimOnly)).ToArray();

            _isRunning = true;
            using var operation = new CancellationTokenSource();
            _cts = operation;
            var ct = operation.Token;
            SetControlsEnabled(false);
            string? folder = null;
            string CreateFolder()
            {
                folder = MediaService.CreateExportFolder(_outputDirectory(),
                    $"media_pipeline_{DateTime.Now:yyyyMMdd_HHmmss}");
                _lastOutputDirectory = folder;
                return folder;
            }

            try
            {
                var pipeline = new MediaPipeline(async () => (await _mediaService.GetFFmpegStatusAsync()).isAvailable,
                    CreateFolder, _record, JoinAsync, CollageAsync);
                int success = await pipeline.RunAsync(jobs, ct);
                string summary = $"[Media] Hoàn tất {success}/{items.Count} tệp. Chưa hoàn tất: {items.Count - success}.";
                if (success == items.Count) Logger.Success(summary);
                else Logger.Warning(summary);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                Logger.Warning("[Media] Đã dừng theo yêu cầu.");
            }
            catch (Exception ex) { Logger.Error($"[Media] Pipeline error: {ex}"); }
            finally
            {
                if (folder != null && Directory.Exists(folder))
                {
                    try
                    {
                        if (!Directory.EnumerateFileSystemEntries(folder).Any())
                        {
                            Directory.Delete(folder);
                            if (_lastOutputDirectory == folder) _lastOutputDirectory = null;
                        }
                    }
                    catch (IOException ex) { Logger.Warning(ex.Message); }
                    catch (UnauthorizedAccessException ex) { Logger.Warning(ex.Message); }
                }
                _cts = null;
                _isRunning = false;
                SetControlsEnabled(true);
            }
        }

        public void ClearActiveCard()
        {
            if (_isRunning || _queueItems.Count == 0) return;
            _pendingImages.Clear();
            _queueItems.Clear();
            SaveQueue();
            _trimPlans.Clear();
            _joinedFiles.Clear();
            ClearPreview();
            UpdateQueueChrome();
            SyncInspectorFromSelection();
            UpdateGlobalRunButton();
            Logger.Info("[Media] Đã xóa toàn bộ hàng đợi.");
        }

        public void OpenLastOutput()
        {
            string target = !string.IsNullOrWhiteSpace(_lastOutputDirectory) && Directory.Exists(_lastOutputDirectory)
                ? _lastOutputDirectory
                : _outputDirectory();

            if (Directory.Exists(target))
            {
                Process.Start(new ProcessStartInfo { FileName = target, UseShellExecute = true });
                return;
            }

            MessageBox.Show("Chưa tìm thấy thư mục Tải xuống (Downloads).", "Thông Báo", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private static string GetDefaultOutputDirectory()
        {
            string downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            return Directory.Exists(downloads)
                ? downloads
                : Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
        }

        // =========================================================================
        // 6. HELPERS & CẤU HÌNH ĐỊNH DẠNG
        // =========================================================================

        public void StopBatch()
        {
            if (_cts == null) return;
            _isStopping = true;
            _cts.Cancel();
            ActionStateChanged?.Invoke();
        }

        private void SetControlsEnabled(bool enabled)
        {
            PipelinePane.IsEnabled = enabled;
            if (enabled) _isStopping = false;
            ActionStateChanged?.Invoke();
        }

        private static string BuildUniqueOutputPath(string outDir, string inputPath, string suffix, string targetExt)
        {
            string baseName = Path.GetFileNameWithoutExtension(inputPath);
            string ext = targetExt.StartsWith('.') ? targetExt : "." + targetExt;
            string candidate = Path.Combine(outDir, $"{baseName}{suffix}{ext}");

            int idx = 1;
            while (File.Exists(candidate))
            {
                candidate = Path.Combine(outDir, $"{baseName}{suffix}_{idx}{ext}");
                idx++;
            }
            return candidate;
        }

        private static double ParseDoubleOrDefault(string? raw, double fallback)
        {
            if (string.IsNullOrWhiteSpace(raw)) return fallback;
            return double.TryParse(raw.Trim().Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out double val)
                ? val
                : fallback;
        }

        private void BtnOpenFormatModal_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            var win = new FormatSettingsWindow(_isAutoFormatMode, _customImageFormat, _customVideoFormat, _customFormatQuality);
            if (!DialogService.Show(this, win)) return;

            SetFormat(win.IsAutoMode, win.ImageFormat, win.VideoFormat, win.QualityIndex);
        }

        internal void SetFormat(bool auto, string image, string video, int quality)
        {
            _isAutoFormatMode = auto;
            _customImageFormat = image;
            _customVideoFormat = video;
            _customFormatQuality = quality;
            UpdateConvertModeSummary();
        }

        private void UpdateConvertModeSummary()
        {
            if (_isAutoFormatMode)
            {
                TxtConvertModeSummary.Text = "Tự động: HEIC ➔ JPG • Video ➔ MP4";
                BtnOpenFormatModal.Content = "Tùy chỉnh định dạng";
            }
            else
            {
                string imgLabel = _customImageFormat == "auto" ? "Tự động" : _customImageFormat.ToUpperInvariant();
                string vidLabel = _customVideoFormat == "keep" ? "Giữ gốc" : _customVideoFormat.ToUpperInvariant();
                TxtConvertModeSummary.Text = $"Tùy chỉnh: Ảnh ➔ {imgLabel} • Video ➔ {vidLabel}";
                BtnOpenFormatModal.Content = $"{imgLabel} / {vidLabel}";
            }
        }

        private (bool Mute, double Percent) ReadVideoAudioSettings()
        {
            double val = SliderVideoAudio != null ? Math.Round(SliderVideoAudio.Value) : 0;
            if (val <= 0) return (true, 0);
            return (false, Math.Clamp(val, 10, 500));
        }

        private void SliderVideoAudio_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (e.NewValue >= 10) _lastNonZeroAudioPercent = Math.Round(e.NewValue);
            UpdateVideoAudioSummary();
        }

        private void BtnVideoAudioMute_Click(object sender, RoutedEventArgs e)
        {
            if (SliderVideoAudio == null) return;
            if (SliderVideoAudio.Value > 0)
            {
                _lastNonZeroAudioPercent = Math.Round(SliderVideoAudio.Value);
                SliderVideoAudio.Value = 0;
            }
            else
            {
                SliderVideoAudio.Value = Math.Clamp(_lastNonZeroAudioPercent, 10, 500);
            }
        }

        private void UpdateVideoAudioSummary()
        {
            if (TxtVideoAudioSummary == null || TxtVideoAudioValue == null || BtnVideoAudioMute == null) return;
            var (mute, percent) = ReadVideoAudioSettings();
            if (mute)
            {
                BtnVideoAudioMute.Content = "🔇";
                TxtVideoAudioValue.Text = "Tắt";
                TxtVideoAudioSummary.Text = "Tắt âm thanh";
            }
            else
            {
                BtnVideoAudioMute.Content = "🔊";
                TxtVideoAudioValue.Text = $"{percent:0}%";
                TxtVideoAudioSummary.Text = $"Âm lượng {percent:0}%";
            }
        }

        private double ReadVideoSpeedSetting()
        {
            string tag = (CmbVideoSpeed?.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "1.5";
            return tag == "custom"
                ? Math.Clamp(ParseDoubleOrDefault(TxtVideoSpeedCustom?.Text, 1.5), 0.25, 8.0)
                : Math.Clamp(ParseDoubleOrDefault(tag, 1.5), 0.25, 8.0);
        }

        private void VideoSpeedSetting_Changed(object sender, SelectionChangedEventArgs e) => UpdateVideoSpeedSummary();
        private void VideoSpeedCustom_TextChanged(object sender, TextChangedEventArgs e) => UpdateVideoSpeedSummary();

        private void UpdateVideoSpeedSummary()
        {
            if (TxtVideoSpeedSummary == null || CmbVideoSpeed == null || PanelVideoSpeedCustom == null) return;
            string tag = (CmbVideoSpeed.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "1.5";
            PanelVideoSpeedCustom.Visibility = tag == "custom" ? Visibility.Visible : Visibility.Collapsed;
            double speed = ReadVideoSpeedSetting();
            TxtVideoSpeedSummary.Text = speed < 1.0 ? $"Chậm {speed:0.##}×" : $"Nhanh {speed:0.##}×";
        }
    }
}
