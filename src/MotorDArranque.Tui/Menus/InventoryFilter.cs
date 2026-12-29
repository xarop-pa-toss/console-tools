using MotorDArranque.Core.Software;

namespace MotorDArranque.Tui.Menus;

/// <summary>
/// Outcome of applying the inventory view filter: the visible packages and how many the filter hid.
/// </summary>
public sealed record InventoryFilterResult
{
    /// <summary>Packages that pass the active filter, in their original order.</summary>
    public IReadOnlyList<SoftwareItem> Items { get; init; } = Array.Empty<SoftwareItem>();

    /// <summary>Number of packages in the snapshot before filtering.</summary>
    public int Total { get; init; }

    /// <summary>Number of packages the filter removed.</summary>
    public int Hidden => Math.Max(0, Total - Items.Count);
}

/// <summary>
/// Presentation-side inventory filtering: the full snapshot is loaded and cached unfiltered, and the active
/// view (radio filter mode + "has available updates" toggle) is applied when the list is shown. Changing the
/// filters therefore never needs a new winget run and the cached "last list" keeps every package.
/// </summary>
/// <remarks>
/// "Managed by WinGet/Store" is purely the export source (<c>winget</c>/<c>msstore</c>). "Installed by
/// WinGet/Store" is best-effort provenance (<see cref="SoftwareItem.InstalledByWingetOrStore"/>): the Store
/// source or a WinGet install marker recorded in the registry. Winget does not record provenance for every
/// install, so some WinGet-installed packages are not proven and stay out of that view.
/// </remarks>
public static class InventoryFilter
{
    /// <summary>Source names kept by the "managed by" view: the WinGet repository and the Microsoft Store.</summary>
    public static readonly IReadOnlyList<string> DefaultSources = ["winget", "msstore"];

    /// <summary>
    /// Applies the chosen <paramref name="mode"/> filter first, then the
    /// <paramref name="hasAvailableUpdatesOnly"/> toggle, and reports the hidden count.
    /// </summary>
    public static InventoryFilterResult Apply(
        IReadOnlyList<SoftwareItem> items,
        InventoryFilterMode mode,
        bool hasAvailableUpdatesOnly)
    {
        ArgumentNullException.ThrowIfNull(items);

        List<SoftwareItem> visible = items.Where(item => Matches(item, mode, hasAvailableUpdatesOnly)).ToList();
        return new InventoryFilterResult { Items = visible, Total = items.Count };
    }

    /// <summary>True when <paramref name="item"/> passes both the mode filter and the updates toggle.</summary>
    public static bool Matches(SoftwareItem item, InventoryFilterMode mode, bool hasAvailableUpdatesOnly)
    {
        ArgumentNullException.ThrowIfNull(item);

        bool passesMode = mode switch
        {
            InventoryFilterMode.InstalledByWingetOrStore => item.InstalledByWingetOrStore,
            InventoryFilterMode.ManagedByWingetOrStore => IsDefaultSource(item),
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown inventory filter mode."),
        };

        return passesMode && (!hasAvailableUpdatesOnly || item.UpdateAvailable);
    }

    /// <summary>True when the item belongs to a winget export source (case-insensitive, surrounding spaces ignored).</summary>
    public static bool IsDefaultSource(SoftwareItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        return DefaultSources.Contains(item.Source.Trim(), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Operator-facing name of <paramref name="mode"/> (radio label, captions, empty-result message).</summary>
    public static string ModeName(InventoryFilterMode mode) => mode switch
    {
        InventoryFilterMode.InstalledByWingetOrStore => "Instalado por WinGet/Loja Microsoft",
        InventoryFilterMode.ManagedByWingetOrStore => "Gerido por WinGet/Loja Microsoft",
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown inventory filter mode."),
    };

    /// <summary>
    /// Operator-facing summary of the active view filter — mode plus updates toggle — used by the main-menu
    /// entry and the empty-result message (for example
    /// <c>Instalado por WinGet/Loja Microsoft · actualizações: não</c>).
    /// </summary>
    public static string Summary(InventoryViewOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return $"{ModeName(options.Mode)} · actualizações: {(options.HasAvailableUpdatesOnly ? "sim" : "não")}";
    }

    /// <summary>
    /// Plain-text table caption note describing the active view filter — mode and updates toggle — so the
    /// rendered list always states what is being shown (no markup).
    /// </summary>
    public static string CaptionNote(InventoryViewOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return $"filtro: {Summary(options)}";
    }
}
