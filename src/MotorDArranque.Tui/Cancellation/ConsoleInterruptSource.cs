namespace MotorDArranque.Tui.Cancellation;

/// <summary>
/// Production <see cref="IConsoleInterruptSource"/>: wraps <see cref="Console.CancelKeyPress"/> and always
/// sets <c>e.Cancel = true</c>, so Ctrl+C cancels the active operation or the active prompt (Esc/back)
/// instead of terminating the application. The operator leaves through "Sair".
/// </summary>
public sealed class ConsoleInterruptSource : IConsoleInterruptSource
{
    /// <inheritdoc />
    public IDisposable Subscribe(Action onInterrupt)
    {
        ArgumentNullException.ThrowIfNull(onInterrupt);

        ConsoleCancelEventHandler handler = (_, args) =>
        {
            // Ctrl+C must never shut the program down: it only cancels the running operation, or — at idle —
            // cancels the prompt the operator is sitting in, like Esc. The app keeps running either way.
            args.Cancel = true;
            onInterrupt();
        };

        Console.CancelKeyPress += handler;
        return new Subscription(() => Console.CancelKeyPress -= handler);
    }

    private sealed class Subscription(Action unsubscribe) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                unsubscribe();
            }
        }
    }
}
