using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CMD_BOX_GUI.Core;
using Microsoft.Win32;

namespace CMD_BOX_GUI.Services
{
    public class OptimizerService
    {
        public static long GetDriveFreeSpace(string? driveLetter = null)
        {
            try
            {
                return new DriveInfo(driveLetter ?? SystemRoot).AvailableFreeSpace;
            }
            catch
            {
                return 0;
            }
        }

        internal static string SystemRoot => Path.GetPathRoot(Environment.SystemDirectory)!;

        private static string[] WindowsOldPaths() =>
            new[] { "Windows.old", "$Windows.~BT", "$Windows.~WS" }.Select(name => Path.Combine(SystemRoot, name)).ToArray();

        private static string[] QuickPaths() =>
            [
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp"),
                Environment.GetFolderPath(Environment.SpecialFolder.Recent),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "D3DSCache"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "WER", "Temp"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CrashDumps")
            ];

        private static string[] DeepPaths()
        {
            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

            return new string[] {
                Path.Combine(winDir, "Prefetch"),
                Path.Combine(winDir, "SystemTemp"),
                Path.Combine(winDir, "ServiceProfiles", "LocalService", "AppData", "Local", "Temp"),
                Path.Combine(winDir, "ServiceProfiles", "NetworkService", "AppData", "Local", "Temp"),
                Path.Combine(winDir, "SoftwareDistribution", "Download"),
                Path.Combine(winDir, "SoftwareDistribution", "DataStore", "Logs"),
                Path.Combine(winDir, "ServiceProfiles", "NetworkService", "AppData", "Local", "Microsoft", "Windows", "DeliveryOptimization", "cache"),
                Path.Combine(winDir, "Logs", "CBS"),
                Path.Combine(winDir, "Logs", "DISM"),
                Path.Combine(winDir, "Logs", "DPX"),
                Path.Combine(winDir, "Logs", "WindowsUpdate"),
                Path.Combine(winDir, "Panther"),
                Path.Combine(winDir, "Minidump"),
                Path.Combine(localApp, "Microsoft", "Windows", "WER", "ReportArchive"),
                Path.Combine(localApp, "Microsoft", "Windows", "WER", "ReportQueue"),
                Path.Combine(localApp, "Microsoft", "Windows", "WER", "ERC"),
                Path.Combine(programData, "Microsoft", "Windows", "WER", "ReportArchive"),
                Path.Combine(programData, "Microsoft", "Windows", "WER", "ReportQueue"),
                Path.Combine(programData, "Microsoft", "Windows", "WER", "Temp"),
                Path.Combine(localApp, "NVIDIA", "DXCache"),
                Path.Combine(localApp, "NVIDIA", "GLCache"),
                Path.Combine(localApp, "NVIDIA Corporation", "NV_Cache"),
                Path.Combine(localApp, "AMD", "DxCache"),
                Path.Combine(localApp, "AMD", "GLCache"),
                Path.Combine(localApp, "Intel", "ShaderCache"),
                Path.Combine(localApp, "Microsoft", "Windows", "INetCache"),
                Path.Combine(appData, "Microsoft", "CryptnetUrlCache", "Content"),
                Path.Combine(appData, "Microsoft", "CryptnetUrlCache", "MetaData"),
                Path.Combine(programData, "Microsoft", "Windows Defender", "Scans", "History", "Results", "Quick"),
                Path.Combine(programData, "Microsoft", "Windows Defender", "Support"),
                Path.Combine(winDir, "Installer", "$PatchCache$"),
                Path.Combine(winDir, "Downloaded Program Files")
            };
        }

        // ================= 1. QUICK CLEAN =================
        public async Task<long> CleanQuickAsync(IProgress<int>? progress = null, CancellationToken ct = default)
        {
            Logger.Info("[Optimizer] Quick Clean bắt đầu...");
            long initialFree = GetDriveFreeSpace();

            var tasks = QuickPaths().Select<string, Action>(path => () => WipeDirectory(path, ct)).Concat(new Action[]
            {
                () =>
                {
                    try { NativeMethods.SHEmptyRecycleBin(IntPtr.Zero, null, NativeMethods.SHERB_NOCONFIRMATION | NativeMethods.SHERB_NOPROGRESSUI | NativeMethods.SHERB_NOSOUND); } catch { }
                },
                () =>
                {
                    try { NativeMethods.DnsFlushResolverCache(); } catch { }
                }
            }).ToArray();

            await Task.Run(() =>
            {
                for (int i = 0; i < tasks.Length; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    tasks[i]();
                    progress?.Report((int)((i + 1) * 100.0 / tasks.Length));
                }
            });

            long freed = Math.Max(0, GetDriveFreeSpace() - initialFree);
            Logger.Success($"[Optimizer] Quick Clean hoàn tất: {SystemCore.FormatBytes(freed)}");
            return freed;
        }

