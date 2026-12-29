namespace MotorDArranque.Tui.Cancellation;

/// <summary>
/// Source of process-level console interrupts (Ctrl+C), abstracted so the interrupt trigger logic can be
/// unit-tested without a real console.
/// </summary>
public interface IConsoleInterruptSource
{
    /// <summary>
    /// Registers <paramref name="onInterrupt"/> to run when Ctrl+C is pressed; dispose the returned
    /// subscription to unregister it. The interrupt is always swallowed — the process must not terminate.
    /// </summary>
    IDisposable Subscribe(Action onInterrupt);
}
