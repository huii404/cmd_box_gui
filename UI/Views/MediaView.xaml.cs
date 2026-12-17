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
using System.Windows.Media;
using CMD_BOX_GUI.Core;
using CMD_BOX_GUI.Services;
using Microsoft.Win32;

namespace CMD_BOX_GUI.UI.Views
{
    public partial class MediaView : UserControl, IFileProcessingTab
    {
        private sealed class MediaCardConfig
        {
            public string Key { get; init; } = string.Empty;
            public string Title { get; init; } = string.Empty;
            public string DialogFilter { get; init; } = string.Empty;
            public Func<string, bool> FileFilter { get; init; } = _ => true;
            public TextBlock CountLabel { get; init; } = null!;
            public Border CardBorder { get; init; } = null!;
            public Func<string, string, CancellationToken, Task<bool>> ProcessFileAsync { get; init; } = null!;
            public List<string> Files { get; } = new();
        }

        private readonly MediaService _mediaService = new();
        private readonly Dictionary<string, MediaCardConfig> _cards = new(StringComparer.OrdinalIgnoreCase);
        private string _activeCardKey = "compress_media";
        private bool _isAutoFormatMode = true;
        private string _customImageFormat = "auto";
        private string _customVideoFormat = ".mp4";
        private int _customFormatQuality = 0;
        private bool _isRunning;
        private CancellationTokenSource? _cts;
        private string? _lastOutputDirectory;

        private const string MediaFilter = "Video & Ảnh|*.mp4;*.mkv;*.avi;*.mov;*.wmv;*.webm;*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.ico;*.gif;*.heic;*.heif;*.avif;*.jfif|Video Files|*.mp4;*.mkv;*.avi;*.mov;*.wmv;*.webm;*.flv;*.m4v|Image Files|*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.ico;*.tiff;*.gif;*.heic;*.heif;*.avif;*.jfif|All Files (*.*)|*.*";
        private const string VideoFilter = "Video Files|*.mp4;*.mkv;*.avi;*.mov;*.wmv;*.webm;*.flv;*.m4v;*.ts;*.3gp|All Files (*.*)|*.*";

        public MediaView()
        {
            InitializeComponent();
            InitializeCardRegistry();
            SetActiveCard("compress_media");
        }


        private void MediaView_Loaded(object sender, RoutedEventArgs e)
        {
            _ = RefreshFfmpegStatusAsync(false);
        }

        // =========================================================================
        // 1. ĐĂNG KÝ 6 CARD GỌN NHẸ (GỘP CHUNG VIDEO & ẢNH)
        // =========================================================================

