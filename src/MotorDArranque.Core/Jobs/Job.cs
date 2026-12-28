namespace MotorDArranque.Core.Jobs;

/// <summary>
/// A unit of work dispatched to an agent: an operation request plus its lifecycle state.
/// Model only; the job state machine lives in the agent runtime (Phase 2).
/// </summary>
public sealed record Job
{
    /// <summary>Unique job identifier assigned when the job is created.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Operation requested.</summary>
    public OperationRequest Request { get; init; } = new();

    /// <summary>Current lifecycle state.</summary>
    public JobStatus Status { get; init; } = JobStatus.Queued;

    /// <summary>UTC instant at which the job was created.</summary>
    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>UTC instant at which execution started; <c>null</c> while queued.</summary>
    public DateTimeOffset? StartedAt { get; init; }

    /// <summary>UTC instant at which the job reached a terminal state; <c>null</c> while queued or running.</summary>
    public DateTimeOffset? CompletedAt { get; init; }

    /// <summary>Terminal outcome; <c>null</c> while queued or running.</summary>
    public JobResult? Result { get; init; }
}
