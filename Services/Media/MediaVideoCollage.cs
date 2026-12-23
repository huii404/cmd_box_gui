using System.IO;
using CMD_BOX_GUI.Core;

namespace CMD_BOX_GUI.Services;

public partial class MediaService
{
    internal async Task CreateVideoCollageAsync(IReadOnlyList<string> files, string output,
        CollageOptions options, CancellationToken ct)
    {
        var (cols, rows) = ResolveCollageGrid(files.Count, options.Columns, options.Rows);
        int count = Math.Min(files.Count, cols * rows);
        int side = Math.Min(1080, 1920 / Math.Max(cols, rows) * 2);
        var filters = new List<string>();
        var positions = new List<string>();
        for (int i = 0; i < count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var tf = options.CellTransforms is { } list && i < list.Count
                ? list[i] : CollageCellTransform.Identity;
            // A pan unit is one visible cell. FFmpeg clamps the crop to the source.
            string size = FormattableString.Invariant($"trunc(min(iw,ih)/{Math.Clamp(tf.Zoom, 1, 4):0.######}/2)*2");
            string crop = FormattableString.Invariant($"crop='{size}':'{size}':(iw-ow)/2-ow*({tf.PanX:0.######}):(ih-oh)/2-oh*({tf.PanY:0.######})");
            filters.Add($"[{i}:v:0]setpts=PTS-STARTPTS,fps=30,{crop},scale={side}:{side},setsar=1,format=yuv420p[c{i}]");
            positions.Add($"{i % cols * side}_{i / cols * side}");
        }

        string source = "[c0]";
        if (count > 1)
        {
            string inputs = string.Concat(Enumerable.Range(0, count).Select(i => $"[c{i}]"));
            filters.Add($"{inputs}xstack=inputs={count}:layout={string.Join("|", positions)}:shortest=1:fill=white[grid]");
            source = "[grid]";
        }
        filters.Add($"{source}pad={cols * side}:{rows * side}:0:0:white[out]");
        string temp = Path.Combine(Path.GetTempPath(), $"cmd_box_media_{Guid.NewGuid():N}.mp4");
        string silent = Path.ChangeExtension(temp, ".silent.mp4");
        string ffmpeg = FindFFmpegPath();
        try
        {
            string inputs = string.Join(" ", files.Take(count).Select(path => $"-threads 2 -i \"{path}\""));
            string args = $"-nostdin -n -loglevel error {inputs} -filter_complex \"{string.Join(";", filters)}\" " +
                $"-map [out] -c:v libx264 -preset fast -crf 20 \"{silent}\"";
            Logger.Info($"[Ghép video] {count} clip · {cols}×{rows}");
            int code = await ProcessRunner.RunProcessAsync(ffmpeg, args, cancellationToken: ct);
            ct.ThrowIfCancellationRequested();
            if (code != 0) throw new IOException($"Không ghép được hình (FFmpeg {code}).");

            // Trim audio to the actual grid duration, even when the first clip is longer.
            var duration = await ProbeDurationAsync(silent, ffmpeg, ct);
            ct.ThrowIfCancellationRequested();
            if (duration <= 0) throw new IOException("Không đọc được thời lượng video ghép.");
            args = FormattableString.Invariant($"-nostdin -n -loglevel error -i \"{silent}\" -i \"{files[0]}\" -map 0:v:0 -map 1:a:0? -c:v copy -c:a aac -af atrim=duration={duration:0.###} -movflags +faststart \"{temp}\"");
            code = await ProcessRunner.RunProcessAsync(ffmpeg, args, cancellationToken: ct);
            ct.ThrowIfCancellationRequested();
            if (code != 0 || !File.Exists(temp) || new FileInfo(temp).Length == 0)
                throw new IOException($"Ghép video thất bại (FFmpeg {code}).");
            File.Move(temp, output);
        }
        finally
        {
            DeleteCompressionTempFile(silent);
            DeleteCompressionTempFile(temp);
        }
    }
}
