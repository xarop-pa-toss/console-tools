namespace MotorDArranque.Core.Winget;

/// <summary>
/// The WinGet install-provenance markers found on one Windows Add/Remove Programs (Uninstall) registry entry.
/// </summary>
/// <remarks>
/// Sanitized copy of the raw registry values, so provenance matching is pure and testable without the
/// registry. Every value is optional: a registry entry typically carries only one of these markers, and an
/// entry without any of them contributes nothing.
/// </remarks>
public sealed record WingetInstallMarker
{
    /// <summary>
    /// Value of the ARP <c>WinGetPackageIdentifier</c> value, when present: the WinGet package id itself.
    /// Portable packages installed by WinGet leave this value behind.
    /// </summary>
    public string? PackageIdentifier { get; init; }

    /// <summary>
    /// Value of the ARP <c>InstallSource</c> value, when present. Some EXE installers run from a WinGet temp
    /// directory, so the path contains <c>\WinGet\</c> followed by a <c>&lt;PackageId&gt;.&lt;Version&gt;</c>
    /// directory segment.
    /// </summary>
    public string? InstallSource { get; init; }

    /// <summary>
    /// Value of the ARP <c>UninstallString</c> value, when present. WinGet-managed entries may point at
    /// <c>winget uninstall --id &lt;PackageId&gt;</c>.
    /// </summary>
    public string? UninstallString { get; init; }
}
