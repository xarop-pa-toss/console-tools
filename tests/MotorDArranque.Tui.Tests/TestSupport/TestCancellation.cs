using MotorDArranque.Tui.Cancellation;

namespace MotorDArranque.Tui.Tests.TestSupport;

/// <summary>
/// Test double for the Ctrl+C source: records subscriptions and lets the test raise the interrupt the way
/// the console would, without touching <see cref="Console"/>.
/// </summary>
internal sealed class ManualInterruptSource : IConsoleInterruptSource
{
    private readonly List<Action> _handlers = [];
    private int _subscriptions;

    public int Subscriptions => Volatile.Read(ref _subscriptions);

    public int ActiveHandlers
    {
        get
        {
            lock (_handlers)
            {
                return _handlers.Count;
            }
        }
    }

    public IDisposable Subscribe(Action onInterrupt)
    {
        ArgumentNullException.ThrowIfNull(onInterrupt);

        Interlocked.Increment(ref _subscriptions);
        lock (_handlers)
        {
            _handlers.Add(onInterrupt);
        }

        return new Subscription(this, onInterrupt);
    }

    /// <summary>Raises the interrupt for every live subscriber, like Ctrl+C does.</summary>
    public void Raise()
    {
        Action[] handlers;
        lock (_handlers)
        {
            handlers = _handlers.ToArray();
        }

        foreach (Action handler in handlers)
        {
            handler();
        }
    }

    private sealed class Subscription(ManualInterruptSource owner, Action handler) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                owner.Remove(handler);
            }
        }
    }

    private void Remove(Action handler)
    {
        lock (_handlers)
        {
            _handlers.Remove(handler);
        }
    }
}

/// <summary>
/// Test double for the Esc input injector: records how often Ctrl+C at idle asked for the Esc cancel
/// gesture, without writing to any real console.
/// </summary>
internal sealed class RecordingInputInjector : IConsoleInputInjector
{
    private int _injections;

    /// <summary>How many times the cancel gesture was injected.</summary>
    public int Injections => Volatile.Read(ref _injections);

    /// <summary>What <see cref="TryInjectCancel"/> reports (default: the key was written).</summary>
    public bool Succeeds { get; init; } = true;

    /// <inheritdoc />
    public bool TryInjectCancel()
    {
        Interlocked.Increment(ref _injections);
        return Succeeds;
    }
}

/// <summary>Factory helpers so each test builds an <see cref="OperationCanceller"/> over fake console seams.</summary>
internal static class TestCanceller
{
    /// <summary>A canceller whose interrupt source never fires (the "no operator interrupt" baseline).</summary>
    public static OperationCanceller Quiet() => new(new ManualInterruptSource(), new RecordingInputInjector());

    /// <summary>A canceller over the given interrupt source and input injector.</summary>
    public static OperationCanceller With(
        IConsoleInterruptSource? interrupts = null,
        IConsoleInputInjector? injector = null)
        => new(interrupts ?? new ManualInterruptSource(), injector ?? new RecordingInputInjector());
}
