using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using CMD_BOX_GUI.Core;
using CMD_BOX_GUI.Services;

namespace CMD_BOX_GUI.UI.Views
{
    public partial class MediaView
    {
        private sealed record DockItem(string IndexLabel, string Title, string ToolTipPath);

        private readonly List<string> _joinFiles = [];
        private readonly List<string> _imageOrder = [];
        private readonly List<string> _videoOrder = [];
        private List<string> _collageFiles => _collageVideoMode ? _videoOrder : _imageOrder;
        private readonly Dictionary<string, BitmapSource?> _collageThumbCache = new(StringComparer.OrdinalIgnoreCase);
        private CancellationTokenSource? _collagePreviewCts;
        private string? _activeDockTab;
        private bool _collageVideoMode;
        private bool _syncingDock;
        private string? _trimSourcePath;
        private int _trimSegmentIndex = -1;

        private static string? MapTaskToDockTab(string taskKey) => taskKey switch
        {
            "trim_video" => "trim",
            "join_video" => "join",
            "collage_images" => "collage",
            "convert_media" => "format",
            "enhance_media" => "enhance",
            _ => null
        };

        private void OnTaskToggledForDock(string taskKey, bool isOn)
        {
            string? tab = MapTaskToDockTab(taskKey);
            if (tab == null) return;
            if (isOn) OpenDock(tab);
            else if (string.Equals(_activeDockTab, tab, StringComparison.Ordinal)) CloseDock();
        }

        private void SyncActiveDockFromQueue()
        {
            if (InlineDock.Visibility != Visibility.Visible || string.IsNullOrEmpty(_activeDockTab)) return;
            switch (_activeDockTab)
            {
                case "trim":
                    RefreshTrimDock();
                    break;
                case "join":
                    SeedJoinFiles();
                    RefreshJoinDock(0);
                    break;
                case "collage":
                    SeedCollageFiles();
                    RefreshCollageDock(0);
                    break;
            }
        }

        private void RestoreSelectedPreview()
        {
            _collagePreviewCts?.Cancel();
            if (QueueListBox.SelectedItems.Count > 0 && QueueListBox.SelectedItems[^1] is MediaQueueItem item)
                LoadPreview(item);
            else if (_queueItems.Count == 0)
                ClearPreview();
        }

        private List<string> GetDialogFiles(string taskKey, bool video)
        {
            var all = new List<string>();
            var assigned = new List<string>();
            foreach (var item in _queueItems)
            {
                if (item.IsVideo != video) continue;
                all.Add(item.FullPath);
                if (item.AssignedTasks.Contains(taskKey))
                    assigned.Add(item.FullPath);
            }
            return assigned.Count > 0 ? assigned : all;
        }

        private void DockTab_Click(object sender, RoutedEventArgs e)
        {
            if (sender is RadioButton { Tag: string tab })
                OpenDock(tab);
        }

        private void CloseDock_Click(object sender, RoutedEventArgs e) => CloseDock();

        private void CloseDock()
        {
            bool wasCollage = _activeDockTab == "collage";
            _activeDockTab = null;
            _collagePreviewCts?.Cancel();
            InlineDock.Visibility = Visibility.Collapsed;
            RowInlineDock.Height = new GridLength(0);
            if (wasCollage) RestoreSelectedPreview();
        }

