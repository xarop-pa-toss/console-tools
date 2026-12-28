namespace MotorDArranque.Core.Processes;

/// <summary>
/// Runs a short-lived child process and returns its captured output. Implementations must read stdout and
/// stderr concurrently, must not throw on non-zero exit codes, and must kill the process tree on timeout or
/// cancellation, reporting those conditions through <see cref="ProcessRunResult"/> instead of throwing.
/// </summary>
public interface IProcessRunner
{
    /// <summary>Runs the requested process to completion (or timeout/cancellation).</summary>
    Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken = default);
}
