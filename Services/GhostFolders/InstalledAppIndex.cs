using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace CMD_BOX_GUI.Services.GhostFolders;

/// <summary>
/// Builds a normalized in-memory index of installed applications, active processes,
/// and hard-excluded system/runtime folders to prevent false positives.
/// </summary>
public sealed partial class InstalledAppIndex
{
    private readonly HashSet<string> _normalizedTokens = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _installLocations = new(StringComparer.OrdinalIgnoreCase);

    // Critical Windows, driver, and runtime folders that must never be flagged.
    private static readonly HashSet<string> HardExcludedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "microsoft", "windows", "windowsapps", "packages", "temp", "tmp",
        "nvidia", "nvidia corporation", "amd", "ati", "intel", "qualcomm", "realtek",
        "dotnet", ".dotnet", "nuget", "d3dscache", "crashdumps", "wer",
        "connecteddevicesplatform", "peerdistrepub", "comms", "elevateddiagnostics",
        "assembly", "common files", "reference assemblies", "windows defender",
        "windows nt", "windows photo viewer", "windows media player", "windows mail",
        "uninstall information", "modifiablestorage", "system32", "syswow64",
        "publishers", "squirreltemp", "cache", "logs"
    };

    // Container folders whose children (depth 2) should be evaluated instead of the container itself.
    private static readonly HashSet<string> ContainerFolderNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Programs" // e.g. %LOCALAPPDATA%\Programs\Microsoft VS Code
    };

    public static bool IsHardExcludedName(string folderName) =>
        string.IsNullOrWhiteSpace(folderName) ||
        folderName.StartsWith('.') ||
        HardExcludedNames.Contains(folderName);

    public static bool IsContainerFolder(string folderName) =>
        ContainerFolderNames.Contains(folderName);

    public static InstalledAppIndex BuildFromSystem(IEnumerable<InstalledAppEntry>? extraEntries = null)
    {
        var index = new InstalledAppIndex();

        // 1. Read Registry Uninstall keys (HKLM 64/32 + HKCU)
        ReadUninstallHive(RegistryHive.LocalMachine, RegistryView.Registry64, index);
        ReadUninstallHive(RegistryHive.LocalMachine, RegistryView.Registry32, index);
        ReadUninstallHive(RegistryHive.CurrentUser, RegistryView.Default, index);

        // 2. Include running process directories & names (catches portable apps)
        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                index.AddToken(proc.ProcessName);
                string? exePath = proc.MainModule?.FileName;
                if (!string.IsNullOrWhiteSpace(exePath))
                {
                    string? dir = Path.GetDirectoryName(exePath);
                    if (!string.IsNullOrWhiteSpace(dir))
                        index.AddInstallLocation(dir);
                }
            }
            catch
            {
                // Access denied on protected/system processes is expected.
            }
            finally
            {
                proc.Dispose();
            }
        }

        // 3. Optional extra entries (used by unit tests / custom whitelists)
        if (extraEntries != null)
        {
            foreach (var entry in extraEntries)
                index.AddEntry(entry);
        }

        return index;
    }

    public static InstalledAppIndex BuildFromEntries(IEnumerable<InstalledAppEntry> entries)
    {
        var index = new InstalledAppIndex();
        foreach (var entry in entries)
            index.AddEntry(entry);
        return index;
    }

    public void AddEntry(InstalledAppEntry entry)
    {
        AddToken(entry.DisplayName);
        AddToken(entry.Publisher);
        AddInstallLocation(entry.InstallLocation);
    }

    public bool IsWhitelistedPath(string folderPath, string folderName)
    {
        string full = Path.GetFullPath(folderPath).TrimEnd(Path.DirectorySeparatorChar);

        // Exact or parent/child match with any known InstallLocation
        foreach (string loc in _installLocations)
        {
            if (full.Equals(loc, StringComparison.OrdinalIgnoreCase) ||
                full.StartsWith(loc + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                loc.StartsWith(full + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        string normFolder = NormalizeToken(folderName);
        if (normFolder.Length == 0) return true;

        if (_normalizedTokens.Contains(normFolder))
            return true;

        // Prefix/contains match for tokens >= 5 chars (e.g. "discord" vs "discordinc")
        foreach (string token in _normalizedTokens)
        {
            if (token.Length >= 5 && (normFolder.Contains(token, StringComparison.OrdinalIgnoreCase) ||
                                      token.Contains(normFolder, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return false;
    }

    private void AddToken(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return;
        string norm = NormalizeToken(raw);
        if (norm.Length > 0)
            _normalizedTokens.Add(norm);

        // Also index individual meaningful words (e.g. "Google Chrome" -> "google", "chrome")
        foreach (string word in raw.Split([' ', '-', '_', '.', '(', ')'], StringSplitOptions.RemoveEmptyEntries))
        {
            string w = NormalizeToken(word);
            if (w.Length >= 4 && w is not ("corp" or "software" or "systems" or "technologies" or "studio"))
                _normalizedTokens.Add(w);
        }
    }

    private void AddInstallLocation(string? rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath)) return;
        try
        {
            string cleaned = rawPath.Trim('"', ' ');
            if (cleaned.Length >= 4 && Path.IsPathFullyQualified(cleaned))
                _installLocations.Add(Path.GetFullPath(cleaned).TrimEnd(Path.DirectorySeparatorChar));
        }
        catch
        {
            // Ignore malformed registry paths
        }
    }

    public static string NormalizeToken(string input)
    {
        string lower = input.Trim().ToLowerInvariant();
        lower = VersionOrNoiseRegex().Replace(lower, "");
        return NonAlnumRegex().Replace(lower, "");
    }

    private static RegistryKey? TryOpenSubKey(RegistryKey parent, string name)
    {
        try { return parent.OpenSubKey(name); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            return null;
        }
    }

    private static void ReadUninstallHive(RegistryHive hive, RegistryView view, InstalledAppIndex index)
    {
        const string uninstallPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var uninstallKey = baseKey.OpenSubKey(uninstallPath);
            if (uninstallKey == null) return;

            foreach (string subName in uninstallKey.GetSubKeyNames())
            {
                using var sub = TryOpenSubKey(uninstallKey, subName);
                if (sub == null) continue;

                string? displayName = sub.GetValue("DisplayName") as string;
                string? publisher = sub.GetValue("Publisher") as string;
                string? installLocation = sub.GetValue("InstallLocation") as string;

                if (!string.IsNullOrWhiteSpace(displayName) || !string.IsNullOrWhiteSpace(installLocation))
                {
                    index.AddEntry(new InstalledAppEntry(
                        displayName ?? string.Empty,
                        publisher ?? string.Empty,
                        installLocation ?? string.Empty));
                }
            }
        }
        catch
        {
            // Ignore inaccessible registry hives
        }
    }

    [GeneratedRegex(@"\b(v?\d+(\.\d+)+|x64|x86|64-bit|32-bit|inc|ltd|llc|corp|corporation|gmbh)\b", RegexOptions.IgnoreCase)]
    private static partial Regex VersionOrNoiseRegex();

    [GeneratedRegex(@"[^\p{L}\p{N}]")]
    private static partial Regex NonAlnumRegex();
}
