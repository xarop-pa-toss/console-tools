namespace MotorDArranque.Tui.Cancellation;

/// <summary>
/// Owns the cancellation scopes of the TUI's long-running operations and turns the operator's interrupt
/// gestures (Ctrl+C, or "q" while an operation runs) into cancellation of the active operation only.
/// </summary>
/// <remarks>
/// <para>
/// A scope is opened by the operation itself (inventory load, catalog search, package batch, export/import,
/// startup checks) around the blocking call and closed when it returns, so prompts — which own the console —
/// are never intercepted: typing "q" in a prompt is ordinary text. At idle (no scope active) Ctrl+C is
/// swallowed by <see cref="AttachToConsole"/> and does nothing; the operator leaves through "Sair".
/// </para>
/// <para>
/// Scopes nest: <see cref="Begin"/> pushes a scope onto a stack and <see cref="CancelActive"/> cancels the
/// innermost one; disposing a scope removes exactly that instance, so a stale interrupt can never cancel a
/// finished operation.
/// </para>
/// </remarks>
public sealed class OperationCanceller
{
    /// <summary>Hint appended to live progress/status text while an operation can be cancelled.</summary>
    public const string CancelHint = "q / Ctrl+C cancela";

    private readonly ICancelKeyProbe _keyProbe;
    private readonly IConsoleInterruptSource _interruptSource;
    private readonly TimeSpan _pollInterval;
    private readonly object _gate = new();
    private readonly List<OperationScope> _active = [];

    /// <summary>
    /// Creates the canceller over the console abstractions.
    /// </summary>
    /// <param name="keyProbe">Probe for the "q" cancel key (production: <see cref="ConsoleCancelKeyProbe"/>).</param>
    /// <param name="interruptSource">Source of Ctrl+C interrupts (production: <see cref="ConsoleInterruptSource"/>).</param>
    /// <param name="pollInterval">How often the "q" key is probed while an operation runs (default 50 ms).</param>
    public OperationCanceller(
        ICancelKeyProbe keyProbe,
        IConsoleInterruptSource interruptSource,
        TimeSpan? pollInterval = null)
    {
        _keyProbe = keyProbe ?? throw new ArgumentNullException(nameof(keyProbe));
        _interruptSource = interruptSource ?? throw new ArgumentNullException(nameof(interruptSource));
        _pollInterval = pollInterval ?? TimeSpan.FromMilliseconds(50);
        if (_pollInterval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(pollInterval), _pollInterval, "The poll interval must be positive.");
        }
    }

    /// <summary>Formats live progress/status text with the cancel hint appended: <c>text · q / Ctrl+C cancela</c>.</summary>
    public static string WithHint(string text) => $"{text} · {CancelHint}";

    /// <summary>
    /// Opens a cancellation scope for one operation, linked to <paramref name="cancellationToken"/> and to
    /// the operator's interrupts. Dispose the scope when the operation ends (preferably with <c>await using</c>).
    /// </summary>
    public OperationScope Begin(CancellationToken cancellationToken = default)
    {
        var scope = new OperationScope(this, cancellationToken, _keyProbe, _pollInterval);
        lock (_gate)
        {
            _active.Add(scope);
        }

        scope.Start();
        return scope;
    }

    /// <summary>
    /// Cancels the innermost active operation, if any. Returns <c>true</c> when an operation was cancelled
    /// and <c>false</c> at idle — Ctrl+C at idle must do nothing and the app keeps running.
    /// </summary>
    public bool CancelActive()
    {
        OperationScope? scope;
        lock (_gate)
        {
            scope = _active.Count == 0 ? null : _active[^1];
        }

        return scope is not null && scope.Cancel();
    }

    /// <summary>
    /// Wires Ctrl+C to <see cref="CancelActive"/> for the lifetime of the returned subscription. Ctrl+C is
    /// always swallowed by the console source, so the process never terminates through it.
    /// </summary>
    public IDisposable AttachToConsole() => _interruptSource.Subscribe(OnInterrupt);

    internal void Remove(OperationScope scope)
    {
        lock (_gate)
        {
            _active.Remove(scope);
        }
    }

    private void OnInterrupt() => CancelActive();
}
