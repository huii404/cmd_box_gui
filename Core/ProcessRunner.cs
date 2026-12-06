using System;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CMD_BOX_GUI.Services;

namespace CMD_BOX_GUI.Core
{
    public static class ProcessRunner
    {
        public static async Task<int> RunProcessAsync(
            string fileName,
            string arguments,
            Action<string>? onOutputLine = null,
            Action<string>? onErrorLine = null,
            CancellationToken cancellationToken = default,
            bool runAsAdmin = false)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bool allowAdmin = SettingsService.Current.AllowAdminCmd;
            bool elevate = runAsAdmin && allowAdmin && !SystemCore.IsAdministrator();

            if (runAsAdmin && !allowAdmin && !SystemCore.IsAdministrator())
            {
                Logger.Info($"[Standard Mode] Đang chạy '{fileName}' với quyền thường (Lệnh Admin đang TẮT).");
            }

            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments
            };

            if (elevate)
            {
                psi.Verb = "runas";
                psi.UseShellExecute = true;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
            }
            else
            {
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                psi.StandardErrorEncoding = Encoding.UTF8;
            }

            using var process = new Process { StartInfo = psi };
            bool started = false;

            if (!psi.UseShellExecute)
            {
                if (onOutputLine != null)
                {
                    process.OutputDataReceived += (_, e) =>
                    {
                        if (e.Data != null) onOutputLine(e.Data);
                    };
                }

                if (onErrorLine != null)
                {
                    process.ErrorDataReceived += (_, e) =>
                    {
                        if (e.Data != null) onErrorLine(e.Data);
                    };
                }
            }

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                started = process.Start();
                if (!started) return -1;

                if (!psi.UseShellExecute)
                {
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();
                }

                await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
                return process.ExitCode;
            }
            catch (OperationCanceledException)
            {
                try
                {
                    if (started && !process.HasExited)
                    {
                        process.Kill(entireProcessTree: true);
                        await process.WaitForExitAsync().ConfigureAwait(false);
                    }
                }
                catch (Exception ex)
                {
                    Logger.Warning($"Không thể dừng tiến trình [{fileName}]: {ex.Message}");
                }
                throw;
            }
            catch (Exception ex)
            {
                Logger.Error($"Lỗi thực thi lệnh [{fileName}]: {ex.Message}");
                return -1;
            }
        }

        public static async Task<string> RunCommandAndGetOutputAsync(string command, string arguments = "", CancellationToken cancellationToken = default)
        {
            var sb = new StringBuilder();
            void AppendLine(string line)
            {
                lock (sb) sb.AppendLine(line);
            }

            await RunProcessAsync(
                command,
                arguments,
                AppendLine,
                AppendLine,
                cancellationToken).ConfigureAwait(false);
            return sb.ToString().Trim();
        }
    }
}
