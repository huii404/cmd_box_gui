using System.IO;
using System.Text.RegularExpressions;
using CMD_BOX_GUI.Core;

namespace CMD_BOX_GUI.Services;

public partial class MediaService
{
    private static async Task<string> ConcatClipsAsync(string ffmpeg, string folder, List<string> clips,
        string ext, CancellationToken ct)
    {
        // Only generated clips. Absolute paths work under directories containing #.
        static string LocalClip(string path) =>
            "file 'file:" + path.Replace('\\', '/').Replace("'", "'\\''") + "'";
        string list = Path.Combine(folder, "clips.txt");
        await File.WriteAllLinesAsync(list, clips.Select(LocalClip), ct);
        string merged = Path.Combine(folder, "joined" + ext);
        string args = $"-nostdin -loglevel error -f concat -safe 0 -protocol_whitelist file -i \"{list}\" -map 0:v:0 -map 0:a:0? -c copy \"{merged}\"";
        int code = await ProcessRunner.RunProcessAsync(ffmpeg, args, onErrorLine: Logger.Warning, cancellationToken: ct);
        if (code != 0 || !File.Exists(merged) || new FileInfo(merged).Length == 0)
            throw new IOException("Không nối được các đoạn video.");
        return merged;
    }

    internal async Task JoinVideosAsync(string[] files, string output, IProgress<int> progress, CancellationToken ct)
    {
        if (files.Length < 2) throw new ArgumentException("Cần ít nhất hai video.");
        string ffmpeg = FindFFmpegPath();
        string folder = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(output)!, $".join_{Guid.NewGuid():N}")).FullName;
        try
        {
            var clips = new List<string>();
            int width = 0, height = 0;
            foreach (string input in files)
            {
                ct.ThrowIfCancellationRequested();
                progress.Report(clips.Count);
                string info = await ProcessRunner.RunCommandAndGetOutputAsync(ffmpeg, $"-hide_banner -i \"{input}\"", ct);
                if (clips.Count == 0)
                {
                    var size = Regex.Match(info, @"Stream [^\r\n]*Video:[^\r\n]*?\b(\d{2,5})x(\d{2,5})\b");
                    if (!size.Success) throw new InvalidDataException("Không đọc được kích thước video đầu.");
                    width = int.Parse(size.Groups[1].Value) & ~1;
                    height = int.Parse(size.Groups[2].Value) & ~1;
                    if (Regex.IsMatch(info, @"rotation of -?(90|270)(?:\.0+)? degrees")) (width, height) = (height, width);
                }
                bool sound = Regex.IsMatch(info, @"Stream [^\r\n]*Audio:");
                string audio = sound ? "-map 0:a:0" : "-f lavfi -i anullsrc=r=48000:cl=stereo -map 1:a:0";
                string clip = Path.Combine(folder, $"part_{clips.Count:D5}.mp4");
                string filter = $"scale={width}:{height}:force_original_aspect_ratio=decrease:force_divisible_by=2,pad={width}:{height}:(ow-iw)/2:(oh-ih)/2,setsar=1,fps=30,format=yuv420p";
                string args = $"-nostdin -loglevel error -i \"{input}\" {audio} -map 0:V:0 -vf \"{filter}\" " +
                    $"-c:v libx264 -preset veryfast -crf 18 -af apad -shortest -c:a aac -ar 48000 -ac 2 -b:a 192k -map_metadata -1 \"{clip}\"";
                Logger.Info($"[Nối video] {clips.Count + 1}/{files.Length} · {Path.GetFileName(input)}");
                int code = await ProcessRunner.RunProcessAsync(ffmpeg, args, onErrorLine: Logger.Warning, cancellationToken: ct);
                if (code != 0 || !File.Exists(clip) || new FileInfo(clip).Length == 0) throw new IOException($"Không xử lý được {Path.GetFileName(input)}.");
                clips.Add(clip);
            }
            progress.Report(files.Length);
            string result = await ConcatClipsAsync(ffmpeg, folder, clips, ".mp4", ct);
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
