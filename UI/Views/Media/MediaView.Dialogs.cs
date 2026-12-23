using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using CMD_BOX_GUI.Core;
using CMD_BOX_GUI.Services;
using CMD_BOX_GUI.UI.Dialogs;
using Microsoft.Win32;

namespace CMD_BOX_GUI.UI.Views
{
    public partial class MediaView
    {
        private List<string> GetDialogFiles(string taskKey, bool video)
        {
            var all = new List<string>();
            var assigned = new List<string>();
            foreach (var item in _queueItems)
            {
                if (item.IsVideo != video) continue;
                all.Add(item.FullPath);
                if (item.AssignedTasks.Contains(taskKey, StringComparer.OrdinalIgnoreCase))
                    assigned.Add(item.FullPath);
            }
            return assigned.Count > 0 ? assigned : all;
        }

        private async void OpenJoin_Click(object sender, RoutedEventArgs e) =>
            await RunDialogAsync("Nối video", "join_video", true, JoinAsync);

        private async void OpenCollage_Click(object sender, RoutedEventArgs e)
        {
            bool video = QueueListBox.SelectedItem is MediaQueueItem { IsVideo: true };
            await RunDialogAsync("Ghép khung", "collage_images", video,
                (files, ct) => CollageAsync(files, ct, video));
        }

        private async Task RunDialogAsync(string title, string taskKey, bool video,
            Func<List<string>, CancellationToken, Task<HashSet<string>?>> run)
        {
            if (IsBusy) return;
            using var operation = new CancellationTokenSource();
            _cts = operation;
            SetControlsEnabled(false);
            try
            {
                await run(GetDialogFiles(taskKey, video), operation.Token);
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested)
            {
                Logger.Warning($"[{title}] Đã dừng.");
            }
            catch (Exception ex)
            {
                Logger.Error($"[{title}] {ex.Message}");
            }
            finally
            {
                _cts = null;
                SetControlsEnabled(true);
            }
        }

        private string[]? ChooseJoinFiles(List<string> seedFiles)
        {
            var dialog = new JoinVideoWindow(_mediaService, seedFiles, VideoFilter);
            return DialogService.Show(this, dialog) ? dialog.Files.ToArray() : null;
        }