        // ================= 2. DEEP CLEAN PRO =================
        public async Task<long> CleanDiskProAsync(IProgress<int>? progress = null, CancellationToken ct = default)
        {
            Logger.Info("[Optimizer] Running Deep Clean PRO (chỉ dọn các mục chuyên sâu, không trùng Quick Clean)...");
            long initialFree = GetDriveFreeSpace();

            await Task.Run(async () =>
            {
                string[] deepPaths = DeepPaths();
                string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                for (int i = 0; i < deepPaths.Length; i++)
                {
                    WipeDirectory(deepPaths[i], ct);
                    progress?.Report(10 + (int)((i + 1) * 55.0 / deepPaths.Length));
                }

                string memoryDmp = Path.Combine(winDir, "MEMORY.DMP");
                if (File.Exists(memoryDmp))
                {
                    try { File.Delete(memoryDmp); } catch { }
                }

                // Never clear Windows Event Logs during routine cache cleanup.
                progress?.Report(80);
                int dismCode = await ProcessRunner.RunProcessAsync(Path.Combine(Environment.SystemDirectory, "dism.exe"),
                    "/online /cleanup-image /startcomponentcleanup", cancellationToken: ct, runAsAdmin: true);
                if (dismCode != 0) throw new IOException($"DISM không hoàn tất (mã {dismCode}).");

                progress?.Report(100);
            });

            long freed = Math.Max(0, GetDriveFreeSpace() - initialFree);
            Logger.Success($"[Optimizer] Deep Clean PRO completed! Freed: {SystemCore.FormatBytes(freed)}");
            return freed;
        }

        private static List<string[]> GetBrowserCacheGroups(string localApp, string appData)
        {
            var groups = new List<string[]>
            {
                new[]
                {
                    Path.Combine(localApp, "Google", "Chrome", "User Data", "Default", "Cache"),
                    Path.Combine(localApp, "Google", "Chrome", "User Data", "Default", "Code Cache"),
                    Path.Combine(localApp, "Google", "Chrome", "User Data", "Default", "GPUCache"),
                    Path.Combine(localApp, "Google", "Chrome", "User Data", "ShaderCache")
                },
                new[]
                {
                    Path.Combine(localApp, "Microsoft", "Edge", "User Data", "Default", "Cache"),
                    Path.Combine(localApp, "Microsoft", "Edge", "User Data", "Default", "Code Cache"),
                    Path.Combine(localApp, "Microsoft", "Edge", "User Data", "Default", "GPUCache")
                },
                new[]
                {
                    Path.Combine(localApp, "BraveSoftware", "Brave-Browser", "User Data", "Default", "Cache"),
                    Path.Combine(localApp, "BraveSoftware", "Brave-Browser", "User Data", "Default", "Code Cache")
                },
                new[]
                {
                    Path.Combine(localApp, "CocCoc", "Browser", "User Data", "Default", "Cache"),
                    Path.Combine(localApp, "CocCoc", "Browser", "User Data", "Default", "Code Cache")
                },
                new[]
                {
                    Path.Combine(appData, "Opera Software", "Opera Stable", "Cache")
                },
                new[]
                {
                    Path.Combine(appData, "Opera Software", "Opera GX Stable", "Cache"),
                    Path.Combine(localApp, "Opera Software", "Opera GX Stable", "Cache")
                },
                new[]
                {
                    Path.Combine(localApp, "Vivaldi", "User Data", "Default", "Cache")
                },
                new[]
                {
                    Path.Combine(localApp, "Arc", "User Data", "Default", "Cache")
                }
            };

            string ffProfile = Path.Combine(localApp, "Mozilla", "Firefox", "Profiles");
            if (Directory.Exists(ffProfile))
            {
                try
                {
                    var ffCaches = Directory.GetDirectories(ffProfile)
                        .Select(p => Path.Combine(p, "cache2"))
                        .ToArray();
                    if (ffCaches.Length > 0)
                    {
                        groups.Add(ffCaches);
                    }
                }
                catch { }
            }

            return groups;
        }

