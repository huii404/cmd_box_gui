using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using CMD_BOX_GUI.Core;

namespace CMD_BOX_GUI.Services
{
    public partial class MediaService
    {

        private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".jpg", ".jpeg", ".png", ".webp", ".bmp", ".tiff", ".tif", ".ico", ".jfif", ".gif", ".heic", ".heif", ".avif"
        };

        private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".webm", ".flv", ".m4v", ".ts", ".3gp"
        };

        private string? _manualFfmpegPath;
        private string? _cachedFfmpegPath;
        private (bool isAvailable, string path, string versionInfo)? _cachedFfmpegStatus;

        public static bool IsImageFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            return ImageExtensions.Contains(Path.GetExtension(path));
        }

        public static bool IsVideoFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            return VideoExtensions.Contains(Path.GetExtension(path));
        }

        /// <summary>
        /// Tạo thư mục con bọc dữ liệu xuất cho các tính năng Media, tự động xử lý ký tự không hợp lệ và trùng tên.
        /// </summary>
        public static string CreateExportFolder(string baseOutDir, string folderName)
        {
            Directory.CreateDirectory(baseOutDir);

            string safeName = SanitizeFolderName(folderName);
            string candidate = Path.Combine(baseOutDir, safeName);

            int idx = 1;
            while (Directory.Exists(candidate))
            {
                candidate = Path.Combine(baseOutDir, $"{safeName}_{idx}");
                idx++;
            }

            Directory.CreateDirectory(candidate);
            return candidate;
        }

        private static string SanitizeFolderName(string? name)
        {
            string trimmed = string.IsNullOrWhiteSpace(name) ? "media_export" : name.Trim();
            char[] invalid = Path.GetInvalidFileNameChars();
            var chars = trimmed.Select(c => invalid.Contains(c) ? '_' : c).ToArray();
            string cleaned = new string(chars).Trim('.', ' ');
            return string.IsNullOrWhiteSpace(cleaned) ? "media_export" : cleaned;
        }

        public static string GetDefaultTargetExtension(string path)
        {
            if (IsImageFile(path))
            {
                string ext = Path.GetExtension(path).ToLowerInvariant();
                if (string.IsNullOrWhiteSpace(ext) || ext is ".heic" or ".heif" or ".avif" or ".jfif")
                    return ".jpg";
                return ext;
            }
            if (IsVideoFile(path)) return ".mp4";
            return Path.GetExtension(path);
        }

        public static string ResolveTargetExtension(string inputPath, bool isAutoMode, string? customImageExt, string? customVideoExt)
        {
            if (isAutoMode)
                return GetDefaultTargetExtension(inputPath);

            if (IsImageFile(inputPath))
            {
                if (string.IsNullOrWhiteSpace(customImageExt) || customImageExt.Equals("auto", StringComparison.OrdinalIgnoreCase))
                    return GetDefaultTargetExtension(inputPath);
                return customImageExt.StartsWith('.') ? customImageExt : "." + customImageExt;
            }

            if (IsVideoFile(inputPath))
            {
                if (string.IsNullOrWhiteSpace(customVideoExt) || customVideoExt.Equals("auto", StringComparison.OrdinalIgnoreCase))
                    return ".mp4";
                if (customVideoExt.Equals("keep", StringComparison.OrdinalIgnoreCase))
                    return Path.GetExtension(inputPath).ToLowerInvariant();
                return customVideoExt.StartsWith('.') ? customVideoExt : "." + customVideoExt;
            }

            return Path.GetExtension(inputPath);
        }

        public void SetManualFfmpegPath(string path)
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
            {
                _manualFfmpegPath = Path.GetFullPath(path);
                _cachedFfmpegStatus = null;
            }
        }

        public string FindFFmpegPath(bool forceRefresh = false)
        {
            if (File.Exists(_manualFfmpegPath)) return _manualFfmpegPath;

            if (!forceRefresh && !string.IsNullOrWhiteSpace(_cachedFfmpegPath) && File.Exists(_cachedFfmpegPath))
            {
                return _cachedFfmpegPath;
            }

            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string[] searchLocations = {
                Path.Combine(baseDir, "ffmpeg.exe"),
                Path.Combine(baseDir, "Cli_mediaEXE", "ffmpeg.exe"),
                Path.Combine(baseDir, "..", "Cli_mediaEXE", "ffmpeg.exe")
            };

            foreach (var loc in searchLocations)
            {
                if (File.Exists(loc))
                {
                    _cachedFfmpegPath = Path.GetFullPath(loc);
                    return _cachedFfmpegPath;
                }
            }

            try
            {
                string? pathEnv = Environment.GetEnvironmentVariable("PATH");
                if (!string.IsNullOrEmpty(pathEnv))
                {
                    foreach (var p in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
                    {
                        string target = Path.Combine(p.Trim().Trim('"'), "ffmpeg.exe");
                        if (File.Exists(target))
                        {
                            _cachedFfmpegPath = Path.GetFullPath(target);
                            return _cachedFfmpegPath;
                        }
                    }
                }
            }
            catch (Exception error) { Logger.Warning($"[Media] Tìm FFmpeg: {error.Message}"); }

            _cachedFfmpegPath = "ffmpeg.exe";
            return _cachedFfmpegPath;
        }

        public async Task<(bool isAvailable, string path, string versionInfo)> GetFFmpegStatusAsync(bool forceRefresh = false)
        {
            string ffmpeg = FindFFmpegPath(forceRefresh);
            if (!forceRefresh && _cachedFfmpegStatus is { } cached &&
                string.Equals(cached.path, ffmpeg, StringComparison.OrdinalIgnoreCase))
            {
                return cached;
            }

            if (File.Exists(ffmpeg))
            {
                try
                {
                    string output = await ProcessRunner.RunCommandAndGetOutputAsync(ffmpeg, "-version");
                    if (!string.IsNullOrWhiteSpace(output) && output.Contains("ffmpeg version", StringComparison.OrdinalIgnoreCase))
                    {
                        string firstLine = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "FFmpeg Ready";
                        _cachedFfmpegStatus = (true, ffmpeg, firstLine);
                        return _cachedFfmpegStatus.Value;
                    }
                }
                catch (Exception error) { Logger.Warning($"[Media] Kiểm tra FFmpeg: {error.Message}"); }
            }

            _cachedFfmpegStatus = (false, ffmpeg, "Chưa tìm thấy FFmpeg");
            return _cachedFfmpegStatus.Value;
        }

        public async Task<(double durationSec, int bitrateKbps)> ProbeMediaInfoAsync(string inputPath, string ffmpegPath, CancellationToken cancellationToken = default)
        {
            try
            {
                string output = await ProcessRunner.RunCommandAndGetOutputAsync(ffmpegPath, $"-i \"{inputPath}\"", cancellationToken);
                double duration = 0;
                int bitrate = 0;

                var durationMatch = System.Text.RegularExpressions.Regex.Match(output, @"Duration:\s*(\d+):(\d+):(\d+(?:\.\d+)?)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (durationMatch.Success)
                {
                    double hours = double.Parse(durationMatch.Groups[1].Value);
                    double minutes = double.Parse(durationMatch.Groups[2].Value);
                    double seconds = double.Parse(durationMatch.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture);
                    duration = hours * 3600 + minutes * 60 + seconds;
                }

                var bitrateMatch = System.Text.RegularExpressions.Regex.Match(output, @"bitrate:\s*(\d+)\s*kb/s", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (bitrateMatch.Success)
                {
                    int.TryParse(bitrateMatch.Groups[1].Value, out bitrate);
                }

                if (bitrate <= 0 && duration > 0)
                {
                    long fileSize = new FileInfo(inputPath).Length;
                    bitrate = (int)((fileSize * 8.0) / (duration * 1000.0));
                }

                return (duration, bitrate);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                return (0, 0);
            }
        }

        private readonly record struct CompressionProbe(
            double DurationSec,
            int BitrateKbps,
            int Width,
            int Height,
            string AudioCodec,
            int AudioBitrateKbps);

        private async Task<CompressionProbe> ProbeCompressionDetailsAsync(string inputPath, string ffmpegPath, CancellationToken cancellationToken)
        {
            try
            {
                string output = await ProcessRunner.RunCommandAndGetOutputAsync(ffmpegPath, $"-i \"{inputPath}\"", cancellationToken);
                double duration = 0;
                int bitrate = 0, width = 0, height = 0, audioBitrate = 0;
                string audioCodec = string.Empty;

                var durationMatch = System.Text.RegularExpressions.Regex.Match(output, @"Duration:\s*(\d+):(\d+):(\d+(?:\.\d+)?)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (durationMatch.Success)
                {
                    double hours = double.Parse(durationMatch.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                    double minutes = double.Parse(durationMatch.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
                    double seconds = double.Parse(durationMatch.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture);
                    duration = hours * 3600 + minutes * 60 + seconds;
                }

                var bitrateMatch = System.Text.RegularExpressions.Regex.Match(output, @"bitrate:\s*(\d+)\s*kb/s", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (bitrateMatch.Success)
                    int.TryParse(bitrateMatch.Groups[1].Value, out bitrate);

                if (bitrate <= 0 && duration > 0)
                {
                    long fileSize = new FileInfo(inputPath).Length;
                    bitrate = (int)((fileSize * 8.0) / (duration * 1000.0));
                }

                var videoMatch = System.Text.RegularExpressions.Regex.Match(output, @"Video:.*?,\s*(\d{2,5})x(\d{2,5})(?:[\s,\[])", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (videoMatch.Success)
                {
                    int.TryParse(videoMatch.Groups[1].Value, out width);
                    int.TryParse(videoMatch.Groups[2].Value, out height);
                }

                var audioMatch = System.Text.RegularExpressions.Regex.Match(output, @"Audio:\s*([a-zA-Z0-9_]+)(?:.*?(\d+)\s*kb/s)?", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (audioMatch.Success)
                {
                    audioCodec = audioMatch.Groups[1].Value.ToLowerInvariant();
                    if (audioMatch.Groups[2].Success)
                        int.TryParse(audioMatch.Groups[2].Value, out audioBitrate);
                }

                return new CompressionProbe(duration, bitrate, width, height, audioCodec, audioBitrate);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                return default;
            }
        }

        private static async Task<bool> VerifyMediaFileAsync(string ffmpegPath, string filePath, CancellationToken cancellationToken)
        {
            try
            {
                var info = new FileInfo(filePath);
                if (!info.Exists || info.Length <= 0) return false;
                // Decode the first frame with -xerror to detect broken headers or truncated streams.
                string args = $"-v error -xerror -i \"{filePath}\" -frames:v 1 -f null -";
                int code = await ProcessRunner.RunProcessAsync(ffmpegPath, args, cancellationToken: cancellationToken);
                return code == 0;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Logger.Warning($"[FFmpeg] Lỗi kiểm tra tệp đầu ra: {ex.Message}");
                return false;
            }
        }

        private static async Task<bool> CopySegmentAsync(string ffmpeg, string inputPath, string outputPath,
            double startTimeSec, double durationSec, CancellationToken cancellationToken)
        {
            string startArg = startTimeSec.ToString(CultureInfo.InvariantCulture);
            string durArg = durationSec > 0 ? FormattableString.Invariant($"-t {durationSec}") : "";
            string length = durationSec > 0 ? $"{durationSec}s" : "đến cuối video";
            Logger.Info($"[FFmpeg] Cắt Video [{Path.GetFileName(inputPath)}] từ {startTimeSec}s ({length}) qua Stream Copy...");

            string args = $"-y -ss {startArg} -i \"{inputPath}\" {durArg} -map_metadata 0 -c copy \"{outputPath}\"";
            int code = await ProcessRunner.RunProcessAsync(ffmpeg, args, cancellationToken: cancellationToken);

            if (code == 0 && new FileInfo(outputPath) is { Exists: true, Length: > 0 })
            {
                long oldSize = new FileInfo(inputPath).Length;
                long newSize = new FileInfo(outputPath).Length;
                Logger.Success($"[FFmpeg] Cắt Video thành công: {Path.GetFileName(outputPath)} ({SystemCore.FormatBytes(oldSize)} ➔ {SystemCore.FormatBytes(newSize)})");
                return true;
            }

            Logger.Error($"[FFmpeg] Cắt Video thất bại cho {Path.GetFileName(inputPath)}");
            return false;
        }

        private static BitmapSource ApplyExifOrientation(BitmapSource source, BitmapMetadata? meta)
        {
            double? ori = meta != null ? ReadMetaNumber(meta, "/app1/ifd/{ushort=274}") : null;
            int angle = ori switch
            {
                3 => 180,
                6 => 90,
                8 => 270,
                _ => 0
            };

            if (angle == 0) return source;
            return new TransformedBitmap(source, new RotateTransform(angle));
        }

        private static BitmapFrame? LoadBitmapFrame(string path)
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var decoder = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            return decoder.Frames.Count > 0 ? decoder.Frames[0] : null;
        }
    }
}
