namespace MotorDArranque.Core.Winget;

/// <summary>
/// Source of the WinGet install-provenance markers read from Windows Add/Remove Programs entries.
/// </summary>
/// <remarks>
/// The production implementation reads the Windows registry; tests substitute a fixed marker list so all
/// provenance matching is verifiable without touching the real registry. Implementations must be
/// best-effort: an unreadable location yields no markers instead of throwing.
/// </remarks>
public interface IWingetInstallMarkerSource
{
    /// <summary>
    /// Returns the markers found on this machine. May return an empty list; must not throw when registry
    /// keys or values are missing or access is denied.
    /// </summary>
    IReadOnlyList<WingetInstallMarker> ReadMarkers();
}
