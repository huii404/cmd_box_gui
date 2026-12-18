namespace CMD_BOX_GUI.Services.GhostFolders;

public enum GhostFolderKind
{
    EmptyFolder,
    OrphanCache,
    OrphanApp,
    ReviewOnly
}

public enum ScanConfidence
{
    High,   // Pattern match only. Always review before cleanup.
    Medium, // Review recommended (e.g., contains binaries or < 30 days old)
    Low     // Skip by default (likely active portable app)
}

public sealed record GhostFolderCandidate(
    string Path,
    string ZoneName,
    GhostFolderKind Kind,
    ScanConfidence Confidence,
    int Score,
    long SizeBytes,
    DateTime LastModifiedUtc,
    string Reason
);

public sealed record InstalledAppEntry(
    string DisplayName,
    string Publisher,
    string InstallLocation
);

public sealed record GhostScanResult(
    IReadOnlyList<GhostFolderCandidate> Candidates,
    int ScannedDirectories,
    int SkippedInaccessibleOrJunctions,
    TimeSpan Elapsed
)
{
    public long TotalReclaimableBytes => Candidates.Where(c => c.Kind != GhostFolderKind.ReviewOnly).Sum(c => c.SizeBytes);
}
