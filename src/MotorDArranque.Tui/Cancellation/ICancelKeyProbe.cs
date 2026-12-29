namespace MotorDArranque.Tui.Cancellation;

/// <summary>
/// Probes the console for the operation cancel key ("q") while a long operation is running.
/// </summary>
/// <remarks>
/// Abstracted so the key-trigger logic can be unit-tested without a real console. Implementations must
/// never throw on non-console hosts (redirected input, no console attached): there is simply no key.
/// </remarks>
public interface ICancelKeyProbe
{
    /// <summary>
    /// Returns <c>true</c> when the cancel key ("q") is pending, consuming that key; <c>false</c> when no
    /// cancel key is available (any other pending key is consumed and ignored).
    /// </summary>
    bool TryConsumeCancelKey();
}
