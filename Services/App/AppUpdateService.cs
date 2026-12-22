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
            string backup = await InstallPackageAsync(zip, Environment.ProcessPath!, release.Version, ct);
            Logger.Success($"[Update] Đã cài v{release.Version}. Sao lưu: {backup}");
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException($"Gói cập nhật không hợp lệ: {ex.Message}", ex);
        }
    }

    internal static async Task<string> InstallPackageAsync(Stream zip, string target, Version version, CancellationToken ct)
    {
        using var archive = new ZipArchive(zip, ZipArchiveMode.Read, leaveOpen: true);
        string folder = $"Models/v{version}";
        string[] files = [ExeName, $"{folder}/NAFNet-SIDD-width32.onnx",
            $"{folder}/AdaptiveLUT/srgb.onnx", $"{folder}/AdaptiveLUT/LICENSE",
            $"{folder}/RealESRGAN/general.onnx", $"{folder}/RealESRGAN/LICENSE"];
        var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);
        long remaining = MaxBytes;
        foreach (var entry in archive.Entries)
        {
            string name = entry.FullName.Replace('\\', '/');
            if (!files.Contains(name) || !entries.TryAdd(name, entry) ||
                entry.Length <= 0 || entry.Length > remaining)
                throw new InvalidDataException("Gói không đúng định dạng portable.");
            remaining -= entry.Length;
        }
        if (entries.Count != files.Length) throw new InvalidDataException("Gói thiếu tệp.");

        string root = Path.GetDirectoryName(target)!;
        string stage = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        string backup = target + $".v{Current}.bak";
        if (Path.Exists(backup)) backup = target + $".v{Current}.{Guid.NewGuid():N}.bak";
        string models = Path.Combine(root, folder);
        string stagedModels = Path.Combine(stage, folder);
        string exe = Path.Combine(stage, ExeName);
        Directory.CreateDirectory(stage);
        try
        {
            foreach (string name in files)
            {
                ct.ThrowIfCancellationRequested();
                string path = Path.Combine(stage, name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await using var input = entries[name].Open();
                await using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
                await input.CopyToAsync(output, ct);
                if (output.Length != entries[name].Length) throw new InvalidDataException("Sai kích thước tệp.");
            }
            var info = FileVersionInfo.GetVersionInfo(exe);
            if (new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart) != version)
                throw new InvalidDataException("Phiên bản trong gói không khớp tag.");
            ct.ThrowIfCancellationRequested();
            // The running executable still reads its own version's models.
            Directory.CreateDirectory(Path.GetDirectoryName(models)!);
            if (Directory.Exists(models))
            {
                // A retry after a failed replace or a manual rollback can reuse identical files.
                foreach (string file in files.Skip(1))
                {
                    await using var existing = File.OpenRead(Path.Combine(root, file));
                    await using var incoming = File.OpenRead(Path.Combine(stage, file));
                    var originalHash = await SHA256.HashDataAsync(existing, ct);
                    var incomingHash = await SHA256.HashDataAsync(incoming, ct);
                    if (!originalHash.SequenceEqual(incomingHash))
                        throw new IOException($"Model đã tồn tại với nội dung khác: {file}");
                }
            }
            else Directory.Move(stagedModels, models);
            File.Replace(exe, target, backup);
            return backup;
        }
        finally
        {
            try { Directory.Delete(stage, recursive: true); }
            catch (Exception ex) { Logger.Warning($"[Update] Không dọn được thư mục tạm: {ex.Message}"); }
        }
    }
}
