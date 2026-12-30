using MotorDArranque.Tui.Cancellation;
using MotorDArranque.Tui.Tests.TestSupport;

namespace MotorDArranque.Tui.Tests;

/// <summary>
/// Covers the Ctrl+C / "q" trigger logic without a real console: the interrupt source is faked, the key
/// probe is scripted, and the tests assert that only the operation scope that is open gets cancelled.
/// </summary>
public class OperationCancellerTests
{
    [Fact]
    public async Task CancelActive_CancelsTheActiveScopeToken()
    {
        OperationCanceller canceller = TestCanceller.Quiet();
        await using OperationScope scope = canceller.Begin();

        bool cancelled = canceller.CancelActive();

        Assert.True(cancelled);
        Assert.True(scope.Token.IsCancellationRequested);
    }

    [Fact]
    public void CancelActive_AtIdle_ReturnsFalseAndCancelsNothing()
    {
        OperationCanceller canceller = TestCanceller.Quiet();

        Assert.False(canceller.CancelActive());
    }

    [Fact]
    public void CancelActive_AfterTheScopeEnded_DoesNotCancelTheFinishedOperation()
    {
        OperationCanceller canceller = TestCanceller.Quiet();
        OperationScope scope = canceller.Begin();
        scope.Dispose();

        Assert.False(canceller.CancelActive());
        Assert.False(scope.Token.IsCancellationRequested);
    }

    [Fact]
    public async Task CallerCancellation_PropagatesToTheScopeToken()
    {
        OperationCanceller canceller = TestCanceller.Quiet();
        using var caller = new CancellationTokenSource();
        await using OperationScope scope = canceller.Begin(caller.Token);

        Assert.False(scope.Token.IsCancellationRequested);

        caller.Cancel();

        Assert.True(scope.Token.IsCancellationRequested);
    }

    [Fact]
    public async Task NestedScopes_CancelOnlyTheInnermost_AndDisposingItRestoresTheOuter()
    {
        OperationCanceller canceller = TestCanceller.Quiet();
        await using OperationScope outer = canceller.Begin();
        OperationScope inner = canceller.Begin();

        Assert.True(canceller.CancelActive());
        Assert.True(inner.Token.IsCancellationRequested);
        Assert.False(outer.Token.IsCancellationRequested);

        inner.Dispose();

        Assert.True(canceller.CancelActive());
        Assert.True(outer.Token.IsCancellationRequested);
    }

    [Fact]
    public async Task CtrlC_CancelsTheActiveScope_AndIsANoOpAtIdle()
    {
        var interrupts = new ManualInterruptSource();
        OperationCanceller canceller = TestCanceller.WithProbe(new ScriptedCancelKeyProbe(), interrupts);
        using IDisposable subscription = canceller.AttachToConsole();

        // Idle: Ctrl+C is swallowed by the console source and cancels nothing.
        interrupts.Raise();

        await using OperationScope scope = canceller.Begin();
        interrupts.Raise();

        Assert.True(scope.Token.IsCancellationRequested);
    }

    [Fact]
    public async Task AttachToConsole_Dispose_UnsubscribesTheInterruptHandler()
    {
        var interrupts = new ManualInterruptSource();
        OperationCanceller canceller = TestCanceller.WithProbe(new ScriptedCancelKeyProbe(), interrupts);
        IDisposable subscription = canceller.AttachToConsole();

        Assert.Equal(1, interrupts.Subscriptions);
        Assert.Equal(1, interrupts.ActiveHandlers);

        await using OperationScope scope = canceller.Begin();
        subscription.Dispose();
        interrupts.Raise();

        Assert.False(scope.Token.IsCancellationRequested);
        Assert.Equal(0, interrupts.ActiveHandlers);
    }

    [Fact]
    public async Task QKey_WhileAScopeIsOpen_CancelsThatScope()
    {
        OperationCanceller canceller = TestCanceller.WithProbe(new ScriptedCancelKeyProbe(false, true));
        await using OperationScope scope = canceller.Begin();
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using CancellationTokenRegistration registration = scope.Token.Register(() => cancelled.TrySetResult());

        await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(scope.Token.IsCancellationRequested);
    }

