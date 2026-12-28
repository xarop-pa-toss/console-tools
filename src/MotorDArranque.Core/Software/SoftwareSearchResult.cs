namespace MotorDArranque.Core.Software;

/// <summary>
/// One software catalog entry returned by a software catalog search: enough to show the package and add it
/// to a desired-state manifest, without the package being installed on this machine.
/// </summary>
public sealed record SoftwareSearchResult
{
    /// <summary>Package identifier (for winget, the exact package id, for example <c>Git.Git</c>).</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Display name as shown by the catalog; empty when the tool reported none.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// Version advertised by the catalog; <see cref="SoftwareVersion.Unknown"/> when the catalog reported
    /// none (or a non-version value).
    /// </summary>
    public SoftwareVersion Version { get; init; } = SoftwareVersion.Unknown;

    /// <summary>Source the entry belongs to (for example <c>winget</c> or <c>msstore</c>); empty when unknown.</summary>
    public string Source { get; init; } = string.Empty;
}
