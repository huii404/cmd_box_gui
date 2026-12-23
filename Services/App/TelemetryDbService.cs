using CMD_BOX_GUI.Core;
using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Data.Sqlite;

namespace CMD_BOX_GUI.Services
{
    public sealed class ActivityLogStat
    {
        public string ModuleName { get; init; } = string.Empty;
        public string ActionName { get; init; } = string.Empty;
        public string Detail { get; init; } = string.Empty;
        public string CreatedAt { get; init; } = string.Empty;
        public int UseCount { get; init; }
        public string UseCountBadge => UseCount > 0 ? $"+{UseCount}" : string.Empty;
    }

    public sealed class ReviewDashboardData
    {
        public int TotalUses { get; init; }
        public long TotalBytesFreed { get; init; }
        public List<ActivityLogStat> RecentLogs { get; init; } = new();
    }

    public static class TelemetryDbService
    {
        private static readonly TaskFactory Queue = new(
            new ConcurrentExclusiveSchedulerPair(TaskScheduler.Default, 1).ExclusiveScheduler);

        internal static Task FlushAsync() => Queue.StartNew(() => { });
        private static readonly string DbPath = Path.Combine(AppPaths.DataDirectory, "usage_stats.db");

        private static readonly string ConnectionString = new SqliteConnectionStringBuilder { DataSource = DbPath }.ToString();
        private static bool _initialized;

        private static void EnsureInitialized()
        {
            if (_initialized) return;

            string? dir = Path.GetDirectoryName(DbPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            using var conn = new SqliteConnection(ConnectionString);
            conn.Open();

            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                CREATE TABLE IF NOT EXISTS feature_usage (
                    feature_key TEXT PRIMARY KEY,
                    feature_name TEXT NOT NULL,
                    module_name TEXT NOT NULL,
                    use_count INTEGER NOT NULL DEFAULT 0,
                    bytes_freed INTEGER NOT NULL DEFAULT 0,
                    last_used_at TEXT NOT NULL
                );
                CREATE TABLE IF NOT EXISTS activity_logs (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    module_name TEXT NOT NULL,
                    action_name TEXT NOT NULL,
                    detail TEXT NOT NULL,
                    created_at TEXT NOT NULL
                );";
            cmd.ExecuteNonQuery();
            _initialized = true;
        }

        public static void RecordUsage(string featureKey, string featureName, string moduleName, string detail = "", long bytesFreed = 0)
        {
            string now = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            _ = Queue.StartNew(() =>
            {
                try
                {
                    EnsureInitialized();

                    using var conn = new SqliteConnection(ConnectionString);
                    conn.Open();
                    using var transaction = conn.BeginTransaction();

                    using (var upsert = conn.CreateCommand())
                    {
                        upsert.Transaction = transaction;
                        upsert.CommandText = @"
                            INSERT INTO feature_usage (feature_key, feature_name, module_name, use_count, bytes_freed, last_used_at)
                            VALUES ($key, $name, $module, 1, $bytes, $now)
                            ON CONFLICT(feature_key) DO UPDATE SET
                                feature_name = excluded.feature_name,
                                module_name = excluded.module_name,
                                use_count = feature_usage.use_count + 1,
                                bytes_freed = feature_usage.bytes_freed + excluded.bytes_freed,
                                last_used_at = excluded.last_used_at;";
                        upsert.Parameters.AddWithValue("$key", featureKey);
                        upsert.Parameters.AddWithValue("$name", featureName);
                        upsert.Parameters.AddWithValue("$module", moduleName);
                        upsert.Parameters.AddWithValue("$bytes", Math.Max(0, bytesFreed));
                        upsert.Parameters.AddWithValue("$now", now);
                        upsert.ExecuteNonQuery();
                    }

                    using (var logCmd = conn.CreateCommand())
                    {
                        logCmd.Transaction = transaction;
                        logCmd.CommandText = @"
                            INSERT INTO activity_logs (module_name, action_name, detail, created_at)
                            VALUES ($module, $action, $detail, $now);
                            DELETE FROM activity_logs WHERE id < (
                                SELECT id FROM activity_logs ORDER BY id DESC LIMIT 1 OFFSET 199
                            );";
                        logCmd.Parameters.AddWithValue("$module", moduleName);
                        logCmd.Parameters.AddWithValue("$action", featureName);
                        logCmd.Parameters.AddWithValue("$detail", string.IsNullOrWhiteSpace(detail) ? "Hoàn tất" : detail);
                        logCmd.Parameters.AddWithValue("$now", now);
                        logCmd.ExecuteNonQuery();
                    }
                    transaction.Commit();
                }
                catch (Exception ex) { Core.Logger.Warning($"[SQLite] Không thể ghi thống kê: {ex.Message}"); }
            });
        }

        public static Task<ReviewDashboardData> GetDashboardDataAsync() =>
            Queue.StartNew(() =>
            {
                EnsureInitialized();

                var usageByFeature = new Dictionary<(string Module, string Feature), int>();
                var logs = new List<ActivityLogStat>();
                int totalUses = 0;
                long totalBytesFreed = 0;

                using var conn = new SqliteConnection(ConnectionString);
                conn.Open();

                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
                        SELECT feature_name, module_name, use_count, bytes_freed
                        FROM feature_usage;";
                    using var reader = cmd.ExecuteReader();
                    while (reader.Read())
                    {
                        string featureName = reader.GetString(0);
                        string moduleName = reader.GetString(1);
                        int count = reader.GetInt32(2);
                        long freed = reader.GetInt64(3);
                        totalUses += count;
                        totalBytesFreed += freed;

                        var key = (moduleName, featureName);
                        usageByFeature[key] = usageByFeature.GetValueOrDefault(key) + count;
                    }
                }

                using (var logCmd = conn.CreateCommand())
                {
                    logCmd.CommandText = @"
                        SELECT module_name, action_name, detail, created_at
                        FROM activity_logs
                        ORDER BY id DESC
                        LIMIT 50;";
                    using var reader = logCmd.ExecuteReader();
                    while (reader.Read())
                    {
                        string moduleName = reader.GetString(0);
                        string actionName = reader.GetString(1);
                        usageByFeature.TryGetValue((moduleName, actionName), out int useCount);

                        logs.Add(new ActivityLogStat
                        {
                            ModuleName = moduleName,
                            ActionName = actionName,
                            Detail = reader.GetString(2),
                            CreatedAt = reader.GetString(3),
                            UseCount = useCount
                        });
                    }
                }

                return new ReviewDashboardData
                {
                    TotalUses = totalUses,
                    TotalBytesFreed = totalBytesFreed,
                    RecentLogs = logs
                };
            });

        public static Task ClearAllStatsAsync() =>
            Queue.StartNew(() =>
            {
                EnsureInitialized();
                using var conn = new SqliteConnection(ConnectionString);
                conn.Open();
                using var transaction = conn.BeginTransaction();
                using var cmd = conn.CreateCommand();
                cmd.Transaction = transaction;
                cmd.CommandText = "DELETE FROM feature_usage; DELETE FROM activity_logs;";
                cmd.ExecuteNonQuery();
                transaction.Commit();
            });
    }
}