        private void InitializeCardRegistry()
        {
            RegisterCard(new MediaCardConfig
            {
                Key = "compress_media",
                Title = "Nén Dung Lượng",
                DialogFilter = MediaFilter,
                FileFilter = p => MediaService.IsVideoFile(p) || MediaService.IsImageFile(p),
                CountLabel = TxtCount_compress_media,
                CardBorder = Card_compress_media,
                ProcessFileAsync = (input, outDir, ct) =>
                {
                    const int standardLevel = 1;
                    string ext = MediaService.IsVideoFile(input) ? ".mp4" : Path.GetExtension(input);
                    string outPath = BuildUniqueOutputPath(outDir, input, "", ext);
                    return _mediaService.CompressMediaAsync(input, outPath, standardLevel, ct);
                }
            });

            RegisterCard(new MediaCardConfig
            {
                Key = "convert_media",
                Title = "Đổi Định Dạng",
                DialogFilter = MediaFilter,
                FileFilter = p => MediaService.IsVideoFile(p) || MediaService.IsImageFile(p),
                CountLabel = TxtCount_convert_media,
                CardBorder = Card_convert_media,
                ProcessFileAsync = (input, outDir, ct) =>
                {
                    string ext = MediaService.ResolveTargetExtension(input, _isAutoFormatMode, _customImageFormat, _customVideoFormat);
                    int quality = _isAutoFormatMode ? 0 : _customFormatQuality;
                    string outPath = BuildUniqueOutputPath(outDir, input, "", ext);
                    return _mediaService.ConvertMediaFormatAsync(input, outPath, quality, ct);
                }
            });

            RegisterCard(new MediaCardConfig
            {
                Key = "enhance_media",
                Title = "Làm Nét Media",
                DialogFilter = MediaFilter,
                FileFilter = p => MediaService.IsVideoFile(p) || MediaService.IsImageFile(p),
                CountLabel = TxtCount_enhance_media,
                CardBorder = Card_enhance_media,
                ProcessFileAsync = (input, outDir, ct) =>
                {
                    int level = CmbEnhanceLevel.SelectedIndex;
                    string ext = MediaService.IsVideoFile(input) ? ".mp4" : Path.GetExtension(input);
                    string outPath = BuildUniqueOutputPath(outDir, input, "", ext);
                    return _mediaService.EnhanceMediaAsync(input, outPath, level, ct);
                }
            });

            RegisterCard(new MediaCardConfig
            {
                Key = "strip_metadata",
                Title = "Xóa Metadata",
                DialogFilter = MediaFilter,
                FileFilter = p => MediaService.IsVideoFile(p) || MediaService.IsImageFile(p),
                CountLabel = TxtCount_strip_metadata,
                CardBorder = Card_strip_metadata,
                ProcessFileAsync = (input, outDir, ct) =>
                {
                    string ext = MediaService.IsImageFile(input)
                        ? MediaService.GetDefaultTargetExtension(input)
                        : Path.GetExtension(input);
                    string outPath = BuildUniqueOutputPath(outDir, input, "", ext);
                    return _mediaService.StripMetadataAsync(input, outPath, ct);
                }
            });

            RegisterCard(new MediaCardConfig
            {
                Key = "exif_frame",
                Title = "Tạo Khung EXIF Ảnh",
                DialogFilter = "Image Files|*.jpg;*.jpeg;*.png;*.webp;*.bmp;*.tiff;*.tif;*.jfif;*.heic;*.heif;*.avif|All Files (*.*)|*.*",
                FileFilter = MediaService.IsImageFile,
                CountLabel = TxtCount_exif_frame,
                CardBorder = Card_exif_frame,
                ProcessFileAsync = (input, outDir, ct) =>
                {
                    int style = CmbExifFrameStyle.SelectedIndex;
                    string ext = Path.GetExtension(input).Equals(".png", StringComparison.OrdinalIgnoreCase) ? ".png" : ".jpg";
                    string outPath = BuildUniqueOutputPath(outDir, input, "", ext);
                    return _mediaService.CreateExifFrameAsync(input, outPath, style, ct);
                }
            });

            RegisterCard(new MediaCardConfig
            {
                Key = "extract_audio",
                Title = "Tách Âm Thanh",
                DialogFilter = VideoFilter,
                FileFilter = MediaService.IsVideoFile,
                CountLabel = TxtCount_extract_audio,
                CardBorder = Card_extract_audio,
                ProcessFileAsync = (input, outDir, ct) =>
                {
                    string outPath = BuildUniqueOutputPath(outDir, input, "", ".mp3");
                    return _mediaService.ExtractAudioAsync(input, outPath, "mp3", ct);
                }
            });

            RegisterCard(new MediaCardConfig
            {
                Key = "trim_video",
                Title = "Cắt Video Nhanh",
                DialogFilter = VideoFilter,
                FileFilter = MediaService.IsVideoFile,
                CountLabel = TxtCount_trim_video,
                CardBorder = Card_trim_video,
                ProcessFileAsync = (input, outDir, ct) =>
                {
                    return _mediaService.ExportSegmentsAsync(input, _trimPlans.GetValueOrDefault(input, DefaultTrim), _joinedFiles.Contains(input),
                        suffix => BuildUniqueOutputPath(outDir, input, suffix, Path.GetExtension(input)), ct);
                }
            });

            RegisterCard(new MediaCardConfig
            {
                Key = "join_video",
                Title = "Nối Video",
                DialogFilter = VideoFilter,
                FileFilter = MediaService.IsVideoFile,
                CountLabel = TxtCount_join_video,
                CardBorder = Card_join_video
            });

            RegisterCard(new MediaCardConfig
            {
                Key = "extract_frame",
                Title = "Cắt Ảnh Từ Video",
                DialogFilter = VideoFilter,
                FileFilter = MediaService.IsVideoFile,
                CountLabel = TxtCount_extract_frame,
                CardBorder = Card_extract_frame,
                ProcessFileAsync = (input, outDir, ct) =>
                {
                    int count = Math.Clamp((int)Math.Round(ParseDoubleOrDefault(TxtFrameCount.Text, 5)), 1, 200);
                    string fmt = (CmbFrameFormat.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? ".png";
                    return _mediaService.ExtractMultipleFramesAsync(input, outDir, count, fmt, ct);
                }
            });
        }

        private void RegisterCard(MediaCardConfig config) => _cards[config.Key] = config;

        // =========================================================================
        // 2. QUẢN LÝ FILE TRÊN CARD
        // =========================================================================

        private void Card_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement el && el.Tag is string key)
            {
                SetActiveCard(key);
            }
        }

