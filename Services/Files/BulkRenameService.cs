using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using CMD_BOX_GUI.Core;

namespace CMD_BOX_GUI.Services
{
    public sealed class BulkRenameOptions
    {
        public string FolderPath { get; init; } = string.Empty;
        public bool IncludeSubfolders { get; init; }
        public string ExtensionFilter { get; init; } = string.Empty;
        public string Template { get; init; } = "{type}_{datetime}_{fp6}";
        public string Prefix { get; init; } = string.Empty;
        public int StartNumber { get; init; } = 1;
        public bool StripDiacritics { get; init; } = true;
        public bool ReplaceSpaces { get; init; } = true;
        public bool ResolveCollisions { get; init; } = true;
        public bool UseLastWriteTime { get; init; } = true;
    }

    public sealed record BulkRenamePreviewItem(
        string SourcePath,
        string TargetPath,
        string Directory,
        string OldName,
        string NewName,
        bool HasConflict,
        bool IsUnchanged,
        string Status,
        string Fingerprint = "");

    public sealed record BulkRenamePreviewResult(
        List<BulkRenamePreviewItem> Items,
        int ReadyCount,
        int ConflictCount,
        int AutoResolvedCount,
        int DuplicateFingerprintCount,
        long ElapsedMs);

    public sealed record BulkRenameUndoEntry(string OriginalPath, string RenamedPath);

    public sealed record BulkRenameResult(
        int Renamed,
        int Skipped,
        int Failed,
        IReadOnlyList<BulkRenameUndoEntry> UndoEntries);

    public static class BulkRenameService
    {
        private const int FingerprintChunkBytes = 64 * 1024;
        private static readonly Regex SeqTokenRegex = new(@"\{seq(?::(0+))?\}", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex FingerprintTokenRegex = new(@"\{(?:fp|hash)(4|6|8|12)\}", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex InvalidCharsRegex = new(@"[\\/:*?""<>|]", RegexOptions.Compiled);
        private static readonly Regex MultiUnderscoreRegex = new(@"_{2,}", RegexOptions.Compiled);

        private static readonly HashSet<string> ImageExts = new(StringComparer.OrdinalIgnoreCase)
            { ".jpg", ".jpeg", ".png", ".webp", ".heic", ".heif", ".avif", ".bmp", ".gif", ".tif", ".tiff", ".raw", ".dng", ".cr2", ".nef", ".arw" };
        private static readonly HashSet<string> VideoExts = new(StringComparer.OrdinalIgnoreCase)
            { ".mp4", ".mov", ".mkv", ".avi", ".wmv", ".webm", ".flv", ".m4v", ".3gp", ".mts", ".m2ts", ".ts" };
        private static readonly HashSet<string> AudioExts = new(StringComparer.OrdinalIgnoreCase)
            { ".mp3", ".wav", ".flac", ".aac", ".m4a", ".ogg", ".opus", ".wma" };
        private static readonly HashSet<string> DocExts = new(StringComparer.OrdinalIgnoreCase)
            { ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".rtf", ".odt", ".txt", ".md", ".csv" };
        private static readonly HashSet<string> ArchiveExts = new(StringComparer.OrdinalIgnoreCase)
            { ".zip", ".rar", ".7z", ".tar", ".gz", ".bz2" };

        public static string NormalizeFolderPath(string? rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath)) return string.Empty;
            string cleaned = rawPath.Trim().Trim('"', '\'');

            if (cleaned.StartsWith("file://", StringComparison.OrdinalIgnoreCase) &&
                Uri.TryCreate(cleaned, UriKind.Absolute, out var uri) && uri.IsFile)
            {
                cleaned = uri.LocalPath;
            }

            try
            {
                return Path.GetFullPath(cleaned);
            }
            catch (Exception)
            {
                return cleaned;
            }
        }

