using Microsoft.Extensions.Logging.Abstractions;
using MotorDArranque.Core.Software;
using MotorDArranque.Tui.Cancellation;
using MotorDArranque.Tui.Menus;
using MotorDArranque.Tui.Presentation;
using MotorDArranque.Tui.Tests.TestSupport;
using Spectre.Console;
using Spectre.Console.Testing;

namespace MotorDArranque.Tui.Tests;

/// <summary>
/// Covers the Ctrl+C-at-idle contract: while a prompt owns the console, Ctrl+C is Esc / back to the previous
/// step. The tests also pin down what Spectre 0.57 itself does with Esc per prompt type, because that is
/// what forces two different cancel mechanisms (injected Esc for list prompts, token for text/confirm).
/// </summary>
[Collection("AnsiConsole")]
public class PromptCancellationTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private static (CancellableTestInput Input, ManualInterruptSource Interrupts, OperationCanceller Canceller) ArrangeWithCancellableConsole(TestConsoleHost host)
    {
        var input = new CancellableTestInput();
        AnsiConsole.Console = new TestInputConsole(host.Console, input);
        var interrupts = new ManualInterruptSource();
        OperationCanceller canceller = TestCanceller.With(interrupts, new RecordingInputInjector());
        return (input, interrupts, canceller);
    }

    // ---------------------------------------------------------------- what Spectre does with Esc

    [Fact]
    public void TextPrompt_IgnoresEscape_SoCtrlCCannotRelyOnIt()
    {
        using var host = new TestConsoleHost();
        host.Console.Input.PushKey(ConsoleKey.Escape);
        host.Console.Input.PushTextWithEnter("git");

        string answer = host.Console.Prompt(new TextPrompt<string>("Pesquisar?").AllowEmpty());

        // Esc was ignored by Spectre's text-input loop: the typed text still arrived.
        Assert.Equal("git", answer);
    }

    [Fact]
    public void ConfirmationPrompt_IgnoresEscape_SoCtrlCCannotRelyOnIt()
    {
        using var host = new TestConsoleHost();
        host.Console.Input.PushKey(ConsoleKey.Escape);
        host.Console.Input.PushKey(ConsoleKey.Enter); // accept the default (yes)

        bool answer = host.Console.Prompt(new ConfirmationPrompt("Instalar?"));

        // Esc did not turn into "no": the default (yes) was accepted.
        Assert.True(answer);
    }

    [Fact]
    public async Task TextPrompt_HonoursItsCancellationToken_SoCtrlCCanCancelIt()
    {
        using var host = new TestConsoleHost();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => host.Console.PromptAsync(new TextPrompt<string>("Pesquisar?").AllowEmpty(), cts.Token));
    }

    [Fact]
    public async Task ConfirmationPrompt_HonoursItsCancellationToken_SoCtrlCCanCancelIt()
    {
        using var host = new TestConsoleHost();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => host.Console.PromptAsync(new ConfirmationPrompt("Instalar?"), cts.Token));
    }

    [Fact]
    public async Task SelectionPrompt_TokenCancellation_ThrowsInsteadOfTakingItsCancelResult()
    {
        // This is why list prompts are cancelled with an injected Esc rather than the token: the token abort
        // throws out of the list prompt (skipping its render-hook clear and cursor restore), while Esc takes
        // the prompt's own AddCancelResult path.
        using var host = new TestConsoleHost();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var prompt = new SelectionPrompt<int>().AddChoices(1, 2, 3).AddCancelResult(-1);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => host.Console.PromptAsync(prompt, cts.Token));
    }

    // ---------------------------------------------------------------- Ctrl+C on a text prompt

    [Fact]
    public async Task TextPrompt_CtrlC_CancelsThePromptAndReturnsTheEmptyBackAnswer()
    {
        using var host = new TestConsoleHost();
        (CancellableTestInput input, ManualInterruptSource interrupts, OperationCanceller canceller) =
            ArrangeWithCancellableConsole(host);
        using IDisposable subscription = canceller.AttachToConsole();

        Task<string> prompt = UiPrompt.TextAsync(canceller, new TextPrompt<string>("Pesquisar?").AllowEmpty());
        await input.Waiting.WaitAsync(Timeout);
        interrupts.Raise();

        Assert.Equal(string.Empty, await prompt.WaitAsync(Timeout));
    }

    [Fact]
    public async Task TextPromptOrCancelled_CtrlC_ReturnsNull()
    {
        using var host = new TestConsoleHost();
        (CancellableTestInput input, ManualInterruptSource interrupts, OperationCanceller canceller) =
            ArrangeWithCancellableConsole(host);
        using IDisposable subscription = canceller.AttachToConsole();

        Task<string?> prompt = UiPrompt.TextOrCancelledAsync(
            canceller,
            new TextPrompt<string>("Pesquisar?").AllowEmpty());
        await input.Waiting.WaitAsync(Timeout);
        interrupts.Raise();

        Assert.Null(await prompt.WaitAsync(Timeout));
    }

    [Fact]
    public async Task TextPromptOrCancelled_EmptyAnswer_ReturnsEmptyStringNotEmptyNull()
    {
        using var host = new TestConsoleHost();
        host.Console.Input.PushKey(ConsoleKey.Enter);

        string? answer = await UiPrompt.TextOrCancelledAsync(
            TestCanceller.Quiet(),
            new TextPrompt<string>("Pesquisar?").AllowEmpty());

        Assert.Equal(string.Empty, answer);
    }

    [Fact]
    public async Task ConfirmPrompt_CtrlC_ReturnsNullSoTheCallerNeverMistakesItForYes()
    {
        using var host = new TestConsoleHost();
        (CancellableTestInput input, ManualInterruptSource interrupts, OperationCanceller canceller) =
            ArrangeWithCancellableConsole(host);
        using IDisposable subscription = canceller.AttachToConsole();

        Task<bool?> prompt = UiPrompt.ConfirmOrCancelledAsync(canceller, "Instalar?");
        await input.Waiting.WaitAsync(Timeout);
        interrupts.Raise();

        Assert.Null(await prompt.WaitAsync(Timeout));
    }

    [Fact]
    public async Task ConfirmAsync_CtrlC_MeansNo()
    {
        using var host = new TestConsoleHost();
        (CancellableTestInput input, ManualInterruptSource interrupts, OperationCanceller canceller) =
            ArrangeWithCancellableConsole(host);
        using IDisposable subscription = canceller.AttachToConsole();

        Task<bool> prompt = UiPrompt.ConfirmAsync(canceller, "Instalar?");
        await input.Waiting.WaitAsync(Timeout);
        interrupts.Raise();

        Assert.False(await prompt.WaitAsync(Timeout));
    }

    [Fact]
    public async Task TextPrompt_TypingQ_IsOrdinaryText_AndDoesNotCancelThePrompt()
    {
        using var host = new TestConsoleHost();
        (CancellableTestInput input, ManualInterruptSource interrupts, OperationCanceller canceller) =
            ArrangeWithCancellableConsole(host);
        using IDisposable subscription = canceller.AttachToConsole();

        Task<string> prompt = UiPrompt.TextAsync(canceller, new TextPrompt<string>("Pesquisar?").AllowEmpty());
        await input.Waiting.WaitAsync(Timeout);
        input.PushText("q");
        input.PushKey(ConsoleKey.Enter);

        // "q" is plain text: nothing intercepts it as a cancel key anymore; only Ctrl+C cancels.
        Assert.Equal("q", await prompt.WaitAsync(Timeout));
        _ = interrupts;
    }

    [Fact]
    public async Task TextPrompt_CallerCancellation_StillPropagatesInsteadOfTurningIntoBack()
    {
        using var host = new TestConsoleHost();
        (CancellableTestInput input, ManualInterruptSource _, OperationCanceller canceller) =
            ArrangeWithCancellableConsole(host);
        using var caller = new CancellationTokenSource();

        Task<string> prompt = UiPrompt.TextAsync(
            canceller,
            new TextPrompt<string>("Pesquisar?").AllowEmpty(),
            caller.Token);
        await input.Waiting.WaitAsync(Timeout);
        caller.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => prompt.WaitAsync(Timeout));
    }

    // ---------------------------------------------------------------- Ctrl+C at a flow's text prompt

    [Fact]
    public async Task InstallScreen_CtrlCAtTheSearchPrompt_ReturnsToTheMenuSilently()
    {
        using var host = new TestConsoleHost();
        (CancellableTestInput input, ManualInterruptSource interrupts, OperationCanceller canceller) =
            ArrangeWithCancellableConsole(host);
        using IDisposable subscription = canceller.AttachToConsole();
        var tool = new FakeSoftwareTool();
        var screen = new InstallScreen(
            tool,
            new PackageOperations(tool, canceller, NullLogger<PackageOperations>.Instance),
            canceller,
            NullLogger<InstallScreen>.Instance);

        Task<UiResult> run = screen.RunAsync();
        await input.Waiting.WaitAsync(Timeout);
        interrupts.Raise();
        UiResult result = await run.WaitAsync(Timeout);

        Assert.True(result.Succeeded);
        Assert.False(result.Pause);
        Assert.Null(result.Information);
        Assert.Null(result.Error);
        Assert.Empty(result.ItemOutcomes);
        Assert.DoesNotContain("cancelad", host.Console.Output, StringComparison.OrdinalIgnoreCase);
    }

    // ---------------------------------------------------------------- list prompt audit

    [Fact]
    public void MainMenuPrompt_EscapeResolvesToStay_NeverToExit()
    {
        using var host = new TestConsoleHost();
        host.Console.Input.PushKey(ConsoleKey.Escape);

        MainMenu.MenuChoice choice = host.Console.Prompt(
            MainMenu.CreateChoicePrompt(new InventoryViewOptions(), cached: null));

        Assert.Equal(MainMenu.MenuChoice.Stay, choice);
        Assert.NotEqual(MainMenu.MenuChoice.Exit, choice);
        Assert.Contains("Carregar lista completa (com actualizações)", host.Console.Output);
    }

    [Fact]
    public void MainMenuPrompt_WithoutACachedList_DoesNotOfferTheCachedEntry()
    {
        using var host = new TestConsoleHost();
        host.Console.Input.PushKey(ConsoleKey.Escape);

        host.Console.Prompt(MainMenu.CreateChoicePrompt(new InventoryViewOptions(), cached: null));

        Assert.DoesNotContain("Carregar última lista", host.Console.Output);
    }

    [Fact]
    public void MainMenuPrompt_WithACachedList_OffersTheCachedEntry()
    {
        using var host = new TestConsoleHost();
        host.Console.Input.PushKey(ConsoleKey.Escape);
        var cached = new SoftwareState
        {
            CapturedAt = new DateTimeOffset(2026, 12, 30, 10, 0, 0, TimeSpan.Zero),
        };

        host.Console.Prompt(MainMenu.CreateChoicePrompt(new InventoryViewOptions(), cached));

        Assert.Contains("Carregar última lista", host.Console.Output);
    }
}
