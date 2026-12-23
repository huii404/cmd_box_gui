using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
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
    public partial class MediaView : UserControl, IProcessingActions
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
            public Border? StepBar { get; init; }
            public TextBlock? StepText { get; init; }
            public Border? SettingsPanel { get; init; }
            public Func<string, string, MediaBatchOptions, CancellationToken, Task<string?>>? ExecuteStepAsync { get; init; }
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
            public bool CanRemove { get; private set; } = true;
            public void SetStatus(string status, bool busy = false)
            {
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
        private async void FfmpegSettings_Expanded(object sender, RoutedEventArgs e) =>
            await RefreshFfmpegStatusAsync(false);

        private async void BtnRefreshFfmpeg_Click(object sender, RoutedEventArgs e) => await RefreshFfmpegStatusAsync(true);

        private async void BtnBrowseFfmpeg_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Chọn tệp ffmpeg.exe",
                Filter = "FFmpeg Executable (ffmpeg.exe)|ffmpeg.exe|All Files (*.*)|*.*"
            };

            if (dlg.ShowDialog() == true && File.Exists(dlg.FileName))
            {
                _mediaService.SetManualFfmpegPath(dlg.FileName);
                await RefreshFfmpegStatusAsync(true);
            }
        }

        private async Task RefreshFfmpegStatusAsync(bool force)
        {
            var status = await _mediaService.GetFFmpegStatusAsync(force);
            TxtFfmpegPathInfo.Text = status.isAvailable
                ? $"Đang sử dụng: {status.path}"
                : "Chưa tìm thấy ffmpeg.exe.";
        }
        private readonly Dictionary<string, MediaTaskConfig> _tasks = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<MediaTaskConfig> _taskOrder = new();
        private readonly ObservableCollection<MediaQueueItem> _queueItems = new();
        private readonly List<string> _defaultTasks = [];
        private readonly DispatcherTimer _videoTimer;

        private bool _isAutoFormatMode = true;
        private string _customImageFormat = "auto";
        private string _customVideoFormat = ".mp4";
        private int _customFormatQuality = 0;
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
        private const string ImageFilter = "Image Files|*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.ico;*.tiff;*.tif;*.gif;*.heic;*.heif;*.avif;*.jfif|All Files (*.*)|*.*";
        private CollageOptions _lastCollageOptions = new();
        private double _lastNonZeroAudioPercent = 150;

        private readonly MediaQueueStore? _queueStore;
        private bool _queueRestored;
        private readonly Func<string> _outputDirectory;
        private readonly Action<string, string, string> _record;

        private readonly Func<List<string>, string[]?> _chooseJoinFiles;

        public MediaView() : this(OutputPath.DefaultDirectory,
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
            Actions.Attach(this);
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
                ExecuteStepAsync = _mediaService.EnhanceStepAsync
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
                ExecuteStepAsync = _mediaService.ExifStepAsync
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
                ExecuteStepAsync = _mediaService.ConvertStepAsync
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
                ExecuteStepAsync = _mediaService.CompressStepAsync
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
                ExecuteStepAsync = _mediaService.StripMetadataStepAsync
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
                ExecuteStepAsync = _mediaService.ExtractAudioStepAsync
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
                SettingsPanel = Settings_extract_frame,
                ExecuteStepAsync = _mediaService.ExtractFramesStepAsync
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
                SettingsPanel = Settings_join_video
            });

            RegisterTask(new MediaTaskConfig
            {
                Key = "video_audio",
                Title = "Âm Thanh Video",
                ShortLabel = "Âm",
                IsChainable = true,
                FileFilter = MediaService.IsVideoFile,
                Toggle = Tgl_video_audio,
                CardBorder = Card_video_audio,
                StepBar = StepBar_video_audio,
                StepText = TxtStep_video_audio,
                SettingsPanel = Settings_video_audio,
                ExecuteStepAsync = _mediaService.AudioLevelStepAsync
            });

            RegisterTask(new MediaTaskConfig
            {
                Key = "video_speed",
                Title = "Tốc Độ Video",
                ShortLabel = "Tốc độ",
                IsChainable = true,
                FileFilter = MediaService.IsVideoFile,
                Toggle = Tgl_video_speed,
                CardBorder = Card_video_speed,
                StepBar = StepBar_video_speed,
                StepText = TxtStep_video_speed,
                SettingsPanel = Settings_video_speed,
                ExecuteStepAsync = _mediaService.SpeedStepAsync
            });

            RegisterTask(new MediaTaskConfig
            {
                Key = "collage_images",
                Title = "Ghép khung ảnh / video",
                ShortLabel = "Ghép khung",
                IsChainable = false,
                FileFilter = p => MediaService.IsImageFile(p) || MediaService.IsVideoFile(p),
                Toggle = Tgl_collage_images,
                CardBorder = Card_collage_images,
                SettingsPanel = Settings_collage_images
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

    }
}
