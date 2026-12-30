namespace MotorDArranque.Tui.Cancellation;

/// <summary>
/// Owns the cancellation scopes of the TUI's long-running operations and turns the operator's interrupt
/// gestures (Ctrl+C anywhere, or "q" while an operation runs) into cancellation of the active operation or
/// the active prompt.
/// </summary>
/// <remarks>
/// <para>
/// Two kinds of scope share this one router:
/// <list type="bullet">
/// <item><description>
/// An <see cref="OperationScope"/> is opened by a long operation (inventory load, catalog search, package
/// batch, export/import, startup checks) around the blocking call. While one is open, Ctrl+C (and the "q"
/// key) cancels that operation only.
/// </description></item>
/// <item><description>
/// A <see cref="PromptScope"/> is opened by <c>UiPrompt</c> while a prompt owns the console. With no
/// operation running, Ctrl+C behaves like Esc / back to the previous menu: a list prompt is cancelled with
/// an injected Esc key, a text/confirm prompt through its cancellation token. Typing "q" in a prompt is
/// ordinary text — the key watcher only runs for an operation.
/// </description></item>
/// </list>
/// </para>
/// <para>
/// Scopes nest: <see cref="Begin"/> pushes a scope onto a stack and <see cref="CancelActive"/> cancels the
/// innermost one; disposing a scope removes exactly that instance, so a stale interrupt can never cancel a
/// finished operation or a prompt that already returned.
/// </para>
/// </remarks>
public sealed class OperationCanceller
{
    /// <summary>Hint appended to live progress/status text while an operation can be cancelled.</summary>
    public const string CancelHint = "q / Ctrl+C cancela";

    private readonly ICancelKeyProbe _keyProbe;
    private readonly IConsoleInterruptSource _interruptSource;
    private readonly IConsoleInputInjector _inputInjector;
    private readonly TimeSpan _pollInterval;
    private readonly object _gate = new();
    private readonly List<OperationScope> _active = [];
    private readonly List<PromptScope> _prompts = [];

    /// <summary>
    /// Creates the canceller over the console abstractions.
    /// </summary>
    /// <param name="keyProbe">Probe for the "q" cancel key (production: <see cref="ConsoleCancelKeyProbe"/>).</param>
    /// <param name="interruptSource">Source of Ctrl+C interrupts (production: <see cref="ConsoleInterruptSource"/>).</param>
    /// <param name="inputInjector">
    /// Injector that synthesises the Esc cancel gesture for the active list prompt
    /// (production: <see cref="WindowsConsoleInputInjector"/>).
    /// </param>
    /// <param name="pollInterval">How often the "q" key is probed while an operation runs (default 50 ms).</param>
    public OperationCanceller(
        ICancelKeyProbe keyProbe,
        IConsoleInterruptSource interruptSource,
        IConsoleInputInjector inputInjector,
        TimeSpan? pollInterval = null)
    {
        _keyProbe = keyProbe ?? throw new ArgumentNullException(nameof(keyProbe));
        _interruptSource = interruptSource ?? throw new ArgumentNullException(nameof(interruptSource));
        _inputInjector = inputInjector ?? throw new ArgumentNullException(nameof(inputInjector));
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
    /// Opens a prompt scope so Ctrl+C at idle cancels the prompt the same way Esc / back would, using the
    /// gesture <paramref name="mode"/> selects for that prompt type. Dispose it when the prompt returns.
    /// </summary>
    public PromptScope BeginPrompt(PromptCancelMode mode, CancellationToken cancellationToken = default)
    {
        var scope = new PromptScope(this, mode, () => _inputInjector.TryInjectCancel(), cancellationToken);
        lock (_gate)
        {
            _prompts.Add(scope);
        }

        return scope;
    }

    /// <summary>
    /// Cancels the innermost active operation, if any. Returns <c>true</c> when an operation was cancelled
    /// and <c>false</c> when no operation is running (at idle the interrupt belongs to the prompt instead).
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
    /// Cancels the prompt currently waiting on the operator, if any: the idle Ctrl+C gesture, equivalent to
    /// Esc / back to the previous menu. Returns <c>true</c> when a prompt was cancelled.
    /// </summary>
    public bool CancelPrompt()
    {
        PromptScope? scope;
        lock (_gate)
        {
            scope = _prompts.Count == 0 ? null : _prompts[^1];
        }

        return scope is not null && scope.Cancel();
    }

    /// <summary>
    /// Wires Ctrl+C to the interrupt router for the lifetime of the returned subscription: an active
    /// operation is cancelled, otherwise the active prompt is cancelled like Esc, otherwise nothing happens.
    /// Ctrl+C is always swallowed by the console source, so the process never terminates through it.
    /// </summary>
    public IDisposable AttachToConsole() => _interruptSource.Subscribe(OnInterrupt);

    internal void Remove(OperationScope scope)
    {
        lock (_gate)
        {
            _active.Remove(scope);
        }
    }

    internal void Remove(PromptScope scope)
    {
        lock (_gate)
        {
            _prompts.Remove(scope);
        }
    }

    private void OnInterrupt()
    {
        // An operation owns the console while a scope is open: Ctrl+C cancels that operation only.
        if (CancelActive())
        {
            return;
        }

        // Idle in a prompt: Ctrl+C is the Esc / back gesture, never an exit.
        CancelPrompt();
    }
}
