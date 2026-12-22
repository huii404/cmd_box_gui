using System.IO;
using System.Text.RegularExpressions;
using CMD_BOX_GUI.Core;

namespace CMD_BOX_GUI.Services;

public partial class MediaService
{
    private readonly record struct JoinProbe(
        string VideoCodec,
        string PixFmt,
        int Width,
        int Height,
        int Rotation,
        string Fps,
        bool HasAudio,
        string AudioCodec,
        int AudioSampleRate,
        int AudioChannels)
    {
        public bool IsValidVideo => !string.IsNullOrEmpty(VideoCodec) && Width > 0 && Height > 0;

        public bool MatchesForStreamCopy(JoinProbe other) =>
            IsValidVideo && other.IsValidVideo &&
            VideoCodec == other.VideoCodec &&
            PixFmt == other.PixFmt &&
            Width == other.Width &&
            Height == other.Height &&
            Rotation == other.Rotation &&
            HasAudio == other.HasAudio &&
            (!HasAudio || (
                !string.IsNullOrEmpty(AudioCodec) &&
                AudioCodec == other.AudioCodec &&
                AudioSampleRate > 0 &&
                AudioSampleRate == other.AudioSampleRate &&
                AudioChannels == other.AudioChannels));

        public bool MatchesNormalizedTarget(int width, int height, int audioSampleRate) =>
            IsValidVideo &&
            VideoCodec == "h264" &&
            PixFmt == "yuv420p" &&
            Width == width &&
            Height == height &&
            Rotation == 0 &&
            HasAudio &&
            AudioCodec == "aac" &&
            AudioSampleRate == audioSampleRate &&
            AudioChannels == 2;

        public string DescribeMismatch(JoinProbe other)
        {
            if (VideoCodec != other.VideoCodec) return $"codec {VideoCodec}/{other.VideoCodec}";
            if (Width != other.Width || Height != other.Height) return $"kích thước {Width}×{Height} vs {other.Width}×{other.Height}";
            if (Rotation != other.Rotation) return $"góc xoay {Rotation}° vs {other.Rotation}°";
            if (PixFmt != other.PixFmt) return $"pix_fmt {PixFmt}/{other.PixFmt}";
            if (HasAudio != other.HasAudio) return "có/không âm thanh";
            if (AudioCodec != other.AudioCodec) return $"audio {AudioCodec}/{other.AudioCodec}";
            if (AudioSampleRate != other.AudioSampleRate) return $"tần số âm thanh {AudioSampleRate}/{other.AudioSampleRate} Hz";
            if (AudioChannels != other.AudioChannels) return $"kênh âm thanh {AudioChannels}/{other.AudioChannels}";
            return "thông số khác";
        }
    }

