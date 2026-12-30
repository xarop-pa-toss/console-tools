using MotorDArranque.Tui.Cancellation;

namespace MotorDArranque.Tui.Tests.TestSupport;

/// <summary>
/// Key probe driven by a test: returns the scripted answers (false once exhausted) and counts how often
/// the watcher polled it, so tests can prove the watcher stops when the operation ends.
/// </summary>
internal sealed class ScriptedCancelKeyProbe(params bool[] answers) : ICancelKeyProbe
{
    private readonly Queue<bool> _answers = new(answers);
    private readonly object _gate = new();
    private int _calls;

    public int Calls
    {
        get
        {
            lock (_gate)
            {
                return _calls;
            }
        }
    }

    public bool TryConsumeCancelKey()
    {
        lock (_gate)
        {
            _calls++;
            return _answers.Count > 0 && _answers.Dequeue();
        }
    }
}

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
    private static readonly TimeSpan FastPoll = TimeSpan.FromMilliseconds(5);

    /// <summary>A canceller that never sees a key press (the "no operator interrupt" baseline for flow tests).</summary>
    public static OperationCanceller Quiet() => new(new ScriptedCancelKeyProbe(), new ManualInterruptSource(), new RecordingInputInjector(), FastPoll);

    /// <summary>A canceller over the given key-probe answers, interrupt source and input injector.</summary>
    public static OperationCanceller WithProbe(
        ICancelKeyProbe probe,
        IConsoleInterruptSource? interrupts = null,
        IConsoleInputInjector? injector = null)
        => new(probe, interrupts ?? new ManualInterruptSource(), injector ?? new RecordingInputInjector(), FastPoll);
}
