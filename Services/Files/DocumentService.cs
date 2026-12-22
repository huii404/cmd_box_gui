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

        public static bool IsPdfDocument(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            return Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsSupportedDocument(string path) => IsWordDocument(path) || IsPdfDocument(path);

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
                    candidates.Add(Path.Combine(dir.Trim().Trim('"'), "soffice.exe"));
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

        public Task<bool> ConvertWordToPdfAsync(
            string inputPath,
            string outputPdfPath,
            CancellationToken cancellationToken = default)
        {
            return ConvertDocumentAsync(
                inputPath,
                outputPdfPath,
                targetFormat: "pdf",
                libreOfficeInFilter: null,
                targetLabel: "PDF",
                wordExportAction: (doc, fullOutPath) =>
                {
                    // wdExportFormatPDF = 17
                    doc.GetType().InvokeMember(
                        "ExportAsFixedFormat",
                        BindingFlags.InvokeMethod,
                        null,
                        doc,
                        new object[]
                        {
                            fullOutPath,
                            17
                        });
                },
                cancellationToken);
        }

        public Task<bool> ConvertPdfToWordAsync(
            string inputPath,
            string outputDocxPath,
            CancellationToken cancellationToken = default)
        {
            return ConvertDocumentAsync(
                inputPath,
                outputDocxPath,
                targetFormat: "docx",
                libreOfficeInFilter: "writer_pdf_import",
                targetLabel: "Word",
                wordExportAction: (doc, fullOutPath) =>
                {
                    // wdFormatXMLDocument = 16 (.docx)
                    try
                    {
                        doc.GetType().InvokeMember(
                            "SaveAs2",
                            BindingFlags.InvokeMethod,
                            null,
                            doc,
                            new object[]
                            {
                                fullOutPath,
                                16
                            });
                    }
                    catch (MissingMethodException)
                    {
                        doc.GetType().InvokeMember(
                            "SaveAs",
                            BindingFlags.InvokeMethod,
                            null,
                            doc,
                            new object[]
                            {
                                fullOutPath,
                                16
                            });
                    }
                },
                cancellationToken);
        }

        private async Task<bool> ConvertDocumentAsync(
            string inputPath,
            string outputPath,
            string targetFormat,
            string? libreOfficeInFilter,
            string targetLabel,
            Action<object, string> wordExportAction,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!File.Exists(inputPath))
            {
                Logger.Error($"[File] Không tìm thấy tệp đầu vào: {inputPath}");
                return false;
            }

            string? outDir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrWhiteSpace(outDir))
            {
                Directory.CreateDirectory(outDir);
            }

            var status = await GetEngineStatusAsync();

            if (status.IsWordAvailable)
            {
                string tempOut = Path.Combine(outDir ?? string.Empty, $".{Guid.NewGuid():N}.{targetFormat}");
                try
                {
                    bool converted = await ConvertWithWordComAsync(inputPath, tempOut, targetLabel, wordExportAction, cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (converted)
                    {
                        File.Move(tempOut, outputPath, overwrite: true);
                        Logger.Success($"[File] [Word] Đã xuất {targetLabel}: {Path.GetFileName(outputPath)}");
                        return true;
                    }
                }
                finally
                {
                    try { File.Delete(tempOut); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        Logger.Warning($"[File] Không thể xóa tệp {targetLabel} tạm: {ex.Message}");
                    }
                }

                if (status.IsLibreOfficeAvailable)
                    Logger.Warning("[File] Word chuyển đổi thất bại. Đang thử LibreOffice.");
            }

            cancellationToken.ThrowIfCancellationRequested();

            if (status.IsLibreOfficeAvailable)
                return await ConvertWithLibreOfficeAsync(status.LibreOfficePath, inputPath, outputPath, targetFormat, libreOfficeInFilter, targetLabel, cancellationToken);

            if (!status.HasAnyEngine)
                Logger.Error("[File] Không tìm thấy Microsoft Word hoặc LibreOffice (soffice.exe) trên máy.");
            return false;
        }

        // A stalled Word instance must not spawn another STA for every file in a batch.
        private static readonly SemaphoreSlim WordSlot = new(1, 1);
        private static readonly TimeSpan WordTimeout = TimeSpan.FromMinutes(2);

        [DllImport("ole32.dll")]
        private static extern int CoEnableCallCancellation(IntPtr reserved);
        [DllImport("ole32.dll")]
        private static extern int CoDisableCallCancellation(IntPtr reserved);
        [DllImport("ole32.dll")]
        private static extern int CoCancelCall(uint threadId, uint timeoutSeconds);
        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        private static Task<bool> ConvertWithWordComAsync(
            string inputPath, string outputPath, string targetLabel,
            Action<object, string> wordExportAction, CancellationToken cancellationToken)
        {
            return RunWordSessionAsync(outputPath, WordTimeout, cancellationToken,
                token => StartWordWorker(inputPath, outputPath, targetLabel, wordExportAction, token));
        }

        internal static async Task<bool> RunWordSessionAsync(string outputPath, TimeSpan timeout,
            CancellationToken cancellationToken, Func<CancellationToken, Task<bool>> start)
        {
            if (!await WordSlot.WaitAsync(0, cancellationToken))
            {
                Logger.Warning("[File] Word vẫn đang xử lý tài liệu trước. Bỏ qua Word cho tệp này.");
                return false;
            }

            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(timeout);
            Task<bool>? worker = null;
            bool completed = false;
            try
            {
                worker = start(deadline.Token);
                bool result = await worker.WaitAsync(deadline.Token);
                completed = true;
                return result;
            }
            catch (OperationCanceledException) when (deadline.IsCancellationRequested)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Logger.Warning($"[File] Word quá thời hạn {timeout.TotalSeconds:0} giây. Đã yêu cầu hủy.");
                return false;
            }
            finally
            {
                if (worker == null || completed)
                    WordSlot.Release();
                else
                    _ = FinishWordCleanupAsync(worker, outputPath);
            }
        }

        private static async Task FinishWordCleanupAsync(Task<bool> worker, string tempPath)
        {
            try
            {
                try { await worker.ConfigureAwait(false); }
                catch (OperationCanceledException) { }
                File.Delete(tempPath);
            }
            catch (Exception ex)
            {
                Logger.Warning($"[File] Dọn phiên Word: {ex.Message}");
            }
            finally { WordSlot.Release(); }
        }

        private static Task<bool> StartWordWorker(
            string inputPath,
            string outputPath,
            string targetLabel,
            Action<object, string> wordExportAction,
            CancellationToken cancellationToken)
        {
            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            var thread = new Thread(() =>
            {
                object? wordApp = null;
                object? documents = null;
                object? doc = null;
                bool converted = false;
                bool enabled = false;
                CancellationTokenRegistration registration = default;

                try
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    enabled = CoEnableCallCancellation(IntPtr.Zero) >= 0;
                    if (!enabled) Logger.Warning("[Word] Không kích hoạt được cơ chế hủy COM. Vẫn áp dụng thời hạn chờ.");
                    if (enabled)
                    {
                        uint threadId = GetCurrentThreadId();
                        registration = cancellationToken.Register(() => CoCancelCall(threadId, 0));
                    }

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

                    cancellationToken.ThrowIfCancellationRequested();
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

                    wordExportAction(doc, Path.GetFullPath(outputPath));

                    cancellationToken.ThrowIfCancellationRequested();
                    converted = File.Exists(outputPath) && new FileInfo(outputPath).Length > 0;
                    if (!converted)
                        Logger.Error($"[File] [Word] Xuất {targetLabel} thất bại: {Path.GetFileName(inputPath)}");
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
                    registration.Dispose();
                    if (enabled) CoDisableCallCancellation(IntPtr.Zero);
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
            catch (Exception ex) { Logger.Warning($"[Word] Close: {ex.GetBaseException().Message}"); }

            try
            {
                wordApp?.GetType().InvokeMember("Quit", BindingFlags.InvokeMethod, null, wordApp, new object[] { 0 });
            }
            catch (Exception ex) { Logger.Warning($"[Word] Quit: {ex.GetBaseException().Message}"); }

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
            string outputPath,
            string targetFormat,
            string? inFilter,
            string targetLabel,
            CancellationToken cancellationToken)
        {
            string tempRoot = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outputPath))!, "CMD_BOX_GUI_Doc_" + Guid.NewGuid().ToString("N"));
            string tempOutDir = Path.Combine(tempRoot, "out");
            string tempProfileDir = Path.Combine(tempRoot, "profile");

            try
            {
                Directory.CreateDirectory(tempOutDir);
                Directory.CreateDirectory(tempProfileDir);

                string profileUri = new Uri(tempProfileDir + Path.DirectorySeparatorChar).AbsoluteUri;
                string filterArg = string.IsNullOrWhiteSpace(inFilter) ? string.Empty : $"--infilter=\"{inFilter}\" ";
                string args = $"\"-env:UserInstallation={profileUri}\" --headless --norestore {filterArg}--convert-to {targetFormat} --outdir \"{tempOutDir}\" \"{Path.GetFullPath(inputPath)}\"";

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

                string expectedTempOut = Path.Combine(tempOutDir, Path.GetFileNameWithoutExtension(inputPath) + "." + targetFormat);
                if (!File.Exists(expectedTempOut))
                {
                    expectedTempOut = Directory.GetFiles(tempOutDir, "*." + targetFormat).FirstOrDefault() ?? string.Empty;
                }

                if (string.IsNullOrEmpty(expectedTempOut) || !File.Exists(expectedTempOut) || new FileInfo(expectedTempOut).Length == 0)
                {
                    Logger.Error($"[File] [LibreOffice] Không tìm thấy tệp {targetLabel} đầu ra cho {Path.GetFileName(inputPath)}.");
                    return false;
                }

                cancellationToken.ThrowIfCancellationRequested();
                File.Move(expectedTempOut, outputPath, overwrite: true);
                Logger.Success($"[File] [LibreOffice] Đã xuất {targetLabel}: {Path.GetFileName(outputPath)}");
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
