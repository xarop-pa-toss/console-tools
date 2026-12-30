namespace MotorDArranque.Tui.Cancellation;

/// <summary>
/// The cancellation lifetime of one long TUI operation: its <see cref="Token"/> is linked to the caller's
/// token and is cancelled when the operator presses Ctrl+C while the scope is open.
/// </summary>
/// <remarks>
/// Disposing the scope detaches it from the <see cref="OperationCanceller"/> and disposes its token source,
/// so a later interrupt can never cancel a finished operation. Use <c>using</c> around the blocking call.
/// </remarks>
public sealed class OperationScope : IDisposable
{
    private readonly OperationCanceller _owner;
    private readonly CancellationTokenSource _source;
    private int _ended;

    internal OperationScope(
        OperationCanceller owner,
        CancellationToken cancellationToken)
    {
        _owner = owner;
        _source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Token = _source.Token;
    }

    /// <summary>
    /// Token for the operation's Core calls: cancelled by the operator's Ctrl+C or by the caller's own
    /// token.
    /// </summary>
    public CancellationToken Token { get; }

    /// <summary>Cancels the operation. Returns <c>false</c> once the scope has ended (nothing to cancel).</summary>
    public bool Cancel()
    {
        if (Volatile.Read(ref _ended) != 0)
        {
            return false;
        }

        try
        {
            _source.Cancel();
            return true;
        }
        catch (ObjectDisposedException)
        {
            // The operation ended while the interrupt was being delivered.
            return false;
        }
        catch (AggregateException)
        {
            // The token is cancelled even when a cancellation callback failed; a throwing callback must
            // not escape the console interrupt handler (that would tear the process down on Ctrl+C).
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
        _source.Dispose();
    }
}
