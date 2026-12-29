namespace MotorDArranque.Core.Software;

/// <summary>
/// Options controlling how a software tool builds an inventory snapshot.
/// </summary>
public sealed record SoftwareInventoryOptions
{
    /// <summary>
    /// When true, the tool resolves each installed package's display name and available version from the
    /// catalog. When false, the inventory is built from installed packages only.
    /// </summary>
    public bool ResolveAvailableVersions { get; init; } = true;

    /// <summary>Upper bound of concurrent catalog lookups. Values below 1 are treated as 1.</summary>
    public int MaxDegreeOfParallelism { get; init; } = 4;

    /// <summary>
    /// Narrows the catalog lookups (display name + available version) to the packages proven to have been
    /// installed by WinGet or the Microsoft Store — see
    /// <see cref="SoftwareItem.InstalledByWingetOrStore"/>. Every other exported package stays in the snapshot
    /// exactly as exported (no <c>winget show</c> call, no name, no available version) and keeps its provenance
    /// flag; it is not an error, it is simply unchecked. <c>false</c> — the default — looks every exported
    /// package up, which is the original behaviour.
    /// </summary>
    /// <remarks>
    /// Provenance is stamped by one install-marker scan that already runs before the lookups (see
    /// <c>WingetSoftwareTool.GetInventoryAsync</c>), so narrowing the scope costs no extra winget work: it only
    /// removes lookups. A package left out of the scope keeps <see cref="SoftwareItem.AvailableVersion"/>
    /// <c>null</c>, which callers must read as "not checked" — never as "up to date".</remarks>
    public bool ResolveOnlyInstalledByWingetOrStore { get; init; }

    /// <summary>
    /// Optional allow-list of source names (for example <c>winget</c> or <c>msstore</c>). When non-empty, items
    /// from any other source (and items whose source is empty) are dropped right after the export and before
    /// catalog lookups run, so filtering also avoids <c>winget show</c> work for excluded packages.
    /// <c>null</c> or an empty list keeps every source — the default, unchanged behavior. Comparison is
    /// case-insensitive and blank entries are ignored.
    /// </summary>
    /// <remarks>
    /// The TUI deliberately leaves this unset: it loads and caches the full snapshot and applies its
    /// presentation-side view filters (installed-by / managed-by WinGet-Loja, has-updates) there, so changing
    /// the filter never needs a new winget run. This option is for callers (controller, agent) that only care
    /// about some sources.
    /// </remarks>
    public IReadOnlyList<string>? Sources { get; init; }
}
