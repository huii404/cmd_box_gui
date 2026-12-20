using System.IO;
using System.Windows.Media.Imaging;
using CMD_BOX_GUI.Core;

namespace CMD_BOX_GUI.Services;

internal readonly record struct VideoSegment(double Start, double End, bool UntilEnd = false)
{
    public double Length => End - Start;
    // Mốc sao chép có thể vượt thời lượng của tệp đích. Giữ nguyên kế hoạch gốc.
    public VideoSegment ForPreview(double duration) =>
        this with { Start = Math.Min(Start, duration), End = UntilEnd ? duration : Math.Min(End, duration) };
    public static string Time(double seconds)
    {
        long ticks = (long)Math.Round(seconds * 100);
        return $"{ticks / 360000:00}:{ticks / 6000 % 60:00}:{ticks / 100 % 60:00}.{ticks % 100:00}";
    }
    public override string ToString() => $"{Time(Start)} → {(UntilEnd ? "Hết video" : Time(End))}";
}

public partial class MediaService
{
    internal async Task<BitmapImage?> ReadTrimFrameAsync(string input, double time, CancellationToken ct, int width = 640)
    {
        string frame = Path.Combine(Path.GetTempPath(), $"cmd_preview_{Guid.NewGuid():N}.jpg");
        try
        {
            string args = FormattableString.Invariant($"-nostdin -loglevel error -ss {time:0.###} -i \"{input}\" -frames:v 1 -vf scale={width}:-2 -q:v 4 \"{frame}\"");
            int code = await ProcessRunner.RunProcessAsync(FindFFmpegPath(), args, cancellationToken: ct);
            if (code != 0 || !File.Exists(frame)) return null;
            using var stream = File.OpenRead(frame);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        finally { DeleteCompressionTempFile(frame); }
    }

    internal async Task<string[]> ExportSegmentsAsync(string input, IReadOnlyList<VideoSegment> segments,
        bool join, Func<string, string> outputPath, CancellationToken ct)
    {
        string ffmpeg = FindFFmpegPath();
        var (duration, _) = await ProbeMediaInfoAsync(input, ffmpeg, ct);
        if (segments.Count == 0 || segments.Any(s => !double.IsFinite(s.Start) || !double.IsFinite(s.End)
            || s.Start < 0 || s.End <= s.Start || (duration > 0 && s.Start >= duration)))
        {
            Logger.Error($"[FFmpeg] Bỏ qua {Path.GetFileName(input)} vì có đoạn bắt đầu ngoài video hoặc mốc cắt không hợp lệ.");
            return [];
        }

        // Keep incomplete clips private until all parts of this input have succeeded.
        string destination = outputPath("");
        string folder = Path.GetDirectoryName(destination)!;
        string ext = Path.GetExtension(input);
        var work = Directory.CreateDirectory(Path.Combine(folder, $".trim_{Guid.NewGuid():N}"));
        try
        {
            var clips = new List<string>();
            for (int i = 0; i < segments.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var segment = segments[i];
                double end = duration > 0 ? Math.Min(duration, segment.End) : segment.End;
                double length = segment.UntilEnd ? 0 : Math.Round(end - segment.Start, 6);
                string clip = Path.Combine(work.FullName, $"clip_{i + 1:D3}{ext}");
                if (!await CopySegmentAsync(ffmpeg, input, clip, segment.Start, length, ct)
                    || new FileInfo(clip).Length == 0) return [];
                clips.Add(clip);
            }

            if (join && clips.Count > 1)
            {
                string merged = await ConcatClipsAsync(ffmpeg, work.FullName, clips, ext, ct);
                clips = [merged];
            }

            ct.ThrowIfCancellationRequested();
            var outputs = new string[clips.Count];
            for (int i = 0; i < clips.Count; i++)
            {
                string path = clips.Count == 1 ? destination : outputPath($"_{i + 1:D2}");
                File.Move(clips[i], path);
                outputs[i] = path;
                Logger.Success($"[FFmpeg] Đã xuất {Path.GetFileName(path)}");
            }
            return outputs;
        }
        finally
        {
            try { work.Delete(recursive: true); }
            catch (Exception ex) { Logger.Warning($"[FFmpeg] Không dọn được thư mục tạm: {ex.Message}"); }
        }
    }
}
