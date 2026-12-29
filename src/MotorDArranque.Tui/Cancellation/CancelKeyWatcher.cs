namespace MotorDArranque.Tui.Cancellation;

/// <summary>
/// Polls an <see cref="ICancelKeyProbe"/> on a background loop while an operation is active and invokes
/// the cancel callback once when the "q" key is detected.
/// </summary>
/// <remarks>
/// The loop runs on the thread pool and stops deterministically: the owning <see cref="OperationScope"/>
/// cancels the loop token and awaits it on dispose, so no task outlives the operation. After the cancel
/// callback fires the loop returns — one cancel key press cancels one operation.
/// </remarks>
internal sealed class CancelKeyWatcher
{
    private readonly ICancelKeyProbe _probe;
    private readonly TimeSpan _pollInterval;
    private readonly Action _onCancel;
    private readonly CancellationTokenSource _stop = new();
    private Task? _loop;

    public CancelKeyWatcher(ICancelKeyProbe probe, TimeSpan pollInterval, Action onCancel)
    {
        _probe = probe ?? throw new ArgumentNullException(nameof(probe));
        _pollInterval = pollInterval;
        _onCancel = onCancel ?? throw new ArgumentNullException(nameof(onCancel));
    }

    /// <summary>Starts the polling loop (idempotent: only the first call starts a loop).</summary>
    public void Start() => _loop ??= Task.Run(LoopAsync);

    /// <summary>Signals the loop to stop without awaiting it (used by the synchronous dispose path).</summary>
    public void Stop() => _stop.Cancel();

    /// <summary>Stops the loop and awaits its exit so the watcher is fully done when this completes.</summary>
    public async Task StopAsync()
    {
        _stop.Cancel();
        if (_loop is not null)
        {
            try
            {
                await _loop.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // The loop ends by cancellation; expected on stop.
            }
        }

        _stop.Dispose();
    }

    private async Task LoopAsync()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                if (_probe.TryConsumeCancelKey())
                {
                    _onCancel();
                    return;
                }

                await Task.Delay(_pollInterval, _stop.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Stop requested: the watcher ends quietly.
        }
    }
}