        private async Task<HashSet<string>?> JoinAsync(List<string> seedFiles, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var files = _chooseJoinFiles(seedFiles);
            if (files == null) return null;
            ct.ThrowIfCancellationRequested();
            if (files.Length < 2) throw new InvalidOperationException("Cần ít nhất 2 video để nối.");
            var status = await _mediaService.GetFFmpegStatusAsync();
            ct.ThrowIfCancellationRequested();
            if (!status.isAvailable) throw new InvalidOperationException("Chọn FFmpeg trong Cấu hình media.");
            string folder = _outputDirectory();
            string output = OutputPath.Unique(folder, files[0], ".mp4", "_joined");
            await _mediaService.JoinVideosAsync(files, output, ct);
            ct.ThrowIfCancellationRequested();
            _lastOutputDirectory = folder;
            Logger.Success($"[Nối video] Đã xuất {output}");
            _record("media_join_video", "Nối Video", $"{files.Length} video");
            return files.ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        private CollageOptions _lastVideoGrid = new(GapPx: 0);

        private async Task<HashSet<string>?> CollageAsync(List<string> seedFiles, CancellationToken ct, bool? videoMode = null)
        {
            ct.ThrowIfCancellationRequested();
            bool video = videoMode ?? MediaService.IsVideoFile(seedFiles.First());
            if (video && !(await _mediaService.GetFFmpegStatusAsync()).isAvailable)
                throw new InvalidOperationException("Chọn FFmpeg trong Cấu hình media.");
            ct.ThrowIfCancellationRequested();
            var dialog = new CollageImagesWindow(_mediaService, seedFiles, video ? VideoFilter : ImageFilter,
                video, video ? _lastVideoGrid : _lastCollageOptions);
            if (!DialogService.Show(this, dialog)) return null;
            ct.ThrowIfCancellationRequested();

            var files = dialog.Files.ToArray();
            if (files.Length == 0) throw new InvalidOperationException("Cần ít nhất 1 tệp để ghép khung.");
            var options = dialog.Options;
            if (video) _lastVideoGrid = options;
            else _lastCollageOptions = options;

            string folder = _outputDirectory();
            var (cols, rows) = MediaService.ResolveCollageGrid(files.Length, options.Columns, options.Rows);
            string output = OutputPath.Unique(folder, files[0], video ? ".mp4" : ".png", $"_collage_{cols}x{rows}");
            if (video)
                await _mediaService.CreateVideoCollageAsync(files, output, options, ct);
            else if (!await _mediaService.CreateImageCollageAsync(files, output, options, ct))
                throw new IOException("Không tạo được ảnh ghép khung.");

            _lastOutputDirectory = folder;
            Logger.Success($"[Ghép khung] Đã xuất {output}");
            _record(video ? "media_collage_video" : "media_collage_images",
                video ? "Ghép khung video" : "Ghép khung ảnh", $"{cols}×{rows}");
            return files.Take(cols * rows).ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        private async void OpenTrim_Click(object sender, RoutedEventArgs e)
        {
            if (IsBusy) return;
            var trimFiles = GetDialogFiles("trim_video", true);

            if (trimFiles.Count == 0)
            {
                var picker = new OpenFileDialog { Filter = VideoFilter, Multiselect = true };
                if (picker.ShowDialog() != true) return;
                AddFilesToQueue(picker.FileNames);
                trimFiles = picker.FileNames.Where(MediaService.IsVideoFile).ToList();
                if (trimFiles.Count == 0) return;
            }

            PausePreview();
            var dialog = new TrimVideoWindow(_mediaService, trimFiles, _joinedFiles, _trimPlans, _currentPreviewPath);
            if (!DialogService.Show(this, dialog)) return;

            foreach (var (path, segments) in dialog.Plans)
                SetTrimPlan(path, segments, dialog.JoinedFiles.Contains(path));
            SaveQueue();
            UpdateTrimSummary();
            RefreshVideoRanges();

            if (dialog.StartNow) await RunTrimAsync(trimFiles);
        }

        private Task RunTrimAsync(List<string> trimFiles)
        {
            var byPath = _queueItems.ToDictionary(i => i.FullPath, StringComparer.OrdinalIgnoreCase);
            var items = trimFiles
                .Select(f => byPath.GetValueOrDefault(f) ?? CreateQueueItem(f))
                .ToList();
            return ExecutePerFilePipelinesAsync(items, trimOnly: true);
        }

        private void SetTrimPlan(string path, IEnumerable<VideoSegment> segments, bool merge)
        {
            _trimPlans[path] = segments.ToArray();
            if (merge) _joinedFiles.Add(path);
            else _joinedFiles.Remove(path);
        }

        private void UpdateTrimSummary()
        {
            var trimItems = GetSelectedQueueItems().Where(i => i.IsVideo && i.AssignedTasks.Contains("trim_video", StringComparer.OrdinalIgnoreCase)).ToList();
            if (trimItems.Count == 0)
            {
                TrimSummary.Text = "15 giây đầu • Stream Copy";
                return;
            }

            int outputs = trimItems.Sum(i => _joinedFiles.Contains(i.FullPath) ? 1 :
                _trimPlans.GetValueOrDefault(i.FullPath, DefaultTrim).Length);
            var first = _trimPlans.GetValueOrDefault(trimItems[0].FullPath, DefaultTrim);
            TrimSummary.Text = trimItems.Count == 1 && first.Length == 1
                ? first[0].ToString()
                : $"{trimItems.Count} video → {outputs} tệp";
        }
    }
}