        internal void OpenDock(string tab)
        {
            bool wasCollage = _activeDockTab == "collage";
            _activeDockTab = tab;
            if (wasCollage && tab != "collage") RestoreSelectedPreview();

            InlineDock.Visibility = Visibility.Visible;
            RowInlineDock.Height = new GridLength(172);

            DockTabTrim.IsChecked = tab == "trim";
            DockTabJoin.IsChecked = tab == "join";
            DockTabCollage.IsChecked = tab == "collage";
            DockTabFormat.IsChecked = tab == "format";
            DockTabEnhance.IsChecked = tab == "enhance";

            DockTrim.Visibility = tab == "trim" ? Visibility.Visible : Visibility.Collapsed;
            DockJoin.Visibility = tab == "join" ? Visibility.Visible : Visibility.Collapsed;
            DockCollage.Visibility = tab == "collage" ? Visibility.Visible : Visibility.Collapsed;
            DockFormat.Visibility = tab == "format" ? Visibility.Visible : Visibility.Collapsed;
            DockEnhance.Visibility = tab == "enhance" ? Visibility.Visible : Visibility.Collapsed;

            switch (tab)
            {
                case "trim":
                    RefreshTrimDock();
                    break;
                case "join":
                    SeedJoinFiles();
                    RefreshJoinDock(0);
                    break;
                case "collage":
                    SeedCollageFiles();
                    RefreshCollageDock(0);
                    break;
                case "format":
                    SyncFormatDock();
                    break;
                case "enhance":
                    ChkEnhanceDenoise.IsChecked = _denoise;
                    ChkEnhanceAutoColor.IsChecked = _autoColor;
                    break;
            }
        }

        // ================= 1. TRIM INLINE DOCK =================

        private void RefreshTrimDock()
        {
            string? source = _currentPreviewPath;
            if (string.IsNullOrEmpty(source) || !MediaService.IsVideoFile(source))
                source = GetDialogFiles("trim_video", true).FirstOrDefault();

            _trimSourcePath = source;
            if (string.IsNullOrEmpty(source))
            {
                TrimSegmentsList.ItemsSource = null;
                TxtTrimStart.Text = "";
                TxtTrimEnd.Text = "";
                BtnTrimRemoveSeg.IsEnabled = false;
                return;
            }

            if (!_trimPlans.TryGetValue(source, out var existing) || existing.Length == 0)
                _trimPlans[source] = [.. DefaultTrim];

            _syncingDock = true;
            TrimJoin.IsChecked = _joinedFiles.Contains(source);
            TrimSplit.IsChecked = TrimJoin.IsChecked != true;
            _syncingDock = false;

            var segments = _trimPlans[source];
            TrimSegmentsList.ItemsSource = segments
                .Select((seg, idx) => new DockItem($"{idx + 1:D2}", seg.ToString(), Path.GetFileName(source)))
                .ToList();
            _trimSegmentIndex = Math.Clamp(_trimSegmentIndex, 0, segments.Length - 1);
            TrimSegmentsList.SelectedIndex = _trimSegmentIndex;
            BtnTrimRemoveSeg.IsEnabled = segments.Length > 1;
        }

        private void TrimSegmentSelected(object sender, SelectionChangedEventArgs e)
        {
            if (_trimSourcePath == null || !_trimPlans.TryGetValue(_trimSourcePath, out var segments)) return;
            int idx = TrimSegmentsList.SelectedIndex;
            if (idx < 0 || idx >= segments.Length) return;
            _trimSegmentIndex = idx;
            TxtTrimStart.Text = segments[idx].Start.ToString("0.##", CultureInfo.InvariantCulture);
            TxtTrimEnd.Text = segments[idx].UntilEnd ? "" : segments[idx].End.ToString("0.##", CultureInfo.InvariantCulture);
        }

        private void TrimMode_Changed(object sender, RoutedEventArgs e)
        {
            if (_syncingDock || _trimSourcePath == null) return;
            if (TrimJoin.IsChecked == true) _joinedFiles.Add(_trimSourcePath);
            else _joinedFiles.Remove(_trimSourcePath);
            SaveQueue();
            UpdateTrimSummary();
        }

        private void TrimSetStartFromPlayhead_Click(object sender, RoutedEventArgs e)
        {
            if (PreviewVideo.NaturalDuration.HasTimeSpan)
                TxtTrimStart.Text = PreviewVideo.Position.TotalSeconds.ToString("0.##", CultureInfo.InvariantCulture);
        }

        private void TrimSetEndFromPlayhead_Click(object sender, RoutedEventArgs e)
        {
            if (PreviewVideo.NaturalDuration.HasTimeSpan)
                TxtTrimEnd.Text = PreviewVideo.Position.TotalSeconds.ToString("0.##", CultureInfo.InvariantCulture);
        }

