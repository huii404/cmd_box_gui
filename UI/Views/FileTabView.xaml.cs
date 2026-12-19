using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using CMD_BOX_GUI.Core;
using CMD_BOX_GUI.Services;

namespace CMD_BOX_GUI.UI.Views
{
    public partial class FileTabView : UserControl
    {
        private readonly string _filePath;
        private readonly Action<string>? _onSendToMedia;

        private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".txt", ".log", ".md", ".json", ".xml", ".yaml", ".yml", ".ini", ".cfg", ".conf", ".toml",
            ".bat", ".cmd", ".ps1", ".sh", ".cs", ".xaml", ".js", ".ts", ".py", ".html", ".css",
            ".sql", ".csv", ".gitignore", ".env", ".reg", ".slnx", ".csproj"
        };

        private static readonly HashSet<string> PreviewableImages = new(StringComparer.OrdinalIgnoreCase)
        {
            ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".ico", ".webp", ".tiff", ".tif"
        };

        /// <summary>
        /// Tạo Tab từ tệp thực tế được nhập (Import / Drag & Drop)
        /// </summary>
        public FileTabView(string filePath, Action<string>? onSendToMedia = null)
        {
            InitializeComponent();
            _filePath = filePath;
            _onSendToMedia = onSendToMedia;

            _ = LoadFileAsync(filePath);
        }

        private async Task LoadFileAsync(string path)
        {
            try { await LoadPreviewAsync(path); }
            catch (Exception ex) { Logger.Warning($"Không thể xem trước tệp: {ex.Message}"); }
        }

        private async Task LoadPreviewAsync(string path)
        {
            if (!File.Exists(path))
            {
                TxtFileName.Text = Path.GetFileName(path);
                TxtFilePath.Text = "Tệp không tồn tại!";
                return;
            }

            var info = new FileInfo(path);
            string ext = info.Extension.ToLowerInvariant();

            TxtFileName.Text = info.Name;
            TxtFilePath.Text = info.FullName;
            BtnOpenExplorer.Visibility = Visibility.Visible;

            bool isImg = MediaService.IsImageFile(path);
            bool isVid = MediaService.IsVideoFile(path);

            if (isImg || isVid)
            {
                BtnSendToMedia.Visibility = Visibility.Visible;
            }

            // 1. Xem trước hình ảnh (Không khóa file nhờ BitmapCacheOption.OnLoad)
            if (PreviewableImages.Contains(ext))
            {
                try
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.UriSource = new Uri(info.FullName, UriKind.Absolute);
                    bmp.EndInit();
                    bmp.Freeze();

                    ImgPreview.Source = bmp;
                    TxtFileIcon.Text = "🖼️";
                    TxtFileMeta.Text = $"{ext.ToUpperInvariant()} • {bmp.PixelWidth}×{bmp.PixelHeight} • {SystemCore.FormatBytes(info.Length)}";

                    PnlTextPreview.Visibility = Visibility.Collapsed;
                    PnlImagePreview.Visibility = Visibility.Visible;
                    PnlBinaryInfo.Visibility = Visibility.Collapsed;
                    return;
                }
                catch
                {
                    // Fallback xuống binary card nếu codec ảnh đặc biệt không đọc được
                }
            }

            // 2. Đọc file văn bản / code / script (dưới 5MB hoặc không chứa null byte nhị phân)
            if (!isVid && !isImg && info.Length <= 5 * 1024 * 1024 && (TextExtensions.Contains(ext) || LooksLikeTextFile(path)))
            {
                try
                {
                    string content = await File.ReadAllTextAsync(path);
                    TxtTextPreview.Text = content;

                    bool isScript = ext is ".bat" or ".cmd" or ".ps1";
                    TxtFileIcon.Text = isScript ? "⚡" : "📄";
                    int lines = 1 + content.AsSpan().Count('\n');
                    TxtFileMeta.Text = $"{(string.IsNullOrEmpty(ext) ? "TEXT" : ext.ToUpperInvariant())} • {lines} dòng • {SystemCore.FormatBytes(info.Length)}";

                    BtnCopyText.Visibility = Visibility.Visible;
                    if (isScript) BtnRunScript.Visibility = Visibility.Visible;

                    PnlTextPreview.Visibility = Visibility.Visible;
                    PnlImagePreview.Visibility = Visibility.Collapsed;
                    PnlBinaryInfo.Visibility = Visibility.Collapsed;
                    return;
                }
                catch (Exception ex)
                {
                    Logger.Warning($"Không thể đọc văn bản '{info.Name}': {ex.Message}");
                }
            }

