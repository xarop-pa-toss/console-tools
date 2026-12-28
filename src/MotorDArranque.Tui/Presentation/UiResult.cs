namespace MotorDArranque.Tui.Presentation;

/// <summary>
/// Outcome of one package-level software operation, rendered per item so the operator can see which
/// package succeeded and which failed (and why).
/// </summary>
public sealed record ItemOutcome
{
    /// <summary>Package identifier the outcome belongs to.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>True when the operation completed successfully.</summary>
    public bool Succeeded { get; init; }

    /// <summary>Plain-text detail: the provider message or the Core failure description. Never markup.</summary>
    public string? Detail { get; init; }
}

/// <summary>
/// Outcome of one menu flow: plain-text messages that <see cref="MenuHandler"/> renders once, at the
/// matching level and in the matching panel. Screens return a result instead of printing their own
/// outcome, which is what keeps a result from being handled twice.
/// </summary>
public sealed record UiResult
{
    /// <summary>True when the flow completed successfully.</summary>
    public bool Succeeded { get; init; } = true;

    /// <summary>Information message; <c>null</c> when there is none.</summary>
    public string? Information { get; init; }

    /// <summary>Warning message; <c>null</c> when there is none.</summary>
    public string? Warning { get; init; }

    /// <summary>Error message; <c>null</c> when there is none.</summary>
    public string? Error { get; init; }

    /// <summary>Per-item outcomes of a package operation; empty when the flow had none.</summary>
    public IReadOnlyList<ItemOutcome> ItemOutcomes { get; init; } = Array.Empty<ItemOutcome>();

    /// <summary>True when the operator must acknowledge the result before the screen is cleared.</summary>
    public bool Pause { get; init; } = true;

    /// <summary>A successful result carrying an optional information message.</summary>
    public static UiResult Ok(string? information = null, string? warning = null)
        => new() { Information = information, Warning = warning };

    /// <summary>A failed result carrying the error message (and optional information/warning).</summary>
    public static UiResult Failure(string error, string? information = null, string? warning = null)
        => new() { Succeeded = false, Error = error, Information = information, Warning = warning };

    /// <summary>Nothing to show and nothing to acknowledge (back/cancel with no work done).</summary>
    public static UiResult Nothing() => new() { Pause = false };
}
