namespace MotorDArranque.Tui.Cancellation;

/// <summary>
/// Injects a cancel gesture into the live console input buffer, so the prompt that currently owns the
/// console treats it exactly as if the operator had pressed Esc.
/// </summary>
/// <remarks>
/// Abstracted so the Ctrl+C routing can be unit-tested without a real console. Implementations must never
/// throw on non-console hosts (redirected input, no console attached, non-Windows): there is simply no
/// prompt to cancel and the injection reports <c>false</c>.
/// </remarks>
public interface IConsoleInputInjector
{
    /// <summary>
    /// Injects one Esc key press (down + up) into the console input buffer. Returns <c>true</c> when the key
    /// events were written; <c>false</c> when there is no interactive console to write to.
    /// </summary>
    bool TryInjectCancel();
}
