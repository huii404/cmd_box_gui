using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using CMD_BOX_GUI.Core;

namespace CMD_BOX_GUI.Services;

internal static class AppUpdateService
{
    private const string Repo = "huii404/cmd_box_gui";
    private const string ExeName = "CMD_BOX_GUI.exe";
    private const long MaxBytes = 256L * 1024 * 1024;
    private static readonly HttpClient Client = new()
    {
        Timeout = TimeSpan.FromSeconds(15),
        DefaultRequestHeaders =
        {
            { "User-Agent", "CMD-BOX-GUI" },
            { "Accept", "application/vnd.github+json" },
            { "X-GitHub-Api-Version", "2022-11-28" }
        }
    };

    internal static Version Current { get; } = new(typeof(AppUpdateService).Assembly.GetName().Version!.ToString(3));
    internal const string ReleasesPage = "https://github.com/" + Repo + "/releases/latest";
    internal sealed record Release(Version Version, string Tag, string? Digest, long Size)
    {
        public string Page => $"https://github.com/{Repo}/releases/tag/{Tag}";
        public string Download => $"https://github.com/{Repo}/releases/download/{Tag}/CMD_BOX_GUI-win-x64-v{Version}.zip";
    }

    private sealed record GitHubRelease([property: JsonPropertyName("tag_name")] string Tag,
        bool Draft, bool Prerelease, Asset[]? Assets);
    private sealed record Asset(string Name, string? Digest, long Size);

    internal static Version ParseTag(string tag)
    {
        var match = Regex.Match(tag, @"\A(?:GUI_)?[vV]?([0-9]+\.[0-9]+\.[0-9]+)\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!match.Success || !Version.TryParse(match.Groups[1].Value, out var version))
            throw new InvalidDataException("Tag phát hành không hợp lệ.");
        return version;
    }

    internal static async Task<Release?> CheckAsync(CancellationToken ct = default)
    {
        using var response = await Client.GetAsync($"https://api.github.com/repos/{Repo}/releases/latest", ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        var data = await response.Content.ReadFromJsonAsync<GitHubRelease>(cancellationToken: ct);
        if (data == null || data.Draft || data.Prerelease) return null;
        var version = ParseTag(data.Tag);
        var zip = data.Assets?.FirstOrDefault(a => a.Name == $"CMD_BOX_GUI-win-x64-v{version}.zip");
        if (zip?.Digest is not string digest || !Regex.IsMatch(digest, @"\Asha256:[0-9a-fA-F]{64}\z")
            || zip.Size is <= 0 or > MaxBytes)
            return new(version, data.Tag, null, 0);
        return new(version, data.Tag, digest[7..], zip.Size);
    }

    // Only the portable single-executable distribution can replace itself.
    internal static bool CanInstall => Environment.ProcessPath is string path &&
        Path.GetFileName(path).Equals(ExeName, StringComparison.OrdinalIgnoreCase) &&
        !File.Exists(Path.ChangeExtension(path, ".dll")) &&
        RuntimeInformation.ProcessArchitecture == Architecture.X64 && !SystemCore.IsAdministrator();

    internal static async Task InstallAsync(Release release, IProgress<int> progress, CancellationToken ct)
    {
        if (!CanInstall || release.Version <= Current || release.Digest == null || ParseTag(release.Tag) != release.Version)
            throw new InvalidOperationException("Không thể cài bản phát hành này.");
        string target = Environment.ProcessPath!;
        string stage = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        string backup = target + $".v{Current}.bak";
        if (File.Exists(backup)) throw new IOException($"Đã có bản sao lưu {backup}.");
        try
        {
            using var response = await Client.GetAsync(release.Download, HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();
            await using var source = await response.Content.ReadAsStreamAsync(ct);
            await using var zip = new FileStream(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()), FileMode.CreateNew, FileAccess.ReadWrite,
                FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
            byte[] buffer = new byte[81920];
            int last = -1;
            int count;
            while ((count = await source.ReadAsync(buffer, ct)) > 0)
            {
                if (zip.Length + count > release.Size) throw new InvalidDataException("Gói tải vượt kích thước dự kiến.");
                await zip.WriteAsync(buffer.AsMemory(0, count), ct);
                int percent = (int)(zip.Length * 100 / release.Size);
                if (percent != last) progress.Report(last = percent);
            }
            zip.Position = 0;
            byte[] hash = await SHA256.HashDataAsync(zip, ct);
            if (zip.Length != release.Size || !Convert.ToHexString(hash).Equals(release.Digest, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Gói cập nhật không khớp SHA-256.");
            zip.Position = 0;
            using var archive = new ZipArchive(zip, ZipArchiveMode.Read);
            if (archive.Entries.Count != 1 || archive.GetEntry(ExeName) is not { Length: > 0 and <= MaxBytes } entry)
                throw new InvalidDataException("Gói không đúng định dạng portable.");
            await using (var input = entry.Open())
            await using (var output = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
                await input.CopyToAsync(output, ct);
            var info = FileVersionInfo.GetVersionInfo(stage);
            if (new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart) != release.Version)
                throw new InvalidDataException("Phiên bản trong gói không khớp tag.");
            ct.ThrowIfCancellationRequested();
            File.Replace(stage, target, backup);
            Logger.Success($"[Update] Đã cài v{release.Version}. Sao lưu: {backup}");
        }
        finally
        {
            try { File.Delete(stage); }
            catch (Exception ex) { Logger.Warning($"[Update] Không dọn được tệp tạm: {ex.Message}"); }
        }
    }
}
