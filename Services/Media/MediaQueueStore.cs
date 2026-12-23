using System.IO;
using System.Text.Json;
using CMD_BOX_GUI.Core;

namespace CMD_BOX_GUI.Services;

internal sealed record MediaQueueEntry(string Path, string[]? Tasks = null,
    VideoSegment[]? Segments = null, bool Merge = false);

internal sealed class MediaQueueStore(string path)
{
    private static readonly JsonSerializerOptions Options = new() { IgnoreReadOnlyProperties = true };

    internal static string DefaultPath => Path.Combine(
        AppContext.BaseDirectory, "media-queue.json");

    internal MediaQueueEntry[] Load()
    {
        try
        {
            if (!File.Exists(path)) return [];
            using var json = JsonDocument.Parse(File.ReadAllText(path));
            var entries = new List<MediaQueueEntry>();
            foreach (var row in json.RootElement.EnumerateArray())
            {
                try
                {
                    // Older versions stored a flat array of paths.
                    var entry = row.ValueKind == JsonValueKind.String
                        ? new MediaQueueEntry(row.GetString()!)
                        : row.Deserialize<MediaQueueEntry>();
                    if (!string.IsNullOrWhiteSpace(entry?.Path)) entries.Add(entry);
                }
                catch (JsonException ex) { Logger.Warning($"[Media] Bỏ qua mục lỗi: {ex.Message}"); }
            }
            return entries.ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            Logger.Warning($"[Media] Không đọc được hàng đợi: {ex.Message}");
            return [];
        }
    }

    internal void Save(IEnumerable<MediaQueueEntry> entries)
    {
        string temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(temp, JsonSerializer.Serialize(entries, Options));
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.Warning($"[Media] Không lưu được hàng đợi: {ex.Message}");
            try { File.Delete(temp); }
            catch (Exception cleanup) { Logger.Warning($"[Media] {cleanup.Message}"); }
        }
    }
}
