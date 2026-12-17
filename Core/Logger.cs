using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace CMD_BOX_GUI.Core
{
    public enum LogLevel
    {
        Info,
        Success,
        Warning,
        Error
    }

    public class LogEntry
    {
        public DateTime Timestamp { get; set; } = DateTime.Now;
        public LogLevel Level { get; set; } = LogLevel.Info;
        public string Message { get; set; } = string.Empty;

        public string FormattedTime => Timestamp.ToString("HH:mm:ss");

        public string Prefix => Level switch
        {
            LogLevel.Success => "[OK]",
            LogLevel.Warning => "[!]",
            LogLevel.Error => "[ERR]",
            _ => "[*]"
        };

        public override string ToString() => $"{FormattedTime} {Prefix} {Message}";
    }

    public static class Logger
    {
        private static readonly ConcurrentQueue<LogEntry> _queue = new();

        public static void Log(string message, LogLevel level = LogLevel.Info)
        {
            var entry = new LogEntry
            {
                Timestamp = DateTime.Now,
                Level = level,
                Message = message
            };

            _queue.Enqueue(entry);
        }

        // The terminal only retains its latest entries. Bound work even if producers never stop.
        internal static int DrainLatest(Span<LogEntry?> buffer, int limit)
        {
            ArgumentOutOfRangeException.ThrowIfZero(buffer.Length);
            int count = 0;
            while (count < limit && _queue.TryDequeue(out var entry))
                buffer[count++ % buffer.Length] = entry;
            return count;
        }

        public static List<LogEntry> DequeueBatch(int maxEntries)
        {
            var list = new List<LogEntry>();
            while (list.Count < maxEntries && _queue.TryDequeue(out var item))
            {
                list.Add(item);
            }
            return list;
        }

        public static void ClearPending() => _queue.Clear();

        public static void Info(string message) => Log(message, LogLevel.Info);
        public static void Success(string message) => Log(message, LogLevel.Success);
        public static void Warning(string message) => Log(message, LogLevel.Warning);
        public static void Error(string message) => Log(message, LogLevel.Error);
    }
}
