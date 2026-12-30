namespace MotorDArranque.Tui.Cancellation;

/// <summary>
/// How a prompt is cancelled when the operator presses Ctrl+C while it owns the console (no operation is
/// running): the idle Ctrl+C gesture means Esc / back to the previous step.
/// </summary>
public enum PromptCancelMode
{
    /// <summary>
    /// The prompt handles Esc natively (Spectre's <c>SelectionPrompt</c> / <c>MultiSelectionPrompt</c> wired
    /// with a cancel result): the cancel gesture is an Esc key injected into the console input buffer, so the
    /// prompt takes its own cancel/back result and runs its render/cursor cleanup.
    /// </summary>
    EscapeKey,

    /// <summary>
    /// The prompt has no Esc handling (Spectre 0.57's <c>TextPrompt</c> / <c>ConfirmationPrompt</c> ignore
    /// Escape): the cancel gesture cancels <see cref="PromptScope.Token"/>, the prompt stops waiting on the
    /// console and throws <see cref="OperationCanceledException"/>, and the caller maps that to back/cancel.
    /// </summary>
    Cancellation,
}

/// <summary>
/// The lifetime of one prompt waiting on the operator: <see cref="OperationCanceller"/> cancels it when
/// Ctrl+C arrives while no operation is running — the "Esc / back to the previous menu" gesture.
/// </summary>
/// <remarks>
/// Dispose the scope when the prompt returns, so a stale Ctrl+C can never cancel the next prompt. A prompt
/// is cancelled at most once, and only while the scope is open.
/// </remarks>
public sealed class PromptScope : IDisposable
{
    private readonly OperationCanceller _owner;
    private readonly PromptCancelMode _mode;
    private readonly Func<bool> _injectEscape;
    private readonly CancellationTokenSource? _source;
    private int _ended;
    private int _cancelled;

    internal PromptScope(
        OperationCanceller owner,
        PromptCancelMode mode,
        Func<bool> injectEscape,
        CancellationToken cancellationToken)
    {
        _owner = owner;
        _mode = mode;
        _injectEscape = injectEscape;
        if (mode == PromptCancelMode.Cancellation)
        {
            _source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            Token = _source.Token;
        }
        else
        {
            Token = cancellationToken;
        }
    }

    /// <summary>
    /// Token the prompt must observe: a copy linked to the caller's token in
    /// <see cref="PromptCancelMode.Cancellation"/> mode (cancelled by Ctrl+C), the caller's token untouched in
    /// <see cref="PromptCancelMode.EscapeKey"/> mode (there the injected Esc is the cancel gesture).
    /// </summary>
    public CancellationToken Token { get; }

    /// <summary>True when the operator's Ctrl+C — not the caller's token — cancelled this prompt.</summary>
    public bool CancelledByInterrupt => Volatile.Read(ref _cancelled) != 0;

    /// <summary>
    /// Delivers the cancel gesture to this prompt (inject Esc, or cancel <see cref="Token"/>). Returns
    /// <c>true</c> when a running prompt was cancelled; <c>false</c> once the scope ended or was already
    /// cancelled.
    /// </summary>
    internal bool Cancel()
    {
        if (Volatile.Read(ref _ended) != 0)
        {
            return false;
        }

        if (Interlocked.Exchange(ref _cancelled, 1) != 0)
        {
            return false;
        }

        if (_mode == PromptCancelMode.EscapeKey)
        {
            return _injectEscape();
        }

        try
        {
            _source!.Cancel();
            return true;
        }
        catch (ObjectDisposedException)
        {
            // The prompt ended while the interrupt was being delivered.
            return false;
        }
        catch (AggregateException)
        {
            // The token is cancelled even when a callback failed; a throwing callback must not escape the
            // console interrupt handler (that would tear the process down on Ctrl+C).
            return true;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _ended, 1) != 0)
        {
            return;
        }

        _owner.Remove(this);
        _source?.Dispose();
    }
}
