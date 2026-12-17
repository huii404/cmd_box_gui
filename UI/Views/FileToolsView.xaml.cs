using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using CMD_BOX_GUI.Core;
using CMD_BOX_GUI.Services;
using Microsoft.Win32;

namespace CMD_BOX_GUI.UI.Views
{
    public partial class FileToolsView : UserControl, IFileProcessingTab
    {
        private sealed class FileCardConfig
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

        private readonly DocumentService _documentService = new();
        private readonly Dictionary<string, FileCardConfig> _cards = new(StringComparer.OrdinalIgnoreCase);
        private string _activeCardKey = "word_to_pdf";
        private bool _isRunning;
        private CancellationTokenSource? _cts;
        private string? _lastOutputDirectory;

        private const string WordFilter = "Tài liệu Word|*.docx;*.doc;*.rtf;*.odt|All Files (*.*)|*.*";

        public FileToolsView()
        {
            InitializeComponent();
            InitializeCardRegistry();
            SetActiveCard("word_to_pdf");
        }

        private void FileToolsView_Loaded(object sender, RoutedEventArgs e)
        {
            _ = RefreshEngineStatusAsync(false);
        }

        // =========================================================================
        // 1. ĐĂNG KÝ CARD CHỨC NĂNG FILE
        // =========================================================================

        private void InitializeCardRegistry()
        {
            RegisterCard(new FileCardConfig
            {
                Key = "word_to_pdf",
                Title = "Word ➔ PDF",
                DialogFilter = WordFilter,
                FileFilter = DocumentService.IsWordDocument,
                CountLabel = TxtCount_word_to_pdf,
                CardBorder = Card_word_to_pdf,
                ProcessFileAsync = (input, outDir, ct) =>
                {
                    string outPath = BuildUniqueOutputPath(outDir, input, ".pdf");
                    return _documentService.ConvertWordToPdfAsync(input, outPath, ct);
                }
            });
        }

        private void RegisterCard(FileCardConfig card)
        {
            _cards[card.Key] = card;
        }

        // =========================================================================
        // 2. CHỌN CARD & NẠP TỆP
        // =========================================================================

