using Spectre.Console;
using Spectre.Console.Testing;

namespace MotorDArranque.Tui.Tests.TestSupport;

/// <summary>
/// Swaps <see cref="AnsiConsole.Console"/> for a <see cref="TestConsole"/> so screen flows that call the
/// static <c>AnsiConsole</c> (prompts, status, progress) can run headless, and restores the previous console
/// on dispose. Tests that use it belong to the <c>AnsiConsole</c> collection so two hosts never swap the
/// static at the same time.
/// </summary>
internal sealed class TestConsoleHost : IDisposable
{
    private readonly IAnsiConsole _previous;

    public TestConsoleHost()
    {
        Console = new TestConsole();
        Console.Profile.Width = 200;
        Console.Profile.Capabilities.Interactive = true;
        _previous = AnsiConsole.Console;
        AnsiConsole.Console = Console;
    }

    public TestConsole Console { get; }

    public void Dispose() => AnsiConsole.Console = _previous;
}