        // ================= 3. BROWSER CACHE =================
        public async Task<int> ClearBrowserCacheAsync(CancellationToken ct = default)
        {
            Logger.Info("[Optimizer] Purging Browser Caches...");
            int cleanedBrowsers = await Task.Run(() =>
            {
                string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                int count = 0;

                foreach (var paths in GetBrowserCacheGroups(localApp, appData))
                {
                    bool anyFound = false;
                    foreach (var path in paths)
                    {
                        if (Directory.Exists(path))
                        {
                            anyFound = true;
                            WipeDirectory(path, ct);
                        }
                    }
                    if (anyFound) count++;
                }

                return count;
            });
            Logger.Success($"[Optimizer] Browser caches purged ({cleanedBrowsers} browsers)!");
            return cleanedBrowsers;
        }

        // ================= 4. DEV CACHES =================
        public async Task<long> CleanDevCachesAsync(IProgress<int>? progress = null, CancellationToken ct = default)
        {
            Logger.Info("[Optimizer] Purging Developer Caches...");
            long initialFree = GetDriveFreeSpace();

            (string Cmd, string Args)[] devCommands = {
                ("npm", "cache clean --force"),
                ("yarn", "cache clean --force"),
                ("pip", "cache purge"),
                ("dotnet", "nuget locals all --clear")
            };

            for (int i = 0; i < devCommands.Length; i++)
            {
                int code = await ProcessRunner.RunProcessAsync(devCommands[i].Cmd, devCommands[i].Args, cancellationToken: ct);
                if (code != 0) Logger.Warning($"[Optimizer] {devCommands[i].Cmd} trả mã {code}.");
                progress?.Report((int)((i + 1) * 80.0 / devCommands.Length));
            }

            string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            WipeDirectory(Path.Combine(user, ".gradle", "caches"), ct);
            WipeDirectory(Path.Combine(user, ".cargo", ".package-cache"), ct);
            WipeDirectory(Path.Combine(user, ".cargo", "registry", "cache"), ct);
            WipeDirectory(Path.Combine(user, ".composer", "cache"), ct);

            progress?.Report(100);
            long freed = Math.Max(0, GetDriveFreeSpace() - initialFree);
            Logger.Success($"[Optimizer] Dev Caches purged! Freed: {SystemCore.FormatBytes(freed)}");
            return freed;
        }

        // ================= 16. EXTENDED DISK CLEANING: WINDOWS.OLD =================
        public async Task<(long Freed, bool Succeeded)> CleanWindowsOldAsync(IProgress<int>? progress = null, CancellationToken ct = default)
        {
            Logger.Info("[Optimizer] Đang quét và dọn sạch các thư mục nâng cấp Windows cũ (Windows.old)...");
            long initialFree = GetDriveFreeSpace();

            bool succeeded = await Task.Run(async () =>
            {
                progress?.Report(20);
                string[] oldPaths = WindowsOldPaths();

                bool removedAll = true;
                for (int i = 0; i < oldPaths.Length; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    string path = oldPaths[i];
                    if (Directory.Exists(path))
                    {
                        Logger.Info($"[Optimizer] Đang xóa thư mục: {path}...");
                        ValidateCleanupDirectory(path);
                        int exitCode = await ProcessRunner.RunProcessAsync(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                            $"/d /c takeown /F \"{path}\" /A /R /D Y /SKIPSL && icacls \"{path}\" /grant *S-1-5-32-544:F /T /L /Q && rd /s /q \"{path}\"",
                            onErrorLine: line => Logger.Warning(line), cancellationToken: ct, runAsAdmin: true);
                        if (exitCode != 0 || Directory.Exists(path))
                        {
                            removedAll = false;
                            Logger.Warning($"[Optimizer] Không thể xóa hoàn toàn {path} (mã thoát: {exitCode}).");
                        }
                    }
                    progress?.Report(20 + (int)((i + 1) * 60.0 / oldPaths.Length));
                }

                int code = await ProcessRunner.RunProcessAsync(Path.Combine(Environment.SystemDirectory, "dism.exe"),
                    "/online /cleanup-image /spsuperseded", cancellationToken: ct, runAsAdmin: true);
                if (code != 0)
                {
                    removedAll = false;
                    Logger.Warning($"[Optimizer] DISM trả mã {code}.");
                }

                progress?.Report(100);
                return removedAll;
            });

            long freed = Math.Max(0, GetDriveFreeSpace() - initialFree);
            if (succeeded)
                Logger.Success($"[Optimizer] Đã dọn dẹp Windows.old và tệp nâng cấp cũ! Dung lượng giải phóng: {SystemCore.FormatBytes(freed)}");
            return (freed, succeeded);
        }

