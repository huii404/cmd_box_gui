using System.Collections.Concurrent;
using System.IO;

namespace CMD_BOX_GUI.Services.GhostFolders;

/// <summary>
/// Targeted, fast, dry-run scanner for empty folders and orphan/ghost app caches.
/// Avoids blind C:\ recursion by scanning only well-known application data zones,
/// skipping reparse points/system folders, and cross-referencing InstalledAppIndex.
/// </summary>
public sealed class GhostFolderScanner
{
    public sealed record ScanZone(string Name, string RootPath, int MaxOrphanDepth);

    private static readonly EnumerationOptions SafeDirEnumOptions = new()
    {
        IgnoreInaccessible = false,
        AttributesToSkip = 0,
        ReturnSpecialDirectories = false
    };

    private static readonly HashSet<string> CacheSubfolderNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Cache", "Code Cache", "GPUCache", "DawnCache", "GrShaderCache", "ShaderCache",
        "logs", "log", "Crashpad", "CrashDumps", "Temp"
    };

    private readonly InstalledAppIndex _index;
    private readonly TimeSpan _staleThreshold;

    public GhostFolderScanner(InstalledAppIndex index, int staleDays = 30)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(staleDays, 1);
        _index = index;
        _staleThreshold = TimeSpan.FromDays(staleDays);
    }

    public static IReadOnlyList<ScanZone> GetDefaultWindowsZones()
    {
        var zones = new List<ScanZone>();

        void AddIfExists(string name, string? path, int maxDepth)
        {
            if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path))
                zones.Add(new ScanZone(name, path, maxDepth));
        }

        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string localLow = string.IsNullOrEmpty(profile) ? string.Empty : Path.Combine(profile, "AppData", "LocalLow");
        string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        string progFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string progFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);

        AddIfExists("AppData\\Local", localAppData, 2);
        AddIfExists("AppData\\Roaming", appData, 2);
        AddIfExists("AppData\\LocalLow", localLow, 2);
        AddIfExists("ProgramData", programData, 2);
        AddIfExists("Program Files", progFiles, 1);
        AddIfExists("Program Files (x86)", progFilesX86, 1);

        return zones;
    }

    public async Task<GhostScanResult> ScanAsync(
        IReadOnlyList<ScanZone> zones,
        IProgress<string>? progress = null,
        CancellationToken ct = default)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var candidates = new ConcurrentBag<GhostFolderCandidate>();
        int scannedDirs = 0;
        int skipped = 0;

        await Parallel.ForEachAsync(
            zones,
            new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct },
            (zone, token) =>
            {
                if (zone.MaxOrphanDepth < 1) return ValueTask.CompletedTask;
                progress?.Report($"Đang quét {zone.Name}...");

                ScanZoneInternal(
                    zone,
                    candidates,
                    ref scannedDirs,
                    ref skipped,
                    token);

                return ValueTask.CompletedTask;
            });

        sw.Stop();

        var sorted = candidates
            .OrderBy(c => c.Confidence)
            .ThenByDescending(c => c.SizeBytes)
            .ThenBy(c => c.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new GhostScanResult(sorted, scannedDirs, skipped, sw.Elapsed);
    }

    internal bool StillMatches(GhostFolderCandidate selected, IReadOnlyList<ScanZone> zones)
    {
        var zone = zones.SingleOrDefault(z => z.Name == selected.ZoneName);
        if (zone == null || zone.MaxOrphanDepth < 1) return false;
        var matches = new ConcurrentBag<GhostFolderCandidate>();
        int scanned = 0, skipped = 0;
        // Enumerate from the trusted root, never open an arbitrary path from the UI.
        ScanZoneInternal(zone, matches, ref scanned, ref skipped, CancellationToken.None, selected.Path);
        return matches.Contains(selected);
    }

    private void ScanZoneInternal(
        ScanZone zone,
        ConcurrentBag<GhostFolderCandidate> candidates,
        ref int scannedDirs,
        ref int skipped,
        CancellationToken ct, string? target = null)
    {
        var cutoff = DateTime.UtcNow - _staleThreshold;
        var root = new DirectoryInfo(zone.RootPath);
        try
        {
            for (var ancestor = root; ancestor != null; ancestor = ancestor.Parent)
            {
                if ((ancestor.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    Interlocked.Increment(ref skipped);
                    return;
                }
            }
            if (IsProtected(root))
            {
                Interlocked.Increment(ref skipped);
                return;
            }
        }
        catch (Exception ex) when (IsReadError(ex))
        {
            Interlocked.Increment(ref skipped);
            return;
        }

        Visit(root, 1, zone, cutoff, candidates, ref scannedDirs, ref skipped, ct, target);
    }

    private void Visit(DirectoryInfo parent, int depth, ScanZone zone, DateTime cutoff,
        ConcurrentBag<GhostFolderCandidate> candidates, ref int scannedDirs, ref int skipped, CancellationToken ct, string? target)
    {
        try
        {
            foreach (var dir in parent.EnumerateDirectories("*", SafeDirEnumOptions))
            {
                ct.ThrowIfCancellationRequested();
                if (target != null && !dir.FullName.Equals(target, StringComparison.OrdinalIgnoreCase) &&
                    !(InstalledAppIndex.IsContainerFolder(dir.Name) &&
                      target.StartsWith(dir.FullName + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
                    continue;
                Interlocked.Increment(ref scannedDirs);
                try
                {
                    if (IsProtected(dir))
                    {
                        Interlocked.Increment(ref skipped);
                        continue;
                    }
                    if (InstalledAppIndex.IsHardExcludedName(dir.Name)) continue;
                    if (InstalledAppIndex.IsContainerFolder(dir.Name))
                    {
                        if (depth < zone.MaxOrphanDepth)
                            Visit(dir, depth + 1, zone, cutoff, candidates, ref scannedDirs, ref skipped, ct, target);
                        continue;
                    }
                    if (dir.LastWriteTimeUtc > cutoff || _index.IsWhitelistedPath(dir.FullName, dir.Name))
                        continue;

                    var candidate = Inspect(dir, zone.Name, cutoff, ref scannedDirs, ref skipped, ct);
                    if (candidate != null) candidates.Add(candidate);
                }
                catch (Exception ex) when (IsReadError(ex))
                {
                    Interlocked.Increment(ref skipped);
                }
            }
        }
        catch (Exception ex) when (IsReadError(ex))
        {
            Interlocked.Increment(ref skipped);
        }
    }

    private static bool IsReadError(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or System.Security.SecurityException;

    private static bool IsProtected(FileSystemInfo entry) =>
        (entry.Attributes & (FileAttributes.ReparsePoint | FileAttributes.System)) != 0;

    // A single unknown branch invalidates the whole candidate. Never infer emptiness from partial results.
    private static GhostFolderCandidate? Inspect(DirectoryInfo root, string zone, DateTime cutoff,
        ref int scannedDirs, ref int skipped, CancellationToken ct)
    {
        long bytes = 0;
        bool hasFiles = false;
        var latest = root.LastWriteTimeUtc;
        var stack = new Stack<(DirectoryInfo Dir, bool InCache)>();
        stack.Push((root, false));
        while (stack.TryPop(out var current))
        {
            ct.ThrowIfCancellationRequested();
            foreach (var entry in current.Dir.EnumerateFileSystemInfos("*", SafeDirEnumOptions))
            {
                ct.ThrowIfCancellationRequested();
                if (IsProtected(entry))
                {
                    Interlocked.Increment(ref skipped);
                    return null;
                }
                if (entry.LastWriteTimeUtc > cutoff) return null;
                if (entry.LastWriteTimeUtc > latest) latest = entry.LastWriteTimeUtc;
                if (entry is DirectoryInfo child)
                {
                    Interlocked.Increment(ref scannedDirs);
                    bool cache = current.InCache || (current.Dir == root && CacheSubfolderNames.Contains(child.Name));
                    if (!cache && InstalledAppIndex.IsHardExcludedName(child.Name)) return null;
                    stack.Push((child, cache));
                }
                else if (entry is FileInfo file)
                {
                    if (!current.InCache || file.Extension.ToLowerInvariant() is
                        ".exe" or ".msi" or ".dll" or ".cmd" or ".bat" or ".ps1" or ".com" or ".lnk")
                        return null;
                    hasFiles = true;
                    bytes += file.Length;
                }
                else return null;
            }
        }

        return new GhostFolderCandidate(root.FullName, zone,
            hasFiles ? GhostFolderKind.OrphanCache : GhostFolderKind.EmptyFolder,
            hasFiles ? ScanConfidence.Medium : ScanConfidence.High, hasFiles ? 60 : 95, bytes, latest,
            hasFiles ? "Chỉ thấy tệp trong nhánh cache/log cũ, cần kiểm tra" : "Cây thư mục cũ không có tệp");
    }
}