    [Fact]
    public async Task QKey_IsNotProbedAfterTheScopeEnded()
    {
        var probe = new ScriptedCancelKeyProbe();
        OperationCanceller canceller = TestCanceller.WithProbe(probe);

        await using (OperationScope scope = canceller.Begin())
        {
            await WaitUntilAsync(() => probe.Calls > 0);
        }

        int callsAfterDispose = probe.Calls;
        await Task.Delay(60);
        Assert.Equal(callsAfterDispose, probe.Calls);
    }

    [Fact]
    public void WithHint_AppendsTheCancelHintToTheLiveText()
    {
        Assert.Equal("A instalar... · q / Ctrl+C cancela", OperationCanceller.WithHint("A instalar..."));
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "condition was not met in time");
            await Task.Delay(5);
        }
    }
}

/// <summary>
/// Covers the Ctrl+C routing between an active operation and an idle prompt: an operation is cancelled on
/// its scope, an idle list prompt gets the injected Esc cancel gesture, an idle text prompt gets its token
/// cancelled, and a stale interrupt never reaches a finished prompt.
/// </summary>
public class PromptCancelRoutingTests
{
    [Fact]
    public void CtrlC_AtIdle_InjectsTheEscCancelGestureIntoTheConsole()
    {
        var interrupts = new ManualInterruptSource();
        var injector = new RecordingInputInjector();
        OperationCanceller canceller = TestCanceller.WithProbe(new ScriptedCancelKeyProbe(), interrupts, injector);
        using IDisposable subscription = canceller.AttachToConsole();
        using PromptScope scope = canceller.BeginPrompt(PromptCancelMode.EscapeKey);

        interrupts.Raise();

        Assert.Equal(1, injector.Injections);
        Assert.True(scope.CancelledByInterrupt);
    }

    [Fact]
    public async Task CtrlC_WhileAnOperationRuns_CancelsTheOperationAndDoesNotTouchTheConsole()
    {
        var interrupts = new ManualInterruptSource();
        var injector = new RecordingInputInjector();
        OperationCanceller canceller = TestCanceller.WithProbe(new ScriptedCancelKeyProbe(), interrupts, injector);
        using IDisposable subscription = canceller.AttachToConsole();
        await using OperationScope scope = canceller.Begin();

        interrupts.Raise();

        Assert.True(scope.Token.IsCancellationRequested);
        Assert.Equal(0, injector.Injections);
    }

    [Fact]
    public void CtrlC_OnATextPrompt_CancelsThePromptTokenInsteadOfInjectingEsc()
    {
        var interrupts = new ManualInterruptSource();
        var injector = new RecordingInputInjector();
        OperationCanceller canceller = TestCanceller.WithProbe(new ScriptedCancelKeyProbe(), interrupts, injector);
        using IDisposable subscription = canceller.AttachToConsole();
        using PromptScope scope = canceller.BeginPrompt(PromptCancelMode.Cancellation);

        interrupts.Raise();

        Assert.True(scope.CancelledByInterrupt);
        Assert.True(scope.Token.IsCancellationRequested);
        Assert.Equal(0, injector.Injections);
    }

    [Fact]
    public void PromptScope_AfterDispose_IgnoresAStaleInterrupt()
    {
        var interrupts = new ManualInterruptSource();
        var injector = new RecordingInputInjector();
        OperationCanceller canceller = TestCanceller.WithProbe(new ScriptedCancelKeyProbe(), interrupts, injector);
        using IDisposable subscription = canceller.AttachToConsole();
        PromptScope scope = canceller.BeginPrompt(PromptCancelMode.Cancellation);

        scope.Dispose();
        interrupts.Raise();

        Assert.False(scope.CancelledByInterrupt);
        Assert.False(scope.Token.IsCancellationRequested);
        Assert.Equal(0, injector.Injections);
    }