    private static JoinProbe ParseJoinProbe(string info)
    {
        var videoLine = Regex.Match(info, @"Stream [^\r\n]*Video:[^\r\n]*");
        string vCodec = string.Empty, pixFmt = string.Empty, fps = string.Empty;
        int width = 0, height = 0, rotation = 0;

        if (videoLine.Success)
        {
            string line = videoLine.Value;
            var codecMatch = Regex.Match(line, @"Video:\s*([a-zA-Z0-9_]+)");
            if (codecMatch.Success) vCodec = codecMatch.Groups[1].Value.ToLowerInvariant();

            var pixMatch = Regex.Match(line, @",\s*(yuv[a-zA-Z0-9]+|rgb[a-zA-Z0-9]+|nv12|nv21|p010le)(?:[\s,(])");
            if (pixMatch.Success) pixFmt = pixMatch.Groups[1].Value.ToLowerInvariant();

            var sizeMatch = Regex.Match(line, @"\b(\d{2,5})x(\d{2,5})\b");
            if (sizeMatch.Success)
            {
                width = int.Parse(sizeMatch.Groups[1].Value);
                height = int.Parse(sizeMatch.Groups[2].Value);
            }

            var fpsMatch = Regex.Match(line, @"(\d+(?:\.\d+)?)\s*fps");
            if (fpsMatch.Success && double.TryParse(fpsMatch.Groups[1].Value, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double parsedFps) && parsedFps > 0)
            {
                fps = Math.Round(parsedFps, 2).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        var rotMatch = Regex.Match(info, @"rotation of (-?\d+)(?:\.0+)? degrees");
        if (rotMatch.Success) rotation = int.Parse(rotMatch.Groups[1].Value);

        var audioLine = Regex.Match(info, @"Stream [^\r\n]*Audio:[^\r\n]*");
        bool hasAudio = audioLine.Success;
        string aCodec = string.Empty;
        int sampleRate = 0, channels = 0;

        if (hasAudio)
        {
            string line = audioLine.Value;
            var codecMatch = Regex.Match(line, @"Audio:\s*([a-zA-Z0-9_]+)");
            if (codecMatch.Success) aCodec = codecMatch.Groups[1].Value.ToLowerInvariant();

            var rateMatch = Regex.Match(line, @"(\d+)\s*Hz");
            if (rateMatch.Success) sampleRate = int.Parse(rateMatch.Groups[1].Value);

            if (Regex.IsMatch(line, @"\bmono\b", RegexOptions.IgnoreCase)) channels = 1;
            else if (Regex.IsMatch(line, @"\bstereo\b", RegexOptions.IgnoreCase)) channels = 2;
            else if (Regex.IsMatch(line, @"\b5\.1\b")) channels = 6;
            else if (Regex.IsMatch(line, @"\b7\.1\b")) channels = 8;
            else
            {
                var chMatch = Regex.Match(line, @"\b(\d+)\s*channels\b", RegexOptions.IgnoreCase);
                if (chMatch.Success) channels = int.Parse(chMatch.Groups[1].Value);
            }
        }

        return new JoinProbe(vCodec, pixFmt, width, height, rotation, fps, hasAudio, aCodec, sampleRate, channels);
    }

    private static async Task<string> ConcatClipsAsync(string ffmpeg, string folder, IReadOnlyList<string> clips,
        string ext, CancellationToken ct)
    {
        // Escape single quotes and prefix file: so absolute paths work even in folders containing #.
        static string LocalClip(string path) =>
            "file 'file:" + Path.GetFullPath(path).Replace('\\', '/').Replace("'", "'\\''") + "'";
        string list = Path.Combine(folder, "clips.txt");
        await File.WriteAllLinesAsync(list, clips.Select(LocalClip), ct);
        string merged = Path.Combine(folder, "joined" + ext);
        string movFlags = ext.Equals(".mp4", StringComparison.OrdinalIgnoreCase) ? " -movflags +faststart" : string.Empty;
        string args = $"-y -nostdin -loglevel error -f concat -safe 0 -protocol_whitelist file -i \"{list}\" -map 0:v:0 -map 0:a:0? -c copy{movFlags} \"{merged}\"";
        int code = await ProcessRunner.RunProcessAsync(ffmpeg, args, onErrorLine: Logger.Warning, cancellationToken: ct);
        if (code != 0 || !File.Exists(merged) || new FileInfo(merged).Length == 0)
            throw new IOException("Không nối được các đoạn video.");
        return merged;
    }

    internal async Task JoinVideosAsync(string[] files, string output, CancellationToken ct)
    {
        if (files.Length < 2) throw new ArgumentException("Cần ít nhất hai video.");
        string ffmpeg = FindFFmpegPath();
        string folder = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(output)!, $".join_{Guid.NewGuid():N}")).FullName;
        try
        {
            var probes = new JoinProbe[files.Length];
            for (int i = 0; i < files.Length; i++)
            {
                ct.ThrowIfCancellationRequested();
                string info = await ProcessRunner.RunCommandAndGetOutputAsync(ffmpeg, $"-hide_banner -i \"{files[i]}\"", ct);
                probes[i] = ParseJoinProbe(info);
            }

            if (!probes[0].IsValidVideo)
                throw new InvalidDataException("Không đọc được kích thước video đầu.");

            int mismatchIndex = Array.FindIndex(probes, 1, p => !probes[0].MatchesForStreamCopy(p));
            if (mismatchIndex < 0)
            {
                Logger.Info($"[Nối video] {files.Length} tệp cùng thông số ({probes[0].VideoCodec} {probes[0].Width}×{probes[0].Height}) — nối nhanh...");
                try
                {
                    string fastResult = await ConcatClipsAsync(ffmpeg, folder, files, ".mp4", ct);
                    ct.ThrowIfCancellationRequested();
                    if (await VerifyMediaFileAsync(ffmpeg, fastResult, ct))
                    {
                        File.Move(fastResult, output);
                        return;
                    }
                    Logger.Warning("[Nối video] Bản nối nhanh không hợp lệ, chuyển sang chuẩn hóa lại...");
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    Logger.Warning($"[Nối video] Không thể nối nhanh ({ex.Message}), chuyển sang chuẩn hóa lại...");
                }
            }
            else
            {
                Logger.Info($"[Nối video] Khác thông số ở tệp {mismatchIndex + 1} ({probes[0].DescribeMismatch(probes[mismatchIndex])}) — chuẩn hóa phần lệch...");
            }

            int width = probes[0].Width & ~1;
            int height = probes[0].Height & ~1;
            if (Math.Abs(probes[0].Rotation) is 90 or 270) (width, height) = (height, width);
            string targetFps = !string.IsNullOrEmpty(probes[0].Fps) ? probes[0].Fps : "30";
            int targetAudioRate = probes[0].HasAudio && probes[0].AudioCodec == "aac" &&
                probes[0].AudioSampleRate > 0 && probes[0].AudioChannels == 2
                ? probes[0].AudioSampleRate : 48000;

            async Task<string> NormalizeClipAsync(int index)
            {
                string input = files[index];
                string audio = probes[index].HasAudio
                    ? "-map 0:a:0"
                    : $"-f lavfi -i anullsrc=r={targetAudioRate}:cl=stereo -map 1:a:0";
                string clip = Path.Combine(folder, $"part_{index:D5}.mp4");
                string filter = $"scale={width}:{height}:force_original_aspect_ratio=decrease:force_divisible_by=2,pad={width}:{height}:(ow-iw)/2:(oh-ih)/2,setsar=1,fps={targetFps},format=yuv420p";
                string args = $"-y -nostdin -loglevel error -i \"{input}\" {audio} -map 0:V:0 -vf \"{filter}\" " +
                    $"-c:v libx264 -preset veryfast -crf 18 -af apad -shortest -c:a aac -ar {targetAudioRate} -ac 2 -b:a 192k -map_metadata -1 \"{clip}\"";
                Logger.Info($"[Nối video] {index + 1}/{files.Length} · {Path.GetFileName(input)}");
                int code = await ProcessRunner.RunProcessAsync(ffmpeg, args, onErrorLine: Logger.Warning, cancellationToken: ct);
                if (code != 0 || !File.Exists(clip) || new FileInfo(clip).Length == 0)
                    throw new IOException($"Không xử lý được {Path.GetFileName(input)}.");
                return clip;
            }

            var clips = new string[files.Length];
            var skippedIndices = new List<int>();
            for (int i = 0; i < files.Length; i++)
            {
                ct.ThrowIfCancellationRequested();
                if (probes[i].MatchesNormalizedTarget(width, height, targetAudioRate))
                {
                    Logger.Info($"[Nối video] {i + 1}/{files.Length} · {Path.GetFileName(files[i])} (giữ nguyên)");
                    clips[i] = files[i];
                    skippedIndices.Add(i);
                }
                else
                {
                    clips[i] = await NormalizeClipAsync(i);
                }
            }

            string result;
            try
            {
                result = await ConcatClipsAsync(ffmpeg, folder, clips, ".mp4", ct);
                ct.ThrowIfCancellationRequested();
                if (skippedIndices.Count > 0 && !await VerifyMediaFileAsync(ffmpeg, result, ct))
                    throw new IOException("Tệp nối thử không hợp lệ.");
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) when (skippedIndices.Count > 0)
            {
                Logger.Warning($"[Nối video] Ghép chọn lọc lỗi ({ex.Message}), chuẩn hóa nốt {skippedIndices.Count} tệp còn lại...");
                foreach (int idx in skippedIndices)
                {
                    ct.ThrowIfCancellationRequested();
                    clips[idx] = await NormalizeClipAsync(idx);
                }
                result = await ConcatClipsAsync(ffmpeg, folder, clips, ".mp4", ct);
            }

            ct.ThrowIfCancellationRequested();
            File.Move(result, output);
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); }
            catch (Exception ex) { Logger.Warning($"[Nối video] {ex.Message}"); }
        }
    }
}
