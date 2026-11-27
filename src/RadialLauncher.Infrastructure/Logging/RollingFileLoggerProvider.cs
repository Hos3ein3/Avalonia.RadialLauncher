using System.Collections.Concurrent;
using System.Text;
using Microsoft.Extensions.Logging;

namespace RadialLauncher.Infrastructure.Logging;

public sealed class RollingFileLoggerProvider : ILoggerProvider
{
    private readonly string _logsDirectory;
    private readonly LogLevel _minLevel;
    private readonly int _retainedDays;
    private readonly object _writeLock = new();
    private readonly ConcurrentDictionary<string, RollingFileLogger> _loggers = new(StringComparer.Ordinal);
    private DateOnly _lastCleanupDate = DateOnly.MinValue;

    public RollingFileLoggerProvider(string logsDirectory, LogLevel minLevel = LogLevel.Information, int retainedDays = 7)
    {
        _logsDirectory = logsDirectory;
        _minLevel = minLevel;
        _retainedDays = Math.Max(1, retainedDays);
        Directory.CreateDirectory(_logsDirectory);
    }

    public ILogger CreateLogger(string categoryName) =>
        _loggers.GetOrAdd(categoryName, name => new RollingFileLogger(name, this));

    internal bool IsEnabled(LogLevel logLevel) => logLevel >= _minLevel && logLevel != LogLevel.None;

    internal void WriteEntry(string categoryName, LogLevel logLevel, EventId eventId, string message, Exception? exception)
    {
        var now = DateTimeOffset.Now;
        var today = DateOnly.FromDateTime(now.LocalDateTime);
        var filePath = Path.Combine(_logsDirectory, $"radiallauncher-{today:yyyyMMdd}.log");

        var sb = new StringBuilder()
            .Append(now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz"))
            .Append(" [")
            .Append(logLevel.ToString())
            .Append("] ")
            .Append(categoryName);

        if (eventId.Id != 0)
        {
            sb.Append(" (").Append(eventId.Id).Append(')');
        }

        sb.Append(": ").Append(message);

        if (exception is not null)
        {
            sb.AppendLine().Append(exception);
        }

        lock (_writeLock)
        {
            try
            {
                Directory.CreateDirectory(_logsDirectory);
                File.AppendAllText(filePath, sb.AppendLine().ToString(), Encoding.UTF8);

                if (_lastCleanupDate != today)
                {
                    _lastCleanupDate = today;
                    CleanupOldLogs(today);
                }
            }
            catch
            {
                // Avoid crashing the application if logging fails.
            }
        }
    }

    private void CleanupOldLogs(DateOnly today)
    {
        var cutoff = today.AddDays(-_retainedDays);
        foreach (var file in Directory.EnumerateFiles(_logsDirectory, "radiallauncher-*.log"))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            const string prefix = "radiallauncher-";
            if (name.Length == prefix.Length + 8 &&
                DateOnly.TryParseExact(name.AsSpan(prefix.Length), "yyyyMMdd", out var fileDate) &&
                fileDate < cutoff)
            {
                try
                {
                    File.Delete(file);
                }
                catch
                {
                    // Ignore cleanup failures.
                }
            }
        }
    }

    public void Dispose()
    {
        _loggers.Clear();
    }

    private sealed class RollingFileLogger : ILogger
    {
        private readonly string _categoryName;
        private readonly RollingFileLoggerProvider _provider;

        public RollingFileLogger(string categoryName, RollingFileLoggerProvider provider)
        {
            _categoryName = categoryName;
            _provider = provider;
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => _provider.IsEnabled(logLevel);

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
                return;

            var message = formatter(state, exception);
            _provider.WriteEntry(_categoryName, logLevel, eventId, message, exception);
        }
    }
}
