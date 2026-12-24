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
using Microsoft.Win32;

namespace CMD_BOX_GUI.UI.Views
{
    public partial class MediaView
    {
        // =========================================================================
        // 2. HÀNG ĐỢI ĐỘC LẬP & SẮP XẾP THỨ TỰ BƯỚC (STEP PIPELINE)
        // =========================================================================

        private List<MediaQueueItem> GetSelectedQueueItems() =>
            QueueListBox.SelectedItems.Cast<MediaQueueItem>().ToList();

        private void BtnAddFiles_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Filter = MediaFilter,
                Multiselect = true
            };

            if (dlg.ShowDialog() == true && dlg.FileNames.Length > 0)
            {
                AddFilesToQueue(dlg.FileNames);
            }
        }

        private void BtnSelectAll_Click(object sender, RoutedEventArgs e)
        {
            if (_queueItems.Count == 0) return;

            if (QueueListBox.SelectedItems.Count == _queueItems.Count)
                QueueListBox.UnselectAll();
            else
                QueueListBox.SelectAll();
        }

        private void BtnRemoveQueueItem_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if (sender is not FrameworkElement el || el.Tag is not string path) return;

            RemoveQueueItem(path);
        }

        internal void RemoveQueueItem(string path)
        {
            var item = _queueItems.FirstOrDefault(i => string.Equals(i.FullPath, path, StringComparison.OrdinalIgnoreCase));
            if (item == null || !item.CanRemove) return;

            _pendingImages.Remove(item);
            _queueItems.Remove(item);
            SaveQueue();
            _trimPlans.Remove(path);
            _joinedFiles.Remove(path);
            _joinFiles.Remove(item.FullPath);
            _imageOrder.Remove(item.FullPath);
            _videoOrder.Remove(item.FullPath);
            SyncActiveDockFromQueue();

            UpdateQueueChrome();
            if (_queueItems.Count == 0) ClearPreview();
            else if (string.Equals(_currentPreviewPath, path, StringComparison.OrdinalIgnoreCase))
                QueueListBox.SelectedIndex = 0;

            SyncInspectorFromSelection();
            Actions.Refresh();
        }

        private void QueueListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var selected = GetSelectedQueueItems();
            SyncInspectorFromSelection();

            if (selected.Count > 0)
            {
                var previewTarget = selected[^1];
                if (!string.Equals(_currentPreviewPath, previewTarget.FullPath, StringComparison.OrdinalIgnoreCase))
                    LoadPreview(previewTarget);
            }
            else if (_queueItems.Count == 0)
            {
                ClearPreview();
            }

            UpdateQueueChrome();
            SyncActiveDockFromQueue();
        }

        private void Workspace_Drop(object sender, DragEventArgs e) => HandleDrop(e);
        private void QueuePane_Drop(object sender, DragEventArgs e) => HandleDrop(e);

        private void HandleDrop(DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            if (e.Data.GetData(DataFormats.FileDrop) is not string[] dropped) return;

            var valid = SystemCore.ExpandAndFilterPaths(dropped, p => MediaService.IsVideoFile(p) || MediaService.IsImageFile(p)).ToArray();
            if (valid.Length > 0)
                AddFilesToQueue(valid);
            e.Handled = true;
        }

        public void ImportExternalFiles(string[] files)
        {
            if (files == null || files.Length == 0) return;
            AddFilesToQueue(files);
        }

        private void SaveQueue() => _queueStore?.Save(_queueItems.Select(item =>
            new MediaQueueEntry(item.FullPath, item.AssignedTasks.ToArray(),
                _trimPlans.GetValueOrDefault(item.FullPath), _joinedFiles.Contains(item.FullPath))));

        private void RestoreQueue()
        {
            if (_queueRestored || _queueStore == null) return;
            _queueRestored = true;
            var saved = _queueStore.Load();
            if (saved.Length == 0) return;
            AppendFiles(saved, restoring: true);
            if (_queueItems.Count != saved.Length) SaveQueue();
        }

        private void AddFilesToQueue(IEnumerable<string> paths)
        {
            // An external drop can arrive before WPF raises Loaded.
            RestoreQueue();
            AppendFiles(paths.Select(path => new MediaQueueEntry(path)), restoring: false);
        }

        private void AppendFiles(IEnumerable<MediaQueueEntry> entries, bool restoring)
        {
            var known = _queueItems.Select(i => i.FullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
            int added = 0;
            int rejected = 0;
            MediaQueueItem? firstAdded = null;

            string[] inherited = restoring ? [] : _defaultTasks.ToArray();

            foreach (var entry in entries)
            {
                string p = entry.Path;
                if (string.IsNullOrWhiteSpace(p) || !Path.IsPathFullyQualified(p) || !File.Exists(p) || (!MediaService.IsVideoFile(p) && !MediaService.IsImageFile(p)))
                {
                    rejected++;
                    continue;
                }

                if (!known.Add(p))
                    continue;

                var item = CreateQueueItem(p);
                foreach (var key in entry.Tasks ?? inherited)
                {
                    if (!string.IsNullOrWhiteSpace(key) && _tasks.TryGetValue(key, out var task) && task.FileFilter(p))
                        AddTaskInOrder(item.AssignedTasks, task.Key);
                }
                if (item.IsVideo && entry.Segments is { Length: > 0 } segments &&
                    segments.All(s => double.IsFinite(s.Start) && double.IsFinite(s.End) && s.Start >= 0 && s.End > s.Start))
                {
                    SetTrimPlan(p, segments, entry.Merge);
                }
                RefreshItemModesLabel(item);
                _queueItems.Add(item);
                _ = LoadThumbnailAsync(item);
                firstAdded ??= item;
                added++;
            }

            if (!restoring && added > 0) SaveQueue();
            if (firstAdded != null && QueueListBox.SelectedItems.Count == 0)
                QueueListBox.SelectedItem = firstAdded;

            UpdateQueueChrome();
            SyncInspectorFromSelection();
            Actions.Refresh();

            if (added > 0) SyncActiveDockFromQueue();
            if (added > 0)
                Logger.Info($"[Media] Đã nạp {added} tệp vào hàng đợi (Tổng: {_queueItems.Count} tệp).");
            if (rejected > 0)
                Logger.Warning($"[Media] Bỏ qua {rejected} tệp không phải ảnh/video hợp lệ.");
        }

        private readonly HashSet<MediaQueueItem> _pendingImages = new();
        private readonly SemaphoreSlim _thumbnailSlots = new(3);

        private async Task LoadThumbnailAsync(MediaQueueItem item)
        {
            _pendingImages.Add(item);
            await _thumbnailSlots.WaitAsync();
            try
            {
                if (!_pendingImages.Remove(item)) return;
                if (item.IsVideo)
                {
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                    var frame = await _mediaService.ReadTrimFrameAsync(item.FullPath, 0, timeout.Token, 96);
                    if (frame != null) item.SetThumbnail(frame);
                    return;
                }
                var image = await Task.Run(() =>
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.DecodePixelWidth = 96;
                    bmp.UriSource = new Uri(item.FullPath);
                    bmp.EndInit();
                    bmp.Freeze();
                    return bmp;
                });
                await Dispatcher.InvokeAsync(() => item.SetThumbnail(image));
            }
            catch (OperationCanceledException) { /* Keep the file type badge. */ }
            catch (Exception ex) { Logger.Warning($"[Media] Thumbnail {item.FileName}: {ex.Message}"); }
            finally { _thumbnailSlots.Release(); }
        }

        private static MediaQueueItem CreateQueueItem(string path)
        {
            string ext = Path.GetExtension(path).TrimStart('.').ToUpperInvariant();
            if (string.IsNullOrEmpty(ext)) ext = "FILE";
            bool isVideo = MediaService.IsVideoFile(path);
            string sizeText = "—";
            try
            {
                var info = new FileInfo(path);
                if (info.Exists) sizeText = SystemCore.FormatBytes(info.Length);
            }
            catch (Exception error) { Logger.Warning($"[Media] Đọc kích thước {path}: {error.Message}"); }

            return new MediaQueueItem
            {
                FullPath = path,
                FileName = Path.GetFileName(path),
                Badge = ext.Length > 4 ? ext[..4] : ext,
                MetaText = $"{(isVideo ? "Video" : "Ảnh")} • {sizeText}",
                IsVideo = isVideo
            };
        }

        private void RefreshItemModesLabel(MediaQueueItem item)
        {
            var chain = item.AssignedTasks
                .Where(k => _tasks.TryGetValue(k, out var t) && t.IsChainable)
                .Select((k, idx) => $"{idx + 1}.{_tasks[k].ShortLabel}")
                .ToList();

            var extras = item.AssignedTasks
                .Where(k => _tasks.TryGetValue(k, out var t) && !t.IsChainable)
                .Select(k => _tasks[k].ShortLabel)
                .ToList();

            var parts = new List<string>();
            if (chain.Count == 1)
                parts.Add(_tasks[item.AssignedTasks.First(k => _tasks[k].IsChainable)].ShortLabel);
            else if (chain.Count > 1)
                parts.Add(string.Join(" → ", chain));

            if (extras.Count > 0)
                parts.Add(string.Join(" • ", extras));

            if (parts.Count == 0)
            {
                item.ModesSummary = "Chưa chọn tác vụ";
                if (TryFindResource("TextMuted") is Brush muted) item.ModesBrush = muted;
            }
            else
            {
                item.ModesSummary = string.Join(" + ", parts);
                if (TryFindResource("AccentCyan") is Brush cyan) item.ModesBrush = cyan;
            }
        }

        private void UpdateQueueChrome()
        {
            TxtQueueCount.Text = _queueItems.Count.ToString();
            bool isEmpty = _queueItems.Count == 0;
            QueueEmptyState.Visibility = isEmpty ? Visibility.Visible : Visibility.Collapsed;
            QueueListBox.Visibility = isEmpty ? Visibility.Collapsed : Visibility.Visible;
            BtnSelectAll.Content = (!isEmpty && QueueListBox.SelectedItems.Count == _queueItems.Count) ? "Bỏ chọn" : "Chọn hết";
            UpdateTrimSummary();
        }

        private List<string> GetActiveOrderedTaskKeys()
        {
            var selected = GetSelectedQueueItems();
            if (selected.Count > 0) return selected[0].AssignedTasks.ToList();
            return _defaultTasks.ToList();
        }

        private void TaskToggle_Click(object sender, RoutedEventArgs e)
        {
            if (_isSyncingToggles) return;
            if (sender is not CheckBox chk || chk.Tag is not string key) return;
            if (!_tasks.TryGetValue(key, out var task)) return;

            var selected = GetSelectedQueueItems();
            int enabled = selected.Count(i => i.AssignedTasks.Contains(key));
            bool isOn = chk.IsChecked == true || (enabled > 0 && enabled < selected.Count &&
                selected.Any(i => !i.AssignedTasks.Contains(key) && task.FileFilter(i.FullPath)));

            if (selected.Count > 0)
            {
                int skipped = 0;
                foreach (var item in selected)
                {
                    if (isOn)
                    {
                        if (task.FileFilter(item.FullPath))
                            AddTaskInOrder(item.AssignedTasks, key);
                        else
                            skipped++;
                    }
                    else
                    {
                        RemoveTask(item.AssignedTasks, key);
                    }
                    RefreshItemModesLabel(item);
                }

                if (skipped > 0)
                    Logger.Warning($"[Media] [{task.Title}] Bỏ qua {skipped} tệp không tương thích.");
            }
            else
            {
                if (isOn) AddTaskInOrder(_defaultTasks, key);
                else RemoveTask(_defaultTasks, key);
            }

            if (selected.Count > 0) SaveQueue();
            SyncInspectorFromSelection();
            Actions.Refresh();
            OnTaskToggledForDock(key, isOn);
        }

        private void BtnStepUp_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement el || el.Tag is not string key) return;
            MoveStep(key, -1);
        }

        private void BtnStepDown_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement el || el.Tag is not string key) return;
            MoveStep(key, +1);
        }

        private void MoveStep(string key, int delta)
        {
            var selected = GetSelectedQueueItems();
            var targetLists = selected.Count > 0
                ? selected.Select(i => i.AssignedTasks).ToList()
                : [_defaultTasks];

            foreach (var list in targetLists)
            {
                var chainOnly = list.Where(k => _tasks.TryGetValue(k, out var t) && t.IsChainable).ToList();
                int idx = chainOnly.FindIndex(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase));
                if (idx < 0) continue;

                int targetIdx = idx + delta;
                if (targetIdx < 0 || targetIdx >= chainOnly.Count) continue;

                // Swap inside chainOnly and rebuild list preserving non-chainable tasks
                (chainOnly[idx], chainOnly[targetIdx]) = (chainOnly[targetIdx], chainOnly[idx]);
                var extras = list.Where(k => _tasks.TryGetValue(k, out var t) && !t.IsChainable).ToList();
                list.Clear();
                list.AddRange(chainOnly);
                list.AddRange(extras);
            }

            foreach (var item in selected) RefreshItemModesLabel(item);
            if (selected.Count > 0) SaveQueue();
            SyncInspectorFromSelection();
        }

        private void BtnApplyAll_Click(object sender, RoutedEventArgs e)
        {
            if (_queueItems.Count == 0)
            {
                Logger.Info("[Media] Hàng đợi trống — thêm tệp trước khi áp dụng.");
                return;
            }

            var selected = GetSelectedQueueItems();
            var activeKeys = GetActiveOrderedTaskKeys();
            if (activeKeys.Count == 0 || selected.Any(i => !i.AssignedTasks.SequenceEqual(activeKeys))) return;

            int applied = 0;
            foreach (var item in _queueItems)
            {
                if (!activeKeys.All(key => _tasks[key].FileFilter(item.FullPath))) continue;
                item.AssignedTasks.Clear();
                item.AssignedTasks.AddRange(activeKeys);
                RefreshItemModesLabel(item);
                applied++;
            }

            if (applied > 0) SaveQueue();
            Logger.Info($"[Media] Áp dụng cho {applied} tệp, giữ nguyên {_queueItems.Count - applied} tệp không tương thích.");
            SyncInspectorFromSelection();
            Actions.Refresh();
            SyncActiveDockFromQueue();
        }

        private void SyncInspectorFromSelection()
        {
            _isSyncingToggles = true;
            try
            {
                var selected = GetSelectedQueueItems();
                List<string> referenceOrder;

                if (selected.Count == 0)
                {
                    TxtInspectorScope.Text = "Mặc định";
                    referenceOrder = _defaultTasks;
                }
                else
                {
                    TxtInspectorScope.Text = selected.Count == 1 ? "1 tệp" : $"{selected.Count} tệp";
                    referenceOrder = selected[0].AssignedTasks;
                }

                bool mixed = selected.Any(i => !i.AssignedTasks.SequenceEqual(referenceOrder));
                BtnApplyAll.IsEnabled = !mixed && referenceOrder.Count > 0 && _queueItems.Count > 0;
                ToolTipService.SetShowOnDisabled(BtnApplyAll, true);
                BtnApplyAll.ToolTip = mixed ? "Chọn một tệp mẫu để áp dụng" :
                    "Thay chuỗi của các tệp tương thích, giữ nguyên các tệp khác";
                UpdateTrimSummary();
                RefreshVideoRanges();
                var chainOrder = referenceOrder
                    .Where(k => _tasks.TryGetValue(k, out var t) && t.IsChainable)
                    .ToList();

                foreach (var task in _taskOrder)
                {
                    bool isOn = selected.Count == 0
                        ? _defaultTasks.Contains(task.Key, StringComparer.OrdinalIgnoreCase)
                        : selected.Any(i => i.AssignedTasks.Contains(task.Key, StringComparer.OrdinalIgnoreCase));

                    bool partial = isOn && selected.Any(i => task.FileFilter(i.FullPath) && !i.AssignedTasks.Contains(task.Key));
                    task.Toggle.IsChecked = partial ? null : isOn;
                    task.Toggle.ToolTip = partial ? "Một số tệp đã bật. Bấm để bật cho các tệp tương thích." : task.Title;
                    if (task.CardBorder != null)
                    {
                        task.CardBorder.SetResourceReference(Border.BorderBrushProperty, isOn ? "AccentCyan" : "BorderSubtle");
                        task.CardBorder.BorderThickness = new Thickness(isOn ? 1.5 : 1);
                    }

                    if (task.SettingsPanel != null)
                        task.SettingsPanel.Visibility = isOn ? Visibility.Visible : Visibility.Collapsed;

                    if (task.IsChainable && task.StepBar != null && task.StepText != null)
                    {
                        int stepIdx = chainOrder.FindIndex(k => string.Equals(k, task.Key, StringComparison.OrdinalIgnoreCase));
                        bool showStep = !mixed && isOn && chainOrder.Count >= 2 && stepIdx >= 0;
                        task.StepBar.Visibility = showStep ? Visibility.Visible : Visibility.Collapsed;
                        if (showStep)
                        {
                            task.StepText.Text = $"Bước {stepIdx + 1}/{chainOrder.Count}";
                            if (task.StepBar.Child is DockPanel panel)
                                foreach (var group in panel.Children.OfType<StackPanel>())
                                    foreach (var button in group.Children.OfType<Button>())
                                        button.IsEnabled = Equals(button.Content, "↑") ? stepIdx > 0 : stepIdx < chainOrder.Count - 1;
                        }
                    }
                    else if (task.StepBar != null)
                    {
                        task.StepBar.Visibility = Visibility.Collapsed;
                    }
                }
            }
            finally
            {
                _isSyncingToggles = false;
            }
        }

    }
}
