using System;
using System.Collections.Generic;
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
    public partial class FileToolsView : UserControl, IProcessingActions
    {
        private const string BulkRenameKey = "bulk_rename";
        private const string DefaultRenameHint = "{type}_{datetime}_{fp6} • Fast Fingerprint chống trùng • Nhấn hoặc kéo thả thư mục";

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
        internal DocumentService DocumentService => _documentService;

        private readonly Dictionary<string, FileCardConfig> _cards = new(StringComparer.OrdinalIgnoreCase);
        private string _activeCardKey = "word_to_pdf";
        private CancellationTokenSource? _cts;
        private string? _lastOutputDirectory;

        private string? _renameFolder;
        private List<BulkRenamePreviewItem> _renamePreview = new();

        private const string WordFilter = "Tài liệu Word|*.docx;*.doc;*.rtf;*.odt|All Files (*.*)|*.*";
        private const string PdfFilter = "Tài liệu PDF|*.pdf|All Files (*.*)|*.*";

        public FileToolsView()
        {
            InitializeComponent();
            Actions.Attach(this);
            InitializeCardRegistry();
            SetActiveCard("word_to_pdf");
        }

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
                    string outPath = OutputPath.Unique(outDir, input, ".pdf");
                    return _documentService.ConvertWordToPdfAsync(input, outPath, ct);
                }
            });

            RegisterCard(new FileCardConfig
            {
                Key = "pdf_to_word",
                Title = "PDF ➔ Word",
                DialogFilter = PdfFilter,
                FileFilter = DocumentService.IsPdfDocument,
                CountLabel = TxtCount_pdf_to_word,
                CardBorder = Card_pdf_to_word,
                ProcessFileAsync = (input, outDir, ct) =>
                {
                    string outPath = OutputPath.Unique(outDir, input, ".docx");
                    return _documentService.ConvertPdfToWordAsync(input, outPath, ct);
                }
            });
        }

        private void RegisterCard(FileCardConfig card) => _cards[card.Key] = card;

        private void Card_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.Tag is string key)
                SetActiveCard(key);
        }

        internal void SetActiveCard(string key)
        {
            bool isBulkRename = string.Equals(key, BulkRenameKey, StringComparison.OrdinalIgnoreCase);
            if (!isBulkRename && !_cards.ContainsKey(key)) return;

            _activeCardKey = isBulkRename ? BulkRenameKey : key;

            foreach (var card in _cards.Values)
            {
                bool isSelected = !isBulkRename && string.Equals(card.Key, key, StringComparison.OrdinalIgnoreCase);
                card.CardBorder.SetResourceReference(Border.BorderBrushProperty, isSelected ? "AccentCyan" : "BorderSubtle");
                card.CardBorder.BorderThickness = new Thickness(isSelected ? 1.5 : 1);
            }

            Card_bulk_rename.SetResourceReference(Border.BorderBrushProperty, isBulkRename ? "AccentCyan" : "BorderSubtle");
            Card_bulk_rename.BorderThickness = new Thickness(isBulkRename ? 1.5 : 1);

            Actions.Refresh();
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
                AddFilesToCard(card, dlg.FileNames);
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
                AddFilesToCard(card, valid);
            e.Handled = true;
        }

        private async void BulkRenameCard_Click(object sender, RoutedEventArgs e)
        {
            SetActiveCard(BulkRenameKey);
            if (IsBusy) return;

            var dlg = new OpenFolderDialog
            {
                Title = "Chọn thư mục chứa tệp cần đổi tên"
            };
            if (!string.IsNullOrWhiteSpace(_renameFolder) && Directory.Exists(_renameFolder))
                dlg.InitialDirectory = _renameFolder;

            if (dlg.ShowDialog(Window.GetWindow(this)) == true && !string.IsNullOrWhiteSpace(dlg.FolderName))
                await LoadRenameFolderAsync(dlg.FolderName);
        }

        private async void BulkRename_Drop(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            if (e.Data.GetData(DataFormats.FileDrop) is not string[] dropped || dropped.Length == 0) return;

            SetActiveCard(BulkRenameKey);
            if (IsBusy) return;

            string? folder = dropped.FirstOrDefault(Directory.Exists) ?? Path.GetDirectoryName(dropped[0]);
            if (!string.IsNullOrWhiteSpace(folder))
                await LoadRenameFolderAsync(folder);
            e.Handled = true;
        }

        public void ImportExternalFiles(string[] files)
        {
            if (files == null || files.Length == 0) return;

            if (string.Equals(_activeCardKey, BulkRenameKey, StringComparison.OrdinalIgnoreCase))
            {
                string? folder = files.FirstOrDefault(Directory.Exists) ?? Path.GetDirectoryName(files[0]);
                if (!string.IsNullOrWhiteSpace(folder))
                    _ = LoadRenameFolderAsync(folder);
                return;
            }

            var docs = SystemCore.ExpandAndFilterPaths(files, DocumentService.IsWordDocument).ToArray();
            var pdfs = SystemCore.ExpandAndFilterPaths(files, DocumentService.IsPdfDocument).ToArray();

            if (docs.Length > 0 && _cards.TryGetValue("word_to_pdf", out var wordCard))
            {
                AddFilesToCard(wordCard, docs);
                SetActiveCard("word_to_pdf");
            }

            if (pdfs.Length > 0 && _cards.TryGetValue("pdf_to_word", out var pdfCard))
            {
                AddFilesToCard(pdfCard, pdfs);
                if (docs.Length == 0)
                    SetActiveCard("pdf_to_word");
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
            if (added > 0) Logger.Info($"[File] [{card.Title}] Đã nạp {added} tệp.");
            if (rejected > 0) Logger.Warning($"[{card.Title}] Bỏ qua {rejected} tệp không hợp lệ.");
        }

        private void UpdateCardCountDisplay(FileCardConfig card)
        {
            int count = card.Files.Count;
            card.CountLabel.Text = count == 0 ? "0 tệp" : $"📂 {count} tệp";
            card.CountLabel.SetResourceReference(TextBlock.ForegroundProperty, count > 0 ? "AccentSuccess" : "TextSecondary");
            Actions.Refresh();
        }

        private void UpdateBulkRenameBadge()
        {
            int count = _renamePreview.Count;
            TxtCount_bulk_rename.Text = count == 0 ? "0 tệp" : $"📂 {count:N0} tệp";
            TxtCount_bulk_rename.SetResourceReference(TextBlock.ForegroundProperty, count > 0 ? "AccentSuccess" : "TextSecondary");
        }

        public string RunButtonText
        {
            get
            {
                if (string.Equals(_activeCardKey, BulkRenameKey, StringComparison.OrdinalIgnoreCase))
                {
                    int ready = _renamePreview.Count(i => !i.IsUnchanged && !i.HasConflict);
                    return $"▶ Chạy: Đổi tên ({ready:N0})";
                }
                return _cards.TryGetValue(_activeCardKey, out var card)
                    ? $"▶ Chạy: {card.Title} ({card.Files.Count})"
                    : "▶ Chạy (0)";
            }
        }

        public string RunButtonToolTip => "Thực thi tác vụ của Card đang chọn";
        public bool IsBusy => _cts != null;
        public bool IsStopping => _cts?.IsCancellationRequested == true;

        public async Task RunActiveCardAsync()
        {
            if (string.Equals(_activeCardKey, BulkRenameKey, StringComparison.OrdinalIgnoreCase))
            {
                await RunBulkRenameAsync();
                return;
            }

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
                    AddFilesToCard(activeCard, dlg.FileNames);

                if (activeCard.Files.Count == 0) return;
            }

            await ExecuteCardsAsync(new[] { activeCard });
        }

        private async Task LoadRenameFolderAsync(string rawFolder, CancellationToken token = default)
        {
            string folder = BulkRenameService.NormalizeFolderPath(rawFolder);
            if (!Directory.Exists(folder))
            {
                Logger.Warning($"[Đổi tên] Không tìm thấy thư mục: {folder}");
                return;
            }

            _renameFolder = folder;
            TxtBulkRenameSummary.Text = $"Đang quét: {folder}";

            try
            {
                var result = await BulkRenameService.BuildPreviewAsync(new BulkRenameOptions
                {
                    FolderPath = folder,
                    IncludeSubfolders = false,
                    Template = "{type}_{datetime}_{fp6}",
                    StripDiacritics = true,
                    ReplaceSpaces = true,
                    ResolveCollisions = true,
                    UseLastWriteTime = true
                }, token);

                _renamePreview = result.Items;
                UpdateBulkRenameBadge();
                TxtBulkRenameSummary.Text =
                    $"{folder} • {result.ReadyCount:N0} tệp đổi • Tránh trùng: {result.AutoResolvedCount:N0} • Trùng FP: {result.DuplicateFingerprintCount:N0}";
                Logger.Info($"[Đổi tên] Đã quét {_renamePreview.Count:N0} tệp trong {result.ElapsedMs} ms (đổi: {result.ReadyCount:N0}, tự tránh trùng: {result.AutoResolvedCount:N0}, trùng tên: {result.ConflictCount:N0}, trùng FP: {result.DuplicateFingerprintCount:N0}).");
                Actions.Refresh();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                Logger.Warning("[Đổi tên] Đã dừng quét thư mục.");
                throw;
            }
            catch (Exception ex)
            {
                Logger.Error($"[Đổi tên] {ex.Message}");
                TxtBulkRenameSummary.Text = DefaultRenameHint;
            }
        }

        private async Task RunBulkRenameAsync()
        {
            if (IsBusy) return;

            if (string.IsNullOrWhiteSpace(_renameFolder) || !Directory.Exists(_renameFolder))
            {
                var dlg = new OpenFolderDialog { Title = "Chọn thư mục chứa tệp cần đổi tên" };
                if (dlg.ShowDialog(Window.GetWindow(this)) != true || string.IsNullOrWhiteSpace(dlg.FolderName))
                    return;
                _renameFolder = BulkRenameService.NormalizeFolderPath(dlg.FolderName);
            }

            using var operation = new CancellationTokenSource();
            _cts = operation;
            Actions.Refresh();

            try
            {
                if (_renamePreview.Count == 0)
                    await LoadRenameFolderAsync(_renameFolder, operation.Token);

                int ready = _renamePreview.Count(i => !i.IsUnchanged && !i.HasConflict);
                if (ready == 0)
                {
                    Logger.Info("[Đổi tên] Không có tệp nào cần đổi tên.");
                    return;
                }

                var result = await BulkRenameService.ExecuteAsync(_renamePreview, operation.Token);
                Logger.Success($"[Đổi tên] Hoàn tất: Đã đổi {result.Renamed:N0}, bỏ qua {result.Skipped:N0}, lỗi {result.Failed:N0}.");
                TelemetryDbService.RecordUsage("file_bulk_rename", "Đổi tên hàng loạt", "Xử Lý File", $"{result.Renamed:N0} tệp");

                _renamePreview.Clear();
                UpdateBulkRenameBadge();
                TxtBulkRenameSummary.Text = $"Đã đổi {result.Renamed:N0} tệp • Bỏ qua: {result.Skipped:N0} • Lỗi: {result.Failed:N0}";
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested)
            {
                Logger.Warning("[Đổi tên] Đã dừng tác vụ theo yêu cầu người dùng.");
            }
            catch (Exception ex)
            {
                Logger.Error($"[Đổi tên] {ex.Message}");
            }
            finally
            {
                _cts = null;
                Actions.Refresh();
            }
        }

        private async Task ExecuteCardsAsync(IReadOnlyList<FileCardConfig> cardsToRun)
        {
            if (IsBusy) return;

            int totalFiles = cardsToRun.Sum(c => c.Files.Count);
            if (totalFiles == 0) return;

            using var operation = new CancellationTokenSource();
            _cts = operation;
            Actions.Refresh();

            int processed = 0;
            int successCount = 0;
            int failCount = 0;

            try
            {
                var engineStatus = await _documentService.GetEngineStatusAsync();
                operation.Token.ThrowIfCancellationRequested();

                if (!engineStatus.HasAnyEngine)
                {
                    MessageBox.Show(
                        "Chưa tìm thấy Microsoft Word hoặc LibreOffice. Mở Profile & Cài đặt → Công cụ & Dữ liệu để chọn soffice.exe nếu đã cài LibreOffice.",
                        "Thiếu Engine Chuyển Đổi",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    return;
                }

                foreach (var card in cardsToRun)
                {
                    foreach (var inputPath in card.Files.ToList())
                    {
                        operation.Token.ThrowIfCancellationRequested();

                        processed++;
                        string fileName = Path.GetFileName(inputPath);

                        try
                        {
                            string outDir = OutputPath.DefaultDirectory();
                            Directory.CreateDirectory(outDir);
                            _lastOutputDirectory = outDir;

                            bool ok = await card.ProcessFileAsync(inputPath, outDir, operation.Token);
                            if (ok)
                            {
                                successCount++;
                                TelemetryDbService.RecordUsage($"file_{card.Key}", $"Chuyển {card.Title}", "Xử Lý File", fileName);
                            }
                            else
                            {
                                failCount++;
                            }
                        }
                        catch (Exception ex) when (ex is not OperationCanceledException || !operation.IsCancellationRequested)
                        {
                            failCount++;
                            Logger.Error($"[File] [{card.Title}] Lỗi xử lý {fileName}: {ex.Message}");
                        }
                    }
                }

                Logger.Success($"[File] Hoàn tất xử lý {processed} tệp (Thành công: {successCount}, Lỗi: {failCount}).");
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested)
            {
                Logger.Warning("[File] Đã dừng tác vụ theo yêu cầu người dùng.");
            }
            finally
            {
                _cts = null;
                Actions.Refresh();
            }
        }

        public void ClearActiveCard()
        {
            if (string.Equals(_activeCardKey, BulkRenameKey, StringComparison.OrdinalIgnoreCase))
            {
                _renameFolder = null;
                _renamePreview.Clear();
                UpdateBulkRenameBadge();
                TxtBulkRenameSummary.Text = DefaultRenameHint;
                Actions.Refresh();
                return;
            }

            if (!_cards.TryGetValue(_activeCardKey, out var activeCard)) return;
            activeCard.Files.Clear();
            UpdateCardCountDisplay(activeCard);
        }

        public string OutputDirectory
        {
            get
            {
                if (string.Equals(_activeCardKey, BulkRenameKey, StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(_renameFolder) && Directory.Exists(_renameFolder))
                    return _renameFolder;

                return Directory.Exists(_lastOutputDirectory)
                    ? _lastOutputDirectory
                    : OutputPath.DefaultDirectory();
            }
        }

        public void StopBatch()
        {
            _cts?.Cancel();
            Actions.Refresh();
        }
    }
}