            // 3. Tệp Video / Audio / Binary lớn
            TxtFileIcon.Text = isVid ? "🎬" : "📦";
            TxtBinaryBigIcon.Text = isVid ? "🎬" : (isImg ? "🖼️" : "📦");
            TxtBinaryTitle.Text = info.Name;
            TxtFileMeta.Text = $"{(string.IsNullOrEmpty(ext) ? "FILE" : ext.ToUpperInvariant())} • {SystemCore.FormatBytes(info.Length)}";
            TxtBinaryDesc.Text = $"Dung lượng: {SystemCore.FormatBytes(info.Length)}  |  Cập nhật: {info.LastWriteTime:dd/MM/yyyy HH:mm}\nĐường dẫn: {info.FullName}";

            PnlTextPreview.Visibility = Visibility.Collapsed;
            PnlImagePreview.Visibility = Visibility.Collapsed;
            PnlBinaryInfo.Visibility = Visibility.Visible;
        }

        private static bool LooksLikeTextFile(string path)
        {
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                byte[] buffer = new byte[Math.Min(4096, (int)fs.Length)];
                int read = fs.Read(buffer, 0, buffer.Length);
                for (int i = 0; i < read; i++)
                {
                    if (buffer[i] == 0) return false;
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void BtnCopyText_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Clipboard.SetDataObject(TxtTextPreview.Text ?? string.Empty, false);
                Logger.Info($"📋 Đã sao chép nội dung tab [{TxtFileName.Text}] vào Clipboard.");
            }
            catch (Exception ex)
            {
                Logger.Warning($"Không thể truy cập Clipboard: {ex.Message}");
            }
        }

        private void BtnSendToMedia_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrWhiteSpace(_filePath) && File.Exists(_filePath))
            {
                _onSendToMedia?.Invoke(_filePath);
            }
        }

        private async void BtnRunScript_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_filePath) || !File.Exists(_filePath)) return;

            var confirm = MessageBox.Show(
                $"Bạn muốn chạy thử kịch bản '{Path.GetFileName(_filePath)}' và xuất kết quả ra Terminal?",
                "Chạy thử Script",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (confirm != MessageBoxResult.Yes) return;

            BtnRunScript.IsEnabled = false;
            try
            {
                string ext = Path.GetExtension(_filePath).ToLowerInvariant();
                Logger.Info($"▶ Bắt đầu thực thi [{Path.GetFileName(_filePath)}]...");

                int code;
                if (ext == ".ps1")
                {
                    code = await ProcessRunner.RunProcessAsync(
                        "powershell.exe",
                        $"-NoProfile -ExecutionPolicy Bypass -File \"{_filePath}\"",
                        line => Logger.Info($"[PS1] {line}"),
                        err => Logger.Warning($"[PS1] {err}"));
                }
                else
                {
                    code = await ProcessRunner.RunProcessAsync(
                        "cmd.exe",
                        $"/c \"{_filePath}\"",
                        line => Logger.Info($"[BAT] {line}"),
                        err => Logger.Warning($"[BAT] {err}"));
                }

                if (code == 0)
                    Logger.Success($"✅ Thực thi hoàn tất [{Path.GetFileName(_filePath)}].");
                else
                    Logger.Error($"Thực thi thất bại [{Path.GetFileName(_filePath)}] (mã thoát: {code}).");
            }
            catch (Exception ex)
            {
                Logger.Error($"Lỗi chạy script: {ex.Message}");
            }
            finally
            {
                BtnRunScript.IsEnabled = true;
            }
        }

        private void BtnOpenExplorer_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrWhiteSpace(_filePath) && File.Exists(_filePath))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"/select,\"{_filePath}\"",
                    UseShellExecute = true
                });
            }
        }

        private void BtnOpenDefaultApp_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrWhiteSpace(_filePath) && File.Exists(_filePath))
            {
                try
                {
                    Process.Start(new ProcessStartInfo { FileName = _filePath, UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    Logger.Warning($"Không mở được tệp: {ex.Message}");
                }
            }
        }
    }
}
