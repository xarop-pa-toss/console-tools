namespace MotorDArranque.Tui.Cancellation;

/// <summary>
/// The cancellation lifetime of one long TUI operation: its <see cref="Token"/> is linked to the caller's
/// token and is cancelled when the operator presses Ctrl+C or "q" while the scope is open.
/// </summary>
/// <remarks>
/// Opening the scope starts the "q" key watcher; disposing it stops the watcher (awaited on the async
/// dispose path) and detaches the scope from the <see cref="OperationCanceller"/>, so a later interrupt can
/// never cancel a finished operation. Use <c>await using</c> so the watcher task is fully stopped before
/// the operation returns.
/// </remarks>
public sealed class OperationScope : IDisposable, IAsyncDisposable
{
    private readonly OperationCanceller _owner;
    private readonly CancellationTokenSource _source;
    private readonly CancelKeyWatcher _watcher;
    private int _ended;

    internal OperationScope(
        OperationCanceller owner,
        CancellationToken cancellationToken,
        ICancelKeyProbe keyProbe,
        TimeSpan pollInterval)
    {
        _owner = owner;
        _source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _watcher = new CancelKeyWatcher(keyProbe, pollInterval, () => Cancel());
        Token = _source.Token;
    }

    /// <summary>
    /// Token for the operation's Core calls: cancelled by the operator's interrupt (Ctrl+C / "q") or by
    /// the caller's own token.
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
        _watcher.Stop();
        _source.Dispose();
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _ended, 1) != 0)
        {
            return;
        }

        _owner.Remove(this);
        await _watcher.StopAsync().ConfigureAwait(false);
        _source.Dispose();
    }

    internal void Start() => _watcher.Start();
}
