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
                    try { if (File.Exists(tempPng)) File.Delete(tempPng); } catch (Exception error) { Logger.Warning($"[Media] Dọn {tempPng}: {error.Message}"); }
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
    }
}
