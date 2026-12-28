using Spectre.Console;

namespace MotorDArranque.Tui;

/// <summary>Shared Spectre styles for the TUI.</summary>
public static class Styles
{
    /// <summary>Highlight for the currently selected prompt item.</summary>
    public static Style Highlight { get; } = new(background: Color.Violet, decoration: Decoration.Bold);

    /// <summary>Accent used for titles and table captions.</summary>
    public static Style Accent { get; } = new(foreground: Color.Turquoise2, decoration: Decoration.Bold);

    /// <summary>Subtle style for secondary captions.</summary>
    public static Style Subtle { get; } = new(foreground: Color.Grey);

    /// <summary>Logo artwork colour.</summary>
    public static Style Logo { get; } = new(foreground: Color.Purple);
}
