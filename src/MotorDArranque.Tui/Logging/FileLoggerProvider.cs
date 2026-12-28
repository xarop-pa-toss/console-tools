using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;

namespace MotorDArranque.Tui.Logging;

/// <summary>
/// File-only <see cref="ILoggerProvider"/> (decision D0b — one console owner).
/// </summary>
/// <remarks>
/// Every line goes to a daily file under the configured directory; nothing is written to the terminal, so
/// logging can never corrupt a live Spectre prompt or progress display. The terminal belongs to the single
/// Spectre renderer and to nothing else.
/// <para>
/// Sink failures are deliberately swallowed: a logging problem must neither crash the UI nor fall back to
/// writing on the console. Each line is flushed as it is written, so a crash still leaves the log behind.
/// </para>
/// </remarks>
public sealed class FileLoggerProvider : ILoggerProvider
{
    private const string FilePrefix = "motor-darranque-";

    private readonly string _logDirectory;
    private readonly Func<DateTimeOffset> _clock;
    private readonly object _gate = new();

    /// <summary>Creates a provider that appends daily log files to <paramref name="logDirectory"/>.</summary>
    /// <param name="logDirectory">Directory for the log files; created on demand.</param>
    /// <param name="clock">Source of timestamps; defaults to local time. Overridable for tests.</param>
    public FileLoggerProvider(string logDirectory, Func<DateTimeOffset>? clock = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(logDirectory);
        _logDirectory = logDirectory;
        _clock = clock ?? (() => DateTimeOffset.Now);
    }

    /// <summary>Directory the provider writes to.</summary>
    public string LogDirectory => _logDirectory;

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);

    /// <inheritdoc />
    public void Dispose()
    {
        // Nothing is buffered: every line is flushed when it is written.
    }

    /// <summary>Path of the log file that holds lines for the day <paramref name="timestamp"/> falls on.</summary>
    public string GetLogFilePath(DateTimeOffset timestamp)
        => Path.Combine(_logDirectory, $"{FilePrefix}{timestamp.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}.log");

    internal void Write(DateTimeOffset timestamp, LogLevel level, string category, string message, Exception? exception)
    {
        var line = new StringBuilder()
            .Append(timestamp.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture))
            .Append(" [").Append(Tag(level)).Append("] ")
            .Append(LastSegment(category)).Append(": ")
            .Append(message);
        if (exception is not null)
        {
            line.AppendLine().Append(exception);
        }

        // Serialise writers so concurrent loggers cannot interleave partial lines.
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(_logDirectory);
                File.AppendAllText(GetLogFilePath(timestamp), line.AppendLine().ToString(), Encoding.UTF8);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
            {
                // Best-effort sink: never crash the UI and never fall back to the console (see class summary).
            }
        }
    }

    private static string Tag(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRC",
        LogLevel.Debug => "DBG",
        LogLevel.Information => "INF",
        LogLevel.Warning => "WRN",
        LogLevel.Error => "ERR",
        LogLevel.Critical => "CRT",
        _ => "NON",
    };

    private static string LastSegment(string? category)
    {
        if (string.IsNullOrEmpty(category))
        {
            return "app";
        }

        int index = category.LastIndexOf('.');
        return index >= 0 && index < category.Length - 1 ? category[(index + 1)..] : category;
    }

    private sealed class FileLogger(FileLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
            => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);
            if (logLevel == LogLevel.None)
            {
                return;
            }

            provider.Write(provider._clock(), logLevel, category, formatter(state, exception), exception);
        }
    }
}
