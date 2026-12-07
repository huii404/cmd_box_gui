using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using CMD_BOX_GUI.Core;

namespace CMD_BOX_GUI.Services
{
    public sealed record DocumentEngineStatus(
        bool IsWordAvailable,
        bool IsLibreOfficeAvailable,
        string LibreOfficePath)
    {
        public bool HasAnyEngine => IsWordAvailable || IsLibreOfficeAvailable;
    }

    public class DocumentService
    {
        private static readonly HashSet<string> WordExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".docx", ".doc", ".rtf", ".odt"
        };

        private string? _manualLibreOfficePath;
        private string? _cachedLibreOfficePath;

        public static bool IsWordDocument(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            return WordExtensions.Contains(Path.GetExtension(path));
        }

        public void SetManualLibreOfficePath(string path)
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
            {
                _manualLibreOfficePath = Path.GetFullPath(path);
                _cachedLibreOfficePath = _manualLibreOfficePath;
            }
        }

        public static bool IsMicrosoftWordAvailable()
        {
            try
            {
                return Type.GetTypeFromProgID("Word.Application") != null;
            }
            catch
            {
                return false;
            }
        }

        public string FindLibreOfficePath(bool forceRefresh = false)
        {
            if (!string.IsNullOrWhiteSpace(_manualLibreOfficePath) && File.Exists(_manualLibreOfficePath))
                return _manualLibreOfficePath;

            if (!forceRefresh && !string.IsNullOrWhiteSpace(_cachedLibreOfficePath) && File.Exists(_cachedLibreOfficePath))
                return _cachedLibreOfficePath;

            var candidates = new List<string>
            {
                Path.Combine(AppContext.BaseDirectory, "soffice.exe"),
                Path.Combine(AppContext.BaseDirectory, "LibreOffice", "program", "soffice.exe"),
                @"C:\Program Files\LibreOffice\program\soffice.exe",
                @"C:\Program Files (x86)\LibreOffice\program\soffice.exe"
            };

            string? pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (!string.IsNullOrWhiteSpace(pathEnv))
            {
                foreach (var dir in pathEnv.Split(';', StringSplitOptions.RemoveEmptyEntries))
                {
                    candidates.Add(Path.Combine(dir.Trim(), "soffice.exe"));
                }
            }

            foreach (var candidate in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (File.Exists(candidate))
                {
                    _cachedLibreOfficePath = candidate;
                    return candidate;
                }
            }

            return string.Empty;
        }

        public Task<DocumentEngineStatus> GetEngineStatusAsync(bool forceRefresh = false)
        {
            return Task.Run(() =>
            {
                bool wordAvailable = IsMicrosoftWordAvailable();
                string libreOfficePath = FindLibreOfficePath(forceRefresh);
                return new DocumentEngineStatus(wordAvailable, !string.IsNullOrEmpty(libreOfficePath), libreOfficePath);
            });
        }

        public async Task<bool> ConvertWordToPdfAsync(
            string inputPath,
            string outputPdfPath,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!File.Exists(inputPath))
            {
                Logger.Error($"[File] Không tìm thấy tệp đầu vào: {inputPath}");
                return false;
            }

            string? outDir = Path.GetDirectoryName(outputPdfPath);
            if (!string.IsNullOrWhiteSpace(outDir))
            {
                Directory.CreateDirectory(outDir);
            }

            var status = await GetEngineStatusAsync();

            if (status.IsWordAvailable)
            {
                string tempPdf = Path.Combine(outDir ?? string.Empty, $".{Guid.NewGuid():N}.pdf");
                try
                {
                    bool converted = await ConvertWithWordComAsync(inputPath, tempPdf, cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (converted)
                    {
                        File.Move(tempPdf, outputPdfPath, overwrite: true);
                        Logger.Success($"[File] [Word] Đã xuất PDF: {Path.GetFileName(outputPdfPath)}");
                        return true;
                    }
                }
                finally
                {
                    try { File.Delete(tempPdf); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        Logger.Warning($"[File] Không thể xóa PDF tạm: {ex.Message}");
                    }
                }

                if (status.IsLibreOfficeAvailable)
                    Logger.Warning("[File] Word chuyển đổi thất bại. Đang thử LibreOffice.");
            }

            cancellationToken.ThrowIfCancellationRequested();

            if (status.IsLibreOfficeAvailable)
                return await ConvertWithLibreOfficeAsync(status.LibreOfficePath, inputPath, outputPdfPath, cancellationToken);

            if (!status.HasAnyEngine)
                Logger.Error("[File] Không tìm thấy Microsoft Word hoặc LibreOffice (soffice.exe) trên máy.");
            return false;
        }

        private static Task<bool> ConvertWithWordComAsync(
            string inputPath,
            string outputPdfPath,
            CancellationToken cancellationToken)
        {
            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            var thread = new Thread(() =>
            {
                object? wordApp = null;
                object? documents = null;
                object? doc = null;
                bool converted = false;

                try
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    Type? wordType = Type.GetTypeFromProgID("Word.Application");
                    if (wordType == null)
                    {
                        Logger.Error("[File] Không thể khởi tạo Microsoft Word COM.");
                        return;
                    }

                    wordApp = Activator.CreateInstance(wordType);
                    if (wordApp == null)
                    {
                        Logger.Error("[File] Khởi tạo Word.Application thất bại.");
                        return;
                    }

                    wordType.InvokeMember("Visible", BindingFlags.SetProperty, null, wordApp, new object[] { false });
                    // wdAlertsNone = 0
                    wordType.InvokeMember("DisplayAlerts", BindingFlags.SetProperty, null, wordApp, new object[] { 0 });

                    documents = wordType.InvokeMember("Documents", BindingFlags.GetProperty, null, wordApp, null);
                    if (documents == null)
                    {
                        return;
                    }

                    // Documents.Open(FileName, ConfirmConversions, ReadOnly, AddToRecentFiles, ..., Visible)
                    doc = documents.GetType().InvokeMember(
                        "Open",
                        BindingFlags.InvokeMethod,
                        null,
                        documents,
                        new object[]
                        {
                            Path.GetFullPath(inputPath),
                            false, // ConfirmConversions
                            true,  // ReadOnly
                            false  // AddToRecentFiles
                        });

                    if (doc == null)
                    {
                        Logger.Error($"[File] Word không thể mở tệp: {Path.GetFileName(inputPath)}");
                        return;
                    }

                    cancellationToken.ThrowIfCancellationRequested();

                    // wdExportFormatPDF = 17
                    doc.GetType().InvokeMember(
                        "ExportAsFixedFormat",
                        BindingFlags.InvokeMethod,
                        null,
                        doc,
                        new object[]
                        {
                            Path.GetFullPath(outputPdfPath),
                            17
                        });

                    cancellationToken.ThrowIfCancellationRequested();
                    converted = File.Exists(outputPdfPath) && new FileInfo(outputPdfPath).Length > 0;
                    if (!converted)
                        Logger.Error($"[File] [Word] Xuất PDF thất bại: {Path.GetFileName(inputPath)}");
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                }
                catch (Exception ex)
                {
                    Exception inner = ex is TargetInvocationException tie && tie.InnerException != null ? tie.InnerException : ex;
                    Logger.Error($"[File] [Word] Lỗi chuyển đổi {Path.GetFileName(inputPath)}: {inner.Message}");
                }
                finally
                {
                    SafeCloseWord(doc, wordApp, documents);
                    if (cancellationToken.IsCancellationRequested)
                        tcs.TrySetCanceled(cancellationToken);
                    else
                        tcs.TrySetResult(converted);
                }
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();

            return tcs.Task;
        }

        private static void SafeCloseWord(object? doc, object? wordApp, object? documents)
        {
            try
            {
                // wdDoNotSaveChanges = 0
                doc?.GetType().InvokeMember("Close", BindingFlags.InvokeMethod, null, doc, new object[] { 0 });
            }
            catch { }

            try
            {
                wordApp?.GetType().InvokeMember("Quit", BindingFlags.InvokeMethod, null, wordApp, new object[] { 0 });
            }
            catch { }

            ReleaseComObject(doc);
            ReleaseComObject(documents);
            ReleaseComObject(wordApp);
        }

        private static void ReleaseComObject(object? obj)
        {
            if (obj != null && Marshal.IsComObject(obj))
            {
                try
                {
                    Marshal.FinalReleaseComObject(obj);
                }
                catch { }
            }
        }

        private static async Task<bool> ConvertWithLibreOfficeAsync(
            string sofficePath,
            string inputPath,
            string outputPdfPath,
            CancellationToken cancellationToken)
        {
            string tempRoot = Path.Combine(Path.GetTempPath(), "CMD_BOX_GUI_Doc_" + Guid.NewGuid().ToString("N"));
            string tempOutDir = Path.Combine(tempRoot, "out");
            string tempProfileDir = Path.Combine(tempRoot, "profile");

            try
            {
                Directory.CreateDirectory(tempOutDir);
                Directory.CreateDirectory(tempProfileDir);

                string profileUri = new Uri(tempProfileDir + Path.DirectorySeparatorChar).AbsoluteUri;
                string args = $"\"-env:UserInstallation={profileUri}\" --headless --norestore --convert-to pdf --outdir \"{tempOutDir}\" \"{Path.GetFullPath(inputPath)}\"";

                int exitCode = await ProcessRunner.RunProcessAsync(
                    sofficePath,
                    args,
                    onOutputLine: line =>
                    {
                        if (!string.IsNullOrWhiteSpace(line))
                            Logger.Info($"[LibreOffice] {line}");
                    },
                    onErrorLine: line =>
                    {
                        if (!string.IsNullOrWhiteSpace(line))
                            Logger.Warning($"[LibreOffice] {line}");
                    },
                    cancellationToken: cancellationToken);

                if (exitCode != 0)
                {
                    Logger.Error($"[File] [LibreOffice] Tiến trình thoát với mã {exitCode} cho {Path.GetFileName(inputPath)}.");
                    return false;
                }

                string expectedTempPdf = Path.Combine(tempOutDir, Path.GetFileNameWithoutExtension(inputPath) + ".pdf");
                if (!File.Exists(expectedTempPdf))
                {
                    expectedTempPdf = Directory.GetFiles(tempOutDir, "*.pdf").FirstOrDefault() ?? string.Empty;
                }

                if (string.IsNullOrEmpty(expectedTempPdf) || !File.Exists(expectedTempPdf))
                {
                    Logger.Error($"[File] [LibreOffice] Không tìm thấy tệp PDF đầu ra cho {Path.GetFileName(inputPath)}.");
                    return false;
                }

                cancellationToken.ThrowIfCancellationRequested();
                File.Move(expectedTempPdf, outputPdfPath, overwrite: true);
                Logger.Success($"[File] [LibreOffice] Đã xuất PDF: {Path.GetFileName(outputPdfPath)}");
                return true;
            }
            finally
            {
                try
                {
                    if (Directory.Exists(tempRoot))
                        Directory.Delete(tempRoot, recursive: true);
                }
                catch { }
            }
        }
    }
}
