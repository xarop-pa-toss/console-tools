using Spectre.Console;

namespace MotorDArranque.Tui;

/// <summary>Shared Spectre styles for the TUI.</summary>
public static class Styles
{
    /// <summary>
    /// Highlight for the currently selected prompt item, shared by every selectable menu and
    /// dialog. White bold text on a dark purple background: <see cref="Color.Purple"/> (128,0,128)
    /// replaces <c>Color.Violet</c> (238,130,238), which rendered as light pink and left the
    /// selection hard to read. Foreground is set explicitly so contrast does not depend on the
    /// terminal's default text colour.
    /// </summary>
    public static Style Highlight { get; } = new(
        foreground: Color.White,
        background: Color.Purple,
        decoration: Decoration.Bold);

    /// <summary>Accent used for titles and table captions.</summary>
    public static Style Accent { get; } = new(foreground: Color.Turquoise2, decoration: Decoration.Bold);

    /// <summary>Subtle style for secondary captions.</summary>
    public static Style Subtle { get; } = new(foreground: Color.Grey);

    /// <summary>Logo artwork colour.</summary>
    public static Style Logo { get; } = new(foreground: Color.Purple);
}
