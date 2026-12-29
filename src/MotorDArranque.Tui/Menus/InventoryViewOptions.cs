namespace MotorDArranque.Tui.Menus;

/// <summary>
/// The two mutually-exclusive inventory filters (radio buttons in the filters dialog).
/// </summary>
public enum InventoryFilterMode
{
    /// <summary>
    /// Packages proven to have been installed by WinGet or the Microsoft Store: the source is
    /// <c>msstore</c>, or a WinGet install marker exists for the package id. Best effort — WinGet does not
    /// record provenance for every install (see <c>SoftwareItem.InstalledByWingetOrStore</c>).
    /// </summary>
    InstalledByWingetOrStore,

    /// <summary>
    /// Packages managed by WinGet or the Microsoft Store: the winget export source is <c>winget</c> or
    /// <c>msstore</c>. This is what <c>winget export</c> returns, so it is the wider, exact view.
    /// </summary>
    ManagedByWingetOrStore,
}

/// <summary>
/// Per-session operator preferences for the inventory view, shared by the filters dialog (which edits them),
/// the main menu (which summarizes them), the inventory screen and the package builder (which apply them).
/// </summary>
/// <remarks>
/// Per-session on purpose: the defaults are the first radio option — installed by WinGet/Store — and the
/// updates-only toggle OFF; a change lasts until the app exits. The state is always visible: in the filters
/// dialog glyphs (◉/○, [x]/[ ]), in the main-menu entry summary and in the inventory table caption + footer
/// while filtering.
/// </remarks>
public sealed class InventoryViewOptions
{
    /// <summary>Active radio filter; defaults to <see cref="InventoryFilterMode.InstalledByWingetOrStore"/>.</summary>
    public InventoryFilterMode Mode { get; set; } = InventoryFilterMode.InstalledByWingetOrStore;

    /// <summary>When true, only packages with an available update are shown. Defaults to false.</summary>
    public bool HasAvailableUpdatesOnly { get; set; }
}
