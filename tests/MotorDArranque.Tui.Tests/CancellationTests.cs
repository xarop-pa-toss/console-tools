using MotorDArranque.Tui.Cancellation;
using MotorDArranque.Tui.Tests.TestSupport;

namespace MotorDArranque.Tui.Tests;

/// <summary>
/// Covers the Ctrl+C trigger logic without a real console: the interrupt source is faked and the tests
/// assert that only the operation scope that is open gets cancelled. Ctrl+C is the only cancel gesture —
/// the old "q" key path was removed.
/// </summary>
public class OperationCancellerTests
{
    [Fact]
    public void CancelActive_CancelsTheActiveScopeToken()
    {
        OperationCanceller canceller = TestCanceller.Quiet();
        using OperationScope scope = canceller.Begin();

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
    public void CallerCancellation_PropagatesToTheScopeToken()
    {
        OperationCanceller canceller = TestCanceller.Quiet();
        using var caller = new CancellationTokenSource();
        using OperationScope scope = canceller.Begin(caller.Token);

        Assert.False(scope.Token.IsCancellationRequested);

        caller.Cancel();

        Assert.True(scope.Token.IsCancellationRequested);
    }

    [Fact]
    public void NestedScopes_CancelOnlyTheInnermost_AndDisposingItRestoresTheOuter()
    {
        OperationCanceller canceller = TestCanceller.Quiet();
        using OperationScope outer = canceller.Begin();
        OperationScope inner = canceller.Begin();

        Assert.True(canceller.CancelActive());
        Assert.True(inner.Token.IsCancellationRequested);
        Assert.False(outer.Token.IsCancellationRequested);

        inner.Dispose();

        Assert.True(canceller.CancelActive());
        Assert.True(outer.Token.IsCancellationRequested);
    }

    [Fact]
    public void CtrlC_CancelsTheActiveScope_AndIsANoOpAtIdle()
    {
        var interrupts = new ManualInterruptSource();
        OperationCanceller canceller = TestCanceller.With(interrupts);
        using IDisposable subscription = canceller.AttachToConsole();

        // Idle: Ctrl+C is swallowed by the console source and cancels nothing.
        interrupts.Raise();

        using OperationScope scope = canceller.Begin();
        interrupts.Raise();

        Assert.True(scope.Token.IsCancellationRequested);
    }

    [Fact]
    public void AttachToConsole_Dispose_UnsubscribesTheInterruptHandler()
    {
        var interrupts = new ManualInterruptSource();
        OperationCanceller canceller = TestCanceller.With(interrupts);
        IDisposable subscription = canceller.AttachToConsole();

        Assert.Equal(1, interrupts.Subscriptions);
        Assert.Equal(1, interrupts.ActiveHandlers);

        using OperationScope scope = canceller.Begin();
        subscription.Dispose();
        interrupts.Raise();

        Assert.False(scope.Token.IsCancellationRequested);
        Assert.Equal(0, interrupts.ActiveHandlers);
    }

    [Fact]
    public void WithHint_AppendsTheCancelHintToTheLiveText()
    {
        Assert.Equal("A instalar... · Ctrl+C cancela", OperationCanceller.WithHint("A instalar..."));
    }

    [Fact]
    public void CancelHint_NamesOnlyCtrlC_AndNeverTheRemovedQKey()
    {
        Assert.Equal("Ctrl+C cancela", OperationCanceller.CancelHint);
        Assert.DoesNotContain("q", OperationCanceller.CancelHint, StringComparison.OrdinalIgnoreCase);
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
        OperationCanceller canceller = TestCanceller.With(interrupts, injector);
        using IDisposable subscription = canceller.AttachToConsole();
        using PromptScope scope = canceller.BeginPrompt(PromptCancelMode.EscapeKey);

        interrupts.Raise();

        Assert.Equal(1, injector.Injections);
        Assert.True(scope.CancelledByInterrupt);
    }

    [Fact]
    public void CtrlC_WhileAnOperationRuns_CancelsTheOperationAndDoesNotTouchTheConsole()
    {
        var interrupts = new ManualInterruptSource();
        var injector = new RecordingInputInjector();
        OperationCanceller canceller = TestCanceller.With(interrupts, injector);
        using IDisposable subscription = canceller.AttachToConsole();
        using OperationScope scope = canceller.Begin();

        interrupts.Raise();

        Assert.True(scope.Token.IsCancellationRequested);
        Assert.Equal(0, injector.Injections);
    }

    [Fact]
    public void CtrlC_OnATextPrompt_CancelsThePromptTokenInsteadOfInjectingEsc()
    {
        var interrupts = new ManualInterruptSource();
        var injector = new RecordingInputInjector();
        OperationCanceller canceller = TestCanceller.With(interrupts, injector);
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
        OperationCanceller canceller = TestCanceller.With(interrupts, injector);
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
        OperationCanceller canceller = TestCanceller.With(interrupts, injector);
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
        OperationCanceller canceller = TestCanceller.With(interrupts, injector);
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
