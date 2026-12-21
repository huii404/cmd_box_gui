using System;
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
        internal const int HistoryLimit = 500;
        private static readonly Queue<LogEntry> _queue = new(HistoryLimit);

        public static void Log(string message, LogLevel level = LogLevel.Info)
        {
            var entry = new LogEntry
            {
                Level = level,
                Message = message
            };

            lock (_queue)
            {
                // Older pending lines would already be outside the terminal history.
                if (_queue.Count == HistoryLimit) _queue.Dequeue();
                _queue.Enqueue(entry);
            }
        }

        internal static int DrainLatest(Span<LogEntry?> buffer)
        {
            ArgumentOutOfRangeException.ThrowIfZero(buffer.Length);
            lock (_queue)
            {
                while (_queue.Count > buffer.Length) _queue.Dequeue();
                int count = _queue.Count;
                for (int i = 0; i < count; i++) buffer[i] = _queue.Dequeue();
                return count;
            }
        }

        public static void ClearPending()
        {
            lock (_queue) _queue.Clear();
        }

        public static void Info(string message) => Log(message, LogLevel.Info);
        public static void Success(string message) => Log(message, LogLevel.Success);
        public static void Warning(string message) => Log(message, LogLevel.Warning);
        public static void Error(string message) => Log(message, LogLevel.Error);
    }
}
