namespace MotorDArranque.Tui.Cancellation;

/// <summary>
/// Owns the cancellation scopes of the TUI's long-running operations and turns the operator's interrupt
/// gesture (Ctrl+C anywhere) into cancellation of the active operation or the active prompt.
/// </summary>
/// <remarks>
/// <para>
/// Two kinds of scope share this one router:
/// <list type="bullet">
/// <item><description>
/// An <see cref="OperationScope"/> is opened by a long operation (inventory load, catalog search, package
/// batch, export/import, startup checks) around the blocking call. While one is open, Ctrl+C cancels that
/// operation only.
/// </description></item>
/// <item><description>
/// A <see cref="PromptScope"/> is opened by <c>UiPrompt</c> while a prompt owns the console. With no
/// operation running, Ctrl+C behaves like Esc / back to the previous menu: a list prompt is cancelled with
/// an injected Esc key, a text/confirm prompt through its cancellation token. Typing "q" in a prompt is
/// ordinary text — Ctrl+C is the only cancel gesture.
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
    public const string CancelHint = "Ctrl+C cancela";

    private readonly IConsoleInterruptSource _interruptSource;
    private readonly IConsoleInputInjector _inputInjector;
    private readonly object _gate = new();
    private readonly List<OperationScope> _active = [];
    private readonly List<PromptScope> _prompts = [];

    /// <summary>
    /// Creates the canceller over the console abstractions.
    /// </summary>
    /// <param name="interruptSource">Source of Ctrl+C interrupts (production: <see cref="ConsoleInterruptSource"/>).</param>
    /// <param name="inputInjector">
    /// Injector that synthesises the Esc cancel gesture for the active list prompt
    /// (production: <see cref="WindowsConsoleInputInjector"/>).
    /// </param>
    public OperationCanceller(
        IConsoleInterruptSource interruptSource,
        IConsoleInputInjector inputInjector)
    {
        _interruptSource = interruptSource ?? throw new ArgumentNullException(nameof(interruptSource));
        _inputInjector = inputInjector ?? throw new ArgumentNullException(nameof(inputInjector));
    }

    /// <summary>Formats live progress/status text with the cancel hint appended: <c>text · Ctrl+C cancela</c>.</summary>
    public static string WithHint(string text) => $"{text} · {CancelHint}";

    /// <summary>
    /// Opens a cancellation scope for one operation, linked to <paramref name="cancellationToken"/> and to
    /// the operator's Ctrl+C interrupt. Dispose the scope when the operation ends (<c>using</c>).
    /// </summary>
    public OperationScope Begin(CancellationToken cancellationToken = default)
    {
        var scope = new OperationScope(this, cancellationToken);
        lock (_gate)
        {
            _active.Add(scope);
        }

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
