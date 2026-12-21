using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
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
using System.Windows.Threading;
using CMD_BOX_GUI.Core;
using CMD_BOX_GUI.Services;
using CMD_BOX_GUI.UI.Dialogs;
using Microsoft.Win32;

namespace CMD_BOX_GUI.UI.Views
{
    public partial class MediaView : UserControl, IFileProcessingTab
    {
        private sealed class MediaTaskConfig
        {
            public string Key { get; init; } = string.Empty;
            public string Title { get; init; } = string.Empty;
            public string ShortLabel { get; init; } = string.Empty;
            public bool IsChainable { get; init; } = true;
            public Func<string, bool> FileFilter { get; init; } = _ => true;
            public CheckBox Toggle { get; init; } = null!;
            public Border CardBorder { get; init; } = null!;
            public Border StepBar { get; init; } = null!;
            public TextBlock StepText { get; init; } = null!;
            public Border? SettingsPanel { get; init; }
            public Func<string, string, BatchOptions, CancellationToken, Task<string?>>? ExecuteStepAsync { get; init; }
        }

        internal sealed class MediaQueueItem : INotifyPropertyChanged
        {
            public string FullPath { get; init; } = string.Empty;
            public string FileName { get; init; } = string.Empty;
            public string Badge { get; init; } = string.Empty;
            public string MetaText { get; init; } = string.Empty;
            public bool IsVideo { get; init; }
            public ImageSource? Thumbnail { get; private set; }
            public void SetThumbnail(ImageSource image)
            {
                Thumbnail = image;
                PropertyChanged?.Invoke(this, new(nameof(Thumbnail)));
                PropertyChanged?.Invoke(this, new(nameof(FallbackBadgeVisibility)));
            }

            public string DisplayStatus => string.IsNullOrEmpty(Status) ? MetaText : Status;
            public string Status { get; private set; } = "";
            public bool Completed { get; private set; }
            public bool CanRemove { get; private set; } = true;
            public void SetStatus(string status, bool busy = false, bool completed = false)
            {
                Completed = completed;
                Status = status;
                CanRemove = !busy;
                PropertyChanged?.Invoke(this, new(nameof(DisplayStatus)));
                PropertyChanged?.Invoke(this, new(nameof(CanRemove)));
            }
            public Visibility FallbackBadgeVisibility => Thumbnail == null ? Visibility.Visible : Visibility.Collapsed;
            // Ordered step list: preserves exact execution order when a file has N modes
            public List<string> AssignedTasks { get; } = new();

