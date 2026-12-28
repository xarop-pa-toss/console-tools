namespace MotorDArranque.Core.Software;

/// <summary>
/// Request for a software operation targeting one package (install, uninstall or upgrade).
/// </summary>
public sealed record SoftwarePackageRequest
{
    /// <summary>Package identifier. Must be non-empty.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Exact version to act on; <c>null</c> means the tool's default (for install/upgrade, latest).</summary>
    public SoftwareVersion? Version { get; init; }

    /// <summary>Source name to constrain the operation to; <c>null</c> lets the tool choose.</summary>
    public string? Source { get; init; }
}
