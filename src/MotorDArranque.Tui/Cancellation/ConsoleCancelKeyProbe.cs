namespace MotorDArranque.Tui.Cancellation;

/// <summary>
/// Production <see cref="ICancelKeyProbe"/> over <see cref="Console"/>: reads pending keys only while an
/// operation is running (the watcher is only started for an operation scope), so prompts that own the
/// console never lose a keystroke to this probe.
/// </summary>
public sealed class ConsoleCancelKeyProbe : ICancelKeyProbe
{
    /// <inheritdoc />
    public bool TryConsumeCancelKey()
    {
        try
        {
            // A redirected stdin (tests, piped input, headless hosts) has no key to read: never block on it.
            if (Console.IsInputRedirected || !Console.KeyAvailable)
            {
                return false;
            }

            return IsCancelKey(Console.ReadKey(intercept: true));
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or NotSupportedException)
        {
            // No console attached (service host, redirected input): there is no key to read.
            return false;
        }
    }

    /// <summary>
    /// True for the bare "q" key: not modified by Ctrl or Alt, so Ctrl+Q / Alt+Q are not mistaken for the
    /// cancel key (Ctrl+C arrives through <see cref="Console.CancelKeyPress"/>, not through polling).
    /// </summary>
    public static bool IsCancelKey(ConsoleKeyInfo key)
        => key.Key == ConsoleKey.Q
            && (key.Modifiers & (ConsoleModifiers.Control | ConsoleModifiers.Alt)) == 0;
}
