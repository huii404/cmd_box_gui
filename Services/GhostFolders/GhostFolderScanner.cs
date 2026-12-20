using System.Collections.Concurrent;
using System.IO;

namespace CMD_BOX_GUI.Services.GhostFolders;

/// <summary>
/// Targeted, fast, dry-run scanner for empty folders and orphan/ghost app caches.
/// Drive roots are discovery-only. Cleanup is limited to known application zones.
/// </summary>
public sealed class GhostFolderScanner
{
    public sealed record ScanZone(string Name, string RootPath, int MaxOrphanDepth, bool ReviewOnly = false);

    private static readonly HashSet<string> ProtectedRoots = new(StringComparer.OrdinalIgnoreCase)
    {
        "Users", "Program Files", "Program Files (x86)", "ProgramData", "Recovery", "PerfLogs",
        "System Volume Information", "Boot", "EFI", "Documents and Settings", "Windows.old", "MSOCache"
    };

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
    public GhostFolderScanner(InstalledAppIndex index) => _index = index;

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

        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.DriveType == DriveType.Fixed && drive.IsReady)
                    zones.Add(new ScanZone(drive.Name, drive.Name, 1, ReviewOnly: true));
            }
            catch (Exception ex) when (IsReadError(ex)) { /* Drive went offline. */ }
        }
        return zones;
    }

    public async Task<GhostScanResult> ScanAsync(
        IReadOnlyList<ScanZone> zones,
        IProgress<string>? progress = null,
        CancellationToken ct = default)
    {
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

        var sorted = candidates
            .OrderBy(c => c.Confidence)
            .ThenByDescending(c => c.SizeBytes)
            .ThenBy(c => c.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new GhostScanResult(sorted, scannedDirs, skipped);
    }

    internal bool StillMatches(GhostFolderCandidate selected, IReadOnlyList<ScanZone> zones, CancellationToken ct = default)
    {
        var zone = zones.SingleOrDefault(z => z.Name == selected.ZoneName);
        if (zone == null || zone.ReviewOnly || selected.Kind == GhostFolderKind.ReviewOnly ||
            zone.MaxOrphanDepth < 1) return false;
        var matches = new ConcurrentBag<GhostFolderCandidate>();
        int scanned = 0, skipped = 0;
        // Enumerate from the trusted root, never open an arbitrary path from the UI.
        ScanZoneInternal(zone, matches, ref scanned, ref skipped, ct, selected.Path);
        return matches.Contains(selected);
    }

    private void ScanZoneInternal(
        ScanZone zone,
        ConcurrentBag<GhostFolderCandidate> candidates,
        ref int scannedDirs,
        ref int skipped,
        CancellationToken ct, string? target = null)
    {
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
            // Windows marks drive roots Hidden | System. Never relax the reparse check above.
            if ((root.Attributes & FileAttributes.System) != 0 && !(zone.ReviewOnly && root.Parent == null))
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

        Visit(root, 1, zone, candidates, ref scannedDirs, ref skipped, ct, target);
    }

    private void Visit(DirectoryInfo parent, int depth, ScanZone zone,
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
                    if (InstalledAppIndex.IsHardExcludedName(dir.Name) ||
                        dir.Name.Equals("mount", StringComparison.OrdinalIgnoreCase)) continue;
                    if (zone.ReviewOnly)
                    {
                        if (!ProtectedRoots.Contains(dir.Name) && !dir.Name.StartsWith('$') &&
                            !_index.IsWhitelistedPath(dir.FullName, dir.Name) &&
                            InspectRootEntry(dir, zone.Name, ct) is { } finding)
                            candidates.Add(finding);
                        continue;
                    }
                    if (InstalledAppIndex.IsContainerFolder(dir.Name))
                    {
                        if (depth < zone.MaxOrphanDepth)
                            Visit(dir, depth + 1, zone, candidates, ref scannedDirs, ref skipped, ct, target);
                        continue;
                    }
                    if (_index.IsWhitelistedPath(dir.FullName, dir.Name))
                        continue;

                    var candidate = Inspect(dir, zone.Name, ref scannedDirs, ref skipped, ct);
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
        (entry.Attributes & (FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden)) != 0;

    private static GhostFolderCandidate? InspectRootEntry(DirectoryInfo dir, string zone,
        CancellationToken ct)
    {
        GhostFolderCandidate Report(string reason) => new(dir.FullName, zone, GhostFolderKind.ReviewOnly,
            ScanConfidence.Low, 0, dir.LastWriteTimeUtc, reason);

        // Only probe a single matching build job. Never enumerate the mounted image.
        var entries = dir.EnumerateFileSystemInfos("*", SafeDirEnumOptions).Take(2).ToArray();
        if (entries.Length == 0) return Report("Thư mục rỗng ở gốc ổ đĩa, có thể do người dùng tạo.");
        if (entries.Length != 1 || entries[0] is not DirectoryInfo job || IsProtected(job) ||
            !job.Name.StartsWith(dir.Name + "-", StringComparison.OrdinalIgnoreCase) ||
            !Guid.TryParseExact(job.Name[(dir.Name.Length + 1)..], "N", out _)) return null;

        bool mount = false, log = false, manifest = false;
        foreach (var entry in job.EnumerateFileSystemInfos("*", SafeDirEnumOptions).Take(32))
        {
            ct.ThrowIfCancellationRequested();
            mount |= entry is DirectoryInfo && entry.Name.Equals("mount", StringComparison.OrdinalIgnoreCase);
            log |= entry is FileInfo && entry.Name.Equals("dism.log", StringComparison.OrdinalIgnoreCase);
            manifest |= entry is FileInfo && entry.Name.Equals("job.json", StringComparison.OrdinalIgnoreCase);
        }
        if (!mount || !log || !manifest) return null;
        return Report(HasRegisteredMount(Path.Combine(job.FullName, "mount"))
            ? "Windows vẫn đăng ký điểm mount của ảnh này. Đã khóa xóa."
            : "Có dấu vết tạo ảnh Windows. Chưa xác minh ảnh đã được tháo, đã khóa xóa.");
    }

    // Missing WIMMount metadata is never evidence that deletion is safe.
    private static bool HasRegisteredMount(string path)
    {
        try
        {
            using var hive = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine,
                Microsoft.Win32.RegistryView.Registry64);
            using var images = hive.OpenSubKey(@"SOFTWARE\Microsoft\WIMMount\Mounted Images");
            if (images == null) return false;
            foreach (string id in images.GetSubKeyNames())
            {
                using var image = images.OpenSubKey(id);
                if (image?.GetValue("Mount Path") is string registered &&
                    Path.TrimEndingDirectorySeparator(registered).Equals(path, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        catch (Exception ex) when (IsReadError(ex)) { return false; }
        return false;
    }

    // A single unknown branch invalidates the whole candidate. Never infer emptiness from partial results.
    private static GhostFolderCandidate? Inspect(DirectoryInfo root, string zone,
        ref int scannedDirs, ref int skipped, CancellationToken ct)
    {
        long bytes = 0;
        bool hasFiles = false;
        bool reviewOnly = false;
        bool blueStacks = zone == @"AppData\Local" &&
            root.Name.Equals("BlueStacks", StringComparison.OrdinalIgnoreCase) &&
            root.Parent?.FullName.Equals(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                StringComparison.OrdinalIgnoreCase) == true;
        bool uninstallLog = false;
        bool looseLog = false;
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
                if (entry.LastWriteTimeUtc > latest) latest = entry.LastWriteTimeUtc;
                if (entry is DirectoryInfo child)
                {
                    if (blueStacks) return null;
                    if (child.Name.Equals("mount", StringComparison.OrdinalIgnoreCase)) return null;
                    Interlocked.Increment(ref scannedDirs);
                    bool cache = current.InCache || (current.Dir == root && CacheSubfolderNames.Contains(child.Name));
                    if (!cache && InstalledAppIndex.IsHardExcludedName(child.Name)) return null;
                    stack.Push((child, cache));
                }
                else if (entry is FileInfo file)
                {
                    string extension = file.Extension.ToLowerInvariant();
                    if (!current.InCache)
                    {
                        // Loose logs may be leftovers, but may also belong to the user.
                        if (current.Dir != root || extension != ".log") return null;
                        looseLog = true;
                        if (blueStacks)
                        {
                            var match = System.Text.RegularExpressions.Regex.Match(file.Name,
                                @"^BlueStacks(?:-Installer|-Uninstaller|MicroInstaller)_[0-9]+(?:\.[0-9]+){3}\.log\z",
                                System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
                            uninstallLog |= match.Success && file.Name.StartsWith("BlueStacks-Uninstaller_", StringComparison.OrdinalIgnoreCase);
                            reviewOnly |= !match.Success && !file.Name.Equals("Logs.log", StringComparison.OrdinalIgnoreCase);
                        }
                    }
                    else if (extension is not (".log" or ".tmp" or ".cache"))
                    {
                        // A folder called Cache can also contain documents or offline data.
                        reviewOnly = true;
                    }
                    if (!reviewOnly && (current.InCache || blueStacks))
                    {
                        // A writer or reader still using this file blocks recycling.
                        using var probe = file.Open(FileMode.Open, FileAccess.Read, FileShare.None);
                    }
                    hasFiles = true;
                    bytes += file.Length;
                }
                else return null;
            }
        }

        if (looseLog && !reviewOnly && uninstallLog)
            return new GhostFolderCandidate(root.FullName, zone, GhostFolderKind.OrphanApp,
                ScanConfidence.Medium, bytes, latest, "Chỉ có nhật ký BlueStacks, gồm nhật ký gỡ cài đặt.");

        if (reviewOnly || looseLog)
            return new GhostFolderCandidate(root.FullName, zone, GhostFolderKind.ReviewOnly,
                ScanConfidence.Low, bytes, latest, "Chưa xác định được nguồn nhật ký hoặc loại tệp trong cache.");

        return new GhostFolderCandidate(root.FullName, zone,
            hasFiles ? GhostFolderKind.OrphanCache : GhostFolderKind.EmptyFolder,
            hasFiles ? ScanConfidence.Medium : ScanConfidence.High, bytes, latest,
            hasFiles ? "Chỉ thấy tệp trong nhánh cache/log, cần kiểm tra" : "Không tìm thấy tệp trong thư mục");
    }
}