        private void Card_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.Tag is string key)
            {
                SetActiveCard(key);
            }
        }

        private void SetActiveCard(string key)
        {
            if (!_cards.ContainsKey(key)) return;
            _activeCardKey = key;

            foreach (var card in _cards.Values)
            {
                bool isSelected = string.Equals(card.Key, key, StringComparison.OrdinalIgnoreCase);
                card.CardBorder.SetResourceReference(Border.BorderBrushProperty, isSelected ? "AccentCyan" : "BorderSubtle");
                card.CardBorder.BorderThickness = new Thickness(isSelected ? 1.5 : 1);
            }

            UpdateGlobalRunButton();
        }

        private void CardPickFiles_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement fe || fe.Tag is not string key) return;
            if (!_cards.TryGetValue(key, out var card)) return;

            SetActiveCard(key);

            var dlg = new OpenFileDialog
            {
                Title = $"Chọn tệp cho [{card.Title}]",
                Filter = card.DialogFilter,
                Multiselect = true
            };

            if (dlg.ShowDialog() == true && dlg.FileNames.Length > 0)
            {
                AddFilesToCard(card, dlg.FileNames);
            }
        }

        private void Card_Drop(object sender, DragEventArgs e)
        {
            if (sender is not FrameworkElement fe || fe.Tag is not string key) return;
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
        /// Tiếp nhận tệp từ bên ngoài (MainWindow kéo thả hoặc mở nhanh)
        /// </summary>
        public void ImportExternalFiles(string[] files)
        {
            if (files == null || files.Length == 0) return;

            var docs = SystemCore.ExpandAndFilterPaths(files, DocumentService.IsWordDocument).ToArray();
            if (docs.Length > 0 && _cards.TryGetValue("word_to_pdf", out var wordCard))
            {
                AddFilesToCard(wordCard, docs);
                SetActiveCard("word_to_pdf");
            }
        }

        private void AddFilesToCard(FileCardConfig card, IEnumerable<string> paths)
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
                Logger.Info($"[File] [{card.Title}] Đã nạp {added} tệp.");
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

        private void UpdateCardCountDisplay(FileCardConfig card)
        {
            int count = card.Files.Count;
            card.CountLabel.Text = count == 0 ? "0 tệp" : $"📂 {count} tệp";
            card.CountLabel.SetResourceReference(TextBlock.ForegroundProperty, count > 0 ? "AccentSuccess" : "TextSecondary");

            UpdateGlobalRunButton();
        }

        private bool _isBusy;
        private bool _isStopping;

        public string RunButtonText => _cards.TryGetValue(_activeCardKey, out var card)
                ? $"▶ Chạy: {card.Title} ({card.Files.Count})"
                : "▶ Chạy (0)";

        public string RunButtonToolTip => "Thực thi tác vụ của Card đang chọn";
        public bool IsBusy => _isBusy;
        public bool IsStopping => _isStopping;
        public event Action? ActionStateChanged;

        private void UpdateGlobalRunButton() => ActionStateChanged?.Invoke();

        // =========================================================================
        // 3. THỰC THI CHUYỂN ĐỔI HÀNG LOẠT
        // =========================================================================

        public async Task RunActiveCardAsync()
        {
            if (!_cards.TryGetValue(_activeCardKey, out var activeCard)) return;

            if (activeCard.Files.Count == 0)
            {
                var dlg = new OpenFileDialog
                {
                    Title = $"Chọn tệp cho [{activeCard.Title}]",
                    Filter = activeCard.DialogFilter,
                    Multiselect = true
                };

                if (dlg.ShowDialog() == true && dlg.FileNames.Length > 0)
                {
                    AddFilesToCard(activeCard, dlg.FileNames);
                }

                if (activeCard.Files.Count == 0) return;
            }

            await ExecuteCardsAsync(new[] { activeCard });
        }

        private async Task ExecuteCardsAsync(IReadOnlyList<FileCardConfig> cardsToRun)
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
                var engineStatus = await _documentService.GetEngineStatusAsync();
                _cts.Token.ThrowIfCancellationRequested();

                if (!engineStatus.HasAnyEngine)
                {
                    MessageBox.Show(
                        "Chưa tìm thấy Microsoft Word hoặc LibreOffice. Trong tab Xử lý file, cuộn đến Cấu hình tài liệu để chọn soffice.exe nếu đã cài LibreOffice.",
                        "Thiếu Engine Chuyển Đổi",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    return;
                }

                foreach (var card in cardsToRun)
                {
                    foreach (var inputPath in card.Files.ToList())
                    {
                        _cts.Token.ThrowIfCancellationRequested();

                        processed++;
                        string fileName = Path.GetFileName(inputPath);
                        StatusBanner.UpdateProgress(processed - 1, $"[{card.Title}] Đang chuyển ({processed}/{totalFiles}): {fileName}...");

                        try
                        {
                            string outDir = GetDefaultOutputDirectory();
                            Directory.CreateDirectory(outDir);
                            _lastOutputDirectory = outDir;

                            bool ok = await card.ProcessFileAsync(inputPath, outDir, _cts.Token);
                            if (ok)
                            {
                                successCount++;
                                TelemetryDbService.RecordUsage($"file_{card.Key}", "Chuyển Word ➔ PDF", "Xử Lý File", fileName);
                            }
                            else
                            {
                                failCount++;
                            }
                        }
                        catch (Exception ex) when (ex is not OperationCanceledException || !_cts.IsCancellationRequested)
                        {
                            failCount++;
                            Logger.Error($"[File] [{card.Title}] Lỗi xử lý {fileName}: {ex.Message}");
                        }

                        StatusBanner.UpdateProgress(processed);
                    }
                }

                StatusBanner.ShowStatus($"Hoàn tất! Thành công: {successCount} tệp | Thất bại: {failCount} tệp.");
                Logger.Success($"[File] Hoàn tất xử lý {processed} tệp (Thành công: {successCount}, Lỗi: {failCount}).");
            }
            catch (OperationCanceledException) when (_cts.IsCancellationRequested)
            {
                StatusBanner.ShowStatus($"Đã dừng. Thành công: {successCount} tệp | Thất bại: {failCount} tệp.");
                Logger.Warning("[File] Đã dừng tác vụ theo yêu cầu người dùng.");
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
        // 4. TRẠNG THÁI ENGINE & HELPERS
        // =========================================================================

        private async void BtnRefreshEngine_Click(object sender, RoutedEventArgs e) => await RefreshEngineStatusAsync(true);

        private async void BtnBrowseLibreOffice_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Chọn tệp soffice.exe (LibreOffice)",
                Filter = "LibreOffice (soffice.exe)|soffice.exe|All Files (*.*)|*.*"
            };

            if (dlg.ShowDialog() == true && File.Exists(dlg.FileName))
            {
                _documentService.SetManualLibreOfficePath(dlg.FileName);
                await RefreshEngineStatusAsync(true);
            }
        }

        private async Task RefreshEngineStatusAsync(bool force)
        {
            var status = await _documentService.GetEngineStatusAsync(force);

            TxtWordEngineInfo.Text = status.IsWordAvailable
                ? "Microsoft Word (COM): Sẵn sàng ✓"
                : "Microsoft Word (COM): Chưa cài đặt";

            TxtLibreOfficePathInfo.Text = status.IsLibreOfficeAvailable
                ? $"LibreOffice (soffice.exe): Sẵn sàng ✓ ({status.LibreOfficePath})"
                : "LibreOffice (soffice.exe): Không tìm thấy trong PATH hoặc Program Files.";

            if (status.IsWordAvailable && status.IsLibreOfficeAvailable)
            {
                StatusBanner.SetRightStatus("Engine: Word + LibreOffice ✓", "AccentSuccess");
            }
            else if (status.IsWordAvailable)
            {
                StatusBanner.SetRightStatus("Engine: Microsoft Word ✓", "AccentSuccess");
            }
            else if (status.IsLibreOfficeAvailable)
            {
                StatusBanner.SetRightStatus("Engine: LibreOffice ✓", "AccentSuccess");
            }
            else
            {
                StatusBanner.SetRightStatus("Engine: Chưa có Word / LibreOffice ✕", "AccentDanger");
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

        private static string BuildUniqueOutputPath(string outDir, string inputPath, string targetExt)
        {
            string baseName = Path.GetFileNameWithoutExtension(inputPath);
            string ext = targetExt.StartsWith('.') ? targetExt : "." + targetExt;
            string candidate = Path.Combine(outDir, $"{baseName}{ext}");

            int idx = 1;
            while (File.Exists(candidate))
            {
                candidate = Path.Combine(outDir, $"{baseName}_{idx}{ext}");
                idx++;
            }
            return candidate;
        }
    }
}
