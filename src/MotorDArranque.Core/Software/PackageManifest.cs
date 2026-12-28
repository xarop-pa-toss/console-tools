namespace MotorDArranque.Core.Software;

/// <summary>
/// Desired-state model: the set of software packages that should be present on a machine.
/// This is a data model only; diffing and reconciliation belong to the controller (Phase 4).
/// Manifests apply to software tools; action tools (for example device control) are not forced into this model.
/// </summary>
public sealed record PackageManifest
{
    /// <summary>Manifest schema version. Starts at 1.</summary>
    public int SchemaVersion { get; init; } = 1;

    /// <summary>Optional manifest name (for example <c>winget-export</c>).</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Required packages. May be empty (an empty manifest requires nothing).</summary>
    public IReadOnlyList<PackageRequirement> Packages { get; init; } = Array.Empty<PackageRequirement>();
}
