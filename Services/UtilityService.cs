using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using CMD_BOX_GUI.Core;

namespace CMD_BOX_GUI.Services
{
    public class UtilityService
    {
        private CancellationTokenSource? _autoClickCts;
        private CancellationTokenSource? _spamCts;

        public async Task StartAutoClickAsync(int x, int y, int clickCount, int intervalMs, IProgress<int>? progress = null)
        {
            _autoClickCts?.Cancel();
            _autoClickCts = new CancellationTokenSource();
            var token = _autoClickCts.Token;

            Logger.Info($"Auto Click tại ({x}, {y}) | {clickCount} lần | {intervalMs}ms.");

            await Task.Run(async () =>
            {
                int executed = 0;
                for (int i = 0; i < clickCount; i++)
                {
                    if (token.IsCancellationRequested)
                    {
                        Logger.Warning($"Đã ngắt Auto Click ({executed}/{clickCount}).");
                        break;
                    }

                    NativeMethods.SetCursorPos(x, y);
                    SystemCore.SimulateLeftClick();
                    executed++;

                    if (clickCount > 0) progress?.Report((int)(executed * 100.0 / clickCount));

                    try { await Task.Delay(intervalMs, token); }
                    catch (TaskCanceledException) { break; }
                }

                if (executed == clickCount) Logger.Success($"Đã click xong {clickCount} lần!");
            });
        }

        public void StopAutoClick() => _autoClickCts?.Cancel();

        public async Task SpamTextAsync(string content, int count, int delayMs, bool autoPressEnter = true)
        {
            _spamCts?.Cancel();
            _spamCts = new CancellationTokenSource();
            var token = _spamCts.Token;

            Logger.Info($"Spam Text ({count} lần)... Bắt đầu sau 2s.");
            try { await Task.Delay(2000, token); }
            catch (TaskCanceledException) { return; }

            await Task.Run(async () =>
            {
                if (token.IsCancellationRequested) return;
                if (!TrySetClipboardText(content))
                {
                    Logger.Error("[Spam Text] Đã dừng vì không thể ghi vào clipboard.");
                    return;
                }

                int executed = 0;
                for (int i = 0; i < count; i++)
                {
                    if (token.IsCancellationRequested)
                    {
                        Logger.Warning($"Đã ngắt Spam Text ({executed}/{count}).");
                        break;
                    }

                    SystemCore.SimulateCtrlV();
                    if (autoPressEnter)
                    {
                        await Task.Delay(15);
                        if (token.IsCancellationRequested) break;
                        SystemCore.SimulateEnter();
                    }

                    executed++;
                    try { await Task.Delay(delayMs, token); }
                    catch (TaskCanceledException) { break; }
                }

                if (executed == count) Logger.Success($"Đã gửi xong {count} lần!");
            });
        }

        public void StopSpamText() => _spamCts?.Cancel();

        public async Task AutoPasteMultiLinesAsync(string multiLineContent, int delayMs)
        {
            var lines = multiLineContent.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 0) return;

            _spamCts?.Cancel();
            _spamCts = new CancellationTokenSource();
            var token = _spamCts.Token;

            Logger.Info($"Auto Paste {lines.Length} dòng... Bắt đầu sau 2s.");
            try { await Task.Delay(2000, token); }
            catch (TaskCanceledException) { return; }

            await Task.Run(async () =>
            {
                int executed = 0;
                foreach (var line in lines)
                {
                    if (token.IsCancellationRequested)
                    {
                        Logger.Warning($"Đã ngắt Auto Paste ({executed}/{lines.Length}).");
                        break;
                    }

                    if (!TrySetClipboardText(line))
                    {
                        Logger.Error($"[Auto Paste] Đã dừng vì không thể ghi vào clipboard ({executed}/{lines.Length} dòng đã dán).");
                        return;
                    }
                    if (token.IsCancellationRequested) break;

                    SystemCore.SimulateCtrlV();
                    await Task.Delay(15);
                if (token.IsCancellationRequested) break;
                    SystemCore.SimulateEnter();

                    executed++;
                    try { await Task.Delay(delayMs, token); }
                    catch (TaskCanceledException) { break; }
                }

                if (executed == lines.Length) Logger.Success($"Đã dán xong {lines.Length} dòng dữ liệu!");
            });
        }

        private static bool TrySetClipboardText(string text)
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null) return false;

            for (int i = 0; i < 5; i++)
            {
                try
                {
                    dispatcher.Invoke(() => Clipboard.SetDataObject(text, true));
                    return true;
                }
                catch
                {
                    Thread.Sleep(20);
                }
            }
            return false;
        }

        public async Task<bool> OpenBatteryReportHtmlAsync()
        {
            string htmlPath = Path.Combine(Path.GetTempPath(), "cmd_battery_report.html");
            if (!await ExportBatteryReportHtmlAsync(htmlPath))
                return false;

            try
            {
                Process.Start(new ProcessStartInfo { FileName = htmlPath, UseShellExecute = true });
                Logger.Success("Đã mở báo cáo pin HTML trên trình duyệt.");
                return true;
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                Logger.Error($"Không thể mở báo cáo pin HTML: {ex.Message}");
                return false;
            }
        }

        public async Task<bool> ExportBatteryReportHtmlAsync(string outputPath)
        {
            Logger.Info($"Đang xuất báo cáo pin HTML tới: {outputPath}");
            int code = await ProcessRunner.RunProcessAsync("powercfg", $"/batteryreport /output \"{outputPath}\"");
            if (code == 0 && File.Exists(outputPath))
            {
                Logger.Success($"Đã xuất báo cáo pin thành công: {outputPath}");
                return true;
            }

            Logger.Error("Không thể xuất báo cáo pin (máy không có pin hoặc powercfg thất bại).");
            return false;
        }
    }
}
