using Microsoft.Extensions.Logging;
using MotorDArranque.Core.Results;
using MotorDArranque.Core.Software;
using MotorDArranque.Core.Tools;
using MotorDArranque.Tui.Cancellation;
using MotorDArranque.Tui.Presentation;
using MotorDArranque.Tui.Rendering;
using MotorDArranque.Tui.Utils;
using Spectre.Console;

namespace MotorDArranque.Tui.Menus;

/// <summary>Where the inventory screen takes its snapshot from.</summary>
public enum InventoryLoadSource
{
    /// <summary>Run a full winget inventory (export + available versions) and cache the resulting snapshot.</summary>
    Full,

    /// <summary>
    /// Show the last cached full snapshot — no winget run. Offered by the menu only when a cache exists, and
    /// still reported cleanly if the cache disappeared in between.
    /// </summary>
    Cache,
}

/// <summary>
/// Local inventory flow: load the inventory through Core (progress rendered here, never in Core), show it
/// as a Spectre table, then let the operator upgrade or uninstall a selection.
/// </summary>
/// <remarks>
/// <para>
/// Cancelling the load (Ctrl+C / "q" on the cancellable progress in <see cref="InventoryLoader"/>) throws
/// <see cref="OperationCanceledException"/> out of this flow before anything is cached, and
/// <see cref="MainMenu"/> returns silently to the menu — no notice and no partial snapshot.
/// Cancelling an upgrade/uninstall batch is handled inside <see cref="PackageOperations"/> and returns the
/// outcomes of the packages that completed, with no cancellation message.
/// </para>
/// <para>
/// Everything happens inside this one flow — there is no recursion back into the inventory from an
/// operations menu, which is what the old <c>ListagemProgramas</c>/<c>ProgOpsMenu</c> pair did. The flow
/// returns a single <see cref="UiResult"/>; the main menu renders it once. A full load stores the snapshot
/// in <see cref="InventoryCache"/>; the view filter (<see cref="InventoryFilter"/>: radio mode — installed by
/// or managed by WinGet/Store — plus the updates-only toggle) is applied here, at presentation time, so
/// changing it or re-opening the cached list never reloads. The active filter is always stated in the table
/// caption, the footer, the log line and the empty-result message.
/// </para>
/// <para>
/// Once loaded, the screen loops on the rendered list: the action prompt exposes "Voltar ao menu principal"
/// (and Esc) and the selection prompt states on-prompt that Esc returns to the list — both back paths keep
/// the snapshot already in memory, so going back never triggers another winget run. The "Actualizar"
/// checklist offers only packages with an available update; "Desinstalar" offers the whole filtered list
/// (see <see cref="SelectionCandidates"/>).
/// </para>
/// <para>
/// A load scoped by the active filter (<see cref="InventoryLoader"/>) leaves the out-of-scope packages
/// without an available version, and the cached "last list" keeps that state. Those rows render neutral and
/// unpromising — never as up to date — and <see cref="InventoryCoverage"/> states in the footer how many of
/// the shown packages were actually checked.
/// </para>
/// </remarks>
public sealed class InventoryScreen(
    InventoryLoader loader,
    InventoryCache cache,
    InventoryViewOptions viewOptions,
    PackageOperations packageOperations,
    OperationCanceller canceller,
    ILogger<InventoryScreen> logger)
{
    internal enum InventoryAction
    {
        Upgrade,
        Uninstall,
        Back,
    }

    /// <summary>Runs the inventory flow, loading the snapshot from <paramref name="source"/>.</summary>
    public async Task<UiResult> RunAsync(
        InventoryLoadSource source = InventoryLoadSource.Full,
        CancellationToken cancellationToken = default)
    {
        OperationResult<SoftwareState> inventory = source == InventoryLoadSource.Cache
            ? LoadCached()
            : await LoadFullAsync(cancellationToken);

        SoftwareState? state = inventory.Value;
        if (!inventory.IsSuccess || state is null)
        {
            return UiResult.Failure(ErrorText.Describe(inventory.Error, "Não foi possível obter a lista de programas."));
        }

        // Snapshot the filter once: the dialog that edits it lives in the main menu, not inside this loop.
        InventoryFilterMode mode = viewOptions.Mode;
        bool updatesOnly = viewOptions.HasAvailableUpdatesOnly;
        InventoryFilterResult filtered = InventoryFilter.Apply(state.Items, mode, updatesOnly);
        IReadOnlyList<SoftwareItem> items = filtered.Items;
        int total = filtered.Total;
        int hidden = filtered.Hidden;

        logger.LogInformation(
            "Inventory: {Shown} of {Total} package(s) shown ({Hidden} hidden; filter: {Mode}, updates only {UpdatesOnly}; {Updates} with an update available; {Resolved} with a verified available version; source {Source}; snapshot {CapturedAt:o}).",
            items.Count,
            total,
            hidden,
            mode,
            updatesOnly ? "on" : "off",
            items.Count(item => item.UpdateAvailable),
            InventoryCoverage.ResolvedCount(items),
            source,
            state.CapturedAt);

        if (items.Count == 0)
        {
            if (total == 0)
            {
                string origin = source == InventoryLoadSource.Cache
                    ? $"A última lista (obtida em {Tables.Timestamp(state.CapturedAt)}) não tem"
                    : "Não foram encontrados";
                return UiResult.Ok($"{origin} programas instalados pelo WinGet.");
            }

            // The list itself is not empty — the active view filter hides every item. Say which one.
            return UiResult.Ok(
                $"O filtro activo ({InventoryFilter.Summary(viewOptions)}) oculta os {total} pacote(s) desta lista. " +
                "Altere os filtros no menu principal para os ver.");
        }

        // The list stays loaded in memory for the whole loop: going back from a selection prompt re-renders
        // the same snapshot (no winget run) and the operator keeps the list they were working on.
        while (true)
        {
            RenderList(items, state, hidden, total);

            InventoryAction action = UiPrompt.Select(canceller, CreateActionPrompt());
            if (action == InventoryAction.Back)
            {
                return UiResult.Nothing();
            }

            SoftwareOperationKind kind = ToKind(action);

            // Never open an empty prompt: "Actualizar" only offers packages with an available update, so a
            // list with no updates has nothing to check and is reported instead of rendering a blank
            // checklist. "Desinstalar" keeps the whole filtered list, so it can only be empty when the
            // filter hid everything (already handled above, before the loop).
            IReadOnlyList<SoftwareItem> candidates = SelectionCandidates(items, kind);
            if (candidates.Count == 0)
            {
                logger.LogInformation(
                    "Inventory: {Kind} has no candidates in the current list ({Mode}, updates only {UpdatesOnly}).",
                    kind,
                    mode,
                    updatesOnly ? "on" : "off");
                return UiResult.Ok(kind == SoftwareOperationKind.Upgrade
                    ? $"Não há actualizações disponíveis nesta lista ({InventoryFilter.Summary(viewOptions)})."
                    : $"Não há pacotes para desinstalar nesta lista ({InventoryFilter.Summary(viewOptions)}).");
            }

            // An empty result means the operator left the prompt with Esc / Ctrl+C ("voltar à lista") or
            // confirmed nothing: both go back to the list instead of closing the flow.
            List<SoftwareItem> selected = UiPrompt.MultiSelect(canceller, CreateSelectionPrompt(kind, candidates));
            if (selected.Count == 0)
            {
                logger.LogInformation("Inventory: {Kind} returned to the list without a selection.", kind);
                continue;
            }

            if (!await UiPrompt.ConfirmAsync(
                    canceller,
                    $"Confirmar {Verb(kind)} de {selected.Count} pacote(s)?",
                    cancellationToken: cancellationToken))
            {
                logger.LogInformation("Inventory: {Kind} cancelled by the operator; back to the list.", kind);
                continue;
            }

            IReadOnlyList<SoftwarePackageRequest> requests = selected.Select(ToRequest).ToList();
            // Cancelling the batch (Ctrl+C / "q") is not an exception: the batch keeps the outcomes of the
            // packages that already completed and reports how many of the requested ones finished.
            PackageBatchResult batch = await packageOperations.RunAsync(kind, requests, cancellationToken);

            return PackageOperations.Summarize(kind, batch);
        }
    }

    private void RenderList(IReadOnlyList<SoftwareItem> items, SoftwareState state, int hidden, int total)
    {
        AnsiConsole.WriteLine();
        AnsiConsole.Write(Tables.Inventory(items, InventoryFilter.CaptionNote(viewOptions)));
        AnsiConsole.WriteLine();

        AnsiConsole.MarkupLine(
            $"[grey]Filtro activo: {Markup.Escape(InventoryFilter.Summary(viewOptions))} — " +
            $"{hidden} de {total} pacote(s) oculto(s). Altere os filtros no menu principal.[/]");

        // The coverage summary rides the timestamp line: one short line, and it is the same for a fresh load
        // and for the cached "last list" because it is derived from the snapshot itself.
        string coverageSummary = InventoryCoverage.Summary(items) is { } summary
            ? $" · {summary}"
            : string.Empty;
        AnsiConsole.MarkupLine(
            $"[grey]Lista obtida em {Markup.Escape(Tables.Timestamp(state.CapturedAt) + coverageSummary)}.[/]");

        // Only shown when some package on screen has no verified available version (out of the lookup scope,
        // or the lookup failed): those rows stay neutral in the Disponível colour and must not be read as
        // up to date.
        if (InventoryCoverage.FooterNote(items) is { } coverage)
        {
            AnsiConsole.MarkupLine($"[grey]{Markup.Escape(coverage)}[/]");
        }

        AnsiConsole.WriteLine();
    }

    /// <summary>
    /// Builds the operation prompt. "Voltar ao menu principal" is a visible choice and Esc is wired to the
    /// same result, so leaving the flow never depends on guessing a key.
    /// </summary>
    internal static SelectionPrompt<InventoryAction> CreateActionPrompt()
    {
        var prompt = new SelectionPrompt<InventoryAction>()
            .Title(
                "[bold]Operação[/]\n" +
                "[grey]Actualizar ou desinstalar pacotes desta lista; Esc volta ao menu principal.[/]")
            .PageSize(10)
            .AddChoices(InventoryAction.Upgrade, InventoryAction.Uninstall, InventoryAction.Back)
            .UseConverter(ActionLabel)
            .HighlightStyle(Styles.Highlight)
            .AddCancelResult(InventoryAction.Back);

        return prompt;
    }

    /// <summary>
    /// Builds the multi-select prompt. Esc is wired to "no selection", which the caller treats as "voltar à
    /// lista": the way back is written on the prompt itself rather than left for the operator to discover.
    /// The offered packages are narrowed by <see cref="SelectionCandidates"/>, so an "Actualizar" checklist
    /// can never list a package that has no available update.
    /// </summary>
    internal static MultiSelectionPrompt<SoftwareItem> CreateSelectionPrompt(
        SoftwareOperationKind kind,
        IReadOnlyList<SoftwareItem> items)
    {
        var prompt = new MultiSelectionPrompt<SoftwareItem>()
            .Title(
                $"[bold]Seleccione os pacotes a {Verb(kind)}[/]\n" +
                "[grey]Esc volta à lista (a lista mantém-se, sem recarregar).[/]")
            .NotRequired()
            .PageSize(25)
            .UseConverter(ChoiceLabels.Installed)
            .HighlightStyle(Styles.Highlight)
            .AddChoices(SelectionCandidates(items, kind))
            .AddCancelResult(new List<SoftwareItem>());

        prompt.InstructionsText = "[grey]Espaço = marcar/desmarcar · Enter = confirmar · Esc = voltar à lista[/]";

        return prompt;
    }

    /// <summary>
    /// The packages a selection prompt may offer for <paramref name="kind"/>: <b>Actualizar</b> lists only the
    /// packages with an available update (<see cref="SoftwareItem.UpdateAvailable"/>), because a package with
    /// nothing to upgrade only produces a failing winget run; <b>Desinstalar</b> keeps every package of the
    /// filtered list — any installed package can be removed. Applied on top of the active view filter (the
    /// caller passes the already-filtered list) and again at the prompt boundary, so no caller can put a
    /// non-updatable package into the upgrade checklist.
    /// </summary>
    internal static IReadOnlyList<SoftwareItem> SelectionCandidates(
        IReadOnlyList<SoftwareItem> items,
        SoftwareOperationKind kind)
    {
        ArgumentNullException.ThrowIfNull(items);

        return kind == SoftwareOperationKind.Upgrade
            ? items.Where(item => item.UpdateAvailable).ToList()
            : items;
    }

    private async Task<OperationResult<SoftwareState>> LoadFullAsync(CancellationToken cancellationToken)
    {
        OperationResult<SoftwareState> loaded = await loader.LoadFullAsync(cancellationToken);
        if (loaded.IsSuccess && loaded.Value is not null)
        {
            cache.Save(loaded.Value);
            logger.LogInformation("Inventory: full snapshot ({Count} package(s)) cached.", loaded.Value.Items.Count);
        }

        return loaded;
    }

    private OperationResult<SoftwareState> LoadCached()
    {
        SoftwareState? cached = cache.GetState();
        if (cached is null)
        {
            logger.LogInformation("Inventory: 'last list' requested but no usable cache exists.");
            return OperationResult<SoftwareState>.Failure(
                OperationErrorCode.NotFound,
                "Não existe nenhuma lista guardada. Use 'Carregar lista completa (com actualizações)' primeiro.");
        }

        return OperationResult<SoftwareState>.Success(cached);
    }

    private static string ActionLabel(InventoryAction action) => action switch
    {
        InventoryAction.Upgrade => "Actualizar",
        InventoryAction.Uninstall => "Desinstalar",
        _ => "Voltar ao menu principal",
    };

    private static SoftwareOperationKind ToKind(InventoryAction action) => action == InventoryAction.Upgrade
        ? SoftwareOperationKind.Upgrade
        : SoftwareOperationKind.Uninstall;

    private static string Verb(SoftwareOperationKind kind) => kind == SoftwareOperationKind.Upgrade
        ? "actualizar"
        : "desinstalar";

    private static SoftwarePackageRequest ToRequest(SoftwareItem item) => new()
    {
        Id = item.Id,
        Source = string.IsNullOrWhiteSpace(item.Source) ? null : item.Source,
    };
}
