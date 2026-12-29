using MotorDArranque.Core.Software;

namespace MotorDArranque.Core.Winget;

/// <summary>
/// Best-effort WinGet/Store install-provenance matching: decides whether a package was installed by WinGet or
/// the Microsoft Store and stamps <see cref="SoftwareItem.InstalledByWingetOrStore"/>.
/// </summary>
/// <remarks>
/// <para>
/// True when the item's source is <c>msstore</c>, or when an Add/Remove Programs marker proves WinGet
/// installed it: <c>WinGetPackageIdentifier</c> equals the package id, <c>InstallSource</c> has a
/// <c>\WinGet\</c> directory followed by <c>&lt;PackageId&gt;[.&lt;Version&gt;]</c>, or <c>UninstallString</c>
/// invokes <c>winget uninstall</c> for the same id. All comparisons are case-insensitive.
/// </para>
/// <para>
/// Winget does not record provenance for every install (only some portable and EXE installers leave ARP
/// markers), so "not proven" does not mean "not installed by winget". Pure and synchronous: no registry
/// access happens here — the markers are passed in.
/// </para>
/// </remarks>
public static class WingetInstallProvenance
{
    /// <summary>Source name of the Microsoft Store in a winget export.</summary>
    public const string StoreSource = "msstore";

    private const string WinGetDirectory = @"\WinGet\";

    /// <summary>
    /// Recomputes <see cref="SoftwareItem.InstalledByWingetOrStore"/> for <paramref name="items"/> from
    /// <paramref name="markers"/>; the input items are not mutated.
    /// </summary>
    public static IReadOnlyList<SoftwareItem> Apply(
        IReadOnlyList<SoftwareItem> items,
        IReadOnlyList<WingetInstallMarker> markers)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(markers);

        return items.Select(item => Apply(item, markers)).ToList();
    }

    /// <summary>Recomputes provenance for every item of <paramref name="state"/> and returns a copy.</summary>
    public static SoftwareState Refresh(SoftwareState state, IReadOnlyList<WingetInstallMarker> markers)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(markers);

        return state with { Items = Apply(state.Items ?? Array.Empty<SoftwareItem>(), markers) };
    }

    /// <summary>
    /// Returns a copy of <paramref name="item"/> with <see cref="SoftwareItem.InstalledByWingetOrStore"/>
    /// set when the source is <c>msstore</c> or any marker in <paramref name="markers"/> proves WinGet
    /// installed it.
    /// </summary>
    public static SoftwareItem Apply(SoftwareItem item, IReadOnlyList<WingetInstallMarker> markers)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(markers);

        bool proven = IsStoreSource(item.Source) || markers.Any(marker => MarkerMatches(item.Id, marker));
        return item with { InstalledByWingetOrStore = proven };
    }

    /// <summary>True when <paramref name="source"/> is the Microsoft Store source (case-insensitive, trimmed).</summary>
    public static bool IsStoreSource(string? source)
        => string.Equals(source?.Trim(), StoreSource, StringComparison.OrdinalIgnoreCase);

    /// <summary>True when any marker in <paramref name="markers"/> proves WinGet installed <paramref name="packageId"/>.</summary>
    public static bool IsWingetInstalled(string? packageId, IReadOnlyList<WingetInstallMarker> markers)
    {
        ArgumentNullException.ThrowIfNull(markers);

        return !string.IsNullOrWhiteSpace(packageId)
            && markers.Any(marker => MarkerMatches(packageId.Trim(), marker));
    }

    /// <summary>
    /// True when one marker identifies <paramref name="packageId"/>: the <c>WinGetPackageIdentifier</c> value
    /// equals the id, the <c>\WinGet\</c> install-source directory segment equals the id or starts with
    /// <c>&lt;id&gt;.</c>, or the uninstall string invokes <c>winget uninstall</c> for the id.
    /// </summary>
    public static bool MarkerMatches(string? packageId, WingetInstallMarker? marker)
    {
        if (string.IsNullOrWhiteSpace(packageId) || marker is null)
        {
            return false;
        }

        string id = packageId.Trim();

        string? identifier = marker.PackageIdentifier?.Trim();
        if (!string.IsNullOrEmpty(identifier)
            && string.Equals(identifier, id, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return InstallSourceMatches(marker.InstallSource, id) || UninstallStringMatches(marker.UninstallString, id);
    }

    /// <summary>
    /// True when <paramref name="installSource"/> contains a <c>\WinGet\</c> directory whose next segment is
    /// <c>&lt;packageId&gt;</c> or <c>&lt;packageId&gt;.&lt;Version&gt;</c> (trailing separators ignored).
    /// </summary>
    public static bool InstallSourceMatches(string? installSource, string? packageId)
    {
        if (string.IsNullOrWhiteSpace(installSource) || string.IsNullOrWhiteSpace(packageId))
        {
            return false;
        }

        string id = packageId.Trim();
        int marker = installSource.LastIndexOf(WinGetDirectory, StringComparison.OrdinalIgnoreCase);
        if (marker < 0)
        {
            return false;
        }

        // The directory immediately after "\WinGet\": "<PackageId>.<Version>" (or bare "<PackageId>").
        string remainder = installSource[(marker + WinGetDirectory.Length)..];
        int segmentEnd = remainder.IndexOfAny(['\\', '/']);
        string segment = (segmentEnd >= 0 ? remainder[..segmentEnd] : remainder).Trim().TrimEnd('\\', '/');
        if (segment.Length == 0)
        {
            return false;
        }

        return string.Equals(segment, id, StringComparison.OrdinalIgnoreCase)
            || segment.StartsWith(id + ".", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// True when <paramref name="uninstallString"/> invokes <c>winget</c> with the <c>uninstall</c> verb and
    /// names <paramref name="packageId"/> as a whole token.
    /// </summary>
    public static bool UninstallStringMatches(string? uninstallString, string? packageId)
    {
        if (string.IsNullOrWhiteSpace(uninstallString) || string.IsNullOrWhiteSpace(packageId))
        {
            return false;
        }

        if (!uninstallString.Contains("winget", StringComparison.OrdinalIgnoreCase)
            || !uninstallString.Contains("uninstall", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return ContainsBoundedToken(uninstallString, packageId.Trim());
    }

    private static bool ContainsBoundedToken(string text, string token)
    {
        int from = 0;
        while (from <= text.Length - token.Length)
        {
            int index = text.IndexOf(token, from, StringComparison.OrdinalIgnoreCase);
            if (index < 0)
            {
                return false;
            }

            int end = index + token.Length;
            bool startsClean = index == 0 || !IsIdChar(text[index - 1]);
            bool endsClean = end == text.Length || !IsIdChar(text[end]);
            if (startsClean && endsClean)
            {
                return true;
            }

            from = index + 1;
        }

        return false;
    }

    private static bool IsIdChar(char value) => char.IsLetterOrDigit(value) || value is '.' or '-' or '_';
}
