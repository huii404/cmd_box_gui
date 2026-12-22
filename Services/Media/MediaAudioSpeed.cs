using System.Globalization;
using System.IO;
using CMD_BOX_GUI.Core;

namespace CMD_BOX_GUI.Services;

public partial class MediaService
{
    public async Task<bool> AdjustVideoAudioAsync(
        string inputPath,
        string outputPath,
        bool mute,
        double volumePercent = 150,
        CancellationToken cancellationToken = default)
    {
        if (!IsVideoFile(inputPath))
        {
            Logger.Warning($"[Âm thanh] Chỉ hỗ trợ tệp video: {Path.GetFileName(inputPath)}");
            return false;
        }

        string ffmpeg = FindFFmpegPath();
        string fileName = Path.GetFileName(inputPath);
        string outExt = Path.GetExtension(outputPath);
        string movFlags = outExt.Equals(".mp4", StringComparison.OrdinalIgnoreCase) ? " -movflags +faststart" : string.Empty;

        if (mute)
        {
            Logger.Info($"[Âm thanh] Đang tắt âm thanh: {fileName}...");
            string copyArgs = $"-y -nostdin -loglevel error -i \"{inputPath}\" -map 0:v:0 -an -c:v copy{movFlags} \"{outputPath}\"";
            int code = await ProcessRunner.RunProcessAsync(ffmpeg, copyArgs, onErrorLine: Logger.Warning, cancellationToken: cancellationToken);
            if (code == 0 && await VerifyMediaFileAsync(ffmpeg, outputPath, cancellationToken))
            {
                Logger.Success($"[Âm thanh] Đã tắt âm thanh (Stream Copy): {Path.GetFileName(outputPath)}");
                return true;
            }

            cancellationToken.ThrowIfCancellationRequested();
            Logger.Warning($"[Âm thanh] Stream Copy không tương thích cho {fileName}, chuyển sang mã hóa lại H.264...");
            string encodeArgs = $"-y -nostdin -loglevel error -i \"{inputPath}\" -map 0:v:0 -an -c:v libx264 -preset veryfast -crf 18 -pix_fmt yuv420p{movFlags} \"{outputPath}\"";
            int encCode = await ProcessRunner.RunProcessAsync(ffmpeg, encodeArgs, onErrorLine: Logger.Warning, cancellationToken: cancellationToken);
            if (encCode == 0 && await VerifyMediaFileAsync(ffmpeg, outputPath, cancellationToken))
            {
                Logger.Success($"[Âm thanh] Đã tắt âm thanh: {Path.GetFileName(outputPath)}");
                return true;
            }

            Logger.Error($"[Âm thanh] Tắt âm thanh thất bại cho {fileName}.");
            return false;
        }

        double clampedPercent = Math.Clamp(volumePercent, 10, 500);
        double factor = clampedPercent / 100.0;
        var probe = await ProbeCompressionDetailsAsync(inputPath, ffmpeg, cancellationToken);
        if (string.IsNullOrEmpty(probe.AudioCodec))
        {
            Logger.Warning($"[Âm thanh] Video {fileName} không có luồng âm thanh để chỉnh âm lượng.");
            return false;
        }

        string volStr = factor.ToString("0.###", CultureInfo.InvariantCulture);
        Logger.Info($"[Âm thanh] Đang chỉnh âm lượng {clampedPercent:0}% cho {fileName}...");
        string args = $"-y -nostdin -loglevel error -i \"{inputPath}\" -map 0:v:0 -map 0:a:0 -c:v copy -af \"volume={volStr}\" -c:a aac -b:a 192k{movFlags} \"{outputPath}\"";
        int volCode = await ProcessRunner.RunProcessAsync(ffmpeg, args, onErrorLine: Logger.Warning, cancellationToken: cancellationToken);
        if (volCode == 0 && await VerifyMediaFileAsync(ffmpeg, outputPath, cancellationToken))
        {
            Logger.Success($"[Âm thanh] Đã chỉnh âm lượng {clampedPercent:0}%: {Path.GetFileName(outputPath)}");
            return true;
        }

        cancellationToken.ThrowIfCancellationRequested();
        Logger.Warning($"[Âm thanh] Stream Copy video thất bại cho {fileName}, chuyển sang mã hóa lại H.264...");
        string fallbackArgs = $"-y -nostdin -loglevel error -i \"{inputPath}\" -map 0:v:0 -map 0:a:0 -c:v libx264 -preset veryfast -crf 18 -pix_fmt yuv420p -af \"volume={volStr}\" -c:a aac -b:a 192k{movFlags} \"{outputPath}\"";
        int fbCode = await ProcessRunner.RunProcessAsync(ffmpeg, fallbackArgs, onErrorLine: Logger.Warning, cancellationToken: cancellationToken);
        if (fbCode == 0 && await VerifyMediaFileAsync(ffmpeg, outputPath, cancellationToken))
        {
            Logger.Success($"[Âm thanh] Đã chỉnh âm lượng {clampedPercent:0}%: {Path.GetFileName(outputPath)}");
            return true;
        }

        Logger.Error($"[Âm thanh] Chỉnh âm lượng thất bại cho {fileName}.");
        return false;
    }

