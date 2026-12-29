using MotorDArranque.Core.Software;
using MotorDArranque.Tui.Rendering;
using Spectre.Console;

namespace MotorDArranque.Tui.Menus;

/// <summary>Prompt labels for software rows, shared by the inventory screen and the package builder.</summary>
/// <remarks>
/// Every dynamic value goes through <see cref="Markup.Escape"/>: package ids, names and versions are input
/// data, and a <c>[</c> in them must render literally instead of being parsed as Spectre markup.
/// </remarks>
internal static class ChoiceLabels
{
    /// <summary>
    /// Installed program: display name (falling back to the id when no name is known), installed version and —
    /// when an update exists — the available version.
    /// </summary>
    /// <remarks>
    /// The id is deliberately not part of the label: the operator picks programs to upgrade or uninstall by
    /// name. Winget's export JSON carries no name, so an export-only item falls back to its id instead of
    /// rendering a blank row.
    /// </remarks>
    public static string Installed(SoftwareItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        string label = Markup.Escape(string.IsNullOrWhiteSpace(item.Name) ? item.Id : item.Name);
        string installed = Markup.Escape(Tables.VersionText(item.InstalledVersion));

        if (item is { UpdateAvailable: true, AvailableVersion: { } available })
        {
            return $"{label}  [yellow]{installed} → {Markup.Escape(available.Raw)}[/]";
        }

        return $"{label}  [grey]{installed}[/]";
    }

    /// <summary>Catalog search result: name, id, advertised version and source.</summary>
    public static string SearchResult(SoftwareSearchResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        string id = Markup.Escape(result.Id);
        string name = string.IsNullOrWhiteSpace(result.Name) ? "—" : Markup.Escape(result.Name);
        string version = Markup.Escape(Tables.VersionText(result.Version));
        string source = string.IsNullOrWhiteSpace(result.Source)
            ? string.Empty
            : $"  [grey]{Markup.Escape(result.Source)}[/]";

        return $"{name}  [bold]{id}[/]  [grey]{version}[/]{source}";
    }
}
