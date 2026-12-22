using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using CMD_BOX_GUI.Core;

namespace CMD_BOX_GUI.Services
{
    public partial class MediaService
    {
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
    }
}
