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
    /// <summary>Installed program: id, installed version and — when an update exists — the available version.</summary>
    public static string Installed(SoftwareItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        string id = Markup.Escape(item.Id);
        string installed = Markup.Escape(Tables.VersionText(item.InstalledVersion));

        if (item is { UpdateAvailable: true, AvailableVersion: { } available })
        {
            return $"{id}  [yellow]{installed} → {Markup.Escape(available.Raw)}[/]";
        }

        return $"{id}  [grey]{installed}[/]";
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
