using System.Collections.Concurrent;
using System.Text;

namespace Engine.Core;

public enum LogLevel
{
    Debug,
    Info,
    Warning,
    Error
}

public sealed record LogEntry(DateTime Timestamp, LogLevel Level, string Category, string Message);

public static class EngineLogger
{
    private static readonly object FileLock = new();
    private static readonly ConcurrentQueue<LogEntry> RecentEntries = new();
    private static string? _logFilePath;

    public static event Action<LogEntry>? OnLog;

    public static void Initialize(string? logsDir = null)
    {
        var dir = logsDir ?? EnginePaths.LogsDirectory;
        Directory.CreateDirectory(dir);
        _logFilePath = Path.Combine(dir, $"engine_{DateTime.Now:yyyyMMdd_HHmmss}.log");
        Info("Core", $"Logger initialized at {_logFilePath}");
    }

    public static void Debug(string category, string message) => Write(LogLevel.Debug, category, message);
    public static void Info(string category, string message) => Write(LogLevel.Info, category, message);
    public static void Warn(string category, string message) => Write(LogLevel.Warning, category, message);
    public static void Error(string category, string message, Exception? ex = null)
    {
        var full = ex is null ? message : $"{message} | {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}";
        Write(LogLevel.Error, category, full);
    }

    public static IReadOnlyList<LogEntry> GetRecent() => RecentEntries.ToArray();

    private static void Write(LogLevel level, string category, string message)
    {
        var entry = new LogEntry(DateTime.UtcNow, level, category, message);
        RecentEntries.Enqueue(entry);
        while (RecentEntries.Count > 250)
        {
            RecentEntries.TryDequeue(out _);
        }

        var line = $"[{entry.Timestamp:HH:mm:ss.fff}] [{level.ToString().ToUpperInvariant()}] [{category}] {message}";
        System.Diagnostics.Debug.WriteLine(line);

        if (_logFilePath is not null)
        {
            lock (FileLock)
            {
                try
                {
                    File.AppendAllText(_logFilePath, line + Environment.NewLine, Encoding.UTF8);
                }
                catch
                {
                    // Avoid recursive logging failure
                }
            }
        }

        OnLog?.Invoke(entry);
    }
}