    public async Task<bool> ChangeVideoSpeedAsync(
        string inputPath,
        string outputPath,
        double speed = 1.5,
        bool keepAudio = true,
        CancellationToken cancellationToken = default)
    {
        if (!IsVideoFile(inputPath))
        {
            Logger.Warning($"[Tốc độ] Chỉ hỗ trợ tệp video: {Path.GetFileName(inputPath)}");
            return false;
        }

        double clampedSpeed = Math.Clamp(speed, 0.25, 8.0);
        string ffmpeg = FindFFmpegPath();
        string fileName = Path.GetFileName(inputPath);
        string outExt = Path.GetExtension(outputPath);
        string movFlags = outExt.Equals(".mp4", StringComparison.OrdinalIgnoreCase) ? " -movflags +faststart" : string.Empty;

        var probe = await ProbeCompressionDetailsAsync(inputPath, ffmpeg, cancellationToken);
        bool hasAudio = !string.IsNullOrEmpty(probe.AudioCodec);
        bool useAudio = keepAudio && hasAudio;

        double ptsFactor = 1.0 / clampedSpeed;
        string vf = $"setpts={ptsFactor.ToString("0.######", CultureInfo.InvariantCulture)}*PTS";
        string audioPart;
        if (useAudio)
        {
            string atempo = BuildAtempoFilter(clampedSpeed);
            audioPart = $"-map 0:a:0 -af \"{atempo}\" -c:a aac -b:a 192k";
        }
        else
        {
            audioPart = "-an";
        }

        Logger.Info($"[Tốc độ] Đang đổi tốc độ {clampedSpeed:0.##}× {(useAudio ? "(giữ âm thanh)" : "(không âm thanh)")} cho {fileName}...");
        string args = $"-y -nostdin -loglevel error -i \"{inputPath}\" -map 0:v:0 -vf \"{vf}\" -c:v libx264 -preset veryfast -crf 18 -pix_fmt yuv420p {audioPart}{movFlags} \"{outputPath}\"";
        int code = await ProcessRunner.RunProcessAsync(ffmpeg, args, onErrorLine: Logger.Warning, cancellationToken: cancellationToken);
        if (code == 0 && await VerifyMediaFileAsync(ffmpeg, outputPath, cancellationToken))
        {
            Logger.Success($"[Tốc độ] Đã xuất {clampedSpeed:0.##}×: {Path.GetFileName(outputPath)}");
            return true;
        }

        Logger.Error($"[Tốc độ] Đổi tốc độ thất bại cho {fileName}.");
        return false;
    }

    internal static string BuildAtempoFilter(double speed)
    {
        double remaining = Math.Clamp(speed, 0.25, 8.0);
        var stages = new List<string>();

        while (remaining > 2.0 + 1e-6)
        {
            stages.Add("atempo=2.0");
            remaining /= 2.0;
        }

        while (remaining < 0.5 - 1e-6)
        {
            stages.Add("atempo=0.5");
            remaining /= 0.5;
        }

        stages.Add($"atempo={remaining.ToString("0.####", CultureInfo.InvariantCulture)}");
        return string.Join(",", stages);
    }
}
