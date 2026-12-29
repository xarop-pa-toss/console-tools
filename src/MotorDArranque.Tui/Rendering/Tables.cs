using System.Globalization;
using MotorDArranque.Core.Software;
using MotorDArranque.Tui.Presentation;
using Spectre.Console;

namespace MotorDArranque.Tui.Rendering;

/// <summary>
/// Builds the Spectre tables the TUI shows.
/// </summary>
/// <remarks>
/// Replaces the hand-padded multi-column string that used to be fed into a <c>MultiSelectionPrompt</c> title:
/// Spectre now computes column widths, and every cell is a <see cref="Text"/> (never markup), so a package
/// name or id containing <c>[</c> renders literally instead of being parsed as markup. Nothing here calls
/// <c>Max()</c> over the rows, so an empty inventory renders an empty table instead of throwing. The
/// inventory table carries its per-package state in the colour of the <c>Disponível</c> cell rather than in a
/// separate <c>Estado</c> column (see <see cref="AvailableVersionCell"/>).
/// </remarks>
public static class Tables
{
    private const string Missing = "—";

    /// <summary>
    /// Inventory table: one row per package, packages with an available update first. Columns are
    /// <c>Nome</c>, <c>Id</c>, <c>Instalado</c> and <c>Disponível</c>; the available-version cell's colour
    /// states whether an update is available, the package is up to date, or nothing is known.
    /// </summary>
    /// <param name="items">Packages to show (already filtered by the caller when a filter is active).</param>
    /// <param name="captionNote">
    /// Optional plain-text note appended to the caption (for example the active source filter); <c>null</c>
    /// keeps the caption as just the update count.
    /// </param>
    public static Table Inventory(IReadOnlyList<SoftwareItem> items, string? captionNote = null)
    {
        ArgumentNullException.ThrowIfNull(items);

        int updates = items.Count(item => item.UpdateAvailable);
        string caption = $"{updates} com actualização disponível";
        if (!string.IsNullOrWhiteSpace(captionNote))
        {
            caption += $" · {captionNote}";
        }

        var table = new Table()
            .Border(TableBorder.Rounded)
            .BorderColor(Color.Purple)
            .Title(new TableTitle($"Programas instalados ({items.Count})", Styles.Accent))
            .Caption(new TableTitle(caption, Styles.Subtle));

        table.AddColumn(new TableColumn("Nome"));
        table.AddColumn(new TableColumn("Id"));
        table.AddColumn(new TableColumn("Instalado"));
        table.AddColumn(new TableColumn("Disponível"));

        foreach (SoftwareItem item in Sort(items))
        {
            table.AddRow(
                Cell(string.IsNullOrWhiteSpace(item.Name) ? Missing : item.Name),
                Cell(item.Id),
                Cell(VersionText(item.InstalledVersion)),
                AvailableVersionCell(item));
        }

        return table;
    }

    /// <summary>
    /// Draft package table: the packages picked so far, in pick order. <paramref name="title"/> names the
    /// caller's context (the package builder's draft, or the install flow's queue); the count rides the
    /// title.
    /// </summary>
    public static Table PackageDraft(IReadOnlyList<PackageRequirement> packages, string title = "Pacote em construção")
    {
        ArgumentNullException.ThrowIfNull(packages);

        var table = new Table()
            .Border(TableBorder.Rounded)
            .BorderColor(Color.Purple)
            .Title(new TableTitle($"{title} ({packages.Count})", Styles.Accent));

        table.AddColumn(new TableColumn("Id"));
        table.AddColumn(new TableColumn("Versão"));
        table.AddColumn(new TableColumn("Origem"));

        foreach (PackageRequirement package in packages)
        {
            table.AddRow(
                Cell(package.Id),
                Cell(VersionText(package.Version)),
                Cell(string.IsNullOrWhiteSpace(package.Source) ? Missing : package.Source));
        }

        return table;
    }

    /// <summary>Per-item outcome table: which package succeeded and which failed, with the reason.</summary>
    public static Table Outcomes(IReadOnlyList<ItemOutcome> outcomes)
    {
        ArgumentNullException.ThrowIfNull(outcomes);

        int succeeded = outcomes.Count(outcome => outcome.Succeeded);

        var table = new Table()
            .Border(TableBorder.Rounded)
            .BorderColor(Color.Purple)
            .Title(new TableTitle($"Resultado por pacote ({succeeded}/{outcomes.Count} com sucesso)", Styles.Accent));

        table.AddColumn(new TableColumn("Pacote"));
        table.AddColumn(new TableColumn("Resultado"));
        table.AddColumn(new TableColumn("Detalhe"));

        foreach (ItemOutcome outcome in outcomes)
        {
            table.AddRow(
                Cell(outcome.Id),
                new Text(
                    outcome.Succeeded ? "OK" : "Falhou",
                    outcome.Succeeded ? new Style(Color.Green) : new Style(Color.Red)),
                Cell(string.IsNullOrWhiteSpace(outcome.Detail) ? Missing : outcome.Detail));
        }

        return table;
    }

    private static Text Cell(string value) => new(value);

    private static IEnumerable<SoftwareItem> Sort(IEnumerable<SoftwareItem> items)
        => items
            .OrderByDescending(item => item.UpdateAvailable)
            .ThenBy(item => string.IsNullOrWhiteSpace(item.Name) ? item.Id : item.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(item => item.Id, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Display text for a version: the raw value, a dash when absent, "Desconhecida" when unknown.
    /// </summary>
    public static string VersionText(SoftwareVersion? version) => version switch
    {
        null => Missing,
        { IsKnown: true } known => known.Raw,
        _ => "Desconhecida",
    };

    /// <summary>
    /// Local-time stamp used for a snapshot in the menu label and the list footer
    /// (for example <c>28-12-2026 14:30</c>).
    /// </summary>
    public static string Timestamp(DateTimeOffset instant)
        => instant.ToLocalTime().ToString("dd-MM-yyyy HH:mm", CultureInfo.InvariantCulture);

    /// <summary>
    /// The <c>Disponível</c> cell — the inventory row's state lives here instead of in a separate
    /// <c>Estado</c> column: the version text in the colour chosen by <see cref="AvailableVersionStyle"/>.
    /// </summary>
    internal static Text AvailableVersionCell(SoftwareItem item)
        => new(VersionText(item.AvailableVersion), AvailableVersionStyle(item));

    /// <summary>
    /// Colour of the <c>Disponível</c> cell: <b>yellow</b> when an update is available, <b>green</b> when the
    /// package is installed and known to be up to date, <b>grey</b> (neutral) when the available version is
    /// absent or unknown. Neutral is never green: an unresolved package — out of the lookup scope, not
    /// checked, or a failed lookup — proves nothing about being up to date, and a package that is not
    /// installed is neither updated nor updatable.
    /// </summary>
    internal static Style AvailableVersionStyle(SoftwareItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (item.UpdateAvailable)
        {
            return new Style(Color.Yellow);
        }

        if (item.IsInstalled && item.AvailableVersion is { IsKnown: true })
        {
            return new Style(Color.Green);
        }

        return new Style(Color.Grey);
    }
}
