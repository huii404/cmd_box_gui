using System.Globalization;
using System.IO;
using CMD_BOX_GUI.Core;

namespace CMD_BOX_GUI.Services;

internal sealed record MediaBatchOptions(bool AutoColor, bool Denoise, int Style, bool Auto, string Image,
    string Video, int Quality, int Count, string Frame,
    bool AudioMute, double AudioPercent, double VideoSpeed);

public partial class MediaService
{
    internal async Task<string?> EnhanceStepAsync(string input, string outDir, MediaBatchOptions options, CancellationToken ct)
    {
        string ext = Path.GetExtension(input);
        string outPath = OutputPath.Unique(outDir, input, ext);
        return await EnhanceImageAsync(input, outPath, ct, options.AutoColor, options.Denoise) ? outPath : null;
    }

    internal async Task<string?> ExifStepAsync(string input, string outDir, MediaBatchOptions options, CancellationToken ct)
    {
        string ext = Path.GetExtension(input).Equals(".png", StringComparison.OrdinalIgnoreCase) ? ".png" : ".jpg";
        string outPath = OutputPath.Unique(outDir, input, ext);
        return await CreateExifFrameAsync(input, outPath, options.Style, ct) ? outPath : null;
    }

    internal async Task<string?> ConvertStepAsync(string input, string outDir, MediaBatchOptions options, CancellationToken ct)
    {
        string ext = ResolveTargetExtension(input, options.Auto, options.Image, options.Video);
        int quality = options.Auto ? 0 : options.Quality;
        string outPath = OutputPath.Unique(outDir, input, ext);
        return await ConvertMediaFormatAsync(input, outPath, quality, ct) ? outPath : null;
    }

    internal async Task<string?> CompressStepAsync(string input, string outDir, MediaBatchOptions options, CancellationToken ct)
    {
        string ext = IsVideoFile(input) ? ".mp4" : Path.GetExtension(input);
        string outPath = OutputPath.Unique(outDir, input, ext);
        return await CompressMediaAsync(input, outPath, 1, ct) ? outPath : null;
    }

    internal async Task<string?> StripMetadataStepAsync(string input, string outDir, MediaBatchOptions options, CancellationToken ct)
    {
        string ext = IsImageFile(input)
            ? GetDefaultTargetExtension(input)
            : Path.GetExtension(input);
        string outPath = OutputPath.Unique(outDir, input, ext);
        return await StripMetadataAsync(input, outPath, ct) ? outPath : null;
    }

    internal async Task<string?> ExtractAudioStepAsync(string input, string outDir, MediaBatchOptions options, CancellationToken ct)
    {
        string outPath = OutputPath.Unique(outDir, input, ".mp3");
        return await ExtractAudioAsync(input, outPath, "mp3", ct) ? outPath : null;
    }

    internal async Task<string?> ExtractFramesStepAsync(string input, string outDir, MediaBatchOptions options, CancellationToken ct)
    {
        return await ExtractMultipleFramesAsync(input, outDir, options.Count, options.Frame, ct) ? outDir : null;
    }

    internal async Task<string?> AudioLevelStepAsync(string input, string outDir, MediaBatchOptions options, CancellationToken ct)
    {
        string ext = Path.GetExtension(input);
        string suffix = options.AudioMute ? "_mute" : $"_vol{(int)Math.Round(options.AudioPercent)}";
        string outPath = OutputPath.Unique(outDir, input, ext, suffix);
        return await AdjustVideoAudioAsync(input, outPath, options.AudioMute, options.AudioPercent, ct) ? outPath : null;
    }

    internal async Task<string?> SpeedStepAsync(string input, string outDir, MediaBatchOptions options, CancellationToken ct)
    {
        string speedTag = options.VideoSpeed.ToString("0.##", CultureInfo.InvariantCulture).Replace('.', '_');
        string outPath = OutputPath.Unique(outDir, input, ".mp4", $"_{speedTag}x");
        return await ChangeVideoSpeedAsync(input, outPath, options.VideoSpeed, keepAudio: true, ct) ? outPath : null;
    }
}
