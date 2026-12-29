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
