using MotorDArranque.Core.Results;

namespace MotorDArranque.Core.Jobs;

/// <summary>
/// Terminal outcome of a job. Built by the job layer (agent); Core only defines the shape.
/// </summary>
public sealed record JobResult
{
    /// <summary>Identifier of the job that produced this result.</summary>
    public string JobId { get; init; } = string.Empty;

    /// <summary>Terminal status: <see cref="JobStatus.Succeeded"/>, <see cref="JobStatus.Failed"/> or <see cref="JobStatus.Cancelled"/>.</summary>
    public JobStatus Status { get; init; }

    /// <summary>Failure details when <see cref="Status"/> is <see cref="JobStatus.Failed"/>; otherwise <c>null</c>.</summary>
    public OperationError? Error { get; init; }

    /// <summary>Optional short summary of what happened.</summary>
    public string? Summary { get; init; }

    /// <summary>UTC instant at which the job reached its terminal state.</summary>
    public DateTimeOffset CompletedAt { get; init; }
}