        private void TrimApplySegment_Click(object sender, RoutedEventArgs e)
        {
            if (_trimSourcePath == null || !_trimPlans.TryGetValue(_trimSourcePath, out var segments)) return;
            if (_trimSegmentIndex < 0 || _trimSegmentIndex >= segments.Length) return;

            double start = Math.Max(0, ParseDoubleOrDefault(TxtTrimStart.Text, 0));
            bool untilEnd = string.IsNullOrWhiteSpace(TxtTrimEnd.Text);
            double end = untilEnd
                ? Math.Max(start + 1, PreviewVideo.NaturalDuration.HasTimeSpan ? PreviewVideo.NaturalDuration.TimeSpan.TotalSeconds : start + 15)
                : Math.Max(start + 0.01, ParseDoubleOrDefault(TxtTrimEnd.Text, start + 15));

            var updated = segments.ToArray();
            updated[_trimSegmentIndex] = new VideoSegment(Math.Round(start, 2), Math.Round(end, 2), untilEnd);
            SetTrimPlan(_trimSourcePath, updated, _joinedFiles.Contains(_trimSourcePath));
            SaveQueue();
            UpdateTrimSummary();
            RefreshVideoRanges();
            RefreshTrimDock();
        }

        private void TrimAddSegment_Click(object sender, RoutedEventArgs e)
        {
            if (_trimSourcePath == null || !_trimPlans.TryGetValue(_trimSourcePath, out var segments)) return;
            double lastEnd = segments.Length > 0 ? segments[^1].End : 0;
            var updated = segments.Append(new VideoSegment(Math.Round(lastEnd, 2), Math.Round(lastEnd + 15, 2))).ToArray();
            _trimSegmentIndex = updated.Length - 1;
            SetTrimPlan(_trimSourcePath, updated, _joinedFiles.Contains(_trimSourcePath));
            SaveQueue();
            UpdateTrimSummary();
            RefreshVideoRanges();
            RefreshTrimDock();
        }

        private void TrimRemoveSegment_Click(object sender, RoutedEventArgs e)
        {
            if (_trimSourcePath == null || !_trimPlans.TryGetValue(_trimSourcePath, out var segments) || segments.Length <= 1) return;
            if (_trimSegmentIndex < 0 || _trimSegmentIndex >= segments.Length) return;
            var list = segments.ToList();
            list.RemoveAt(_trimSegmentIndex);
            _trimSegmentIndex = Math.Clamp(_trimSegmentIndex, 0, list.Count - 1);
            SetTrimPlan(_trimSourcePath, list, _joinedFiles.Contains(_trimSourcePath));
            SaveQueue();
            UpdateTrimSummary();
            RefreshVideoRanges();
            RefreshTrimDock();
        }

        private void SetTrimPlan(string path, IEnumerable<VideoSegment> segments, bool merge)
        {
            _trimPlans[path] = segments.ToArray();
            if (merge) _joinedFiles.Add(path);
            else _joinedFiles.Remove(path);
        }

