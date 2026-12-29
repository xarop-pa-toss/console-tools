namespace MotorDArranque.Tui.Presentation;

/// <summary>
/// Outcome of one package batch run: the per-item outcomes produced so far, how many packages were
/// requested and whether the batch was cancelled before it finished.
/// </summary>
/// <remarks>
/// Cancellation is not a per-package failure and not a success claim: the packages that already completed
/// keep their outcomes in <see cref="Outcomes"/>, the interrupted package and the ones never started have
/// no outcome at all, and <see cref="Cancelled"/> records why the batch stopped early.
/// </remarks>
public sealed record PackageBatchResult
{
    /// <summary>Outcomes of the packages that completed, in request order.</summary>
    public IReadOnlyList<ItemOutcome> Outcomes { get; init; } = Array.Empty<ItemOutcome>();

    /// <summary>How many packages the batch was asked to process.</summary>
    public int Requested { get; init; }

    /// <summary>True when the operator cancelled the batch before every requested package completed.</summary>
    public bool Cancelled { get; init; }

    /// <summary>An empty batch: nothing requested, nothing cancelled.</summary>
    public static PackageBatchResult Empty { get; } = new();
}