    [Fact]
    public void PromptScope_CancelsOnlyOnce_SoARepeatedInterruptDoesNotInjectTwice()
    {
        var interrupts = new ManualInterruptSource();
        var injector = new RecordingInputInjector();
        OperationCanceller canceller = TestCanceller.WithProbe(new ScriptedCancelKeyProbe(), interrupts, injector);
        using IDisposable subscription = canceller.AttachToConsole();
        using PromptScope scope = canceller.BeginPrompt(PromptCancelMode.EscapeKey);

        interrupts.Raise();
        interrupts.Raise();

        Assert.Equal(1, injector.Injections);
    }

    [Fact]
    public void NestedPromptScopes_CancelOnlyTheInnermost()
    {
        var interrupts = new ManualInterruptSource();
        var injector = new RecordingInputInjector();
        OperationCanceller canceller = TestCanceller.WithProbe(new ScriptedCancelKeyProbe(), interrupts, injector);
        using IDisposable subscription = canceller.AttachToConsole();
        using PromptScope outer = canceller.BeginPrompt(PromptCancelMode.Cancellation);
        using PromptScope inner = canceller.BeginPrompt(PromptCancelMode.EscapeKey);

        interrupts.Raise();

        Assert.True(inner.CancelledByInterrupt);
        Assert.False(outer.Token.IsCancellationRequested);
        Assert.Equal(1, injector.Injections);
    }
}

/// <summary>Covers the production input injector's pure guard (no real console is touched).</summary>
public class WindowsConsoleInputInjectorTests
{
    [Theory]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    public void CanInject_OnlyOnWindowsWithANonRedirectedInput(bool isWindows, bool isInputRedirected, bool expected)
    {
        Assert.Equal(expected, WindowsConsoleInputInjector.CanInject(isWindows, isInputRedirected));
    }
}

/// <summary>Covers the production key probe's key classification (no real console involved).</summary>
public class ConsoleCancelKeyProbeTests
{
    [Theory]
    [InlineData(ConsoleKey.Q, false, false, false, true)]
    [InlineData(ConsoleKey.Q, true, false, false, true)]
    [InlineData(ConsoleKey.Q, false, false, true, false)]
    [InlineData(ConsoleKey.Q, false, true, false, false)]
    [InlineData(ConsoleKey.A, false, false, false, false)]
    [InlineData(ConsoleKey.Enter, false, false, false, false)]
    public void IsCancelKey_OnlyTheBareQKeyCancels(
        ConsoleKey key,
        bool shift,
        bool alt,
        bool control,
        bool expected)
    {
        var info = new ConsoleKeyInfo('q', key, shift, alt, control);

        Assert.Equal(expected, ConsoleCancelKeyProbe.IsCancelKey(info));
    }
}

/// <summary>Covers the polling watcher: one cancel per key press, and a deterministic stop.</summary>
public class CancelKeyWatcherTests
{
    [Fact]
    public async Task Watcher_InvokesTheCancelCallbackOnceForAPendingKey()
    {
        var probe = new ScriptedCancelKeyProbe(true);
        int cancelled = 0;
        var firstCancel = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var watcher = new CancelKeyWatcher(
            probe,
            TimeSpan.FromMilliseconds(5),
            () =>
            {
                Interlocked.Increment(ref cancelled);
                firstCancel.TrySetResult();
            });

        watcher.Start();
        await firstCancel.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await watcher.StopAsync();

        Assert.Equal(1, cancelled);
        Assert.Equal(1, probe.Calls);
    }

    [Fact]
    public async Task Watcher_StopAsync_EndsThePollingLoop()
    {
        var probe = new ScriptedCancelKeyProbe();
        var watcher = new CancelKeyWatcher(probe, TimeSpan.FromMilliseconds(5), () => { });

        watcher.Start();
        await WaitUntilAsync(() => probe.Calls > 0);
        await watcher.StopAsync();

        int callsAfterStop = probe.Calls;
        await Task.Delay(60);
        Assert.Equal(callsAfterStop, probe.Calls);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "condition was not met in time");
            await Task.Delay(5);
        }
    }
}
