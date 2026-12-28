namespace MotorDArranque.Core.Software;

/// <summary>
/// One entry of a desired-state manifest: a package that should be present.
/// </summary>
public sealed record PackageRequirement
{
    /// <summary>Package identifier. Must be non-empty.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>
    /// Desired version. <c>null</c> means "unspecified": any installed version satisfies presence and
    /// install/upgrade operations resolve the latest available version. A known version names an exact
    /// desired version. <see cref="SoftwareVersion.Unknown"/> is treated as unspecified.
    /// </summary>
    public SoftwareVersion? Version { get; init; }

    /// <summary>Source name the package belongs to; <c>null</c> means the tool's default source.</summary>
    public string? Source { get; init; }
}
