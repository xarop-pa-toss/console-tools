namespace MotorDArranque.Core.Results;

/// <summary>
/// Structured description of a failed domain operation.
/// </summary>
public sealed record OperationError
{
    /// <summary>Failure classification.</summary>
    public OperationErrorCode Code { get; init; } = OperationErrorCode.Unknown;

    /// <summary>Human-readable, non-localized description of the failure (English, no UI markup).</summary>
    public string Message { get; init; } = string.Empty;

    /// <summary>Optional technical detail (raw exit code, stderr excerpt, file path). Never used for control flow.</summary>
    public string? Detail { get; init; }

    public override string ToString()
        => Detail is null || Detail.Length == 0 ? $"{Code}: {Message}" : $"{Code}: {Message} ({Detail})";
}