        private static void WipeDirectory(string path, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(path)) return;
            try
            {
                var root = ValidateCleanupDirectory(path);
                ClearContents(root, ct);
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                // Optional caches may not exist.
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                Logger.Warning($"[Optimizer] Bỏ qua {path}: {ex.Message}");
            }
        }

        internal static DirectoryInfo ValidateCleanupDirectory(string path)
        {
            if (!Path.IsPathFullyQualified(path) || Path.GetPathRoot(path)?.Length != 3)
                throw new IOException("Đường dẫn không phải đường dẫn ổ đĩa cục bộ.");

            var root = new DirectoryInfo(path);
            if (root.Parent == null || new DriveInfo(root.Root.FullName).DriveType != DriveType.Fixed)
                throw new IOException("Không dọn gốc ổ đĩa hoặc ổ không cố định.");

            // Check from the volume down, before enumerating even the first entry.
            var ancestors = new Stack<DirectoryInfo>();
            for (DirectoryInfo? current = root; current != null; current = current.Parent)
                ancestors.Push(current);
            foreach (var directory in ancestors)
            {
                if (File.GetAttributes(directory.FullName).HasFlag(FileAttributes.ReparsePoint))
                    throw new IOException($"Đường dẫn chuyển hướng tại {directory.FullName}");
            }

            return root;
        }

