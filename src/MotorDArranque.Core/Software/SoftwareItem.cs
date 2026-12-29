using System.Text.Json.Serialization;

namespace MotorDArranque.Core.Software;

/// <summary>
/// One software package as seen by an agent's software tool: the installed version (if any), the available
/// version (if resolved) and the source the package belongs to.
/// </summary>
public sealed record SoftwareItem
{
    /// <summary>Package identifier (for winget, the exact package id, e.g. <c>Git.Git</c>).</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Display name, when known. Winget's export JSON omits it; it is filled by catalog lookups.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// Installed version. <c>null</c> means the package is not installed; <see cref="SoftwareVersion.Unknown"/>
    /// means it is installed but the tool did not report a version.
    /// </summary>
    public SoftwareVersion? InstalledVersion { get; init; }

    /// <summary>
    /// Available (catalog) version. <c>null</c> means it has not been resolved; <see cref="SoftwareVersion.Unknown"/>
    /// means a lookup succeeded but reported no version.
    /// </summary>
    public SoftwareVersion? AvailableVersion { get; init; }

    /// <summary>Source name (for winget, e.g. <c>winget</c> or <c>msstore</c>); empty when unknown.</summary>
    public string Source { get; init; } = string.Empty;

    /// <summary>
    /// Best-effort install provenance: <c>true</c> when the package is known to have been installed by WinGet or
    /// the Microsoft Store — the source is <c>msstore</c>, or a Windows Add/Remove Programs entry carries a
    /// WinGet install marker for this package id (see <c>WingetInstallProvenance</c>).
    /// </summary>
    /// <remarks>
    /// WinGet does not record install provenance reliably: only some portable and EXE installers leave ARP
    /// markers, so <c>false</c> means "not proven", not "not installed by WinGet". Defaults to <c>false</c> so
    /// snapshots written before this field existed deserialize cleanly.
    /// </remarks>
    public bool InstalledByWingetOrStore { get; init; }

    /// <summary>True when an installed version is present (even if it is <see cref="SoftwareVersion.Unknown"/>).</summary>
    [JsonIgnore]
    public bool IsInstalled => InstalledVersion is not null;

    /// <summary>True when a known, strictly newer available version has been resolved.</summary>
    [JsonIgnore]
    public bool UpdateAvailable
        => InstalledVersion is not null && AvailableVersion is not null && AvailableVersion.IsNewerThan(InstalledVersion);
}
