namespace MotorDArranque.Tui.Tests.TestSupport;

/// <summary>
/// Serializes the test classes that swap the static <see cref="Spectre.Console.AnsiConsole.Console"/> for a
/// <see cref="TestConsoleHost"/>, so only one host owns the static console at a time. Classes outside this
/// collection never touch the static console and may run in parallel as usual.
/// </summary>
[CollectionDefinition("AnsiConsole")]
public sealed class AnsiConsoleCollection
{
}
