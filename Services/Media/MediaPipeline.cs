using System.IO;
using CMD_BOX_GUI.Core;

namespace CMD_BOX_GUI.Services;

internal sealed class MediaPipeline(
    Func<Task<bool>> checkFfmpeg,
    Func<string> createFolder,
    Action<string, string, string> recordUsage,
    Func<List<string>, CancellationToken, Task<HashSet<string>?>> join,
    Func<List<string>, CancellationToken, Task<HashSet<string>?>> collage,
    string[] joinOrder, string[] imageOrder, string[] videoOrder)
{
    internal sealed record Step(string Key, string Title, string ShortLabel, bool IsChainable,
        Func<string, bool> FileFilter, Func<string, string, CancellationToken, Task<string[]>> RunAsync);

    internal sealed class Job(string path, Step[] steps, Action<string, bool> report)
    {
        public string FullPath { get; } = path;
        public string FileName { get; } = Path.GetFileName(path);
        public Step[] Steps { get; } = steps;
        public bool Busy { get; private set; }
        public bool Completed { get; private set; }
        public string Status { get; private set; } = "";

        public void SetStatus(string status, bool busy = false, bool completed = false)
        {
            (Status, Busy, Completed) = (status, busy, completed);
            report(status, busy);
        }
    }

    // Keep outputs from each source together, including multiple trim segments.
    private static List<string> OrderedOutputs(IEnumerable<KeyValuePair<Job, string[]>> group, string[] order)
    {
        var ranks = order.Select((path, index) => (path, index))
            .ToDictionary(x => x.path, x => x.index, StringComparer.OrdinalIgnoreCase);
        return group.OrderBy(pair => ranks.GetValueOrDefault(pair.Key.FullPath, int.MaxValue))
            .SelectMany(pair => pair.Value).ToList();
    }

    public async Task<int> RunAsync(IReadOnlyList<Job> jobs, CancellationToken ct)
    {
        string? folder = null;
        var pendingJoin = new Dictionary<Job, string[]>();
        var pendingCollage = new Dictionary<Job, string[]>();
        ct.ThrowIfCancellationRequested();
        foreach (var item in jobs) item.SetStatus("Đang chờ", true);
        try
        {
            if (jobs.Any(j => j.Steps.Any(t => t.Key is not ("exif_frame" or "enhance_media" or "collage_images"))))
            {
                bool available = await checkFfmpeg();
                ct.ThrowIfCancellationRequested();
                if (!available)
                    throw new InvalidOperationException("Chưa tìm thấy ffmpeg.exe. Chọn FFmpeg trong Cấu hình media.");
            }

            foreach (var item in jobs)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    if (folder == null && item.Steps.Any(t => t.Key is not ("join_video" or "collage_images")))
                    {
                        folder = createFolder();
                        Logger.Info($"[Media] Thư mục xuất: {folder}");
                    }
                    var result = await RunJobAsync(item, folder ?? "", ct);
                    ct.ThrowIfCancellationRequested();
                    if (result.JoinCandidates.Length > 0)
                    {
                        pendingJoin.Add(item, result.JoinCandidates);
                        item.SetStatus("Chờ nối", true);
                    }
                    if (result.CollageCandidates.Length > 0)
                    {
                        pendingCollage.Add(item, result.CollageCandidates);
                        item.SetStatus("Chờ ghép khung", true);
                    }
                    else if (result.JoinCandidates.Length == 0) item.SetStatus("Hoàn tất", completed: true);
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    item.SetStatus("Thất bại");
                    Logger.Error($"[Media] {item.FileName}: {ex.Message}");
                }
            }

            ct.ThrowIfCancellationRequested();
            if (pendingJoin.Count > 0)
            {
                var candidates = OrderedOutputs(pendingJoin, joinOrder);
                if (candidates.Count < 2)
                {
                    Logger.Warning("[Nối video] Cần ít nhất 2 video.");
                    foreach (var item in pendingJoin.Keys) item.SetStatus("Thiếu video nối");
                }
                else
                {
                    foreach (var item in pendingJoin.Keys) item.SetStatus("Đang nối", true);
                    var joined = await join(candidates, ct);
                    ct.ThrowIfCancellationRequested();
                    foreach (var (item, paths) in pendingJoin)
                    {
                        if (joined == null) item.SetStatus("Đã hủy nối");
                        else if (paths.All(joined.Contains)) item.SetStatus("Hoàn tất", completed: true);
                        else item.SetStatus("Chưa nối đủ");
                    }
                }
            }

            ct.ThrowIfCancellationRequested();
            foreach (var group in pendingCollage.GroupBy(pair => MediaService.IsVideoFile(pair.Value[0])))
            {
                var candidates = OrderedOutputs(group, group.Key ? videoOrder : imageOrder);
                var incompleteJoins = group.Where(pair => pendingJoin.ContainsKey(pair.Key) && !pair.Key.Completed)
                    .ToDictionary(pair => pair.Key, pair => pair.Key.Status);
                foreach (var pair in group) pair.Key.SetStatus("Đang ghép khung", true);
                var merged = await collage(candidates, ct);
                ct.ThrowIfCancellationRequested();
                foreach (var (item, paths) in group)
                {
                    if (merged == null) item.SetStatus("Đã hủy ghép");
                    else if (incompleteJoins.TryGetValue(item, out var status)) item.SetStatus(status);
                    else if (paths.All(merged.Contains)) item.SetStatus("Hoàn tất", completed: true);
                    else item.SetStatus("Ngoài số khung");
                }
            }

            return jobs.Count(j => j.Completed);
        }
        finally
        {
            foreach (var item in jobs.Where(j => j.Busy))
                item.SetStatus(ct.IsCancellationRequested ? "Đã dừng" : "Thất bại");
        }
    }

    private sealed record JobOutputs(string[] JoinCandidates, string[] CollageCandidates);

    private async Task<JobOutputs> RunJobAsync(Job item, string folder, CancellationToken ct)
    {
        var chain = item.Steps.Where(t => t.IsChainable).ToArray();
        var extras = item.Steps.Where(t => !t.IsChainable).ToArray();
        int strip = Array.FindIndex(chain, t => t.Key == "strip_metadata");
        if (strip >= 0 && Array.FindIndex(chain, t => t.Key == "exif_frame") > strip)
            Logger.Warning($"[Media] {item.FileName}: Xóa metadata trước Khung EXIF có thể làm mất thông số.");

        string[] inputs = [item.FullPath];
        using var temp = chain.Length > 1 ? new MediaWorkspace() : null;
        for (int i = 0; i < chain.Length; i++)
        {
            var step = chain[i];
            string target = i == chain.Length - 1 ? folder : temp!.Path;
            item.SetStatus($"Bước {i + 1}/{chain.Length} · {step.ShortLabel}", true);
            Logger.Info($"[Media] {item.FileName} · {item.Status}");
            var next = new List<string>();
            foreach (var input in inputs)
            {
                ct.ThrowIfCancellationRequested();
                CheckInput(step, input);
                var outputs = await step.RunAsync(input, target, ct);
                ct.ThrowIfCancellationRequested();
                if (outputs.Length == 0 || outputs.Any(path => !File.Exists(path)))
                    throw new IOException($"Không xuất được {step.Title}.");
                next.AddRange(outputs);
            }
            inputs = next.ToArray();
            recordUsage($"media_{step.Key}", step.Title, item.FileName);
        }

        foreach (var extra in extras)
        {
            item.SetStatus(extra.Title, true);
            foreach (var input in inputs)
            {
                ct.ThrowIfCancellationRequested();
                CheckInput(extra, input);
                if (extra.Key is "join_video" or "collage_images") continue;
                var result = await extra.RunAsync(input, folder, ct);
                ct.ThrowIfCancellationRequested();
                if (result.Length == 0) throw new IOException($"Không xuất được {extra.Title}.");
            }
            if (extra.Key is not ("join_video" or "collage_images"))
                recordUsage($"media_{extra.Key}", extra.Title, item.FileName);
        }
        return new JobOutputs(
            extras.Any(t => t.Key == "join_video") ? inputs : [],
            extras.Any(t => t.Key == "collage_images") ? inputs : []);
    }

    private static void CheckInput(Step step, string input)
    {
        if (!File.Exists(input)) throw new FileNotFoundException($"Không tìm thấy {input}.");
        if (!step.FileFilter(input))
            throw new InvalidDataException($"{step.Title} không hỗ trợ {Path.GetExtension(input)}.");
    }

    private sealed class MediaWorkspace : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("cmd_box_media_").FullName;
        public void Dispose()
        {
            try { Directory.Delete(Path, recursive: true); }
            catch (Exception ex) { Logger.Warning($"[Media] Không dọn được {Path}: {ex.Message}"); }
        }
    }
}
