using MotorDArranque.Core.Software;

namespace MotorDArranque.Tui.Menus;

/// <summary>
/// Presentation-side account of how much of a snapshot's available-version data was really resolved.
/// </summary>
/// <remarks>
/// <para>
/// A load scoped by the active filter (see <see cref="InventoryLoader"/>) deliberately skips the catalog
/// lookup for packages not proven to be installed by WinGet/Store, and a lookup that failed leaves its
/// package unresolved as well; either way <see cref="SoftwareItem.AvailableVersion"/> stays <c>null</c>. The
/// inventory table renders that as <c>—</c> in the neutral colour and never as up to date, and these notes
/// state how many of the shown packages were actually checked — so a cached "last list" filled by a scoped
/// load, or a later switch to a wider filter, cannot read as "everything is up to date".
/// </para>
/// <para>
/// Everything is derived from the snapshot itself (no extra state, no winget call), so a snapshot read back
/// from the cache file is described exactly like the one loaded in this session.
/// </para>
/// </remarks>
public static class InventoryCoverage
{
    /// <summary>Number of packages in <paramref name="items"/> whose available version was resolved.</summary>
    public static int ResolvedCount(IReadOnlyList<SoftwareItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        return items.Count(item => item.AvailableVersion is not null);
    }

    /// <summary>
    /// Number of packages in <paramref name="items"/> left without an available version: not checked (out of
    /// the lookup scope) or the lookup failed.
    /// </summary>
    public static int UnresolvedCount(IReadOnlyList<SoftwareItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        return items.Count(item => item.AvailableVersion is null);
    }

    /// <summary>
    /// Short plain-text summary of the coverage (<c>N de M com versão disponível verificada</c>) for the list
    /// footer, or <c>null</c> when every package in <paramref name="items"/> was resolved.
    /// </summary>
    public static string? Summary(IReadOnlyList<SoftwareItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        int unresolved = UnresolvedCount(items);
        return unresolved == 0
            ? null
            : $"{items.Count - unresolved} de {items.Count} com versão disponível verificada";
    }

    /// <summary>
    /// Footer explanation shown when some of <paramref name="items"/> have no verified available version:
    /// says they cannot be called up to date, and names the filter that checks every package. <c>null</c> when
    /// everything was resolved.
    /// </summary>
    public static string? FooterNote(IReadOnlyList<SoftwareItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        int unresolved = UnresolvedCount(items);
        if (unresolved == 0)
        {
            return null;
        }

        return $"{unresolved} de {items.Count} pacote(s) sem versão disponível verificada — não é possível dizer se têm actualização. " +
            $"Para verificar todos, active o filtro '{InventoryFilter.ModeName(InventoryFilterMode.ManagedByWingetOrStore)}' e carregue a lista completa.";
    }
}
