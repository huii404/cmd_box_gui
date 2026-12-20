using System.IO;
using System.Text.Json;
using CMD_BOX_GUI.Core;

namespace CMD_BOX_GUI.Services;

internal sealed class MediaQueueStore(string path)
{
    internal static string DefaultPath => Path.Combine(
        AppContext.BaseDirectory, "media-queue.json");

    internal string[] Load()
    {
        try
        {
            if (!File.Exists(path)) return [];
            return JsonSerializer.Deserialize<string[]>(File.ReadAllText(path)) ?? [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Logger.Warning($"[Media] Không đọc được hàng đợi: {ex.Message}");
            return [];
        }
    }

    internal void Save(IEnumerable<string> paths)
    {
        string temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(temp, JsonSerializer.Serialize(paths));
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
