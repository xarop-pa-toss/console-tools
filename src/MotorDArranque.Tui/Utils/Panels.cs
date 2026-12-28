using Spectre.Console;

namespace MotorDArranque.Tui.Utils;

/// <summary>
/// Spectre panels for the three message levels (replaces <c>Mensagens</c>).
/// </summary>
/// <remarks>
/// Dynamic text is always passed through <see cref="Markup.Escape"/> before being wrapped in markup, so a
/// package name, id or provider error containing <c>[</c> is rendered literally instead of being parsed as
/// markup (which used to throw or swallow text).
/// </remarks>
public static class Panels
{
    /// <summary>Information panel (blue header).</summary>
    public static void Info(string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        Write(
            new Panel(new Markup($"[DeepSkyBlue1]{Markup.Escape(message)}[/]"))
            {
                Header = new PanelHeader("[DeepSkyBlue1 bold] :thumbs_up:  Info [/]"),
                Border = BoxBorder.Rounded,
                BorderStyle = new Style(Color.DeepSkyBlue1),
            });
    }

    /// <summary>Warning panel (yellow header).</summary>
    public static void Warning(string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        Write(
            new Panel(new Markup($"[yellow]{Markup.Escape(message)}[/]"))
            {
                Header = new PanelHeader("[yellow bold] :warning:  Aviso [/]"),
                Border = BoxBorder.Rounded,
                BorderStyle = new Style(Color.Yellow3_1),
            });
    }

    /// <summary>Error panel (red header).</summary>
    public static void Error(string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        Write(
            new Panel(new Markup($"[red]{Markup.Escape(message)}[/]"))
            {
                Header = new PanelHeader("[red bold] :cross_mark:  Erro [/]"),
                Border = BoxBorder.Rounded,
                BorderStyle = new Style(Color.Red3),
            });
    }

    private static void Write(Panel panel) => AnsiConsole.Write(panel);
}
