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
}