        internal void SetActiveCard(string key)
        {
            if (!_cards.TryGetValue(key, out var activeCard)) return;
            _activeCardKey = key;

            var activeBrush = TryFindResource("AccentCyan") as Brush ?? Brushes.DeepSkyBlue;
            var normalBrush = TryFindResource("BorderSubtle") as Brush ?? Brushes.DimGray;

            foreach (var c in _cards.Values)
            {
                if (c.CardBorder == null) continue;
                bool isSelected = string.Equals(c.Key, key, StringComparison.OrdinalIgnoreCase);
                c.CardBorder.BorderBrush = isSelected ? activeBrush : normalBrush;
                c.CardBorder.BorderThickness = new Thickness(isSelected ? 1.5 : 1);
            }

            UpdateGlobalRunButton();
        }

        private static readonly VideoSegment[] DefaultTrim = [new(0, 15)];
        private HashSet<string> _joinedFiles = new(StringComparer.OrdinalIgnoreCase);

        private Dictionary<string, VideoSegment[]> _trimPlans = new(StringComparer.OrdinalIgnoreCase);

        private async void OpenJoin_Click(object sender, RoutedEventArgs e)
        {
            if (_isRunning) return;
            SetActiveCard("join_video");
            await RunActiveCardAsync();
        }

        private async Task OpenJoinAsync()
        {
            if (_isRunning) return;
            var card = _cards["join_video"];
            var dialog = new JoinVideoWindow(_mediaService, card.Files, VideoFilter) { Owner = Window.GetWindow(this) };
            if (dialog.ShowDialog() != true) return;
            string[] files = dialog.Files.ToArray();
            card.Files.Clear();
            card.Files.AddRange(files);
            UpdateCardCountDisplay(card);
            _isRunning = true;
            using var operation = new CancellationTokenSource();
            _cts = operation;
            SetControlsEnabled(false);
            StatusBanner.ShowRunning("Đang chuẩn bị nối video…", 0, files.Length + 1);
            try
            {
                var status = await _mediaService.GetFFmpegStatusAsync();
                operation.Token.ThrowIfCancellationRequested();
                if (!status.isAvailable) { StatusBanner.ShowStatus("Chọn FFmpeg trong Cấu hình media."); return; }
                string folder = GetDefaultOutputDirectory();
                string output = BuildUniqueOutputPath(folder, files[0], "_joined", ".mp4");
                var progress = new Progress<int>(i =>
                {
                    if (_cts == operation)
                        StatusBanner.UpdateProgress(i, i == files.Length ? "Đang nối video…" :
                            $"[{i + 1}/{files.Length}] {Path.GetFileName(files[i])}");
                });
                await _mediaService.JoinVideosAsync(files, output, progress, operation.Token);
                _lastOutputDirectory = folder;
                Logger.Success($"[Nối video] Đã xuất {output}");
                StatusBanner.ShowStatus($"Đã nối {files.Length} video · {Path.GetFileName(output)}");
                TelemetryDbService.RecordUsage("media_join_video", card.Title, "Media", $"{files.Length} video");
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested)
            {
                StatusBanner.ShowStatus("Đã dừng nối video.");
            }
            catch (Exception ex)
            {
                Logger.Error($"[Nối video] {ex.Message}");
                StatusBanner.ShowStatus("Nối video thất bại. Xem log để biết chi tiết.");
            }
            finally
            {
                _cts = null;
                _isRunning = false;
                SetControlsEnabled(true);
            }
        }

