using CMD_BOX_GUI.Core;
using CMD_BOX_GUI.Services.GhostFolders;
using Microsoft.VisualBasic.FileIO;
using System.IO;

namespace CMD_BOX_GUI.Services;

internal static class GhostCleanupService
{
    private static GhostFolderScanner.ScanZone[] LocalZones() =>
        GhostFolderScanner.GetDefaultWindowsZones()
            .Where(z => Path.GetPathRoot(z.RootPath) is { Length: 3 } drive &&
                        new DriveInfo(drive).DriveType == DriveType.Fixed)
            .DistinctBy(z => z.RootPath, StringComparer.OrdinalIgnoreCase)
            .ToArray();

    public static async Task<GhostScanResult> ScanAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var scanner = new GhostFolderScanner(InstalledAppIndex.BuildFromSystem());
        var result = await scanner.ScanAsync(LocalZones(), ct: ct);
        Logger.Info($"[Ghost] {result.ScannedDirectories} thư mục, {result.Candidates.Count} ứng viên ({SystemCore.FormatBytes(result.TotalReclaimableBytes)}), bỏ qua {result.SkippedInaccessibleOrJunctions} mục bị chặn.");
        return result;
    }

    // Shell dialogs need an STA thread. Never retry a failed recycle as a permanent delete.
    public static Task<(int Moved, long Bytes)> RecycleAsync(IReadOnlyList<GhostFolderCandidate> selected, CancellationToken ct = default)
    {
        var completion = new TaskCompletionSource<(int Moved, long Bytes)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            int moved = 0;
            long bytes = 0;
            try
            {
                var zones = LocalZones();
                foreach (var item in selected)
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        var scanner = new GhostFolderScanner(InstalledAppIndex.BuildFromSystem());
                        if (!scanner.StillMatches(item, zones, ct))
                        {
                            Logger.Warning($"[Ghost] Bỏ qua mục đã thay đổi hoặc không còn phù hợp: {item.Path}");
                            continue;
                        }
                        ct.ThrowIfCancellationRequested();
                        FileSystem.DeleteDirectory(item.Path, UIOption.AllDialogs,
                            RecycleOption.SendToRecycleBin, UICancelOption.ThrowException);
                        moved++;
                        // StillMatches verified the byte count before the folder was moved.
                        bytes += item.SizeBytes;
                        string size = item.Kind == GhostFolderKind.EmptyFolder
                            ? "Rỗng · 0 B"
                            : SystemCore.FormatBytes(item.SizeBytes);
                        Logger.Success($"[Ghost] Đã dọn [{size}] {item.Path}");
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                    catch (OperationCanceledException)
                    {
                        Logger.Info("[Ghost] Người dùng đã dừng dọn.");
                        break;
                    }
                    catch (Exception ex)
                    {
                        Logger.Warning($"[Ghost] Bỏ qua {item.Path}: {ex.Message}");
                    }
                }
                Logger.Info($"[Ghost] Đã chuyển vào Thùng rác {moved}/{selected.Count} thư mục · {SystemCore.FormatBytes(bytes)}.");
                completion.SetResult((moved, bytes));
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { completion.TrySetCanceled(ct); }
            catch (Exception ex) { completion.SetException(ex); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return completion.Task;
    }
}
