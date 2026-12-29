using MotorDArranque.Core.Software;

namespace MotorDArranque.Tui.Menus;

/// <summary>
/// Accumulates the packages the operator picked for a new manifest — from the programs installed on this PC
/// and/or from catalog search results — deduplicated by package id (case-insensitive, first pick wins).
/// </summary>
/// <remarks>
/// Pure: no prompts and no I/O. <see cref="PackageBuilderScreen"/> owns the interaction and the file write,
/// which is what keeps the pick/dedup/version rules unit-testable.
/// </remarks>
public sealed class PackageBuilder
{
    private readonly List<PackageRequirement> _packages = [];
    private readonly HashSet<string> _ids = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Packages chosen so far, in the order they were picked.</summary>
    public IReadOnlyList<PackageRequirement> Packages => _packages;

    /// <summary>Adds picked installed programs; returns how many were new (duplicates are skipped).</summary>
    public int AddInstalled(IEnumerable<SoftwareItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        return Add(items.Select(FromInstalled));
    }

    /// <summary>Adds picked catalog search results; returns how many were new (duplicates are skipped).</summary>
    public int AddSearchResults(IEnumerable<SoftwareSearchResult> results)
    {
        ArgumentNullException.ThrowIfNull(results);
        return Add(results.Select(FromSearchResult));
    }

    /// <summary>
    /// Adds requirements, skipping blank ids and ids already in the package. Returns how many were added.
    /// </summary>
    public int Add(IEnumerable<PackageRequirement> requirements)
    {
        ArgumentNullException.ThrowIfNull(requirements);

        int added = 0;
        foreach (PackageRequirement requirement in requirements)
        {
            if (requirement is null || string.IsNullOrWhiteSpace(requirement.Id))
            {
                continue;
            }

            string id = requirement.Id.Trim();
            if (!_ids.Add(id))
            {
                continue;
            }

            _packages.Add(requirement with { Id = id });
            added++;
        }

        return added;
    }

    /// <summary>
    /// Removes the package with <paramref name="id"/> (case-insensitive, trimmed); returns <c>true</c> when
    /// it was in the package. The id becomes available for picking again, so the install queue can drop a
    /// pick and re-add it later without remembering a stale dedup entry.
    /// </summary>
    public bool Remove(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        string trimmed = id.Trim();
        int index = _packages.FindIndex(package => string.Equals(package.Id, trimmed, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            return false;
        }

        _ids.Remove(_packages[index].Id);
        _packages.RemoveAt(index);
        return true;
    }

    /// <summary>Builds the manifest named <paramref name="name"/> from the packages chosen so far.</summary>
    public PackageManifest ToManifest(string name) => new()
    {
        Name = name ?? string.Empty,
        Packages = _packages.ToList(),
    };

    /// <summary>
    /// Maps an installed program to a manifest entry the way <c>winget export</c> does: the installed version
    /// is kept when known and dropped when unknown, so the manifest never pins the literal <c>Unknown</c>.
    /// </summary>
    public static PackageRequirement FromInstalled(SoftwareItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new PackageRequirement
        {
            Id = item.Id,
            Version = item.InstalledVersion is { IsKnown: true } version ? version : null,
            Source = string.IsNullOrWhiteSpace(item.Source) ? null : item.Source.Trim(),
        };
    }

    /// <summary>
    /// Maps a catalog search result to a manifest entry: the version stays unspecified so installs resolve
    /// the latest available version — the version shown by the search is informational, not a pin.
    /// </summary>
    public static PackageRequirement FromSearchResult(SoftwareSearchResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return new PackageRequirement
        {
            Id = result.Id,
            Version = null,
            Source = string.IsNullOrWhiteSpace(result.Source) ? null : result.Source.Trim(),
        };
    }
}