        private async void OpenTrim_Click(object sender, RoutedEventArgs e)
        {
            if (_isRunning) return;
            SetActiveCard("trim_video");
            var card = _cards["trim_video"];
            if (card.Files.Count == 0)
            {
                var picker = new OpenFileDialog { Filter = card.DialogFilter, Multiselect = true };
                if (picker.ShowDialog() != true) return;
                AddFilesToCard(card, picker.FileNames);
                if (card.Files.Count == 0) return;
            }

            var dialog = new TrimVideoWindow(_mediaService, card.Files, _joinedFiles, _trimPlans)
            {
                Owner = Window.GetWindow(this)
            };
            if (dialog.ShowDialog() != true) return;

            _trimPlans = dialog.Plans.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray(), StringComparer.OrdinalIgnoreCase);
            _joinedFiles = dialog.JoinedFiles;
            UpdateTrimSummary(card);
            if (dialog.StartNow) await ExecuteCardsAsync([card]);
        }

        private void UpdateTrimSummary(MediaCardConfig card)
        {
            foreach (var path in _trimPlans.Keys.Where(p => !card.Files.Contains(p, StringComparer.OrdinalIgnoreCase)).ToArray())
                _trimPlans.Remove(path);
            _joinedFiles.RemoveWhere(path => !card.Files.Contains(path, StringComparer.OrdinalIgnoreCase));
            if (card.Files.Count == 0)
            {
                TrimSummary.Text = "Chọn video và đặt mốc cắt";
                return;
            }
            int outputs = card.Files.Sum(file => _joinedFiles.Contains(file) ? 1 :
                _trimPlans.GetValueOrDefault(file, DefaultTrim).Length);
            var first = _trimPlans.GetValueOrDefault(card.Files[0], DefaultTrim);
            TrimSummary.Text = card.Files.Count == 1 && first.Length == 1
                ? first[0].ToString() : $"{card.Files.Count} video → {outputs} tệp";
        }

        private void CardPickFiles_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement el || el.Tag is not string key) return;
            if (!_cards.TryGetValue(key, out var card)) return;

            SetActiveCard(key);

            var dlg = new OpenFileDialog
            {
                Filter = card.DialogFilter,
                Multiselect = true
            };

            if (dlg.ShowDialog() == true && dlg.FileNames.Length > 0)
            {
                AddFilesToCard(card, dlg.FileNames);
            }
        }

        internal void ScrollToTop() => CardScrollViewer.ScrollToTop();

        private void Card_Drop(object sender, DragEventArgs e)
        {
            if (sender is not FrameworkElement el || el.Tag is not string key) return;
            if (!_cards.TryGetValue(key, out var card)) return;
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            if (e.Data.GetData(DataFormats.FileDrop) is not string[] dropped) return;

            SetActiveCard(key);
            var valid = SystemCore.ExpandAndFilterPaths(dropped, card.FileFilter).ToArray();
            if (valid.Length > 0)
            {
                AddFilesToCard(card, valid);
            }
            else
            {
                StatusBanner.ShowStatus($"[{card.Title}] Không tìm thấy tệp phù hợp.");
            }
            e.Handled = true;
        }

        /// <summary>
        /// Tiếp nhận tệp từ bên ngoài (MainWindow kéo thả hoặc nút mở nhanh)
        /// </summary>
        public void ImportExternalFiles(string[] files)
        {
            if (files == null || files.Length == 0) return;

            var media = files.Where(f => File.Exists(f) && (MediaService.IsVideoFile(f) || MediaService.IsImageFile(f))).ToArray();

            if (media.Length > 0 && _cards.TryGetValue("compress_media", out var mediaCard))
            {
                AddFilesToCard(mediaCard, media);
                SetActiveCard("compress_media");
            }
        }

        private void AddFilesToCard(MediaCardConfig card, IEnumerable<string> paths)
        {
            int added = 0;
            int rejected = 0;
            foreach (var p in paths)
            {
                if (!File.Exists(p) || !card.FileFilter(p))
                {
                    rejected++;
                    continue;
                }
                if (!card.Files.Contains(p, StringComparer.OrdinalIgnoreCase))
                {
                    card.Files.Add(p);
                    added++;
                }
            }

            UpdateCardCountDisplay(card);
            string? statusMsg = null;
            if (added > 0)
            {
                statusMsg = $"[{card.Title}] Đã thêm {added} tệp (Tổng: {card.Files.Count} tệp).";
                Logger.Info($"[Media] [{card.Title}] Đã nạp {added} tệp.");
            }

            if (rejected > 0)
            {
                string message = $"[{card.Title}] Bỏ qua {rejected} tệp không hợp lệ.";
                statusMsg = added > 0 ? $"{statusMsg} {message}" : message;
                Logger.Warning(message);
            }

            if (statusMsg != null)
            {
                StatusBanner.ShowStatus(statusMsg);
            }
        }

        private void UpdateCardCountDisplay(MediaCardConfig card)
        {
            if (card.Key == "trim_video") UpdateTrimSummary(card);
            int count = card.Files.Count;
            card.CountLabel.Text = count == 0 ? "0 tệp" : $"📂 {count} tệp";
            card.CountLabel.Foreground = count > 0
                ? (TryFindResource("AccentSuccess") as Brush ?? Brushes.MediumSeaGreen)
                : (TryFindResource("TextSecondary") as Brush ?? Brushes.Gray);

            UpdateGlobalRunButton();
        }

        private bool _isBusy;
        private bool _isStopping;

        public string RunButtonText => _cards.TryGetValue(_activeCardKey, out var card)
            ? $"▶ Chạy: {card.Title} ({card.Files.Count})"
            : "▶ Chạy (0)";

        public string RunButtonToolTip => "Chỉ chạy 1 Card đang chọn để tiết kiệm tài nguyên";
        public bool IsBusy => _isBusy;
        public bool IsStopping => _isStopping;
        public event Action? ActionStateChanged;

        private void UpdateGlobalRunButton() => ActionStateChanged?.Invoke();

        // =========================================================================
        // 3. THỰC THI 1 CARD ĐANG CHỌN MỖI PHIÊN (TIẾT KIỆM TÀI NGUYÊN)
        // =========================================================================

        public async Task RunActiveCardAsync()
        {
            if (!_cards.TryGetValue(_activeCardKey, out var activeCard)) return;

            if (activeCard.Files.Count == 0)
            {
                var dlg = new OpenFileDialog
                {
                    Filter = activeCard.DialogFilter,
                    Multiselect = true
                };

                if (dlg.ShowDialog() == true && dlg.FileNames.Length > 0)
                {
                    AddFilesToCard(activeCard, dlg.FileNames);
                }

                if (activeCard.Files.Count == 0) return;
            }

            if (activeCard.Key == "join_video") await OpenJoinAsync();
            else await ExecuteCardsAsync(new[] { activeCard });
        }


        private async Task ExecuteCardsAsync(IReadOnlyList<MediaCardConfig> cardsToRun)
        {
            if (_isRunning) return;

            int totalFiles = cardsToRun.Sum(c => c.Files.Count);
            if (totalFiles == 0) return;

            _isRunning = true;
            _cts = new CancellationTokenSource();
            SetControlsEnabled(false);

            StatusBanner.ShowRunning($"[{cardsToRun[0].Title}] Đang chuẩn bị (0/{totalFiles})...", 0, totalFiles);

            int processed = 0;
            int successCount = 0;
            int failCount = 0;

            try
            {
                if (cardsToRun.Any(c => !string.Equals(c.Key, "exif_frame", StringComparison.OrdinalIgnoreCase)))
                {
                    var status = await _mediaService.GetFFmpegStatusAsync();
                    _cts.Token.ThrowIfCancellationRequested();
                    if (!status.isAvailable)
                    {
                        MessageBox.Show("Chưa tìm thấy ffmpeg.exe. Trong tab Media, cuộn đến Cấu hình media để chọn đường dẫn.", "Thiếu FFmpeg", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                }

                foreach (var card in cardsToRun)
                {
                    string baseOutDir = GetDefaultOutputDirectory();
                    string? cardOutDir = null;

                    try
                    {
                        foreach (var inputPath in card.Files.ToList())
                        {
                            _cts.Token.ThrowIfCancellationRequested();

                            processed++;
                            string fileName = Path.GetFileName(inputPath);
                            StatusBanner.UpdateProgress(processed - 1, $"[{card.Title}] Đang xử lý ({processed}/{totalFiles}): {fileName}...");

                            try
                            {
                                if (cardOutDir == null)
                                {
                                    cardOutDir = MediaService.CreateExportFolder(baseOutDir, $"{card.Key}_{DateTime.Now:yyyyMMdd_HHmmss}");
                                    _lastOutputDirectory = cardOutDir;
                                    Logger.Info($"[Media] [{card.Title}] Thư mục xuất: {cardOutDir}");
                                }

                                bool ok = await card.ProcessFileAsync(inputPath, cardOutDir, _cts.Token);
                                if (ok)
                                {
                                    successCount++;
                                    TelemetryDbService.RecordUsage($"media_{card.Key}", card.Title, "Media", fileName);
                                }
                                else failCount++;
                            }
                            catch (Exception ex) when (ex is not OperationCanceledException || !_cts.IsCancellationRequested)
                            {
                                failCount++;
                                Logger.Error($"[Media] [{card.Title}] Lỗi xử lý {fileName}: {ex.Message}");
                            }

                            StatusBanner.UpdateProgress(processed);
                        }
                    }
                    finally
                    {
                        if (cardOutDir != null && Directory.Exists(cardOutDir) && !Directory.EnumerateFileSystemEntries(cardOutDir).Any())
                        {
                            try
                            {
                                Directory.Delete(cardOutDir);
                                if (string.Equals(_lastOutputDirectory, cardOutDir, StringComparison.OrdinalIgnoreCase))
                                {
                                    _lastOutputDirectory = null;
                                }
                            }
                            catch { }
                        }
                    }
                }

                StatusBanner.ShowStatus($"Hoàn tất! Thành công: {successCount} tệp | Thất bại: {failCount} tệp.");
                Logger.Success($"[Media] Hoàn tất xử lý {processed} tệp (Thành công: {successCount}, Lỗi: {failCount}).");
            }
            catch (OperationCanceledException) when (_cts.IsCancellationRequested)
            {
                StatusBanner.ShowStatus($"Đã dừng. Thành công: {successCount} tệp | Thất bại: {failCount} tệp.");
                Logger.Warning("[Media] Đã dừng tác vụ theo yêu cầu người dùng.");
            }
            finally
            {
                _cts?.Dispose();
                _cts = null;
                _isRunning = false;
                SetControlsEnabled(true);
            }
        }

        private void BadgeCount_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if (sender is not FrameworkElement el || el.Tag is not string key) return;
            if (!_cards.TryGetValue(key, out var card)) return;

            SetActiveCard(key);
            FileQueuePopup.ShowFor(
                el,
                card.Title,
                card.Files,
                fullPath =>
                {
                    if (_isRunning) return;
                    card.Files.Remove(fullPath);
                    UpdateCardCountDisplay(card);
                    FileQueuePopup.Refresh(card.Title, card.Files);
                },
                () =>
                {
                    if (_isRunning) return;
                    card.Files.Clear();
                    UpdateCardCountDisplay(card);
                    StatusBanner.ShowStatus($"Đã xóa danh sách tệp của '{card.Title}'.");
                });
        }

        public void ClearActiveCard()
        {
            if (!_cards.TryGetValue(_activeCardKey, out var activeCard)) return;
            activeCard.Files.Clear();
            UpdateCardCountDisplay(activeCard);
            StatusBanner.ShowStatus($"Đã xóa danh sách tệp của '{activeCard.Title}'.");
        }

        public void OpenLastOutput()
        {
            string target = !string.IsNullOrWhiteSpace(_lastOutputDirectory) && Directory.Exists(_lastOutputDirectory)
                ? _lastOutputDirectory
                : GetDefaultOutputDirectory();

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
        // 4. TRẠNG THÁI FFMPEG & HELPERS
        // =========================================================================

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
            if (status.isAvailable)
            {
                StatusBanner.SetRightStatus("FFmpeg: Sẵn sàng ✓", "AccentSuccess");
                TxtFfmpegPathInfo.Text = $"Đang sử dụng: {status.path}";
            }
            else
            {
                StatusBanner.SetRightStatus("FFmpeg: Chưa tìm thấy ✕", "AccentDanger");
                TxtFfmpegPathInfo.Text = "Không tìm thấy ffmpeg.exe trong PATH hoặc thư mục ứng dụng. Nhấn nút bên dưới để chỉ định thủ công.";
            }
        }

        public void StopBatch()
        {
            _cts?.Cancel();
            _isStopping = true;
            ActionStateChanged?.Invoke();
            StatusBanner.UpdateProgress(0, "Đang dừng tác vụ...");
        }

        private void SetControlsEnabled(bool enabled)
        {
            _isBusy = !enabled;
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

        // =========================================================================
        // 5. BẢNG TÙY CHỈNH ĐỔI ĐỊNH DẠNG (MODAL OVERLAY)
        // =========================================================================

        private void BtnOpenFormatModal_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            SetActiveCard("convert_media");

            if (FormatPopup.IsOpen)
            {
                FormatPopup.IsOpen = false;
                return;
            }

            RbFormatAuto.IsChecked = _isAutoFormatMode;
            RbFormatCustom.IsChecked = !_isAutoFormatMode;
            SelectComboItemByTag(CmbFormatTargetImage, _customImageFormat);
            SelectComboItemByTag(CmbFormatTargetVideo, _customVideoFormat);
            CmbFormatQuality.SelectedIndex = Math.Clamp(_customFormatQuality, 0, 2);

            UpdateCustomFormatPanelState();
            FormatPopup.IsOpen = true;
        }

        private void BtnCloseFormatModal_Click(object sender, RoutedEventArgs e)
        {
            FormatPopup.IsOpen = false;
        }

        private void FormatModeRadio_Changed(object sender, RoutedEventArgs e)
        {
            UpdateCustomFormatPanelState();
        }

        private void UpdateCustomFormatPanelState()
        {
            if (PnlCustomFormatOptions == null) return;
            bool isCustom = RbFormatCustom?.IsChecked == true;
            PnlCustomFormatOptions.IsEnabled = isCustom;
            PnlCustomFormatOptions.Opacity = isCustom ? 1.0 : 0.6;
        }

        private void BtnResetFormatAuto_Click(object sender, RoutedEventArgs e)
        {
            RbFormatAuto.IsChecked = true;
            CmbFormatTargetImage.SelectedIndex = 0;
            CmbFormatTargetVideo.SelectedIndex = 0;
            CmbFormatQuality.SelectedIndex = 0;
            UpdateCustomFormatPanelState();
        }

        private void BtnApplyFormatModal_Click(object sender, RoutedEventArgs e)
        {
            _isAutoFormatMode = RbFormatAuto.IsChecked == true;
            _customImageFormat = (CmbFormatTargetImage.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "auto";
            _customVideoFormat = (CmbFormatTargetVideo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? ".mp4";
            _customFormatQuality = Math.Max(0, CmbFormatQuality.SelectedIndex);

            UpdateConvertModeSummary();
            FormatPopup.IsOpen = false;
        }

        private void UpdateConvertModeSummary()
        {
            if (_isAutoFormatMode)
            {
                TxtConvertModeSummary.Text = "Tự động: Ảnh giữ chuẩn (HEIC ➔ JPG) • Video ➔ MP4";
                BtnOpenFormatModal.Content = "🎛️ Bảng Định Dạng";
            }
            else
            {
                string imgLabel = _customImageFormat == "auto" ? "Tự động" : _customImageFormat.ToUpperInvariant();
                string vidLabel = _customVideoFormat == "keep" ? "Giữ gốc" : _customVideoFormat.ToUpperInvariant();
                TxtConvertModeSummary.Text = $"Tùy chỉnh: Ảnh ➔ {imgLabel} • Video ➔ {vidLabel}";
                BtnOpenFormatModal.Content = $"🎛️ {imgLabel} / {vidLabel}";
            }
        }

        private static void SelectComboItemByTag(ComboBox combo, string tag)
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