        private void UpdateTrimSummary()
        {
            var trimItems = GetSelectedQueueItems().Where(i => i.IsVideo && i.AssignedTasks.Contains("trim_video")).ToList();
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

        // ================= 2. JOIN VIDEO INLINE DOCK =================

        private void SeedJoinFiles()
        {
            var assigned = _queueItems.Where(i => i.AssignedTasks.Contains("join_video"))
                .Select(i => i.FullPath).ToList();
            var ordered = ApplyDockOrder(assigned, _joinFiles);
            _joinFiles.Clear();
            _joinFiles.AddRange(ordered);
        }

        private void RemoveDockTask(string path, string key)
        {
            var item = _queueItems.FirstOrDefault(i => StringComparer.OrdinalIgnoreCase.Equals(i.FullPath, path));
            if (item == null) return;
            RemoveTask(item.AssignedTasks, key);
            RefreshItemModesLabel(item);
            SaveQueue();
            SyncInspectorFromSelection();
            Actions.Refresh();
        }

        private void RefreshJoinDock(int selected)
        {
            JoinFilesList.ItemsSource = _joinFiles
                .Select((p, i) => new DockItem($"{i + 1:D2}", Path.GetFileName(p), p))
                .ToList();
            if (_joinFiles.Count > 0)
                JoinFilesList.SelectedIndex = Math.Clamp(selected, 0, _joinFiles.Count - 1);
            TxtJoinSummary.Text = $"{_joinFiles.Count} video → 1 tệp MP4";
            BtnJoinRemove.IsEnabled = _joinFiles.Count > 0;
            UpdateJoinButtons();
        }

        private void JoinSelection_Changed(object sender, SelectionChangedEventArgs e) => UpdateJoinButtons();

        private void UpdateJoinButtons()
        {
            int i = JoinFilesList.SelectedIndex;
            BtnJoinLeft.IsEnabled = i > 0;
            BtnJoinRight.IsEnabled = i >= 0 && i < _joinFiles.Count - 1;
        }

        private void JoinMoveLeft_Click(object sender, RoutedEventArgs e) => MoveListItem(_joinFiles, JoinFilesList.SelectedIndex, -1, RefreshJoinDock);
        private void JoinMoveRight_Click(object sender, RoutedEventArgs e) => MoveListItem(_joinFiles, JoinFilesList.SelectedIndex, 1, RefreshJoinDock);

        private void JoinRemove_Click(object sender, RoutedEventArgs e)
        {
            int i = JoinFilesList.SelectedIndex;
            if (i < 0 || i >= _joinFiles.Count) return;
            RemoveDockTask(_joinFiles[i], "join_video");
            _joinFiles.RemoveAt(i);
            RefreshJoinDock(i);
        }

        private async Task<HashSet<string>?> JoinAsync(List<string> seedFiles, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var files = seedFiles.ToArray();
            if (files.Length < 2) throw new InvalidOperationException("Cần ít nhất 2 video để nối.");
            var status = await _mediaService.GetFFmpegStatusAsync();
            ct.ThrowIfCancellationRequested();
            if (!status.isAvailable) throw new InvalidOperationException("Chọn FFmpeg trong Profile & Cài đặt → Công cụ & Dữ liệu.");
            string folder = _outputDirectory();
            string output = OutputPath.Unique(folder, files[0], ".mp4", "_joined");
            await _mediaService.JoinVideosAsync(files, output, ct);
            ct.ThrowIfCancellationRequested();
            _lastOutputDirectory = folder;
            Logger.Success($"[Nối video] Đã xuất {output}");
            _record("media_join_video", "Nối Video", $"{files.Length} video");
            return files.ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        // ================= 3. COLLAGE INLINE DOCK =================

        private void SeedCollageFiles()
        {
            var assigned = _queueItems.Where(i => i.AssignedTasks.Contains("collage_images")).ToList();
            bool video = QueueListBox.SelectedItem is MediaQueueItem selected &&
                assigned.Any(i => i.IsVideo == selected.IsVideo)
                ? selected.IsVideo : assigned.FirstOrDefault()?.IsVideo ?? false;
            _collageVideoMode = video;
            var seed = assigned.Where(i => i.IsVideo == video).Select(i => i.FullPath).ToList();
            var ordered = ApplyDockOrder(seed, _collageFiles);
            _collageFiles.Clear();
            _collageFiles.AddRange(ordered);
        }

        private CollageOptions BuildCollageOptions(int fileCount, bool video)
        {
            int cols = 0, rows = 0;
            string tag = (CmbCollageLayout.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "0x0";
            if (tag == "custom")
            {
                cols = int.TryParse(TxtCollageCols.Text.Trim(), out int c) ? Math.Clamp(c, 1, 10) : 2;
                rows = int.TryParse(TxtCollageRows.Text.Trim(), out int r) ? Math.Clamp(r, 1, 10) : 2;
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
            return new CollageOptions(cols, rows, video ? 0 : 8, System.Windows.Media.Colors.White);
        }

        private void RefreshCollageDock(int selected)
        {
            CollageFilesList.ItemsSource = _collageFiles
                .Select((p, i) => new DockItem($"{i + 1:D2}", Path.GetFileName(p), p))
                .ToList();
            if (_collageFiles.Count > 0)
                CollageFilesList.SelectedIndex = Math.Clamp(selected, 0, _collageFiles.Count - 1);

            string tag = (CmbCollageLayout.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "0x0";
            PanelCollageCustom.Visibility = tag == "custom" ? Visibility.Visible : Visibility.Collapsed;

            var opt = BuildCollageOptions(_collageFiles.Count, _collageVideoMode);
            var (cols, rows) = MediaService.ResolveCollageGrid(_collageFiles.Count, opt.Columns, opt.Rows);
            string kind = _collageVideoMode ? "video" : "ảnh";
            TxtCollageSummary.Text = _collageFiles.Count == 0
                ? $"0 {kind}"
                : $"{_collageFiles.Count} {kind} → {cols}×{rows}";
            BtnCollageRemove.IsEnabled = _collageFiles.Count > 0;
            UpdateCollageButtons();
            if (_activeDockTab == "collage") ScheduleCollagePreview(cols, rows, opt);
        }

        private async void ScheduleCollagePreview(int cols, int rows, CollageOptions opt)
        {
            _collagePreviewCts?.Cancel();
            if (_collageFiles.Count == 0)
            {
                RestoreSelectedPreview();
                return;
            }

            using var cts = new CancellationTokenSource();
            _collagePreviewCts = cts;
            var paths = _collageFiles.Take(cols * rows).ToList();
            bool video = _collageVideoMode;

            try
            {
                await Task.Delay(50, cts.Token);
                var thumbs = new List<BitmapSource?>(paths.Count);
                foreach (string path in paths)
                {
                    cts.Token.ThrowIfCancellationRequested();
                    if (!_collageThumbCache.TryGetValue(path, out var bmp))
                    {
                        bmp = video
                            ? await _mediaService.ReadTrimFrameAsync(path, 0, cts.Token, 480)
                            : await Task.Run(() => _mediaService.LoadImageForPreview(path, 480), cts.Token);
                        cts.Token.ThrowIfCancellationRequested();
                        if (bmp != null) _collageThumbCache[path] = bmp;
                    }
                    thumbs.Add(bmp);
                }

                if (cts.IsCancellationRequested || _activeDockTab != "collage") return;
                int maxSide = Math.Max(cols, rows);
                int cellSize = Math.Clamp(640 / maxSide, 60, 260);
                int gap = Math.Max(0, (int)Math.Round(opt.GapPx * (cellSize / (double)MediaService.CollageImageSide(cols, rows, opt.GapPx))));
                var preview = MediaService.RenderCollageBitmap(thumbs, cols, rows, cellSize, cellSize, gap, opt.EffectiveBackground);

                StopPreviewVideo();
                PreviewVideo.Visibility = Visibility.Collapsed;
                VideoTransportBar.Visibility = Visibility.Collapsed;
                PreviewEmptyState.Visibility = Visibility.Collapsed;
                PreviewImage.Source = preview;
                PreviewImage.Visibility = Visibility.Visible;
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested) { }
            catch (Exception ex)
            {
                Logger.Warning($"[Ghép khung] Không tạo được xem trước: {ex.Message}");
            }
            finally
            {
                if (_collagePreviewCts == cts) _collagePreviewCts = null;
            }
        }

        private void CollageSelection_Changed(object sender, SelectionChangedEventArgs e) => UpdateCollageButtons();

        private void UpdateCollageButtons()
        {
            int i = CollageFilesList.SelectedIndex;
            BtnCollageLeft.IsEnabled = i > 0;
            BtnCollageRight.IsEnabled = i >= 0 && i < _collageFiles.Count - 1;
        }

        private void CollageLayout_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded) RefreshCollageDock(CollageFilesList.SelectedIndex);
        }

        private void CollageCustom_Changed(object sender, TextChangedEventArgs e)
        {
            if (IsLoaded) RefreshCollageDock(CollageFilesList.SelectedIndex);
        }

        private void CollageMoveLeft_Click(object sender, RoutedEventArgs e) => MoveListItem(_collageFiles, CollageFilesList.SelectedIndex, -1, RefreshCollageDock);
        private void CollageMoveRight_Click(object sender, RoutedEventArgs e) => MoveListItem(_collageFiles, CollageFilesList.SelectedIndex, 1, RefreshCollageDock);

        private void CollageRemove_Click(object sender, RoutedEventArgs e)
        {
            int i = CollageFilesList.SelectedIndex;
            if (i < 0 || i >= _collageFiles.Count) return;
            RemoveDockTask(_collageFiles[i], "collage_images");
            _collageFiles.RemoveAt(i);
            RefreshCollageDock(i);
        }

        private async Task<HashSet<string>?> CollageAsync(List<string> seedFiles, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (seedFiles.Count == 0) throw new InvalidOperationException("Cần ít nhất 1 tệp để ghép khung.");
            bool video = MediaService.IsVideoFile(seedFiles.First());
            if (video && !(await _mediaService.GetFFmpegStatusAsync()).isAvailable)
                throw new InvalidOperationException("Chọn FFmpeg trong Profile & Cài đặt → Công cụ & Dữ liệu.");
            ct.ThrowIfCancellationRequested();

            var files = seedFiles.ToArray();
            var options = BuildCollageOptions(files.Length, video);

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

        // ================= 4. FORMAT & 5. ENHANCE INLINE DOCK =================

        private void SyncFormatDock()
        {
            _syncingDock = true;
            RbFmtAuto.IsChecked = _isAutoFormatMode;
            RbFmtCustom.IsChecked = !_isAutoFormatMode;
            SelectComboByTag(CmbFmtImage, _customImageFormat);
            SelectComboByTag(CmbFmtVideo, _customVideoFormat);
            CmbFmtQuality.SelectedIndex = Math.Clamp(_customFormatQuality, 0, 2);
            CmbFmtImage.IsEnabled = CmbFmtVideo.IsEnabled = CmbFmtQuality.IsEnabled = !_isAutoFormatMode;
            _syncingDock = false;
        }

        private void FormatSetting_Changed(object sender, RoutedEventArgs e)
        {
            if (_syncingDock || !IsLoaded) return;
            bool auto = RbFmtAuto.IsChecked == true;
            CmbFmtImage.IsEnabled = CmbFmtVideo.IsEnabled = CmbFmtQuality.IsEnabled = !auto;
            string img = (CmbFmtImage.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "auto";
            string vid = (CmbFmtVideo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? ".mp4";
            SetFormat(auto, img, vid, Math.Max(0, CmbFmtQuality.SelectedIndex));
        }

        private void EnhanceSetting_Changed(object sender, RoutedEventArgs e)
        {
            _denoise = ChkEnhanceDenoise.IsChecked == true;
            _autoColor = ChkEnhanceAutoColor.IsChecked == true;
        }

        // ================= HELPERS =================

        private static string[] ApplyDockOrder(List<string> seedFiles, List<string> preferredOrder)
        {
            if (preferredOrder.Count == 0) return seedFiles.ToArray();
            var allowed = new HashSet<string>(seedFiles, StringComparer.OrdinalIgnoreCase);
            var ordered = new List<string>(seedFiles.Count);
            foreach (string path in preferredOrder)
            {
                if (allowed.Remove(path)) ordered.Add(path);
            }
            foreach (string path in seedFiles)
            {
                if (allowed.Remove(path)) ordered.Add(path);
            }
            return ordered.ToArray();
        }

        private static void MoveListItem(List<string> list, int index, int delta, Action<int> refresh)
        {
            int next = index + delta;
            if (index < 0 || next < 0 || next >= list.Count) return;
            (list[index], list[next]) = (list[next], list[index]);
            refresh(next);
        }

        private static void SelectComboByTag(ComboBox combo, string tag)
        {
            foreach (var item in combo.Items.OfType<ComboBoxItem>())
            {
                if (string.Equals(item.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase))
                {
                    combo.SelectedItem = item;
                    return;
                }
            }
            if (combo.Items.Count > 0) combo.SelectedIndex = 0;
        }
    }
}