        public static Task<BulkRenamePreviewResult> BuildPreviewAsync(
            BulkRenameOptions options,
            CancellationToken cancellationToken = default)
        {
            return Task.Run(() =>
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                string folder = NormalizeFolderPath(options.FolderPath);
                if (!Directory.Exists(folder))
                    throw new DirectoryNotFoundException($"Không tìm thấy thư mục: {folder}");

                string template = string.IsNullOrWhiteSpace(options.Template)
                    ? "{type}_{datetime}_{fp6}"
                    : options.Template.Trim();

                var allowedExts = ParseExtensions(options.ExtensionFilter);
                var searchOption = options.IncludeSubfolders ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
                var files = EnumerateFilesSafe(folder, searchOption, allowedExts, cancellationToken);

                int total = files.Count;
                int autoPad = Math.Max(2, total.ToString(CultureInfo.InvariantCulture).Length);
                int index = Math.Max(0, options.StartNumber);
                bool needFingerprint = FingerprintTokenRegex.IsMatch(template);

                // Tính Fast Fingerprint song song cho hiệu năng cao với 4.000+ file ảnh/video
                var fingerprints = new string[total];
                var lengths = new long[total];
                var timestamps = new DateTime[total];

                Parallel.For(0, total, new ParallelOptions { CancellationToken = cancellationToken }, i =>
                {
                    string path = files[i];
                    try
                    {
                        var info = new FileInfo(path);
                        lengths[i] = info.Length;
                        timestamps[i] = options.UseLastWriteTime ? info.LastWriteTime : info.CreationTime;
                        if (needFingerprint)
                            fingerprints[i] = ComputeFastFingerprint(path, info.Length);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        Logger.Warning($"[Đổi tên] Không đọc được thông tin '{Path.GetFileName(path)}': {ex.Message}");
                        timestamps[i] = DateTime.Now;
                        if (needFingerprint)
                            fingerprints[i] = Guid.NewGuid().ToString("N")[..12];
                    }
                });

                var sourceSet = new HashSet<string>(files, StringComparer.OrdinalIgnoreCase);
                var existingByDir = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
                var reservedTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var seenFingerprints = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                var results = new List<BulkRenamePreviewItem>(total);
                int readyCount = 0;
                int conflictCount = 0;
                int autoResolvedCount = 0;
                int duplicateFpCount = 0;

                for (int i = 0; i < total; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    string filePath = files[i];
                    string dir = Path.GetDirectoryName(filePath) ?? folder;
                    string oldName = Path.GetFileName(filePath);
                    string ext = Path.GetExtension(filePath);
                    string stem = Path.GetFileNameWithoutExtension(filePath);
                    string fp = fingerprints[i] ?? string.Empty;

                    if (needFingerprint && fp.Length > 0 && !seenFingerprints.Add(fp))
                        duplicateFpCount++;

                    if (!existingByDir.TryGetValue(dir, out var nonBatchNames))
                    {
                        nonBatchNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        try
                        {
                            foreach (var existing in Directory.EnumerateFileSystemEntries(dir))
                            {
                                if (!sourceSet.Contains(existing))
                                    nonBatchNames.Add(Path.GetFileName(existing));
                            }
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                        {
                            Logger.Warning($"[Đổi tên] Không đọc được danh sách kiểm tra trùng tại '{dir}': {ex.Message}");
                        }
                        existingByDir[dir] = nonBatchNames;
                    }

                    string renderedStem = ApplyTemplate(
                        template,
                        stem,
                        ext,
                        options.Prefix,
                        index++,
                        autoPad,
                        timestamps[i],
                        lengths[i],
                        fp,
                        options.StripDiacritics,
                        options.ReplaceSpaces);

                    if (string.IsNullOrWhiteSpace(renderedStem))
                        renderedStem = SanitizeName(stem, options.StripDiacritics, options.ReplaceSpaces);

                    if (string.IsNullOrWhiteSpace(renderedStem))
                        renderedStem = $"file_{index - 1}";

                    string candidateName = renderedStem + ext;
                    string candidatePath = Path.Combine(dir, candidateName);
                    bool unchanged = string.Equals(oldName, candidateName, StringComparison.Ordinal);
                    bool hasConflict = false;
                    string status;

                    if (unchanged)
                    {
                        reservedTargets.Add(candidatePath);
                        status = "Giữ nguyên";
                    }
                    else
                    {
                        bool collides = nonBatchNames.Contains(candidateName) || reservedTargets.Contains(candidatePath);
                        if (collides && options.ResolveCollisions)
                        {
                            int suffix = 1;
                            while (collides)
                            {
                                candidateName = $"{renderedStem}_{suffix}{ext}";
                                candidatePath = Path.Combine(dir, candidateName);
                                collides = nonBatchNames.Contains(candidateName) || reservedTargets.Contains(candidatePath);
                                suffix++;
                            }
                            reservedTargets.Add(candidatePath);
                            autoResolvedCount++;
                            readyCount++;
                            status = $"Tránh trùng (_{suffix - 1})";
                        }
                        else if (collides)
                        {
                            hasConflict = true;
                            conflictCount++;
                            status = "Trùng tên";
                        }
                        else
                        {
                            reservedTargets.Add(candidatePath);
                            readyCount++;
                            status = "Sẵn sàng";
                        }
                    }

                    results.Add(new BulkRenamePreviewItem(
                        SourcePath: filePath,
                        TargetPath: candidatePath,
                        Directory: dir,
                        OldName: oldName,
                        NewName: candidateName,
                        HasConflict: hasConflict,
                        IsUnchanged: unchanged,
                        Status: status,
                        Fingerprint: fp.Length >= 6 ? fp[..6] : fp));
                }

                sw.Stop();
                return new BulkRenamePreviewResult(results, readyCount, conflictCount, autoResolvedCount, duplicateFpCount, sw.ElapsedMilliseconds);
            }, cancellationToken);
        }

