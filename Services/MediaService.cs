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
            catch { }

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
                catch { }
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

        public async Task<bool> CompressVideoAsync(string inputPath, string outputPath, int compressionLevel = 1, CancellationToken cancellationToken = default)
        {
            string ffmpeg = FindFFmpegPath();
            long oldSize = new FileInfo(inputPath).Length;
            var probe = await ProbeCompressionDetailsAsync(inputPath, ffmpeg, cancellationToken);
            double durationSec = probe.DurationSec;
            int origBitrateKbps = probe.BitrateKbps;

            // Nén nhẹ 10–20% để giữ trọn độ nét gốc, tránh mờ video
            int crf = compressionLevel switch
            {
                0 => 19, // Giảm ~10%
                2 => 21, // Giảm ~18%
                3 => 22, // Giảm ~20%
                _ => 20  // Mặc định: Giảm ~15%
            };

            double targetRatio = compressionLevel switch
            {
                0 => 0.90,
                2 => 0.82,
                3 => 0.80,
                _ => 0.85
            };

            int audioBitrate = compressionLevel == 0 ? 160 : 128;
            bool needEvenScale = probe.Width <= 0 || probe.Height <= 0 || (probe.Width % 2 != 0) || (probe.Height % 2 != 0);
            string scaleFilter = needEvenScale ? "-vf \"scale=trunc(iw/2)*2:trunc(ih/2)*2\" " : string.Empty;

            string targetAudioArgs(int maxAudioKbps) =>
                probe.AudioCodec == "aac" && probe.AudioBitrateKbps > 0 && probe.AudioBitrateKbps <= maxAudioKbps
                    ? "-c:a copy"
                    : $"-c:a aac -b:a {maxAudioKbps}k";

            string directory = Path.GetDirectoryName(Path.GetFullPath(outputPath))!;
            string stagedPath = Path.Combine(directory, $".{Guid.NewGuid():N}{Path.GetExtension(outputPath)}");
            string args;
            if (origBitrateKbps > 0)
            {
                int targetTotalKbps = Math.Max(200, (int)(origBitrateKbps * targetRatio));
                int targetAudioKbps = Math.Min(audioBitrate, Math.Max(64, (int)(targetTotalKbps * 0.12)));
                int maxVideoBitrate = Math.Max(150, targetTotalKbps - targetAudioKbps);

                Logger.Info($"[FFmpeg] Nén nhẹ Video [{Path.GetFileName(inputPath)}] (Gốc: {origBitrateKbps} kbps, MaxRate: {maxVideoBitrate} kbps, CRF {crf}, Preset: medium)...");
                args = $"-y -i \"{inputPath}\" -map_metadata 0 {scaleFilter}-c:v libx264 -profile:v high -preset medium -tune film -crf {crf} -maxrate {maxVideoBitrate}k -bufsize {maxVideoBitrate * 2}k -pix_fmt yuv420p -movflags +faststart+use_metadata_tags {targetAudioArgs(targetAudioKbps)} \"{stagedPath}\"";
            }
            else
            {
                Logger.Info($"[FFmpeg] Nén nhẹ Video [{Path.GetFileName(inputPath)}] (CRF {crf}, Preset: medium)...");
                args = $"-y -i \"{inputPath}\" -map_metadata 0 {scaleFilter}-c:v libx264 -profile:v high -preset medium -tune film -crf {crf} -pix_fmt yuv420p -movflags +faststart+use_metadata_tags {targetAudioArgs(audioBitrate)} \"{stagedPath}\"";
            }

            try
            {
                int code = await ProcessRunner.RunProcessAsync(ffmpeg, args, cancellationToken: cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();

                bool validStaged = code == 0 && await VerifyMediaFileAsync(ffmpeg, stagedPath, cancellationToken);
                if (validStaged)
                {
                    long newSize = new FileInfo(stagedPath).Length;

                    // Nếu bản nén >= file gốc và có thời lượng hợp lệ -> Pass 2 nhẹ theo đúng targetRatio (10–20%) với preset fast
                    if (newSize >= oldSize && durationSec > 0)
                    {
                        Logger.Warning($"[FFmpeg] File sau khi encode ({SystemCore.FormatBytes(newSize)}) >= File gốc ({SystemCore.FormatBytes(oldSize)}). Thử nén thích ứng ({Math.Round((1 - targetRatio) * 100)}%)...");

                        long targetSizeBytes = (long)(oldSize * targetRatio);
                        int strictTotalKbps = Math.Max(180, (int)((targetSizeBytes * 8.0) / (durationSec * 1000.0)));
                        int strictAudioKbps = Math.Min(audioBitrate, Math.Max(64, (int)(strictTotalKbps * 0.12)));
                        int strictVideoKbps = Math.Max(140, strictTotalKbps - strictAudioKbps);

                        string retryPath = Path.Combine(directory, $".{Guid.NewGuid():N}{Path.GetExtension(outputPath)}");
                        try
                        {
                            string pass2Args = $"-y -i \"{inputPath}\" -map_metadata 0 {scaleFilter}-c:v libx264 -profile:v high -b:v {strictVideoKbps}k -maxrate {strictVideoKbps}k -bufsize {strictVideoKbps * 2}k -preset fast -tune film -pix_fmt yuv420p -movflags +faststart+use_metadata_tags {targetAudioArgs(strictAudioKbps)} \"{retryPath}\"";
                            int retryCode = await ProcessRunner.RunProcessAsync(ffmpeg, pass2Args, cancellationToken: cancellationToken);
                            cancellationToken.ThrowIfCancellationRequested();

                            if (retryCode == 0 && await VerifyMediaFileAsync(ffmpeg, retryPath, cancellationToken))
                            {
                                long retrySize = new FileInfo(retryPath).Length;
                                if (retrySize > 0 && retrySize < newSize)
                                {
                                    File.Move(retryPath, stagedPath, overwrite: true);
                                    newSize = retrySize;
                                }
                            }
                            else
                            {
                                Logger.Warning("[FFmpeg] Bản nén lại không hợp lệ hoặc thất bại. Giữ bản nén đầu tiên.");
                            }
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                        {
                            Logger.Warning($"[FFmpeg] Không thể lưu bản nén lại: {ex.Message}. Giữ bản nén đầu tiên.");
                        }
                        finally
                        {
                            DeleteCompressionTempFile(retryPath);
                        }
                    }

                    cancellationToken.ThrowIfCancellationRequested();
                    if (newSize >= oldSize)
                    {
                        Logger.Info($"[FFmpeg] Video gốc đã tối ưu ({SystemCore.FormatBytes(oldSize)}), giữ nguyên bản gốc để tránh hỏng/mờ.");
                        File.Copy(inputPath, outputPath, overwrite: true);
                        return true;
                    }

                    File.Move(stagedPath, outputPath, overwrite: true);
                    Logger.Success($"[FFmpeg] Nén xong Video [{Path.GetFileName(inputPath)}]: {SystemCore.FormatBytes(oldSize)} ➔ {SystemCore.FormatBytes(newSize)}");
                    return true;
                }

                Logger.Error($"[FFmpeg] Nén Video thất bại hoặc tệp đầu ra không hợp lệ cho {Path.GetFileName(inputPath)}");
                return false;
            }
            finally
            {
                DeleteCompressionTempFile(stagedPath);
            }
        }

        private static void DeleteCompressionTempFile(string path)
        {
            try { File.Delete(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Logger.Warning($"[FFmpeg] Không thể xóa tệp nén tạm: {ex.Message}");
            }
        }

        public async Task<bool> CompressImageAsync(string inputPath, string outputPath, int compressionLevel = 1, CancellationToken cancellationToken = default)
        {
            string ffmpeg = FindFFmpegPath();
            string ext = Path.GetExtension(inputPath).ToLowerInvariant();
            string outExt = Path.GetExtension(outputPath).ToLowerInvariant();
            long oldSize = new FileInfo(inputPath).Length;

            Logger.Info($"[FFmpeg] Nén nhẹ Ảnh [{Path.GetFileName(inputPath)}]...");

            string directory = Path.GetDirectoryName(Path.GetFullPath(outputPath))!;
            string staged = Path.Combine(directory, $".{Guid.NewGuid():N}{outExt}");
            string retry = Path.Combine(directory, $".{Guid.NewGuid():N}{outExt}");

            async Task<long> EncodeAsync(string destination, string options)
            {
                string args = $"-n -i \"{inputPath}\" -map_metadata 0 -frames:v 1 -update 1 {options} \"{destination}\"";
                int code = await ProcessRunner.RunProcessAsync(ffmpeg, args, cancellationToken: cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (code != 0) return 0;
                if (!await VerifyMediaFileAsync(ffmpeg, destination, cancellationToken)) return 0;
                return new FileInfo(destination).Length;
            }

            // Nén nhẹ 10–20% để giữ độ nét ảnh gốc; PNG dùng mức 6 cho tốc độ tốt hơn mức 9.
            const string jpeg = "-pix_fmt yuvj420p -color_range 2";
            string format = outExt is ".jpg" or ".jpeg" or ".webp" or ".png" ? outExt : ext;
            string options = format switch
            {
                ".jpg" or ".jpeg" => $"-q:v {(compressionLevel == 0 ? 3 : compressionLevel >= 2 ? 5 : 4)} {jpeg}",
                ".webp" => $"-c:v libwebp -quality {(compressionLevel == 0 ? 88 : compressionLevel >= 2 ? 76 : 82)} -preset default",
                ".png" => "-c:v png -compression_level 6",
                _ => "-q:v 4"
            };

            try
            {
                long newSize = await EncodeAsync(staged, options);
                if (newSize <= 0)
                {
                    Logger.Error($"[FFmpeg] Nén ảnh thất bại hoặc tệp đầu ra không hợp lệ: {Path.GetFileName(inputPath)}");
                    return false;
                }

                string selected = staged;
                string? fallback = format switch
                {
                    ".jpg" or ".jpeg" => $"-q:v 6 {jpeg}",
                    ".webp" => "-c:v libwebp -quality 72 -preset default",
                    _ => null
                };
                if (newSize >= oldSize && fallback != null)
                {
                    long retrySize = await EncodeAsync(retry, fallback);
                    if (retrySize == 0)
                        Logger.Warning("[FFmpeg] Bản nén lại không hợp lệ hoặc thất bại. Giữ bản nén đầu tiên.");
                    else if (retrySize < newSize)
                    {
                        selected = retry;
                        newSize = retrySize;
                    }
                }

                cancellationToken.ThrowIfCancellationRequested();
                if (newSize >= oldSize && string.Equals(ext, outExt, StringComparison.OrdinalIgnoreCase))
                {
                    Logger.Info($"[FFmpeg] Ảnh gốc đã tối ưu ({SystemCore.FormatBytes(oldSize)}), giữ nguyên bản gốc để tránh mờ.");
                    File.Copy(inputPath, outputPath, overwrite: true);
                    return true;
                }

                File.Move(selected, outputPath, overwrite: true);
                Logger.Success($"[FFmpeg] Nén xong ảnh [{Path.GetFileName(inputPath)}]: {SystemCore.FormatBytes(oldSize)} ➔ {SystemCore.FormatBytes(newSize)}");
                return true;
            }
            finally
            {
                DeleteCompressionTempFile(staged);
                DeleteCompressionTempFile(retry);
            }
        }

        public async Task<bool> CompressMediaAsync(string inputPath, string outputPath, int compressionLevel = 1, CancellationToken cancellationToken = default)
        {
            return IsImageFile(inputPath)
                ? await CompressImageAsync(inputPath, outputPath, compressionLevel, cancellationToken)
                : await CompressVideoAsync(inputPath, outputPath, compressionLevel, cancellationToken);
        }

        public async Task<bool> ConvertMediaFormatAsync(string inputPath, string outputPath, int qualityPreset = 0, CancellationToken cancellationToken = default)
        {
            string ffmpeg = FindFFmpegPath();
            string outExt = Path.GetExtension(outputPath).ToLowerInvariant();

            Logger.Info($"[FFmpeg] Chuyển định dạng [{Path.GetFileName(inputPath)}] ➔ [{outExt}] (Bảo toàn metadata)...");

            string args = BuildSafeConvertArgs(inputPath, outputPath, outExt, qualityPreset);

            int code = await ProcessRunner.RunProcessAsync(ffmpeg, args, cancellationToken: cancellationToken);

            if (code == 0 && new FileInfo(outputPath) is { Exists: true, Length: > 0 })
            {
                long oldSize = new FileInfo(inputPath).Length;
                long newSize = new FileInfo(outputPath).Length;
                Logger.Success($"[FFmpeg] Chuyển đổi thành công: {outputPath} ({SystemCore.FormatBytes(oldSize)} ➔ {SystemCore.FormatBytes(newSize)})");
                return true;
            }

            Logger.Error($"[FFmpeg] Chuyển đổi định dạng thất bại cho {Path.GetFileName(inputPath)}");
            return false;
        }

        private static string BuildSafeConvertArgs(string inputPath, string outputPath, string outExt, int qualityPreset)
        {
            if (IsImageFile(outputPath) && !IsVideoFile(inputPath))
            {
                int jpgQ = qualityPreset == 0 ? 2 : (qualityPreset >= 2 ? 7 : 4);
                int webpQ = qualityPreset == 0 ? 95 : (qualityPreset >= 2 ? 72 : 85);
                int pngLevel = qualityPreset == 0 ? 6 : 9;

                return outExt switch
                {
                    ".jpg" or ".jpeg" or ".jfif" =>
                        $"-y -i \"{inputPath}\" -map_metadata 0 -frames:v 1 -update 1 -pix_fmt yuvj420p -color_range 2 -q:v {jpgQ} \"{outputPath}\"",
                    ".png" =>
                        $"-y -i \"{inputPath}\" -map_metadata 0 -frames:v 1 -update 1 -c:v png -compression_level {pngLevel} \"{outputPath}\"",
                    ".webp" =>
                        $"-y -i \"{inputPath}\" -map_metadata 0 -frames:v 1 -update 1 -c:v libwebp -quality {webpQ} -preset default \"{outputPath}\"",
                    ".bmp" =>
                        $"-y -i \"{inputPath}\" -frames:v 1 -update 1 -pix_fmt bgr24 -c:v bmp \"{outputPath}\"",
                    ".ico" =>
                        $"-y -i \"{inputPath}\" -frames:v 1 -update 1 -vf \"scale='min(256,iw)':'min(256,ih)':force_original_aspect_ratio=decrease\" -pix_fmt rgba \"{outputPath}\"",
                    ".tiff" or ".tif" =>
                        $"-y -i \"{inputPath}\" -map_metadata 0 -frames:v 1 -update 1 -c:v tiff \"{outputPath}\"",
                    ".gif" =>
                        $"-y -i \"{inputPath}\" -vf \"split[s0][s1];[s0]palettegen[p];[s1][p]paletteuse\" \"{outputPath}\"",
                    _ =>
                        $"-y -i \"{inputPath}\" -map_metadata 0 -frames:v 1 -update 1 \"{outputPath}\""
                };
            }

            // Video hoặc chuyển từ Video/Ảnh sang định dạng Video (ép chẵn kích thước + pix_fmt yuv420p để không sập codec/mã màu)
            int crf = qualityPreset == 0 ? 18 : (qualityPreset >= 2 ? 26 : 22);
            return outExt switch
            {
                ".mp4" or ".m4v" =>
                    $"-y -i \"{inputPath}\" -map_metadata 0 -vf \"scale=trunc(iw/2)*2:trunc(ih/2)*2\" -c:v libx264 -profile:v high -preset medium -crf {crf} -pix_fmt yuv420p -movflags +faststart+use_metadata_tags -c:a aac -b:a 192k \"{outputPath}\"",
                ".mov" =>
                    $"-y -i \"{inputPath}\" -map_metadata 0 -vf \"scale=trunc(iw/2)*2:trunc(ih/2)*2\" -c:v libx264 -preset medium -crf {crf} -pix_fmt yuv420p -movflags +faststart+use_metadata_tags -c:a aac -b:a 192k \"{outputPath}\"",
                ".mkv" =>
                    $"-y -i \"{inputPath}\" -map_metadata 0 -vf \"scale=trunc(iw/2)*2:trunc(ih/2)*2\" -c:v libx264 -preset medium -crf {crf} -pix_fmt yuv420p -c:a aac -b:a 192k \"{outputPath}\"",
                ".webm" =>
                    $"-y -i \"{inputPath}\" -map_metadata 0 -vf \"scale=trunc(iw/2)*2:trunc(ih/2)*2\" -c:v libvpx-vp9 -crf {crf + 8} -b:v 0 -pix_fmt yuv420p -c:a libopus -b:a 128k \"{outputPath}\"",
                ".avi" =>
                    $"-y -i \"{inputPath}\" -map_metadata 0 -vf \"scale=trunc(iw/2)*2:trunc(ih/2)*2\" -c:v libx264 -preset medium -crf {crf} -pix_fmt yuv420p -c:a libmp3lame -b:a 192k \"{outputPath}\"",
                ".gif" =>
                    $"-y -i \"{inputPath}\" -vf \"fps=15,scale=480:-1:flags=lanczos,split[s0][s1];[s0]palettegen[p];[s1][p]paletteuse\" \"{outputPath}\"",
                _ =>
                    $"-y -i \"{inputPath}\" -map_metadata 0 -vf \"scale=trunc(iw/2)*2:trunc(ih/2)*2\" -c:v libx264 -preset medium -crf {crf} -pix_fmt yuv420p -c:a aac -b:a 192k \"{outputPath}\""
            };
        }

        public async Task<bool> EnhanceImageAsync(string inputPath, string outputPath, CancellationToken cancellationToken = default, int color = 0, bool denoise = false)
        {
            Logger.Info($"[AI ảnh] Phục hồi 2× [{Path.GetFileName(inputPath)}], màu {color}%...");
            string outExt = Path.GetExtension(outputPath).ToLowerInvariant();

            if (outExt == ".webp")
            {
                string tempPng = Path.Combine(Path.GetTempPath(), "CmdBox_Enhance_" + Guid.NewGuid().ToString("N") + ".png");
                try
                {
                    bool ok = await NativeImageEnhancer.EnhanceImageAsync(inputPath, tempPng, cancellationToken, color, denoise);
                    if (ok && File.Exists(tempPng))
                    {
                        string ffmpeg = FindFFmpegPath();
                        string args = $"-y -threads 0 -i \"{tempPng}\" -map_metadata 0 -c:v libwebp -quality 95 \"{outputPath}\"";
                        int code = await ProcessRunner.RunProcessAsync(ffmpeg, args, cancellationToken: cancellationToken);
                        if (code == 0 && new FileInfo(outputPath) is { Exists: true, Length: > 0 })
                        {
                            long oldSize = new FileInfo(inputPath).Length;
                            long newSize = new FileInfo(outputPath).Length;
                            Logger.Success($"[Ảnh] Xử lý ảnh thành công: {Path.GetFileName(outputPath)} ({SystemCore.FormatBytes(oldSize)} ➔ {SystemCore.FormatBytes(newSize)})");
                            return true;
                        }
                    }
                }
                finally
                {
                    try { if (File.Exists(tempPng)) File.Delete(tempPng); } catch { }
                }
            }
            else
            {
                bool ok = await NativeImageEnhancer.EnhanceImageAsync(inputPath, outputPath, cancellationToken, color, denoise);
                if (ok && new FileInfo(outputPath) is { Exists: true, Length: > 0 })
                {
                    long oldSize = new FileInfo(inputPath).Length;
                    long newSize = new FileInfo(outputPath).Length;
                    Logger.Success($"[Ảnh] Xử lý ảnh thành công: {Path.GetFileName(outputPath)} ({SystemCore.FormatBytes(oldSize)} ➔ {SystemCore.FormatBytes(newSize)})");
                    return true;
                }
            }

            Logger.Error($"[Ảnh] Xử lý ảnh thất bại cho {Path.GetFileName(inputPath)}");
            return false;
        }

        public Task<bool> EnhanceMediaAsync(string inputPath, string outputPath, CancellationToken cancellationToken = default, int color = 0, bool denoise = false)
        {
            return IsImageFile(inputPath)
                ? EnhanceImageAsync(inputPath, outputPath, cancellationToken, color, denoise)
                : Task.FromResult(false);
        }

        public async Task<bool> ExtractAudioAsync(string inputPath, string outputPath, string format = "mp3", CancellationToken cancellationToken = default)
        {
            if (IsImageFile(inputPath)) return false;

            string ffmpeg = FindFFmpegPath();
            string outExt = Path.GetExtension(outputPath).ToLowerInvariant().TrimStart('.');
            if (string.IsNullOrWhiteSpace(outExt)) outExt = format.ToLowerInvariant().TrimStart('.');

            string codecArgs = outExt switch
            {
                "wav" => "-c:a pcm_s16le",
                "flac" => "-c:a flac",
                "ogg" => "-c:a libvorbis -q:a 5",
                "aac" or "m4a" => "-c:a aac -b:a 256k",
                _ => "-c:a libmp3lame -b:a 320k"
            };

            Logger.Info($"[FFmpeg] Trích xuất Audio từ [{Path.GetFileName(inputPath)}] ➔ [.{outExt}]...");
            string args = $"-y -i \"{inputPath}\" -map_metadata 0 -vn {codecArgs} \"{outputPath}\"";
            int code = await ProcessRunner.RunProcessAsync(ffmpeg, args, cancellationToken: cancellationToken);

            if (code == 0 && new FileInfo(outputPath) is { Exists: true, Length: > 0 })
            {
                long newSize = new FileInfo(outputPath).Length;
                Logger.Success($"[FFmpeg] Trích xuất Audio thành công: {Path.GetFileName(outputPath)} ({SystemCore.FormatBytes(newSize)})");
                return true;
            }

            Logger.Error($"[FFmpeg] Trích xuất Audio thất bại cho {Path.GetFileName(inputPath)}");
            return false;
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

        public async Task<bool> ExtractMultipleFramesAsync(
            string inputPath,
            string outDir,
            int frameCount,
            string formatExt = ".png",
            CancellationToken cancellationToken = default)
        {
            if (IsImageFile(inputPath)) return false;

            frameCount = Math.Clamp(frameCount, 1, 200);
            string ffmpeg = FindFFmpegPath();
            string fileName = Path.GetFileName(inputPath);
            string baseName = Path.GetFileNameWithoutExtension(inputPath);
            string ext = formatExt.StartsWith('.') ? formatExt : "." + formatExt;

            var (durationSec, _) = await ProbeMediaInfoAsync(inputPath, ffmpeg, cancellationToken);
            Logger.Info($"[FFmpeg] Cắt đều {frameCount} ảnh từ [{fileName}] (Thời lượng: {durationSec:0.#}s)...");

            string framesDir = CreateExportFolder(outDir, $"{baseName}_frames");

            int success = 0;
            try
            {
                for (int i = 0; i < frameCount; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    double ts = durationSec > 0
                        ? (durationSec / (frameCount + 1)) * (i + 1)
                        : 0;

                    string outPath = Path.Combine(framesDir, $"{baseName}_frame_{i + 1}{ext}");

                    string timeArg = Math.Max(0, ts).ToString("0.###", CultureInfo.InvariantCulture);
                    string args = $"-y -ss {timeArg} -i \"{inputPath}\" -frames:v 1 -update 1 -q:v 2 \"{outPath}\"";
                    int code = await ProcessRunner.RunProcessAsync(ffmpeg, args, cancellationToken: cancellationToken);

                    if (code == 0 && new FileInfo(outPath) is { Exists: true, Length: > 0 })
                    {
                        success++;
                    }
                }

                cancellationToken.ThrowIfCancellationRequested();
                if (success > 0)
                {
                    Logger.Success($"[FFmpeg] Đã cắt thành công {success}/{frameCount} ảnh vào thư mục [{Path.GetFileName(framesDir)}].");
                    return true;
                }

                Logger.Error($"[FFmpeg] Cắt ảnh thất bại cho [{fileName}].");
                return false;
            }
            finally
            {
                if (success == 0)
                {
                    try
                    {
                        // Never recursively delete a partial export or a file placed here by the user.
                        if (!Directory.EnumerateFileSystemEntries(framesDir).Any())
                            Directory.Delete(framesDir);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        Logger.Warning($"[FFmpeg] Không dọn được thư mục ảnh trống: {ex.Message}");
                    }
                }
            }
        }

        public async Task<bool> StripMetadataAsync(
            string inputPath,
            string outputPath,
            CancellationToken cancellationToken = default)
        {
            string ffmpeg = FindFFmpegPath();
            string fileName = Path.GetFileName(inputPath);
            long oldSize = new FileInfo(inputPath).Length;

            if (IsVideoFile(inputPath))
            {
                Logger.Info($"[FFmpeg] Xóa toàn bộ Metadata Video [{fileName}] (Stream Copy)...");
                string args = $"-y -i \"{inputPath}\" -map 0 -map_metadata -1 -map_chapters -1 -c copy \"{outputPath}\"";
                int code = await ProcessRunner.RunProcessAsync(ffmpeg, args, cancellationToken: cancellationToken);

                if (code != 0 || new FileInfo(outputPath) is not { Exists: true, Length: > 0 })
                {
                    string fallbackArgs = $"-y -i \"{inputPath}\" -map_metadata -1 -map_chapters -1 -c:v copy -c:a copy \"{outputPath}\"";
                    code = await ProcessRunner.RunProcessAsync(ffmpeg, fallbackArgs, cancellationToken: cancellationToken);
                }

                if (code == 0 && new FileInfo(outputPath) is { Exists: true, Length: > 0 })
                {
                    long newSize = new FileInfo(outputPath).Length;
                    Logger.Success($"[FFmpeg] Đã xóa sạch Metadata Video: {Path.GetFileName(outputPath)} ({SystemCore.FormatBytes(oldSize)} ➔ {SystemCore.FormatBytes(newSize)})");
                    return true;
                }

                Logger.Error($"[FFmpeg] Xóa Metadata Video thất bại cho {fileName}");
                return false;
            }

            if (IsImageFile(inputPath))
            {
                string outExt = Path.GetExtension(outputPath).ToLowerInvariant();
                Logger.Info($"[FFmpeg] Xóa toàn bộ Metadata/EXIF Ảnh [{fileName}]...");

                string args = outExt switch
                {
                    ".jpg" or ".jpeg" or ".jfif" => $"-y -i \"{inputPath}\" -map_metadata -1 -frames:v 1 -update 1 -q:v 2 -pix_fmt yuvj420p -color_range 2 \"{outputPath}\"",
                    ".png" => $"-y -i \"{inputPath}\" -map_metadata -1 -frames:v 1 -update 1 -c:v png -compression_level 6 \"{outputPath}\"",
                    ".webp" => $"-y -i \"{inputPath}\" -map_metadata -1 -frames:v 1 -update 1 -c:v libwebp -quality 95 \"{outputPath}\"",
                    ".bmp" => $"-y -i \"{inputPath}\" -map_metadata -1 -frames:v 1 -update 1 -c:v bmp \"{outputPath}\"",
                    ".gif" => $"-y -i \"{inputPath}\" -map_metadata -1 \"{outputPath}\"",
                    _ => $"-y -i \"{inputPath}\" -map_metadata -1 -frames:v 1 -update 1 -q:v 2 \"{outputPath}\""
                };

                int code = await ProcessRunner.RunProcessAsync(ffmpeg, args, cancellationToken: cancellationToken);
                if (code == 0 && new FileInfo(outputPath) is { Exists: true, Length: > 0 })
                {
                    long newSize = new FileInfo(outputPath).Length;
                    Logger.Success($"[FFmpeg] Đã xóa sạch Metadata Ảnh: {Path.GetFileName(outputPath)} ({SystemCore.FormatBytes(oldSize)} ➔ {SystemCore.FormatBytes(newSize)})");
                    return true;
                }

                Logger.Error($"[FFmpeg] Xóa Metadata Ảnh thất bại cho {fileName}");
                return false;
            }

            return false;
        }

        private sealed class ExifPhotoInfo
        {
            public string Make { get; init; } = string.Empty;
            public string Model { get; init; } = string.Empty;
            public string Lens { get; init; } = string.Empty;
            public string FocalLength { get; init; } = string.Empty;
            public string Aperture { get; init; } = string.Empty;
            public string ShutterSpeed { get; init; } = string.Empty;
            public string Iso { get; init; } = string.Empty;
            public string DateTaken { get; init; } = string.Empty;
        }

        public Task<bool> CreateExifFrameAsync(
            string inputPath,
            string outputPath,
            int frameStyle = 0,
            CancellationToken cancellationToken = default)
        {
            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var thread = new Thread(() =>
            {
                string? tempFallbackPath = null;
                try
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        tcs.SetCanceled(cancellationToken);
                        return;
                    }

                    string fileName = Path.GetFileName(inputPath);
                    Logger.Info($"[ExifFrame] Đang trích xuất metadata & render khung ảnh [{fileName}]...");

                    string decodePath = inputPath;
                    BitmapFrame? rawFrame = null;

                    try
                    {
                        rawFrame = LoadBitmapFrame(decodePath);
                    }
                    catch
                    {
                        string ffmpeg = FindFFmpegPath();
                        if (!File.Exists(ffmpeg))
                        {
                            Logger.Error($"[ExifFrame] Windows thiếu codec đọc {Path.GetExtension(inputPath).ToUpperInvariant()} và chưa có ffmpeg.exe để giải mã thay thế.");
                            tcs.SetResult(false);
                            return;
                        }

                        Logger.Info($"[ExifFrame] Dùng FFmpeg giải mã định dạng {Path.GetExtension(inputPath).ToUpperInvariant()}...");
                        tempFallbackPath = Path.Combine(Path.GetTempPath(), $"cmdbox_exif_{Guid.NewGuid():N}.jpg");
                        string ffArgs = $"-y -i \"{inputPath}\" -map_metadata 0 -frames:v 1 -update 1 -q:v 1 -pix_fmt yuvj420p -color_range 2 \"{tempFallbackPath}\"";
                        int ffCode = ProcessRunner.RunProcessAsync(ffmpeg, ffArgs, cancellationToken: cancellationToken).GetAwaiter().GetResult();

                        if (ffCode != 0 || !File.Exists(tempFallbackPath))
                        {
                            Logger.Error($"[ExifFrame] FFmpeg không thể giải mã tệp {fileName}.");
                            tcs.SetResult(false);
                            return;
                        }

                        decodePath = tempFallbackPath;
                        rawFrame = LoadBitmapFrame(decodePath);
                    }

                    if (rawFrame == null)
                    {
                        Logger.Error($"[ExifFrame] Không đọc được frame ảnh: {fileName}");
                        tcs.SetResult(false);
                        return;
                    }

                        var metadata = rawFrame.Metadata as BitmapMetadata;
                        ExifPhotoInfo exif = ExtractExifInfo(metadata, inputPath);
                        if (string.IsNullOrWhiteSpace(exif.Model) && string.IsNullOrWhiteSpace(exif.Make))
                        {
                            exif = EnrichExifFromFfmpeg(exif, inputPath, cancellationToken);
                        }
                        BitmapSource source = ApplyExifOrientation(rawFrame, metadata);

                    int imgW = source.PixelWidth;
                    int imgH = source.PixelHeight;
                    int shortSide = Math.Min(imgW, imgH);

                    bool isGlass = frameStyle == 1;

                    double sidePad = Math.Max(24, Math.Round(shortSide * (isGlass ? 0.045 : 0.032)));
                    double topPad = sidePad;
                    double bottomPad = Math.Max(90, Math.Round(shortSide * (isGlass ? 0.135 : 0.125)));

                    int canvasW = (int)Math.Round(imgW + sidePad * 2);
                    int canvasH = (int)Math.Round(imgH + topPad + bottomPad);

                    // Giới hạn kích thước render tối đa an toàn tránh tràn VRAM với ảnh quá lớn
                    const int maxDim = 4800;
                    double scale = 1.0;
                    if (Math.Max(canvasW, canvasH) > maxDim)
                    {
                        scale = (double)maxDim / Math.Max(canvasW, canvasH);
                        canvasW = (int)Math.Round(canvasW * scale);
                        canvasH = (int)Math.Round(canvasH * scale);
                        sidePad *= scale;
                        topPad *= scale;
                        bottomPad *= scale;
                    }

                    double drawImgW = canvasW - sidePad * 2;
                    double drawImgH = canvasH - topPad - bottomPad;

                    Brush bgBrush = isGlass ? new SolidColorBrush(Color.FromRgb(18, 18, 22)) : Brushes.White;
                    Brush primaryText = isGlass ? new SolidColorBrush(Color.FromRgb(248, 250, 252)) : new SolidColorBrush(Color.FromRgb(24, 24, 27));
                    Brush secondaryText = isGlass ? new SolidColorBrush(Color.FromRgb(203, 213, 225)) : new SolidColorBrush(Color.FromRgb(113, 113, 122));
                    Brush accentBrush = new SolidColorBrush(Color.FromRgb(220, 38, 38)); // Chấm đỏ kiểu Leica
                    Pen dividerPen = new Pen(isGlass
                        ? new SolidColorBrush(Color.FromArgb(110, 255, 255, 255))
                        : new SolidColorBrush(Color.FromRgb(228, 228, 231)),
                        Math.Max(1.0, bottomPad * 0.014));

                    string cameraTitle = BuildCameraTitle(exif);
                    string leftSub = !string.IsNullOrWhiteSpace(exif.DateTaken)
                        ? exif.DateTaken
                        : $"{imgW} × {imgH}";

                    var specs = new[] { exif.FocalLength, exif.Aperture, exif.ShutterSpeed, exif.Iso }
                        .Where(s => !string.IsNullOrWhiteSpace(s))
                        .ToArray();
                    string specsText = specs.Length > 0 ? string.Join("  ·  ", specs) : $"{imgW} × {imgH} px";
                    string rightSub = !string.IsNullOrWhiteSpace(exif.Lens) ? exif.Lens : Path.GetExtension(inputPath).TrimStart('.').ToUpperInvariant();

                    double titleSize = Math.Max(13, bottomPad * 0.22);
                    double subSize = Math.Max(10, bottomPad * 0.145);
                    var typefaceBold = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
                    var typefaceSemi = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
                    var typefaceReg = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

                    var visual = new DrawingVisual();
                    using (DrawingContext dc = visual.RenderOpen())
                    {
                        if (isGlass)
                        {
                            DrawGlassExifFrame(dc, source, canvasW, canvasH, sidePad, topPad, drawImgW, drawImgH);
                        }
                        else
                        {
                            dc.DrawRectangle(bgBrush, null, new Rect(0, 0, canvasW, canvasH));
                            dc.DrawImage(source, new Rect(sidePad, topPad, drawImgW, drawImgH));
                        }

                        double barTop = topPad + drawImgH;
                        double centerY = barTop + bottomPad * 0.5;

                        var ftLeftTitle = CreateFormattedText(cameraTitle, typefaceBold, titleSize, primaryText);
                        var ftLeftSub = CreateFormattedText(leftSub, typefaceReg, subSize, secondaryText);

                        var ftRightTitle = CreateFormattedText(specsText, typefaceSemi, titleSize * 0.92, primaryText);
                        var ftRightSub = CreateFormattedText(rightSub, typefaceReg, subSize, secondaryText);

                        double leftH = ftLeftTitle.Height + ftLeftSub.Height + bottomPad * 0.05;
                        double leftY = centerY - leftH / 2.0;
                        dc.DrawText(ftLeftTitle, new Point(sidePad, leftY));
                        dc.DrawText(ftLeftSub, new Point(sidePad, leftY + ftLeftTitle.Height + bottomPad * 0.05));

                        double rightH = ftRightTitle.Height + ftRightSub.Height + bottomPad * 0.05;
                        double rightY = centerY - rightH / 2.0;
                        double rightTitleX = canvasW - sidePad - ftRightTitle.Width;
                        double rightSubX = canvasW - sidePad - ftRightSub.Width;
                        dc.DrawText(ftRightTitle, new Point(rightTitleX, rightY));
                        dc.DrawText(ftRightSub, new Point(rightSubX, rightY + ftRightTitle.Height + bottomPad * 0.05));

                        // Dấu chấm đỏ + vạch ngăn tinh tế bên trái cụm thông số
                        double rightBlockLeft = Math.Min(rightTitleX, rightSubX);
                        double divX = rightBlockLeft - sidePad * 0.65;
                        if (divX > sidePad + ftLeftTitle.Width + sidePad * 0.5)
                        {
                            double dotRadius = Math.Max(3.0, bottomPad * 0.065);
                            dc.DrawEllipse(accentBrush, null, new Point(divX - dotRadius * 2.4, centerY), dotRadius, dotRadius);
                            dc.DrawLine(dividerPen, new Point(divX, centerY - bottomPad * 0.24), new Point(divX, centerY + bottomPad * 0.24));
                        }
                    }

                    var rtb = new RenderTargetBitmap(canvasW, canvasH, 96, 96, PixelFormats.Pbgra32);
                    rtb.Render(visual);

                    string outExt = Path.GetExtension(outputPath).ToLowerInvariant();
                    BitmapEncoder encoder = outExt == ".png"
                        ? new PngBitmapEncoder()
                        : new JpegBitmapEncoder { QualityLevel = 95 };
                    encoder.Frames.Add(BitmapFrame.Create(rtb));

                    cancellationToken.ThrowIfCancellationRequested();
                    using (var outFs = new FileStream(outputPath, FileMode.Create, FileAccess.Write))
                    {
                        encoder.Save(outFs);
                    }

                    Logger.Success($"[ExifFrame] Đã tạo khung EXIF: {Path.GetFileName(outputPath)} ({canvasW}×{canvasH})");
                    tcs.SetResult(true);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    tcs.SetCanceled(cancellationToken);
                }
                catch (Exception ex)
                {
                    Logger.Error($"[ExifFrame] Lỗi tạo khung EXIF: {ex.Message}");
                    tcs.SetResult(false);
                }
                finally
                {
                    if (tempFallbackPath != null)
                    {
                        try { File.Delete(tempFallbackPath); } catch { }
                    }
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
            return tcs.Task;
        }

        private static void DrawGlassExifFrame(
            DrawingContext dc,
            BitmapSource source,
            int canvasW,
            int canvasH,
            double sidePad,
            double topPad,
            double drawImgW,
            double drawImgH)
        {
            // 1. Nền tối trung tính chống hở mép khi làm mờ
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(16, 18, 24)), null, new Rect(0, 0, canvasW, canvasH));

            // 2. Render nền ảnh làm mờ ở độ phân giải 1/4 để lấy màu phản chiếu từ chính bức ảnh (nhanh & mượt)
            int bgW = Math.Max(200, (int)Math.Round(canvasW * 0.25));
            int bgH = Math.Max(200, (int)Math.Round(canvasH * 0.25));
            double blurRadius = Math.Clamp(Math.Min(bgW, bgH) * 0.14, 18, 50);
            double bleed = blurRadius * 1.6;

            // Tính hình chữ nhật UniformToFill trên bgW x bgH + bleed để giữ tỉ lệ ảnh gốc
            double targetW = bgW + bleed * 2;
            double targetH = bgH + bleed * 2;
            double srcAspect = (double)source.PixelWidth / Math.Max(1, source.PixelHeight);
            double dstAspect = targetW / Math.Max(1, targetH);
            double drawBgW = targetW;
            double drawBgH = targetH;
            if (srcAspect > dstAspect)
                drawBgW = targetH * srcAspect;
            else
                drawBgH = targetW / srcAspect;

            double drawBgX = (bgW - drawBgW) / 2.0;
            double drawBgY = (bgH - drawBgH) / 2.0;

            var bgVisual = new DrawingVisual
            {
                Effect = new BlurEffect
                {
                    Radius = blurRadius,
                    KernelType = KernelType.Gaussian,
                    RenderingBias = RenderingBias.Quality
                }
            };
            using (DrawingContext bgDc = bgVisual.RenderOpen())
            {
                bgDc.DrawImage(source, new Rect(drawBgX, drawBgY, drawBgW, drawBgH));
            }

            var bgRtb = new RenderTargetBitmap(bgW, bgH, 96, 96, PixelFormats.Pbgra32);
            bgRtb.Render(bgVisual);
            bgRtb.Freeze();

            dc.DrawImage(bgRtb, new Rect(0, 0, canvasW, canvasH));

            // 3. Lớp phủ kính mờ (Frosted Glass Tint) giúp giữ độ tương phản chữ EXIF
            var glassTint = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb(72, 24, 28, 38), 0.0),
                    new GradientStop(Color.FromArgb(105, 16, 18, 26), 0.72),
                    new GradientStop(Color.FromArgb(150, 10, 12, 18), 1.0)
                },
                new Point(0, 0),
                new Point(0, 1));
            dc.DrawRectangle(glassTint, null, new Rect(0, 0, canvasW, canvasH));

            // 4. Ánh phản quang chéo kiểu mặt kính (Diagonal Specular Sheen)
            var specularSheen = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb(52, 255, 255, 255), 0.00),
                    new GradientStop(Color.FromArgb(18, 255, 255, 255), 0.24),
                    new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.44),
                    new GradientStop(Color.FromArgb(24, 255, 255, 255), 0.62),
                    new GradientStop(Color.FromArgb(4, 255, 255, 255), 0.80),
                    new GradientStop(Color.FromArgb(30, 255, 255, 255), 1.00)
                },
                new Point(0, 0),
                new Point(1, 0.85));
            dc.DrawRectangle(specularSheen, null, new Rect(0, 0, canvasW, canvasH));

            // 5. Viền sáng mép ngoài tấm kính (Outer Glass Rim)
            double rimThickness = Math.Max(1.5, sidePad * 0.03);
            var rimBrush = new LinearGradientBrush(
                Color.FromArgb(120, 255, 255, 255),
                Color.FromArgb(28, 255, 255, 255),
                new Point(0, 0),
                new Point(1, 1));
            dc.DrawRectangle(null, new Pen(rimBrush, rimThickness),
                new Rect(rimThickness / 2.0, rimThickness / 2.0, canvasW - rimThickness, canvasH - rimThickness));

            // 6. Bóng đổ mềm & khung ảnh bo góc đặt nổi trên mặt kính
            var imgRect = new Rect(sidePad, topPad, drawImgW, drawImgH);
            double cornerRadius = Math.Max(10, Math.Min(drawImgW, drawImgH) * 0.022);
            double shadowStep = Math.Max(3.0, sidePad * 0.14);

            for (int i = 3; i >= 1; i--)
            {
                double expand = shadowStep * i * 0.55;
                double offsetY = shadowStep * i * 0.35;
                var shadowRect = new Rect(
                    imgRect.X - expand,
                    imgRect.Y - expand * 0.4 + offsetY,
                    imgRect.Width + expand * 2,
                    imgRect.Height + expand * 1.4);
                byte alpha = (byte)(36 - i * 8);
                dc.DrawRoundedRectangle(
                    new SolidColorBrush(Color.FromArgb(alpha, 0, 0, 0)),
                    null,
                    shadowRect,
                    cornerRadius + expand * 0.35,
                    cornerRadius + expand * 0.35);
            }

            // Vẽ ảnh chính bo góc
            dc.PushClip(new RectangleGeometry(imgRect, cornerRadius, cornerRadius));
            dc.DrawImage(source, imgRect);

            // Phản quang kính nhẹ ở góc trên-trái ảnh
            var photoGlint = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb(34, 255, 255, 255), 0.0),
                    new GradientStop(Color.FromArgb(10, 255, 255, 255), 0.28),
                    new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.55)
                },
                new Point(0, 0),
                new Point(0.65, 0.55));
            dc.DrawRectangle(photoGlint, null, imgRect);
            dc.Pop();

            // Viền vát kính quanh khung ảnh
            double innerBorder = Math.Max(1.2, sidePad * 0.028);
            var innerRimBrush = new LinearGradientBrush(
                Color.FromArgb(150, 255, 255, 255),
                Color.FromArgb(40, 255, 255, 255),
                new Point(0, 0),
                new Point(1, 1));
            dc.DrawRoundedRectangle(null, new Pen(innerRimBrush, innerBorder), imgRect, cornerRadius, cornerRadius);
        }

        private static FormattedText CreateFormattedText(string text, Typeface typeface, double emSize, Brush brush)
        {
            return new FormattedText(
                text,
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                typeface,
                emSize,
                brush,
                1.0);
        }

        private static string BuildCameraTitle(ExifPhotoInfo exif)
        {
            if (string.IsNullOrWhiteSpace(exif.Model) && string.IsNullOrWhiteSpace(exif.Make))
                return "SHOT ON CAMERA";

            if (string.IsNullOrWhiteSpace(exif.Make))
                return exif.Model.Trim();

            if (string.IsNullOrWhiteSpace(exif.Model))
                return exif.Make.Trim();

            if (exif.Model.Contains(exif.Make, StringComparison.OrdinalIgnoreCase))
                return exif.Model.Trim();

            return $"{exif.Make.Trim()} {exif.Model.Trim()}";
        }

        private static ExifPhotoInfo ExtractExifInfo(BitmapMetadata? meta, string filePath)
        {
            if (meta == null)
            {
                return new ExifPhotoInfo
                {
                    DateTaken = File.GetLastWriteTime(filePath).ToString("yyyy.MM.dd HH:mm")
                };
            }

            string make = ReadMetaString(meta, "/app1/ifd/{ushort=271}");
            string model = ReadMetaString(meta, "/app1/ifd/{ushort=272}");
            string lens = ReadMetaString(meta, "/app1/ifd/exif/{ushort=42036}");

            double? focal35 = ReadMetaNumber(meta, "/app1/ifd/exif/{ushort=41989}");
            double? focal = focal35 ?? ReadMetaRational(meta, "/app1/ifd/exif/{ushort=37386}");
            string focalStr = focal.HasValue && focal.Value > 0 ? $"{Math.Round(focal.Value):0}mm" : string.Empty;

            double? fNum = ReadMetaRational(meta, "/app1/ifd/exif/{ushort=33437}");
            string fStr = fNum.HasValue && fNum.Value > 0 ? $"f/{fNum.Value.ToString("0.#", CultureInfo.InvariantCulture)}" : string.Empty;

            double? exp = ReadMetaRational(meta, "/app1/ifd/exif/{ushort=33434}");
            string expStr = string.Empty;
            if (exp.HasValue && exp.Value > 0)
            {
                expStr = exp.Value >= 1.0
                    ? $"{exp.Value.ToString("0.#", CultureInfo.InvariantCulture)}s"
                    : $"1/{Math.Round(1.0 / exp.Value):0}s";
            }

            double? iso = ReadMetaNumber(meta, "/app1/ifd/exif/{ushort=34855}");
            string isoStr = iso.HasValue && iso.Value > 0 ? $"ISO {(int)iso.Value}" : string.Empty;

            string rawDate = ReadMetaString(meta, "/app1/ifd/exif/{ushort=36867}");
            string dateStr = FormatExifDate(rawDate, filePath);

            return new ExifPhotoInfo
            {
                Make = make,
                Model = model,
                Lens = lens,
                FocalLength = focalStr,
                Aperture = fStr,
                ShutterSpeed = expStr,
                Iso = isoStr,
                DateTaken = dateStr
            };
        }

        private static string FormatExifDate(string rawDate, string filePath)
        {
            if (!string.IsNullOrWhiteSpace(rawDate) &&
                DateTime.TryParseExact(rawDate.Trim(), "yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
            {
                return dt.ToString("yyyy.MM.dd HH:mm");
            }
            return File.GetLastWriteTime(filePath).ToString("yyyy.MM.dd HH:mm");
        }

        private static string ReadMetaString(BitmapMetadata meta, string query)
        {
            try
            {
                if (meta.ContainsQuery(query))
                    return meta.GetQuery(query)?.ToString()?.Trim() ?? string.Empty;
            }
            catch { }
            return string.Empty;
        }

        private static double? ReadMetaRational(BitmapMetadata meta, string query)
        {
            try
            {
                if (!meta.ContainsQuery(query)) return null;
                object? val = meta.GetQuery(query);
                if (val is ulong u)
                {
                    uint num = (uint)(u & 0xFFFFFFFF);
                    uint den = (uint)(u >> 32);
                    if (den != 0) return (double)num / den;
                }
                else if (val is long l)
                {
                    int num = (int)(l & 0xFFFFFFFF);
                    int den = (int)(l >> 32);
                    if (den != 0) return (double)num / den;
                }
                else if (val != null && double.TryParse(val.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out double d))
                {
                    return d;
                }
            }
            catch { }
            return null;
        }

        private static double? ReadMetaNumber(BitmapMetadata meta, string query)
        {
            try
            {
                if (!meta.ContainsQuery(query)) return null;
                object? val = meta.GetQuery(query);
                if (val is ushort[] arr && arr.Length > 0) return arr[0];
                if (val != null) return Convert.ToDouble(val, CultureInfo.InvariantCulture);
            }
            catch { }
            return null;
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

        private ExifPhotoInfo EnrichExifFromFfmpeg(ExifPhotoInfo current, string inputPath, CancellationToken cancellationToken)
        {
            try
            {
                string ffmpeg = FindFFmpegPath();
                if (!File.Exists(ffmpeg)) return current;

                string output = ProcessRunner.RunCommandAndGetOutputAsync(ffmpeg, $"-i \"{inputPath}\"", cancellationToken).GetAwaiter().GetResult();
                if (string.IsNullOrWhiteSpace(output)) return current;

                string make = current.Make;
                string model = current.Model;
                string dateTaken = current.DateTaken;

                foreach (var rawLine in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int colonIdx = rawLine.IndexOf(':');
                    if (colonIdx <= 0) continue;

                    string key = rawLine[..colonIdx].Trim().ToLowerInvariant();
                    string val = rawLine[(colonIdx + 1)..].Trim();
                    if (string.IsNullOrWhiteSpace(val)) continue;

                    if (string.IsNullOrWhiteSpace(make) && (key == "make" || key.EndsWith(".make")))
                        make = val;
                    else if (string.IsNullOrWhiteSpace(model) && (key == "model" || key.EndsWith(".model")))
                        model = val;
                    else if ((key == "creation_time" || key == "date") && DateTime.TryParse(val, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var dt))
                        dateTaken = dt.ToString("yyyy.MM.dd HH:mm");
                }

                return new ExifPhotoInfo
                {
                    Make = make,
                    Model = model,
                    Lens = current.Lens,
                    FocalLength = current.FocalLength,
                    Aperture = current.Aperture,
                    ShutterSpeed = current.ShutterSpeed,
                    Iso = current.Iso,
                    DateTaken = dateTaken
                };
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                return current;
            }
        }
    }
}
