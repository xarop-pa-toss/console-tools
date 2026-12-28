using Spectre.Console;

namespace MotorDArranque.Tui.Utils;

/// <summary>
/// Terminal helpers shared by the menus.
/// </summary>
/// <remarks>
/// Nothing here starts a child process: process execution lives in Core's <c>IProcessRunner</c> so that
/// child output is always captured and can never land inside a live Spectre prompt (D0b). The old
/// <c>CorrerProcessoAsync</c>, <c>ParseExportJsonParaListaProgramas</c>, <c>ReiniciarPrograma</c> and the
/// per-character ANSI gradient are gone — winget work moved to Core, and the gradient broke on <c>[</c>.
/// </remarks>
public static class ConsoleUtils
{
    /// <summary>Writes the logo artwork and the product banner.</summary>
    public static void PrintLogo()
    {
        // Plain Text, not Markup: the ASCII art contains characters that markup would try to parse.
        AnsiConsole.Write(new Text(Assets.Logo, Styles.Logo));

        var title = new Panel(
            new Markup(
                "[Invert Aqua]   MOTOR D'ARRANQUE   [/]\n\n" +
                "Ferramenta de instalação de software com Winget").Centered())
            .BorderColor(Color.Purple)
            .HeaderAlignment(Justify.Center)
            .RoundedBorder();
        AnsiConsole.Write(Align.Left(title));
    }

    /// <summary>
    /// Waits for a single key press using Spectre's input instead of <c>Console.Read()</c>, so the pause is
    /// part of the same renderer that owns the terminal.
    /// </summary>
    public static void WaitForKeyPress(string message = "Prima qualquer tecla para continuar...")
    {
        AnsiConsole.MarkupLine($"[grey]{Markup.Escape(message)}[/]");
        AnsiConsole.Console.Input.ReadKey(intercept: true);
    }
}
