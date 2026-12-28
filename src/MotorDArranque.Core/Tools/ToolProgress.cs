namespace MotorDArranque.Core.Tools;

/// <summary>
/// Progress notification emitted by tools through <see cref="IProgress{T}"/>. Domain libraries never write to
/// the console; presentation layers decide how to render progress.
/// </summary>
public sealed record ToolProgress
{
    /// <summary>Package or item the notification relates to; <c>null</c> for operation-wide notifications.</summary>
    public string? PackageId { get; init; }

    /// <summary>Short English description of the current step.</summary>
    public string Message { get; init; } = string.Empty;

    /// <summary>Number of completed work units, when countable.</summary>
    public int? Completed { get; init; }

    /// <summary>Total number of work units, when countable.</summary>
    public int? Total { get; init; }
}
