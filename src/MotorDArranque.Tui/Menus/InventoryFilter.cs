using MotorDArranque.Core.Software;

namespace MotorDArranque.Tui.Menus;

/// <summary>
/// Presentation-side inventory filtering: the full snapshot is loaded and cached unfiltered, and the
/// "only WinGet + Microsoft Store" view is applied when the list is shown. Toggling the view therefore never
/// needs a new winget run, and the cached "last list" keeps every source.
/// </summary>
public static class InventoryFilter
{
    /// <summary>Source names kept by the default view: the WinGet repository and the Microsoft Store.</summary>
    public static readonly IReadOnlyList<string> DefaultSources = ["winget", "msstore"];

    /// <summary>
    /// Returns <paramref name="items"/> unchanged when the filter is off; otherwise only the items whose
    /// source belongs to <see cref="DefaultSources"/>.
    /// </summary>
    public static IReadOnlyList<SoftwareItem> Apply(IReadOnlyList<SoftwareItem> items, bool onlyWingetAndStore)
    {
        ArgumentNullException.ThrowIfNull(items);
        return onlyWingetAndStore ? items.Where(IsDefaultSource).ToList() : items;
    }

    /// <summary>True when the item belongs to a default source (case-insensitive, surrounding spaces ignored).</summary>
    public static bool IsDefaultSource(SoftwareItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return DefaultSources.Contains(item.Source.Trim(), StringComparer.OrdinalIgnoreCase);
    }
}
