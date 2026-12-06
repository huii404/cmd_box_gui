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
    public partial class FileToolsView : UserControl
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
        // 2. CHUYỂN TAB, CHỌN CARD & NẠP TỆP
        // =========================================================================

        private void TabFile_Click(object sender, RoutedEventArgs e)
        {
            if (PnlTabDocuments == null || PnlTabConfig == null) return;

            PnlTabDocuments.Visibility = TabDocuments.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            PnlTabConfig.Visibility = TabConfig.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        }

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
            var valid = ExpandAndFilterPaths(dropped, card.FileFilter).ToArray();
            if (valid.Length > 0)
            {
                AddFilesToCard(card, valid);
            }
            e.Handled = true;
        }

        /// <summary>
        /// Tiếp nhận tệp từ bên ngoài (MainWindow kéo thả hoặc mở nhanh)
        /// </summary>
        public void ImportExternalFiles(string[] files)
        {
            if (files == null || files.Length == 0) return;

            var docs = ExpandAndFilterPaths(files, DocumentService.IsWordDocument).ToArray();
            if (docs.Length > 0 && _cards.TryGetValue("word_to_pdf", out var wordCard))
            {
                AddFilesToCard(wordCard, docs);
                TabDocuments.IsChecked = true;
                TabFile_Click(TabDocuments, new RoutedEventArgs());
                SetActiveCard("word_to_pdf");
            }
        }

        private static IEnumerable<string> ExpandAndFilterPaths(IEnumerable<string> paths, Func<string, bool> filter)
        {
            foreach (var p in paths)
            {
                if (File.Exists(p) && filter(p))
                {
                    yield return p;
                }
                else if (Directory.Exists(p))
                {
                    string[] files;
                    try
                    {
                        files = Directory.GetFiles(p, "*.*", SearchOption.TopDirectoryOnly);
                    }
                    catch
                    {
                        continue;
                    }

                    foreach (var f in files)
                    {
                        if (filter(f)) yield return f;
                    }
                }
            }
        }

        private void AddFilesToCard(FileCardConfig card, IEnumerable<string> paths)
        {
            int added = 0;
            foreach (var p in paths)
            {
                if (File.Exists(p) && !card.Files.Contains(p, StringComparer.OrdinalIgnoreCase))
                {
                    card.Files.Add(p);
                    added++;
                }
            }

            UpdateCardCountDisplay(card);
            if (added > 0)
            {
                TxtStatus.Text = $"[{card.Title}] Đã thêm {added} tệp (Tổng: {card.Files.Count} tệp).";
                Logger.Info($"[File] [{card.Title}] Đã nạp {added} tệp.");
            }
        }

        private void UpdateCardCountDisplay(FileCardConfig card)
        {
            int count = card.Files.Count;
            card.CountLabel.Text = count == 0 ? "0 tệp" : $"📂 {count} tệp";
            card.CountLabel.SetResourceReference(TextBlock.ForegroundProperty, count > 0 ? "AccentSuccess" : "TextSecondary");

            UpdateGlobalRunButton();
        }

        private void UpdateGlobalRunButton()
        {
            if (!_cards.TryGetValue(_activeCardKey, out var activeCard)) return;
            BtnRunActiveCard.Content = $"▶ Chạy: {activeCard.Title} ({activeCard.Files.Count})";
        }

        // =========================================================================
        // 3. THỰC THI CHUYỂN ĐỔI HÀNG LOẠT
        // =========================================================================

        private async void BtnRunActiveCard_Click(object sender, RoutedEventArgs e)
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

            var engineStatus = await _documentService.GetEngineStatusAsync();

            if (!engineStatus.HasAnyEngine)
            {
                MessageBox.Show(
                    "Chưa tìm thấy Microsoft Word hoặc LibreOffice (soffice.exe) trên máy!\nVui lòng cài đặt hoặc vào tab 'Cấu Hình' để chỉ định đường dẫn soffice.exe.",
                    "Thiếu Engine Chuyển Đổi",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            int totalFiles = cardsToRun.Sum(c => c.Files.Count);
            if (totalFiles == 0) return;

            _isRunning = true;
            _cts = new CancellationTokenSource();
            SetControlsEnabled(false);

            PbBatchTotal.Visibility = Visibility.Visible;
            PbBatchTotal.Value = 0;
            PbBatchTotal.Maximum = totalFiles;

            int processed = 0;
            int successCount = 0;
            int failCount = 0;

            try
            {
                foreach (var card in cardsToRun)
                {
                    foreach (var inputPath in card.Files.ToList())
                    {
                        if (SystemCore.CheckEmergencyStop()) _cts.Cancel();
                        _cts.Token.ThrowIfCancellationRequested();

                        processed++;
                        string fileName = Path.GetFileName(inputPath);
                        TxtStatus.Text = $"[{card.Title}] Đang chuyển ({processed}/{totalFiles}): {fileName}...";

                        try
                        {
                            string outDir = GetDefaultOutputDirectory();
                            Directory.CreateDirectory(outDir);
                            _lastOutputDirectory = outDir;

                            bool ok = await card.ProcessFileAsync(inputPath, outDir, _cts.Token);
                            if (ok)
                            {
                                successCount++;
                                TelemetryDbService.RecordUsage($"file_{card.Key}", card.Title, "File", fileName);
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

                        PbBatchTotal.Value = processed;
                    }
                }

                TxtStatus.Text = $"Hoàn tất! Thành công: {successCount} tệp | Thất bại: {failCount} tệp.";
                Logger.Success($"[File] Hoàn tất xử lý {processed} tệp (Thành công: {successCount}, Lỗi: {failCount}).");
            }
            catch (OperationCanceledException) when (_cts.IsCancellationRequested)
            {
                TxtStatus.Text = $"Đã dừng. Thành công: {successCount} tệp | Thất bại: {failCount} tệp.";
                Logger.Warning("[File] Đã dừng tác vụ theo yêu cầu người dùng.");
            }
            finally
            {
                PbBatchTotal.Visibility = Visibility.Collapsed;
                _cts?.Dispose();
                _cts = null;
                _isRunning = false;
                SetControlsEnabled(true);
            }
        }

        private void BtnClearActiveCard_Click(object sender, RoutedEventArgs e)
        {
            if (!_cards.TryGetValue(_activeCardKey, out var activeCard)) return;
            activeCard.Files.Clear();
            UpdateCardCountDisplay(activeCard);
            TxtStatus.Text = $"Đã xóa danh sách tệp của '{activeCard.Title}'.";
        }

        private void BtnOpenLastOutput_Click(object sender, RoutedEventArgs e)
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
                TxtEngineStatus.Text = "Engine: Word + LibreOffice ✓";
                TxtEngineStatus.SetResourceReference(TextBlock.ForegroundProperty, "AccentSuccess");
            }
            else if (status.IsWordAvailable)
            {
                TxtEngineStatus.Text = "Engine: Microsoft Word ✓";
                TxtEngineStatus.SetResourceReference(TextBlock.ForegroundProperty, "AccentSuccess");
            }
            else if (status.IsLibreOfficeAvailable)
            {
                TxtEngineStatus.Text = "Engine: LibreOffice ✓";
                TxtEngineStatus.SetResourceReference(TextBlock.ForegroundProperty, "AccentSuccess");
            }
            else
            {
                TxtEngineStatus.Text = "Engine: Chưa có Word / LibreOffice ✕";
                TxtEngineStatus.SetResourceReference(TextBlock.ForegroundProperty, "AccentDanger");
            }
        }

        private void SetControlsEnabled(bool enabled)
        {
            BtnRunActiveCard.IsEnabled = enabled;
            BtnClearActiveCard.IsEnabled = enabled;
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
