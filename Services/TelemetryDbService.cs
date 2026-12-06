using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Data.Sqlite;

namespace CMD_BOX_GUI.Services
{
    public sealed class FeatureUsageStat
    {
        public string FeatureKey { get; init; } = string.Empty;
        public string FeatureName { get; init; } = string.Empty;
        public string ModuleName { get; init; } = string.Empty;
        public int UseCount { get; init; }
        public long BytesFreed { get; init; }
        public string LastUsedAt { get; init; } = string.Empty;
        public double BarPercent { get; set; }
        public string UseCountLabel => $"{UseCount} lượt";
    }

    public sealed class ActivityLogStat
    {
        public long Id { get; init; }
        public string ModuleName { get; init; } = string.Empty;
        public string ActionName { get; init; } = string.Empty;
        public string Detail { get; init; } = string.Empty;
        public string CreatedAt { get; init; } = string.Empty;
    }

    public sealed class ReviewDashboardData
    {
        public int TotalUses { get; init; }
        public long TotalBytesFreed { get; init; }
        public string TopFeatureName { get; init; } = "Chưa có dữ liệu";
        public int TopFeatureCount { get; init; }
        public string LastActivityTime { get; init; } = "—";
        public string DatabasePath { get; init; } = string.Empty;
        public List<FeatureUsageStat> Features { get; init; } = new();
        public List<ActivityLogStat> RecentLogs { get; init; } = new();
    }

    public static class TelemetryDbService
    {
        private static readonly object _sync = new();
        private static readonly string DbPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CMD_BOX_GUI",
            "usage_stats.db");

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
            try
            {
                lock (_sync)
                {
                    EnsureInitialized();
                    string now = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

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
                            DELETE FROM activity_logs WHERE id NOT IN (
                                SELECT id FROM activity_logs ORDER BY id DESC LIMIT 200
                            );";
                        logCmd.Parameters.AddWithValue("$module", moduleName);
                        logCmd.Parameters.AddWithValue("$action", featureName);
                        logCmd.Parameters.AddWithValue("$detail", string.IsNullOrWhiteSpace(detail) ? "Hoàn tất" : detail);
                        logCmd.Parameters.AddWithValue("$now", now);
                        logCmd.ExecuteNonQuery();
                    }
                    transaction.Commit();
                }
            }
            catch { }
        }

        public static ReviewDashboardData GetDashboardData()
        {
            lock (_sync)
            {
                EnsureInitialized();

                var features = new List<FeatureUsageStat>();
                var logs = new List<ActivityLogStat>();
                int totalUses = 0;
                long totalBytesFreed = 0;

                using var conn = new SqliteConnection(ConnectionString);
                conn.Open();

                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
                        SELECT feature_key, feature_name, module_name, use_count, bytes_freed, last_used_at
                        FROM feature_usage
                        ORDER BY use_count DESC, last_used_at DESC;";
                    using var reader = cmd.ExecuteReader();
                    while (reader.Read())
                    {
                        int count = reader.GetInt32(3);
                        long freed = reader.GetInt64(4);
                        totalUses += count;
                        totalBytesFreed += freed;

                        features.Add(new FeatureUsageStat
                        {
                            FeatureKey = reader.GetString(0),
                            FeatureName = reader.GetString(1),
                            ModuleName = reader.GetString(2),
                            UseCount = count,
                            BytesFreed = freed,
                            LastUsedAt = reader.GetString(5)
                        });
                    }
                }

                int maxCount = features.Count > 0 ? Math.Max(1, features[0].UseCount) : 1;
                foreach (var f in features)
                {
                    f.BarPercent = Math.Round((double)f.UseCount / maxCount * 100.0, 1);
                }

                using (var logCmd = conn.CreateCommand())
                {
                    logCmd.CommandText = @"
                        SELECT id, module_name, action_name, detail, created_at
                        FROM activity_logs
                        ORDER BY id DESC
                        LIMIT 50;";
                    using var reader = logCmd.ExecuteReader();
                    while (reader.Read())
                    {
                        logs.Add(new ActivityLogStat
                        {
                            Id = reader.GetInt64(0),
                            ModuleName = reader.GetString(1),
                            ActionName = reader.GetString(2),
                            Detail = reader.GetString(3),
                            CreatedAt = reader.GetString(4)
                        });
                    }
                }

                return new ReviewDashboardData
                {
                    TotalUses = totalUses,
                    TotalBytesFreed = totalBytesFreed,
                    TopFeatureName = features.Count > 0 ? features[0].FeatureName : "Chưa có dữ liệu",
                    TopFeatureCount = features.Count > 0 ? features[0].UseCount : 0,
                    LastActivityTime = logs.Count > 0 ? logs[0].CreatedAt : "—",
                    DatabasePath = DbPath,
                    Features = features,
                    RecentLogs = logs
                };
            }
        }

        public static void ClearAllStats()
        {
            lock (_sync)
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
            }
        }
    }
}