            private string _modesSummary = "Chưa chọn";
            public string ModesSummary
            {
                get => _modesSummary;
                set
                {
                    if (_modesSummary == value) return;
                    if (CanRemove) SetStatus("");
                    _modesSummary = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ModesSummary)));
                }
            }

            private Brush _modesBrush = Brushes.Gray;
            public Brush ModesBrush
            {
                get => _modesBrush;
                set
                {
                    if (_modesBrush == value) return;
                    _modesBrush = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ModesBrush)));
                }
            }

            public event PropertyChangedEventHandler? PropertyChanged;
        }

        private readonly MediaService _mediaService = new();
        internal MediaService Service => _mediaService;
        private readonly Dictionary<string, MediaTaskConfig> _tasks = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<MediaTaskConfig> _taskOrder = new();
        private readonly ObservableCollection<MediaQueueItem> _queueItems = new();
        private readonly List<string> _defaultTasks = [];
        private readonly DispatcherTimer _videoTimer;

        private bool _isAutoFormatMode = true;
        private string _customImageFormat = "auto";
        private string _customVideoFormat = ".mp4";
        private int _customFormatQuality = 0;
        private bool _isRunning;
        private bool _isStopping;
        private bool _isSyncingToggles;
        private CancellationTokenSource? _cts;
        private string? _lastOutputDirectory;

        private bool _isVideoPlaying;
        private bool _isDraggingSeek;
        private VideoSegment[] _ranges = [];
        private int _rangeIndex;
        private double _elapsedBeforeRange;
        private string? _currentPreviewPath;

        private static readonly VideoSegment[] DefaultTrim = [new(0, 15)];
        private readonly HashSet<string> _joinedFiles = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, VideoSegment[]> _trimPlans = new(StringComparer.OrdinalIgnoreCase);

        private const string MediaFilter = "Video & Ảnh|*.mp4;*.mkv;*.avi;*.mov;*.wmv;*.webm;*.flv;*.m4v;*.ts;*.3gp;*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.ico;*.tiff;*.tif;*.gif;*.heic;*.heif;*.avif;*.jfif|Video Files|*.mp4;*.mkv;*.avi;*.mov;*.wmv;*.webm;*.flv;*.m4v;*.ts;*.3gp|Image Files|*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.ico;*.tiff;*.tif;*.gif;*.heic;*.heif;*.avif;*.jfif|All Files (*.*)|*.*";
        private const string VideoFilter = "Video Files|*.mp4;*.mkv;*.avi;*.mov;*.wmv;*.webm;*.flv;*.m4v;*.ts;*.3gp|All Files (*.*)|*.*";

        private readonly MediaQueueStore? _queueStore;
        private bool _queueRestored;
        private readonly Func<string> _outputDirectory;
        private readonly Action<string, string, string> _record;

        private readonly Func<List<string>, string[]?> _chooseJoinFiles;

        public MediaView() : this(GetDefaultOutputDirectory,
            (key, title, detail) => TelemetryDbService.RecordUsage(key, title, "Media", detail),
            queueStore: new MediaQueueStore(MediaQueueStore.DefaultPath)) { }

        internal MediaView(Func<string> outputDirectory, Action<string, string, string> record,
            Func<List<string>, string[]?>? chooseJoinFiles = null, MediaQueueStore? queueStore = null)
        {
            _queueStore = queueStore;
            _outputDirectory = outputDirectory;
            _record = record;
            _chooseJoinFiles = chooseJoinFiles ?? ChooseJoinFiles;
            InitializeComponent();
            QueueListBox.ItemsSource = _queueItems;

            _videoTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
            _videoTimer.Tick += VideoTimer_Tick;
            IsVisibleChanged += (_, _) =>
            {
                if (!IsVisible) PausePreview();
            };

            InitializeTaskRegistry();
            SyncInspectorFromSelection();
            UpdateQueueChrome();
        }

        private void MediaView_Loaded(object sender, RoutedEventArgs e)
        {
            RestoreQueue();
            foreach (var item in _queueItems) RefreshItemModesLabel(item);
        }

        private void MediaView_Unloaded(object sender, RoutedEventArgs e)
        {
            PausePreview();
        }

        private void PausePreview()
        {
            _isDraggingSeek = false;
            if (!_isVideoPlaying) return;
            PreviewVideo.Pause();
            _videoTimer.Stop();
            _isVideoPlaying = false;
            BtnPlayPause.Content = "▶";
        }

        // =========================================================================
        // 1. ĐĂNG KÝ 9 TÁC VỤ & PHÂN LOẠI CHUỖI BƯỚC (CHAINABLE vs SIDE OUTPUT)
        // =========================================================================

        private void InitializeTaskRegistry()
        {

            RegisterTask(new MediaTaskConfig
            {
                Key = "trim_video",
                Title = "Cắt Video",
                ShortLabel = "Cắt",
                IsChainable = true,
                FileFilter = MediaService.IsVideoFile,
                Toggle = Tgl_trim_video,
                CardBorder = Card_trim_video,
                StepBar = StepBar_trim_video,
                StepText = TxtStep_trim_video,
                SettingsPanel = Settings_trim_video
            });

            RegisterTask(new MediaTaskConfig
            {
                Key = "enhance_media",
                Title = "Làm Nét Ảnh",
                ShortLabel = "Nét",
                IsChainable = true,
                FileFilter = MediaService.IsImageFile,
                Toggle = Tgl_enhance_media,
                CardBorder = Card_enhance_media,
                StepBar = StepBar_enhance_media,
                StepText = TxtStep_enhance_media,
                SettingsPanel = Settings_enhance_media,
                ExecuteStepAsync = async (input, outDir, options, ct) =>
                {
                    string ext = Path.GetExtension(input);
                    string outPath = BuildUniqueOutputPath(outDir, input, "", ext);
                    return await _mediaService.EnhanceMediaAsync(input, outPath, ct, options.Color, options.Denoise) ? outPath : null;
                }
            });

            RegisterTask(new MediaTaskConfig
            {
                Key = "exif_frame",
                Title = "Tạo Khung EXIF",
                ShortLabel = "EXIF",
                IsChainable = true,
                FileFilter = MediaService.IsImageFile,
                Toggle = Tgl_exif_frame,
                CardBorder = Card_exif_frame,
                StepBar = StepBar_exif_frame,
                StepText = TxtStep_exif_frame,
                SettingsPanel = Settings_exif_frame,
                ExecuteStepAsync = async (input, outDir, options, ct) =>
                {
                    int style = options.Style;
                    string ext = Path.GetExtension(input).Equals(".png", StringComparison.OrdinalIgnoreCase) ? ".png" : ".jpg";
                    string outPath = BuildUniqueOutputPath(outDir, input, "", ext);
                    return await _mediaService.CreateExifFrameAsync(input, outPath, style, ct) ? outPath : null;
                }
            });

            RegisterTask(new MediaTaskConfig
            {
                Key = "convert_media",
                Title = "Đổi Định Dạng",
                ShortLabel = "Đổi",
                IsChainable = true,
                FileFilter = p => MediaService.IsImageFile(p) || MediaService.IsVideoFile(p),
                Toggle = Tgl_convert_media,
                CardBorder = Card_convert_media,
                StepBar = StepBar_convert_media,
                StepText = TxtStep_convert_media,
                SettingsPanel = Settings_convert_media,
                ExecuteStepAsync = async (input, outDir, options, ct) =>
                {
                    string ext = MediaService.ResolveTargetExtension(input, options.Auto, options.Image, options.Video);
                    int quality = options.Auto ? 0 : options.Quality;
                    string outPath = BuildUniqueOutputPath(outDir, input, "", ext);
                    return await _mediaService.ConvertMediaFormatAsync(input, outPath, quality, ct) ? outPath : null;
                }
            });

            RegisterTask(new MediaTaskConfig
            {
                Key = "compress_media",
                Title = "Nén Dung Lượng",
                ShortLabel = "Nén",
                IsChainable = true,
                FileFilter = p => MediaService.IsImageFile(p) || MediaService.IsVideoFile(p),
                Toggle = Tgl_compress_media,
                CardBorder = Card_compress_media,
                StepBar = StepBar_compress_media,
                StepText = TxtStep_compress_media,
                ExecuteStepAsync = async (input, outDir, options, ct) =>
                {
                    const int standardLevel = 1;
                    string ext = MediaService.IsVideoFile(input) ? ".mp4" : Path.GetExtension(input);
                    string outPath = BuildUniqueOutputPath(outDir, input, "", ext);
                    return await _mediaService.CompressMediaAsync(input, outPath, standardLevel, ct) ? outPath : null;
                }
            });

            RegisterTask(new MediaTaskConfig
            {
                Key = "strip_metadata",
                Title = "Xóa Metadata",
                ShortLabel = "Metadata",
                IsChainable = true,
                FileFilter = p => MediaService.IsImageFile(p) || MediaService.IsVideoFile(p),
                Toggle = Tgl_strip_metadata,
                CardBorder = Card_strip_metadata,
                StepBar = StepBar_strip_metadata,
                StepText = TxtStep_strip_metadata,
                ExecuteStepAsync = async (input, outDir, options, ct) =>
                {
                    string ext = MediaService.IsImageFile(input)
                        ? MediaService.GetDefaultTargetExtension(input)
                        : Path.GetExtension(input);
                    string outPath = BuildUniqueOutputPath(outDir, input, "", ext);
                    return await _mediaService.StripMetadataAsync(input, outPath, ct) ? outPath : null;
                }
            });

            RegisterTask(new MediaTaskConfig
            {
                Key = "extract_audio",
                Title = "Tách MP3",
                ShortLabel = "MP3",
                IsChainable = false,
                FileFilter = MediaService.IsVideoFile,
                Toggle = Tgl_extract_audio,
                CardBorder = Card_extract_audio,
                StepBar = StepBar_extract_audio,
                StepText = TxtStep_extract_audio,
                ExecuteStepAsync = async (input, outDir, options, ct) =>
                {
                    string outPath = BuildUniqueOutputPath(outDir, input, "", ".mp3");
                    return await _mediaService.ExtractAudioAsync(input, outPath, "mp3", ct) ? outPath : null;
                }
            });

            RegisterTask(new MediaTaskConfig
            {
                Key = "extract_frame",
                Title = "Cắt Ảnh",
                ShortLabel = "Ảnh",
                IsChainable = false,
                FileFilter = MediaService.IsVideoFile,
                Toggle = Tgl_extract_frame,
                CardBorder = Card_extract_frame,
                StepBar = StepBar_extract_frame,
                StepText = TxtStep_extract_frame,
                SettingsPanel = Settings_extract_frame,
                ExecuteStepAsync = async (input, outDir, options, ct) =>
                {
                    int count = options.Count;
                    string fmt = options.Frame;
                    return await _mediaService.ExtractMultipleFramesAsync(input, outDir, count, fmt, ct) ? outDir : null;
                }
            });

            RegisterTask(new MediaTaskConfig
            {
                Key = "join_video",
                Title = "Nối Video",
                ShortLabel = "Nối",
                IsChainable = false,
                FileFilter = MediaService.IsVideoFile,
                Toggle = Tgl_join_video,
                CardBorder = Card_join_video,
                StepBar = StepBar_join_video,
                StepText = TxtStep_join_video,
                SettingsPanel = Settings_join_video
            });
        }

        private void RegisterTask(MediaTaskConfig config)
        {
            _tasks[config.Key] = config;
            _taskOrder.Add(config);
        }

        private static void AddTaskInOrder(List<string> list, string key)
        {
            if (!list.Contains(key, StringComparer.OrdinalIgnoreCase))
                list.Add(key);
        }

        private static void RemoveTask(List<string> list, string key)
        {
            list.RemoveAll(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase));
        }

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

            UpdateQueueChrome();
            if (_queueItems.Count == 0) ClearPreview();
            else if (string.Equals(_currentPreviewPath, path, StringComparison.OrdinalIgnoreCase))
                QueueListBox.SelectedIndex = 0;

            SyncInspectorFromSelection();
            UpdateGlobalRunButton();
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

        private void SaveQueue() => _queueStore?.Save(_queueItems.Select(item => item.FullPath));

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
            AppendFiles(paths, restoring: false);
        }

        private void AppendFiles(IEnumerable<string> paths, bool restoring)
        {
            var known = _queueItems.Select(i => i.FullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
            int added = 0;
            int rejected = 0;
            MediaQueueItem? firstAdded = null;

            string[] inherited = restoring ? [] : _defaultTasks.ToArray();

            foreach (var p in paths)
            {
                if (string.IsNullOrWhiteSpace(p) || !Path.IsPathFullyQualified(p) || !File.Exists(p) || (!MediaService.IsVideoFile(p) && !MediaService.IsImageFile(p)))
                {
                    rejected++;
                    continue;
                }

                if (!known.Add(p))
                    continue;

                var item = CreateQueueItem(p);
                foreach (var key in inherited)
                {
                    if (_tasks.TryGetValue(key, out var task) && task.FileFilter(p))
                        AddTaskInOrder(item.AssignedTasks, key);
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
            UpdateGlobalRunButton();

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
                if (info.Exists) sizeText = FormatFileSize(info.Length);
            }
            catch { }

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

            SyncInspectorFromSelection();
            UpdateGlobalRunButton();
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

            Logger.Info($"[Media] Áp dụng cho {applied} tệp, giữ nguyên {_queueItems.Count - applied} tệp không tương thích.");
            SyncInspectorFromSelection();
            UpdateGlobalRunButton();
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

                    if (task.IsChainable)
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
                    else
                    {
                        task.StepBar.Visibility = isOn ? Visibility.Visible : Visibility.Collapsed;
                    }
                }
            }
            finally
            {
                _isSyncingToggles = false;
            }
        }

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
            catch { }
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

        // =========================================================================
        // 4. CẮT & NỐI VIDEO (DIALOG CHUYÊN BIỆT)
        // =========================================================================

        private async void OpenJoin_Click(object sender, RoutedEventArgs e)
        {
            if (_isRunning) return;
            var joinFiles = _queueItems
                .Where(i => i.IsVideo && i.AssignedTasks.Contains("join_video", StringComparer.OrdinalIgnoreCase))
                .Select(i => i.FullPath)
                .ToList();

            if (joinFiles.Count == 0)
                joinFiles = _queueItems.Where(i => i.IsVideo).Select(i => i.FullPath).ToList();

            await OpenJoinAsync(joinFiles);
        }

        private async Task OpenJoinAsync(List<string> seedFiles)
        {
            if (_isRunning) return;
            _isRunning = true;
            using var operation = new CancellationTokenSource();
            _cts = operation;
            SetControlsEnabled(false);
            try
            {
                await JoinAsync(seedFiles, operation.Token);
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested)
            {
                Logger.Warning("[Nối video] Đã dừng nối video.");
            }
            catch (Exception ex)
            {
                Logger.Error($"[Nối video] {ex.Message}");
            }
            finally
            {
                _cts = null;
                _isRunning = false;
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
            string output = BuildUniqueOutputPath(folder, files[0], "_joined", ".mp4");
            await _mediaService.JoinVideosAsync(files, output, new Progress<int>(_ => { }), ct);
            ct.ThrowIfCancellationRequested();
            _lastOutputDirectory = folder;
            Logger.Success($"[Nối video] Đã xuất {output}");
            _record("media_join_video", "Nối Video", $"{files.Length} video");
            return files.ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        private async void OpenTrim_Click(object sender, RoutedEventArgs e)
        {
            if (_isRunning) return;
            var trimFiles = _queueItems
                .Where(i => i.IsVideo && i.AssignedTasks.Contains("trim_video", StringComparer.OrdinalIgnoreCase))
                .Select(i => i.FullPath)
                .ToList();

            if (trimFiles.Count == 0)
                trimFiles = _queueItems.Where(i => i.IsVideo).Select(i => i.FullPath).ToList();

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
            UpdateTrimSummary();
            RefreshVideoRanges();

            if (dialog.StartNow) await RunTrimAsync(trimFiles);
        }

        private Task RunTrimAsync(List<string> trimFiles)
        {
            var items = trimFiles
                .Select(f => _queueItems.FirstOrDefault(i => string.Equals(i.FullPath, f, StringComparison.OrdinalIgnoreCase)) ?? CreateQueueItem(f))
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
            _color = dialog.AutoColor.IsChecked == true ? dialog.ColorStrength : 0;
            _denoise = dialog.UseDenoise;
            EnhanceSettings.Content = $"AI 2× · {(_color > 0 ? $"Màu {_color}%" : "Cài đặt")}";
        }

        private sealed record BatchOptions(int Color, bool Denoise, int Style, bool Auto, string Image,
            string Video, int Quality, int Count, string Frame);

        private sealed record Job(MediaQueueItem Item, MediaTaskConfig[] Steps, VideoSegment[] Segments, bool Merge);

        private async Task<string[]> RunJobAsync(Job job, BatchOptions options, string folder, CancellationToken ct)
        {
            var item = job.Item;
            var chain = job.Steps.Where(t => t.IsChainable).ToArray();
            var extras = job.Steps.Where(t => !t.IsChainable).ToArray();
            int strip = Array.FindIndex(chain, t => t.Key == "strip_metadata");
            if (strip >= 0 && Array.FindIndex(chain, t => t.Key == "exif_frame") > strip)
                Logger.Warning($"[Media] {item.FileName}: Xóa metadata trước Khung EXIF có thể làm mất thông số.");

            string[] inputs = [item.FullPath];
            using var temp = chain.Length > 1 ? new MediaWorkspace() : null;
            for (int i = 0; i < chain.Length; i++)
            {
                var step = chain[i];
                string target = i == chain.Length - 1 ? folder : temp!.Path;
                item.SetStatus($"Bước {i + 1}/{chain.Length} · {step.ShortLabel}", true);
                Logger.Info($"[Media] {item.FileName} · {item.Status}");
                var next = new List<string>();
                foreach (var input in inputs)
                {
                    ct.ThrowIfCancellationRequested();
                    CheckInput(step, input);
                    string[] outputs;
                    if (step.Key == "trim_video")
                    {
                        outputs = await _mediaService.ExportSegmentsAsync(input, job.Segments, job.Merge,
                            suffix => BuildUniqueOutputPath(target, input, suffix, Path.GetExtension(input)), ct);
                    }
                    else
                    {
                        string? path = await step.ExecuteStepAsync!(input, target, options, ct);
                        outputs = path == null ? [] : [path];
                    }
                    ct.ThrowIfCancellationRequested();
                    if (outputs.Length == 0 || outputs.Any(path => !File.Exists(path)))
                        throw new IOException($"Không xuất được {step.Title}.");
                    next.AddRange(outputs);
                }
                inputs = next.ToArray();
                _record($"media_{step.Key}", step.Title, item.FileName);
            }

            foreach (var extra in extras)
            {
                item.SetStatus(extra.Title, true);
                foreach (var input in inputs)
                {
                    ct.ThrowIfCancellationRequested();
                    CheckInput(extra, input);
                    if (extra.Key == "join_video") continue;
                    var result = await extra.ExecuteStepAsync!(input, folder, options, ct);
                    ct.ThrowIfCancellationRequested();
                    if (string.IsNullOrEmpty(result)) throw new IOException($"Không xuất được {extra.Title}.");
                }
                if (extra.Key != "join_video")
                    _record($"media_{extra.Key}", extra.Title, item.FileName);
            }
            return extras.Any(t => t.Key == "join_video") ? inputs : [];
        }

        private static void CheckInput(MediaTaskConfig step, string input)
        {
            if (!File.Exists(input)) throw new FileNotFoundException($"Không tìm thấy {input}.");
            if (!step.FileFilter(input))
                throw new InvalidDataException($"{step.Title} không hỗ trợ {Path.GetExtension(input)}.");
        }

        private sealed class MediaWorkspace : IDisposable
        {
            public string Path { get; } = Directory.CreateTempSubdirectory("cmd_box_media_").FullName;
            public void Dispose()
            {
                try { Directory.Delete(Path, recursive: true); }
                catch (Exception ex) { Logger.Warning($"[Media] Không dọn được {Path}: {ex.Message}"); }
            }
        }

        private async Task ExecutePerFilePipelinesAsync(List<MediaQueueItem> items, bool trimOnly = false)
        {
            if (_isRunning || items.Count == 0) return;
            var options = new BatchOptions(_color, _denoise, CmbExifFrameStyle.SelectedIndex,
                _isAutoFormatMode, _customImageFormat, _customVideoFormat, _customFormatQuality,
                Math.Clamp((int)Math.Round(ParseDoubleOrDefault(TxtFrameCount.Text, 5)), 1, 200),
                (CmbFrameFormat.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? ".png");
            var jobs = items.Select(item => new Job(item,
                trimOnly ? [_tasks["trim_video"]] : item.AssignedTasks.Select(k => _tasks[k]).ToArray(),
                _trimPlans.GetValueOrDefault(item.FullPath, DefaultTrim).ToArray(),
                _joinedFiles.Contains(item.FullPath))).ToArray();

            _isRunning = true;
            using var operation = new CancellationTokenSource();
            _cts = operation;
            var ct = operation.Token;
            SetControlsEnabled(false);
            foreach (var item in items) item.SetStatus("Đang chờ", true);
            string? folder = null;
            var pending = new Dictionary<MediaQueueItem, string[]>();
            try
            {
                if (jobs.Any(j => j.Steps.Any(t => t.Key is not ("exif_frame" or "enhance_media"))))
                {
                    var status = await _mediaService.GetFFmpegStatusAsync();
                    ct.ThrowIfCancellationRequested();
                    if (!status.isAvailable)
                        throw new InvalidOperationException("Chưa tìm thấy ffmpeg.exe. Chọn FFmpeg trong Cấu hình media.");
                }

                foreach (var job in jobs)
                {
                    ct.ThrowIfCancellationRequested();
                    var item = job.Item;
                    try
                    {
                        if (folder == null && job.Steps.Any(t => t.Key != "join_video"))
                        {
                            folder = MediaService.CreateExportFolder(_outputDirectory(),
                                $"media_pipeline_{DateTime.Now:yyyyMMdd_HHmmss}");
                            _lastOutputDirectory = folder;
                            Logger.Info($"[Media] Thư mục xuất: {folder}");
                        }
                        var candidates = await RunJobAsync(job, options, folder ?? "", ct);
                        ct.ThrowIfCancellationRequested();
                        if (candidates.Length > 0)
                        {
                            pending.Add(item, candidates);
                            item.SetStatus("Chờ nối", true);
                        }
                        else item.SetStatus("Hoàn tất", completed: true);
                    }
                    catch (Exception ex) when (!ct.IsCancellationRequested)
                    {
                        item.SetStatus("Thất bại");
                        Logger.Error($"[Media] {item.FileName}: {ex.Message}");
                    }
                }

                ct.ThrowIfCancellationRequested();
                if (pending.Count > 0)
                {
                    var candidates = pending.Values.SelectMany(paths => paths).ToList();
                    if (candidates.Count < 2)
                    {
                        Logger.Warning("[Nối video] Cần ít nhất 2 video.");
                        foreach (var item in pending.Keys) item.SetStatus("Thiếu video nối");
                    }
                    else
                    {
                        foreach (var item in pending.Keys) item.SetStatus("Đang nối", true);
                        var joined = await JoinAsync(candidates, ct);
                        ct.ThrowIfCancellationRequested();
                        foreach (var (item, paths) in pending)
                        {
                            if (joined == null) item.SetStatus("Đã hủy nối");
                            else if (paths.All(joined.Contains)) item.SetStatus("Hoàn tất", completed: true);
                            else item.SetStatus("Chưa nối đủ");
                        }
                    }
                }

                int success = items.Count(i => i.Completed);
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
                foreach (var item in items.Where(i => !i.CanRemove))
                    item.SetStatus(ct.IsCancellationRequested ? "Đã dừng" : "Thất bại");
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
    }
}
