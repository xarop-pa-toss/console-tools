using Microsoft.Extensions.Logging;
using MotorDArranque.Tui.Cancellation;
using MotorDArranque.Tui.Presentation;
using Spectre.Console;

namespace MotorDArranque.Tui.Menus;

/// <summary>
/// The "Filtros" dialog for the inventory list: a radio choice between <b>Instalado por WinGet/Loja</b> and
/// <b>Gerido por WinGet/Loja</b>, plus a checkbox toggle for <b>Só com actualizações disponíveis</b>.
/// </summary>
/// <remarks>
/// <para>
/// The dialog edits the per-session <see cref="InventoryViewOptions"/> in place and re-prompts after every
/// choice, so the radio (◉/○) and checkbox ([x]/[ ]) glyphs re-render with the new state immediately — the
/// same toggle-in-place behaviour the old single filter toggle had. "Voltar", Esc and Ctrl+C (which the
/// prompt routes through its Esc cancel result) all leave the dialog back to the main menu.
/// </para>
/// <para>
/// Nothing is loaded, filtered or cached here: the filter is applied by the inventory screen (and the
/// package builder) at presentation time, so changing it never runs winget.
/// </para>
/// </remarks>
public sealed class InventoryFilterScreen(
    InventoryViewOptions viewOptions,
    OperationCanceller canceller,
    ILogger<InventoryFilterScreen> logger)
{
    internal enum FilterChoice
    {
        InstalledByWingetOrStore,
        ManagedByWingetOrStore,
        UpdatesToggle,
        Back,
    }

    /// <summary>Runs the dialog loop until the operator chooses "Voltar" or presses Esc / Ctrl+C.</summary>
    public void Run()
    {
        while (true)
        {
            FilterChoice choice = UiPrompt.Select(canceller, CreatePrompt(viewOptions));
            if (choice == FilterChoice.Back)
            {
                return;
            }

            ApplyChoice(viewOptions, choice);
            logger.LogInformation(
                "Inventory filters: mode {Mode}, updates only {UpdatesOnly}.",
                viewOptions.Mode,
                viewOptions.HasAvailableUpdatesOnly);
        }
    }

    /// <summary>
    /// Applies a dialog choice to <paramref name="options"/>: the two mode choices are mutually exclusive
    /// (radio), the updates choice flips the checkbox. "Voltar" changes nothing.
    /// </summary>
    internal static void ApplyChoice(InventoryViewOptions options, FilterChoice choice)
    {
        ArgumentNullException.ThrowIfNull(options);

        switch (choice)
        {
            case FilterChoice.InstalledByWingetOrStore:
                options.Mode = InventoryFilterMode.InstalledByWingetOrStore;
                break;
            case FilterChoice.ManagedByWingetOrStore:
                options.Mode = InventoryFilterMode.ManagedByWingetOrStore;
                break;
            case FilterChoice.UpdatesToggle:
                options.HasAvailableUpdatesOnly = !options.HasAvailableUpdatesOnly;
                break;
            default:
                break;
        }
    }

    /// <summary>Builds the radio/checkbox prompt for the current <paramref name="options"/> state.</summary>
    internal static SelectionPrompt<FilterChoice> CreatePrompt(InventoryViewOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var prompt = new SelectionPrompt<FilterChoice>()
            .Title(
                "[bold]Filtros da lista de programas[/]\n" +
                "[grey]Radio: filtro de origem · checkbox: só com actualizações · Voltar/Esc fecha.[/]\n" +
                "[grey]\"Instalado por\" é melhor esforço: só alguns programas instalados pelo WinGet deixam rasto.[/]")
            .PageSize(10)
            .AddChoices(
                FilterChoice.InstalledByWingetOrStore,
                FilterChoice.ManagedByWingetOrStore,
                FilterChoice.UpdatesToggle,
                FilterChoice.Back)
            .UseConverter(choice => Label(choice, options))
            .HighlightStyle(Styles.Highlight)
            .AddCancelResult(FilterChoice.Back);

        return prompt;
    }

    /// <summary>Label of one dialog choice with its current glyph state (◉/○ for radio, [x]/[ ] for checkbox).</summary>
    internal static string Label(FilterChoice choice, InventoryViewOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return choice switch
        {
            FilterChoice.InstalledByWingetOrStore => Radio(
                options.Mode == InventoryFilterMode.InstalledByWingetOrStore,
                InventoryFilter.ModeName(InventoryFilterMode.InstalledByWingetOrStore)),
            FilterChoice.ManagedByWingetOrStore => Radio(
                options.Mode == InventoryFilterMode.ManagedByWingetOrStore,
                InventoryFilter.ModeName(InventoryFilterMode.ManagedByWingetOrStore)),
            FilterChoice.UpdatesToggle => Checkbox(options.HasAvailableUpdatesOnly, "Só com actualizações disponíveis"),
            _ => "Voltar",
        };
    }

    private static string Radio(bool selected, string text)
        => selected ? $"[green]◉[/] {Markup.Escape(text)}" : $"○ {Markup.Escape(text)}";

    private static string Checkbox(bool isChecked, string text)
    {
        // [x] / [ ] would be parsed as Spectre markup, so the glyph is escaped.
        string glyph = Markup.Escape(isChecked ? "[x]" : "[ ]");
        return isChecked ? $"[green]{glyph}[/] {Markup.Escape(text)}" : $"{glyph} {Markup.Escape(text)}";
    }
}