        private static bool ClearContents(DirectoryInfo directory, CancellationToken ct, int depth = 0)
        {
            if (depth >= 128)
            {
                Logger.Warning($"[Optimizer] Bỏ qua cây quá sâu tại {directory.FullName}");
                return false;
            }
            bool empty = true;
            foreach (var entry in directory.EnumerateFileSystemInfos())
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    if (File.GetAttributes(entry.FullName).HasFlag(FileAttributes.ReparsePoint))
                    {
                        Logger.Warning($"[Optimizer] Bỏ qua liên kết {entry.FullName}");
                        empty = false;
                        continue;
                    }

                    if (entry is DirectoryInfo child && !ClearContents(child, ct, depth + 1))
                    {
                        empty = false;
                        continue;
                    }
                    // Non-recursive deletion also preserves files created during the scan.
                    entry.Delete();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    empty = false;
                    Logger.Warning($"[Optimizer] Không thể dọn {entry.FullName}: {ex.Message}");
                }
            }
            return empty;
        }

        // ================= 5. QUẢN LÝ DỊCH VỤ RÁC & UWP BLOATWARE (HELLZERG OPTIMIZER PATTERN) =================

        public static void RefreshServiceStatus(Models.SystemServiceItem svc)
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{svc.ServiceName}");
                if (key != null && key.GetValue("Start") is int startVal)
                {
                    if (startVal == 4)
                    {
                        svc.CurrentStartupMode = Models.ServiceStartupMode.Disabled;
                        return;
                    }
                    if (startVal == 3)
                    {
                        svc.CurrentStartupMode = Models.ServiceStartupMode.Manual;
                        return;
                    }
                    if (startVal == 2)
                    {
                        bool isDelayed = key.GetValue("DelayedAutostart") is int d && d == 1;
                        svc.CurrentStartupMode = isDelayed
                            ? Models.ServiceStartupMode.AutomaticDelayed
                            : Models.ServiceStartupMode.Automatic;
                        return;
                    }
                }
                svc.CurrentStartupMode = Models.ServiceStartupMode.Unknown;
            }
            catch (Exception ex)
            {
                svc.CurrentStartupMode = Models.ServiceStartupMode.Unknown;
                Logger.Warning($"[Optimizer] {svc.ServiceName}: {ex.Message}");
            }
        }

        public static List<Models.SystemServiceItem> GetUnneededServicesList(bool readStatus = true)
        {
            var list = new List<Models.SystemServiceItem>
            {
                new() { ServiceName = "DiagTrack", DisplayName = "Connected User Experiences & Telemetry", Category = "Telemetry", Description = "Thu thập dữ liệu chẩn đoán & gửi ẩn về máy chủ Microsoft.", Impact = "Tiết kiệm RAM & SSD I/O", RiskLevel = "Safe", TargetStartupMode = Models.ServiceStartupMode.Disabled },
                new() { ServiceName = "dmwappushservice", DisplayName = "Device Management WAP Push", Category = "Telemetry", Description = "Kênh chuyển tin nhắn telemetry và định tuyến quản lý thiết bị.", Impact = "Bảo mật & Giảm tiến trình nền", RiskLevel = "Safe", TargetStartupMode = Models.ServiceStartupMode.Disabled },
                new() { ServiceName = "diagnosticshub.standardcollector.service", DisplayName = "Microsoft (R) Diagnostics Hub Standard Collector", Category = "Telemetry", Description = "Thu thập sự kiện chẩn đoán thời gian thực cho Visual Studio / OEM.", Impact = "Tiết kiệm CPU", RiskLevel = "Safe", TargetStartupMode = Models.ServiceStartupMode.Disabled },
                new() { ServiceName = "WerSvc", DisplayName = "Windows Error Reporting Service", Category = "Báo Lỗi", Description = "Ghi log khi app bị crash và gửi báo cáo lỗi lên Microsoft.", Impact = "Tiết kiệm dung lượng ổ C", RiskLevel = "Safe", TargetStartupMode = Models.ServiceStartupMode.Disabled },

                new() { ServiceName = "MapsBroker", DisplayName = "Downloaded Maps Manager", Category = "Hệ Thống", Description = "Tự động tải & cập nhật bản đồ ngoại tuyến của ứng dụng Windows Maps.", Impact = "Giảm tiêu hao SSD & Network", RiskLevel = "Moderate", TargetStartupMode = Models.ServiceStartupMode.Disabled },
                new() { ServiceName = "XblAuthManager", DisplayName = "Xbox Live Auth Manager", Category = "Xbox", Description = "Quản lý xác thực tài khoản Xbox Live (nên chuyển Manual/Disabled nếu không chơi game Xbox).", Impact = "Tiết kiệm RAM", RiskLevel = "Moderate", TargetStartupMode = Models.ServiceStartupMode.Manual },
                new() { ServiceName = "XblGameSave", DisplayName = "Xbox Live Game Save", Category = "Xbox", Description = "Đồng bộ lưu file save của các game trong Xbox App.", Impact = "Tiết kiệm Network & RAM", RiskLevel = "Moderate", TargetStartupMode = Models.ServiceStartupMode.Manual },
                new() { ServiceName = "XboxNetApiSvc", DisplayName = "Xbox Live Networking Service", Category = "Xbox", Description = "Dịch vụ mạng hỗ trợ kết nối mạng cho Xbox Live.", Impact = "Giảm tải mạng", RiskLevel = "Moderate", TargetStartupMode = Models.ServiceStartupMode.Manual },
                new() { ServiceName = "XboxGipSvc", DisplayName = "Xbox Accessory Management Service", Category = "Xbox", Description = "Quản lý phụ kiện tay cầm Xbox chuyên dụng.", Impact = "Tiết kiệm RAM", RiskLevel = "Moderate", TargetStartupMode = Models.ServiceStartupMode.Manual },

                new() { ServiceName = "WSearch", DisplayName = "Windows Search Indexer", Category = "Hệ Thống", Description = "Lập chỉ mục tìm kiếm liên tục (tắt giúp giảm 100% Disk HDD/SSD yếu, nhưng tìm file trong Explorer sẽ chậm hơn).", Impact = "Hạ nhiệt ổ cứng & CPU", RiskLevel = "Complex", TargetStartupMode = Models.ServiceStartupMode.Manual },
                new() { ServiceName = "SysMain", DisplayName = "SysMain (Superfetch)", Category = "Hệ Thống", Description = "Nạp trước ứng dụng vào RAM (tắt giúp giải phóng RAM cho game nặng, nhưng trên HDD mở app lần đầu chậm hơn).", Impact = "Chống nghẽn RAM & Disk", RiskLevel = "Complex", TargetStartupMode = Models.ServiceStartupMode.Disabled }
            };

            if (!readStatus) return list;
            foreach (var svc in list)
            {
                RefreshServiceStatus(svc);
            }

            return list;
        }

        public Task<int> ApplyServiceStartupModeAsync(string serviceName, Models.ServiceStartupMode mode)
            => ApplyServicesStartupBatchAsync([(serviceName, mode)]);

        internal static string BuildServiceScript(IEnumerable<(string ServiceName, Models.ServiceStartupMode Mode)> items)
        {
            var allowed = GetUnneededServicesList(readStatus: false).Select(s => s.ServiceName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var commands = new List<string>();
            foreach (var (name, mode) in items)
            {
                if (!allowed.Contains(name))
                    throw new ArgumentException("Dịch vụ ngoài danh sách hỗ trợ.", nameof(items));
                string start = mode switch
                {
                    Models.ServiceStartupMode.Disabled => "disabled",
                    Models.ServiceStartupMode.Manual => "demand",
                    Models.ServiceStartupMode.Automatic => "auto",
                    Models.ServiceStartupMode.AutomaticDelayed => "delayed-auto",
                    _ => throw new ArgumentOutOfRangeException(nameof(items))
                };
                // Only fixed service names and modes reach the elevated command. No temporary script.
                string sc = Path.Combine(Environment.SystemDirectory, "sc.exe");
                commands.Add($"& '{sc}' config '{name}' start= {start}; if ($LASTEXITCODE -ne 0) {{ $failed = 1 }}");
                if (mode == Models.ServiceStartupMode.Disabled)
                    commands.Add($"if ($LASTEXITCODE -eq 0) {{ & '{sc}' stop '{name}'; if ($LASTEXITCODE -notin 0,1062) {{ $failed = 1 }} }}");
                else if (mode == Models.ServiceStartupMode.Automatic)
                    commands.Add($"if ($LASTEXITCODE -eq 0) {{ & '{sc}' start '{name}'; if ($LASTEXITCODE -notin 0,1056) {{ $failed = 1 }} }}");
            }
            return commands.Count == 0 ? "" : "$failed = 0; " + string.Join("; ", commands) + "; exit $failed";
        }

        public Task<int> ApplyServicesStartupBatchAsync(IEnumerable<(string ServiceName, Models.ServiceStartupMode Mode)> items)
        {
            string script = BuildServiceScript(items);
            if (script.Length == 0) return Task.FromResult(0);
            return ProcessRunner.RunProcessAsync(
                Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"),
                $"-NoProfile -NonInteractive -Command \"{script}\"",
                onOutputLine: line => Logger.Info(line), onErrorLine: line => Logger.Warning(line), runAsAdmin: true);
        }

        public async Task<Models.JunkScanSummary> ScanJunkSizesAsync(CancellationToken ct = default)
        {
            return await Task.Run(() =>
            {
                string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                long Size(string path) => GetDirectorySizeSafe(path, ct);
                long quick = QuickPaths().Sum(Size);
                long proExtra = DeepPaths().Sum(Size);
                long winOld = WindowsOldPaths().Sum(Size);

                long devCache = Size(Path.Combine(user, ".gradle", "caches"))
                              + Size(Path.Combine(user, ".cargo", ".package-cache"))
                              + Size(Path.Combine(user, ".cargo", "registry", "cache"))
                              + Size(Path.Combine(user, ".nuget", "packages"))
                              + Size(Path.Combine(user, ".composer", "cache"))
                              + Size(Path.Combine(appData, "npm-cache"))
                              + Size(Path.Combine(localApp, "pip", "cache"));

                long browser = 0;
                int detectedBrowsers = 0;
                foreach (var paths in GetBrowserCacheGroups(localApp, appData))
                {
                    bool anyExists = false;
                    foreach (var dir in paths)
                    {
                        if (Directory.Exists(dir))
                        {
                            anyExists = true;
                            browser += Size(dir);
                        }
                    }
                    if (anyExists) detectedBrowsers++;
                }

                return new Models.JunkScanSummary
                {
                    QuickCleanBytes = quick,
                    DeepCleanProBytes = proExtra,
                    WindowsOldBytes = winOld,
                    DevCacheBytes = devCache,
                    BrowserCacheBytes = browser,
                    DetectedBrowserCount = detectedBrowsers
                };
            });
        }

        private static long GetDirectorySizeSafe(string path, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return 0;
            long total = 0;
            try
            {
                ValidateCleanupDirectory(path);
                var stack = new Stack<string>();
                stack.Push(path);
                while (stack.Count > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    string current = stack.Pop();
                    try
                    {
                        foreach (var file in Directory.EnumerateFiles(current))
                        {
                            ct.ThrowIfCancellationRequested();
                            try { if (!File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint)) total += new FileInfo(file).Length; } catch (IOException) { }
                        }
                        foreach (var sub in Directory.EnumerateDirectories(current))
                        {
                            var attrs = File.GetAttributes(sub);
                            if ((attrs & FileAttributes.ReparsePoint) == 0)
                            {
                                stack.Push(sub);
                            }
                        }
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            return total;
        }
    }
}
