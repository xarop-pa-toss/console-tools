namespace MotorDArranque.Core.Processes;

/// <summary>
/// Outcome of a child process run. A non-zero exit code is reported here, never thrown.
/// </summary>
public sealed record ProcessRunResult
{
    /// <summary>False when the process could not be started at all (for example executable not found).</summary>
    public bool Started { get; init; }

    /// <summary>Reason the process could not be started; non-null only when <see cref="Started"/> is false.</summary>
    public string? StartFailureMessage { get; init; }

    /// <summary>Exit code reported by the process. Only meaningful when <see cref="Started"/> is true. Zero on success.</summary>
    public int ExitCode { get; init; }

    /// <summary>Complete captured standard output.</summary>
    public string StandardOutput { get; init; } = string.Empty;

    /// <summary>Complete captured standard error.</summary>
    public string StandardError { get; init; } = string.Empty;

    /// <summary>True when the process tree was killed because the request timeout elapsed.</summary>
    public bool TimedOut { get; init; }

    /// <summary>True when the process tree was killed because the caller's cancellation token was cancelled.</summary>
    public bool Cancelled { get; init; }

    /// <summary>True only when the process started, exited with code 0, and was neither cancelled nor timed out.</summary>
    public bool Succeeded => Started && ExitCode == 0 && !TimedOut && !Cancelled;
}
