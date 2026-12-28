using Microsoft.Extensions.Logging;

namespace MotorDArranque.Tui.Utils;

/// <summary>
/// Pairs "log to the file at the right level" with "show the matching Spectre panel".
/// </summary>
/// <remarks>
/// Each method maps to exactly one level and one panel. The old helpers rendered the error panel from
/// <c>MyLogInfo</c>, so every message — including plain information — was shown as an error.
/// </remarks>
public static class LoggerExtensions
{
    /// <summary>Logs at <see cref="LogLevel.Information"/> and shows the info panel.</summary>
    public static void WriteInfo(this ILogger logger, string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        logger.LogInformation("{Message}", message);
        Panels.Info(message);
    }

    /// <summary>Logs at <see cref="LogLevel.Warning"/> and shows the warning panel.</summary>
    public static void WriteWarning(this ILogger logger, string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        logger.LogWarning("{Message}", message);
        Panels.Warning(message);
    }

    /// <summary>Logs at <see cref="LogLevel.Error"/> and shows the error panel.</summary>
    public static void WriteError(this ILogger logger, string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        logger.LogError("{Message}", message);
        Panels.Error(message);
    }
}
