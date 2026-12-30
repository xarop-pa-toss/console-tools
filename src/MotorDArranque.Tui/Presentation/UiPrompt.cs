using MotorDArranque.Tui.Cancellation;
using Spectre.Console;

namespace MotorDArranque.Tui.Presentation;

/// <summary>
/// Runs a Spectre prompt with Ctrl+C wired to the prompt's cancel/back path, whatever prompt type it is.
/// </summary>
/// <remarks>
/// <para>
/// The mechanism differs per prompt family because Spectre 0.57 treats Esc differently for each:
/// <list type="bullet">
/// <item><description>
/// List prompts (<see cref="SelectionPrompt{T}"/> / <see cref="MultiSelectionPrompt{T}"/>) have a native
/// Esc cancel path when they declare a cancel result. <c>Select</c>/<c>MultiSelect</c> register an
/// <see cref="PromptCancelMode.EscapeKey"/> scope, so Ctrl+C injects an Esc key into the console input
/// buffer and the prompt takes its own cancel result — including its render-hook clear and cursor restore,
/// which a thrown cancellation would skip.
/// </description></item>
/// <item><description>
/// <c>TextPrompt</c> and <c>ConfirmationPrompt</c> have no Esc handling at all (their input loop ignores
/// Escape). <c>TextAsync</c>/<c>TextOrCancelledAsync</c>/<c>ConfirmAsync</c>/<c>ConfirmOrCancelledAsync</c>
/// register a <see cref="PromptCancelMode.Cancellation"/> scope, so Ctrl+C cancels the prompt token: Spectre
/// stops waiting on the console and throws <see cref="OperationCanceledException"/>, which the helper maps to
/// the caller's back value (empty string, or <c>null</c> when the caller must distinguish cancel from an
/// empty answer). A cancelled app token still propagates — only an operator interrupt becomes "back".
/// </description></item>
/// </list>
/// </para>
/// <para>
/// Callers must still make sure the list prompts they pass carry a cancel result
/// (<c>AddCancelResult</c>), otherwise Esc — and therefore Ctrl+C — is ignored by the prompt.
/// </para>
/// </remarks>
internal static class UiPrompt
{
    /// <summary>Runs a single-choice list prompt; Ctrl+C cancels through the prompt's own Esc cancel result.</summary>
    public static T Select<T>(OperationCanceller canceller, SelectionPrompt<T> prompt)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(canceller);
        ArgumentNullException.ThrowIfNull(prompt);

        using PromptScope scope = canceller.BeginPrompt(PromptCancelMode.EscapeKey);
        return AnsiConsole.Prompt(prompt);
    }

    /// <summary>Runs a multi-select list prompt; Ctrl+C cancels through the prompt's own Esc cancel result.</summary>
    public static List<T> MultiSelect<T>(OperationCanceller canceller, MultiSelectionPrompt<T> prompt)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(canceller);
        ArgumentNullException.ThrowIfNull(prompt);

        using PromptScope scope = canceller.BeginPrompt(PromptCancelMode.EscapeKey);
        return AnsiConsole.Prompt(prompt);
    }

    /// <summary>
    /// Runs a text prompt; Ctrl+C cancels it and returns the empty string — the flows' documented way back.
    /// </summary>
    public static async Task<string> TextAsync(
        OperationCanceller canceller,
        TextPrompt<string> prompt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(canceller);
        ArgumentNullException.ThrowIfNull(prompt);

        using PromptScope scope = canceller.BeginPrompt(PromptCancelMode.Cancellation, cancellationToken);
        try
        {
            return await AnsiConsole.PromptAsync(prompt, scope.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (scope.CancelledByInterrupt && !cancellationToken.IsCancellationRequested)
        {
            // The operator's Ctrl+C at a text prompt is "back", not a failure and not an exit.
            return string.Empty;
        }
    }

    /// <summary>
    /// Runs a text prompt where Ctrl+C is distinguishable from an empty answer: returns <c>null</c> when the
    /// operator cancelled the prompt (Ctrl+C gives back the previous step) and the typed text otherwise.
    /// Used where an empty answer has its own meaning (for example "clear the search") and cancelling must
    /// leave the current state untouched. A cancelled app token still propagates.
    /// </summary>
    public static async Task<string?> TextOrCancelledAsync(
        OperationCanceller canceller,
        TextPrompt<string> prompt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(canceller);
        ArgumentNullException.ThrowIfNull(prompt);

        using PromptScope scope = canceller.BeginPrompt(PromptCancelMode.Cancellation, cancellationToken);
        try
        {
            return await AnsiConsole.PromptAsync(prompt, scope.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (scope.CancelledByInterrupt && !cancellationToken.IsCancellationRequested)
        {
            // The operator's Ctrl+C at a text prompt is "back", not a failure and not an exit.
            return null;
        }
    }

    /// <summary>
    /// Runs a y/n confirmation; Ctrl+C means "no" (back), never "yes", and never an exit.
    /// </summary>
    public static async Task<bool> ConfirmAsync(
        OperationCanceller canceller,
        string message,
        bool defaultValue = true,
        CancellationToken cancellationToken = default)
        => await ConfirmOrCancelledAsync(canceller, message, defaultValue, cancellationToken).ConfigureAwait(false) ?? false;

    /// <summary>
    /// Runs a y/n confirmation where Ctrl+C is distinguishable from "no": returns <c>true</c>/<c>false</c>
    /// for yes/no and <c>null</c> when the operator cancelled the prompt. Used where "no" and "cancel" have
    /// different meanings (the startup WinGet install prompt, where cancelling leaves startup cleanly).
    /// </summary>
    public static async Task<bool?> ConfirmOrCancelledAsync(
        OperationCanceller canceller,
        string message,
        bool defaultValue = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(canceller);
        ArgumentNullException.ThrowIfNull(message);

        var prompt = new ConfirmationPrompt(message) { DefaultValue = defaultValue };
        using PromptScope scope = canceller.BeginPrompt(PromptCancelMode.Cancellation, cancellationToken);
        try
        {
            return await AnsiConsole.PromptAsync(prompt, scope.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (scope.CancelledByInterrupt && !cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }
}