        public static Task<BulkRenameResult> ExecuteAsync(
            IReadOnlyList<BulkRenamePreviewItem> items,
            CancellationToken cancellationToken = default)
        {
            return Task.Run(() =>
            {
                var toRename = items.Where(i => !i.IsUnchanged && !i.HasConflict).ToList();
                int skipped = items.Count - toRename.Count;
                int failed = 0;

                var staged = new List<(BulkRenamePreviewItem Item, string TempPath)>(toRename.Count);
                foreach (var item in toRename)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!File.Exists(item.SourcePath))
                    {
                        failed++;
                        Logger.Warning($"[Đổi tên] Bỏ qua tệp không còn tồn tại: {item.OldName}");
                        continue;
                    }

                    string ext = Path.GetExtension(item.SourcePath);
                    string tempPath = Path.Combine(item.Directory, $".cmdbox_tmp_{Guid.NewGuid():N}{ext}");
                    try
                    {
                        File.Move(item.SourcePath, tempPath);
                        staged.Add((item, tempPath));
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        failed++;
                        Logger.Error($"[Đổi tên] Pha 1 lỗi với '{item.OldName}': {ex.Message}");
                    }
                }

                var undoEntries = new List<BulkRenameUndoEntry>(staged.Count);
                int renamed = 0;

                foreach (var (item, tempPath) in staged)
                {
                    try
                    {
                        if (File.Exists(item.TargetPath) &&
                            !string.Equals(tempPath, item.TargetPath, StringComparison.OrdinalIgnoreCase))
                        {
                            File.Move(tempPath, item.SourcePath);
                            failed++;
                            Logger.Warning($"[Đổi tên] Đích đã tồn tại, khôi phục '{item.OldName}'.");
                            continue;
                        }

                        File.Move(tempPath, item.TargetPath);
                        renamed++;
                        undoEntries.Add(new BulkRenameUndoEntry(item.SourcePath, item.TargetPath));
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        failed++;
                        Logger.Error($"[Đổi tên] Pha 2 lỗi với '{item.OldName}' → '{item.NewName}': {ex.Message}");
                        try
                        {
                            if (File.Exists(tempPath) && !File.Exists(item.SourcePath))
                                File.Move(tempPath, item.SourcePath);
                        }
                        catch (Exception rollbackEx)
                        {
                            Logger.Error($"[Đổi tên] Không khôi phục được tệp tạm '{tempPath}': {rollbackEx.Message}");
                        }
                    }
                }

                return new BulkRenameResult(renamed, skipped, failed, undoEntries);
            }, cancellationToken);
        }

        public static Task<(int Restored, int Failed)> UndoAsync(
            IReadOnlyList<BulkRenameUndoEntry> entries,
            CancellationToken cancellationToken = default)
        {
            return Task.Run(() =>
            {
                var staged = new List<(BulkRenameUndoEntry Entry, string TempPath)>(entries.Count);
                int failed = 0;

                foreach (var entry in entries)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!File.Exists(entry.RenamedPath))
                    {
                        failed++;
                        Logger.Warning($"[Hoàn tác] Không thấy tệp: {Path.GetFileName(entry.RenamedPath)}");
                        continue;
                    }

                    string dir = Path.GetDirectoryName(entry.RenamedPath) ?? string.Empty;
                    string ext = Path.GetExtension(entry.RenamedPath);
                    string tempPath = Path.Combine(dir, $".cmdbox_undo_{Guid.NewGuid():N}{ext}");
                    try
                    {
                        File.Move(entry.RenamedPath, tempPath);
                        staged.Add((entry, tempPath));
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        failed++;
                        Logger.Error($"[Hoàn tác] Pha 1 lỗi với '{Path.GetFileName(entry.RenamedPath)}': {ex.Message}");
                    }
                }

                int restored = 0;
                foreach (var (entry, tempPath) in staged)
                {
                    try
                    {
                        File.Move(tempPath, entry.OriginalPath);
                        restored++;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        failed++;
                        Logger.Error($"[Hoàn tác] Pha 2 lỗi với '{Path.GetFileName(entry.OriginalPath)}': {ex.Message}");
                        try
                        {
                            if (File.Exists(tempPath) && !File.Exists(entry.RenamedPath))
                                File.Move(tempPath, entry.RenamedPath);
                        }
                        catch (Exception rollbackEx)
                        {
                            Logger.Error($"[Hoàn tác] Không khôi phục được tệp tạm '{tempPath}': {rollbackEx.Message}");
                        }
                    }
                }

                return (restored, failed);
            }, cancellationToken);
        }

        private static string ApplyTemplate(
            string template,
            string originalStem,
            string ext,
            string prefix,
            int seq,
            int autoPad,
            DateTime stamp,
            long byteLength,
            string fingerprint,
            bool stripDiacritics,
            bool replaceSpaces)
        {
            string result = template;
            result = result.Replace("{prefix}", prefix ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            result = result.Replace("{type}", GetTypeTag(ext), StringComparison.OrdinalIgnoreCase);
            result = result.Replace("{name}", originalStem, StringComparison.OrdinalIgnoreCase);
            result = result.Replace("{date}", stamp.ToString("yyyyMMdd", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase);
            result = result.Replace("{time}", stamp.ToString("HHmmss", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase);
            result = result.Replace("{datetime}", stamp.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase);
            result = result.Replace("{ms}", stamp.ToString("fff", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase);
            result = result.Replace("{size}", ToBase36(byteLength), StringComparison.OrdinalIgnoreCase);

            result = SeqTokenRegex.Replace(result, m =>
            {
                string format = m.Groups[1].Success ? m.Groups[1].Value : new string('0', autoPad);
                return seq.ToString(format, CultureInfo.InvariantCulture);
            });

            if (fingerprint.Length > 0)
            {
                result = FingerprintTokenRegex.Replace(result, m =>
                {
                    int len = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                    return fingerprint.Length >= len ? fingerprint[..len] : fingerprint;
                });
            }

            while (result.Contains("{rand4}", StringComparison.OrdinalIgnoreCase))
            {
                int idx = result.IndexOf("{rand4}", StringComparison.OrdinalIgnoreCase);
                result = string.Concat(result.AsSpan(0, idx), Guid.NewGuid().ToString("N").AsSpan(0, 4), result.AsSpan(idx + 7));
            }

            return SanitizeName(result, stripDiacritics, replaceSpaces);
        }

        private static string GetTypeTag(string ext)
        {
            if (ImageExts.Contains(ext)) return "IMG";
            if (VideoExts.Contains(ext)) return "VID";
            if (AudioExts.Contains(ext)) return "AUD";
            if (DocExts.Contains(ext)) return "DOC";
            if (ArchiveExts.Contains(ext)) return "ARC";
            return "FILE";
        }

        private static string ToBase36(long value)
        {
            const string alphabet = "0123456789abcdefghijklmnopqrstuvwxyz";
            if (value <= 0) return "0";
            Span<char> buffer = stackalloc char[13];
            int pos = buffer.Length;
            while (value > 0)
            {
                buffer[--pos] = alphabet[(int)(value % 36)];
                value /= 36;
            }
            return new string(buffer[pos..]);
        }

        /// <summary>
        /// Tính Fast Content Fingerprint cho tệp ảnh/video lớn:
        /// kết hợp kích thước byte + 64KB đầu + 64KB giữa + 64KB cuối → SHA-256 (12 hex).
        /// </summary>
        private static string ComputeFastFingerprint(string filePath, long fileLength)
        {
            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 65536);
            using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

            Span<byte> lenBytes = stackalloc byte[8];
            BitConverter.TryWriteBytes(lenBytes, fileLength);
            hasher.AppendData(lenBytes);

            if (fileLength <= FingerprintChunkBytes * 3L)
            {
                byte[] buffer = new byte[65536];
                int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                    hasher.AppendData(buffer.AsSpan(0, read));
            }
            else
            {
                byte[] chunk = new byte[FingerprintChunkBytes];
                long[] offsets = [0, (fileLength - FingerprintChunkBytes) / 2, fileLength - FingerprintChunkBytes];
                foreach (long offset in offsets)
                {
                    stream.Position = offset;
                    int read = stream.Read(chunk, 0, chunk.Length);
                    if (read > 0) hasher.AppendData(chunk.AsSpan(0, read));
                }
            }

            Span<byte> hash = stackalloc byte[32];
            hasher.GetHashAndReset(hash);
            return Convert.ToHexStringLower(hash)[..12];
        }

        private static string SanitizeName(string value, bool stripDiacritics, bool replaceSpaces)
        {
            string text = value.Trim();
            if (stripDiacritics)
            {
                var sb = new StringBuilder(text.Length);
                foreach (char c in text.Normalize(NormalizationForm.FormD))
                {
                    if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                        sb.Append(c == 'đ' ? 'd' : c == 'Đ' ? 'D' : c);
                }
                text = sb.ToString();
            }

            text = InvalidCharsRegex.Replace(text, "_");
            if (replaceSpaces)
                text = text.Replace(' ', '_');

            text = MultiUnderscoreRegex.Replace(text, "_");
            return text.Trim(' ', '.', '_');
        }

        private static HashSet<string> ParseExtensions(string raw)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(raw)) return set;

            foreach (var part in raw.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries))
            {
                string ext = part.Trim().TrimStart('*');
                if (string.IsNullOrEmpty(ext)) continue;
                if (!ext.StartsWith('.')) ext = "." + ext;
                set.Add(ext);
            }
            return set;
        }

        private static List<string> EnumerateFilesSafe(
            string folder,
            SearchOption searchOption,
            HashSet<string> allowedExts,
            CancellationToken cancellationToken)
        {
            var list = new List<string>();
            try
            {
                foreach (var file in Directory.EnumerateFiles(folder, "*", searchOption))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (allowedExts.Count > 0 && !allowedExts.Contains(Path.GetExtension(file)))
                        continue;
                    list.Add(file);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Logger.Warning($"[Đổi tên] Một số tệp không thể truy cập trong '{folder}': {ex.Message}");
            }

            list.Sort(StringComparer.OrdinalIgnoreCase);
            return list;
        }
    }
}
