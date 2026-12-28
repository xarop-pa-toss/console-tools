namespace MotorDArranque.Tui.Menus;

/// <summary>
/// Per-session operator preferences for the inventory view, shared by the main menu (which owns the toggle)
/// and the inventory screen (which applies the filter when presenting).
/// </summary>
/// <remarks>
/// Per-session on purpose: the default is ON — only WinGet + Microsoft Store packages — and a change lasts
/// until the app exits. The state is always visible: in the menu label of the toggle and in the inventory
/// table caption + footer while filtering is active.
/// </remarks>
public sealed class InventoryViewOptions
{
    /// <summary>True (the default) shows only packages from <c>winget</c> and <c>msstore</c>.</summary>
    public bool OnlyWingetAndStore { get; set; } = true;
}
