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
/// Cancelling the load (Ctrl+C on the cancellable progress in <see cref="InventoryLoader"/>) throws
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
/// A fuzzy search (<see cref="FuzzySearch"/>) can narrow the filtered list on top of the view filter: the
/// "Pesquisar na lista…" action asks for a query (Ctrl+C backs out with the search unchanged, an empty query
/// clears it) and the rendered list states the active query and the <c>N de M</c> match count. The search
/// narrows both the table and the packages offered by the Actualizar / Desinstalar checklists. Each checklist
/// additionally asks for a query before the multi-select prompt (empty = all candidates, Ctrl+C = back to
/// the list) so the operator can type a few letters and pick only the fuzzy-matched packages, ranked by
/// match quality; the Actualizar checklist still excludes packages with no available update (see
/// <see cref="SelectionCandidates"/>).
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
        Search,
        ClearSearch,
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

        // Active fuzzy search over the already-filtered list; null means no search. It composes with the view
        // filter (applied above) and narrows both the rendered table and the operation checklists below.
        string? searchQuery = null;

        // The list stays loaded in memory for the whole loop: going back from a selection prompt re-renders
        // the same snapshot (no winget run) and the operator keeps the list they were working on.
        while (true)
        {
            IReadOnlyList<SoftwareItem> displayed = FuzzySearch.Filter(items, searchQuery);
            if (searchQuery is not null)
            {
                logger.LogInformation(
                    "Inventory: search '{Query}' shows {Shown} of {Filtered} filtered package(s).",
                    searchQuery,
                    displayed.Count,
                    items.Count);
            }

            RenderList(displayed, state, hidden, total, items.Count, searchQuery);

            InventoryAction action = UiPrompt.Select(canceller, CreateActionPrompt(searchQuery));
            if (action == InventoryAction.Back)
            {
                return UiResult.Nothing();
            }

            if (action == InventoryAction.Search)
            {
                // Ctrl+C at the search prompt leaves the current search untouched; both paths return to the list.
                searchQuery = await PromptSearchAsync(searchQuery, cancellationToken);
                continue;
            }

            if (action == InventoryAction.ClearSearch)
            {
                logger.LogInformation("Inventory: search cleared.");
                searchQuery = null;
                continue;
            }

            SoftwareOperationKind kind = ToKind(action);

            // Never open an empty prompt: "Actualizar" only offers packages with an available update, so a
            // list with no updates has nothing to check and is reported instead of rendering a blank
            // checklist. "Desinstalar" keeps the whole filtered list, so it can only be empty when the
            // filter hid everything (already handled above, before the loop).
            IReadOnlyList<SoftwareItem> candidates = SelectionCandidates(displayed, kind);
            if (candidates.Count == 0)
            {
                logger.LogInformation(
                    "Inventory: {Kind} has no candidates in the current list ({Mode}, updates only {UpdatesOnly}).",
                    kind,
                    mode,
                    updatesOnly ? "on" : "off");
                string message = kind == SoftwareOperationKind.Upgrade
                    ? $"Não há actualizações disponíveis nesta lista ({InventoryFilter.Summary(viewOptions)})."
                    : $"Não há pacotes para desinstalar nesta lista ({InventoryFilter.Summary(viewOptions)}).";
                if (searchQuery is not null)
                {
                    // The search narrowed the list (or the search only matched non-updatable packages):
                    // explain and stay on the list so the operator can clear or change the search.
                    ShowInfo(
                        $"{message} A pesquisa activa ('{searchQuery}') limita a lista mostrada.");
                    continue;
                }

                return UiResult.Ok(message);
            }

            // Checklist search: the operator types a query to narrow the candidates before choosing. Empty
            // means every candidate; Ctrl+C returns to the list. The candidates were already narrowed by
            // SelectionCandidates above (Actualizar excludes packages without an available update), so the
            // fuzzy search only ever narrows that set.
            string? typedQuery = await UiPrompt.TextOrCancelledAsync(
                canceller,
                CreateChecklistSearchPrompt(kind),
                cancellationToken);
            if (typedQuery is null)
            {
                logger.LogInformation("Inventory: {Kind} checklist search cancelled; back to the list.", kind);
                continue;
            }

            string checklistQuery = typedQuery.Trim();
            IReadOnlyList<SoftwareItem> offered = checklistQuery.Length == 0
                ? candidates
                : FuzzySearch.Filter(candidates, checklistQuery);
            if (offered.Count == 0)
            {
                logger.LogInformation(
                    "Inventory: {Kind} checklist search '{Query}' matched no candidate.",
                    kind,
                    checklistQuery);
                ShowInfo($"Nenhum pacote corresponde a '{checklistQuery}' nesta lista.");
                continue;
            }

            // An empty result means the operator left the prompt with Esc / Ctrl+C ("voltar à lista") or
            // confirmed nothing: both go back to the list instead of closing the flow.
            List<SoftwareItem> selected = UiPrompt.MultiSelect(canceller, CreateSelectionPrompt(kind, offered));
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
            // Cancelling the batch (Ctrl+C) is not an exception: the batch keeps the outcomes of the
            // packages that already completed and reports how many of the requested ones finished.
            PackageBatchResult batch = await packageOperations.RunAsync(kind, requests, cancellationToken);

            return PackageOperations.Summarize(kind, batch);
        }
    }

    private async Task<string?> PromptSearchAsync(string? activeQuery, CancellationToken cancellationToken)
    {
        string? typed = await UiPrompt.TextOrCancelledAsync(
            canceller,
            CreateSearchPrompt(activeQuery),
            cancellationToken);
        if (typed is null)
        {
            // Ctrl+C at the search prompt: back to the list with the active search unchanged.
            logger.LogInformation("Inventory: search prompt cancelled; back to the list.");
            return activeQuery;
        }

        string trimmed = typed.Trim();
        if (trimmed.Length == 0)
        {
            logger.LogInformation("Inventory: search cleared (empty query).");
            return null;
        }

        logger.LogInformation("Inventory: search set to '{Query}'.", trimmed);
        return trimmed;
    }

    private void RenderList(
        IReadOnlyList<SoftwareItem> displayed,
        SoftwareState state,
        int hidden,
        int total,
        int filteredCount,
        string? searchQuery)
    {
        AnsiConsole.WriteLine();

        // The caption states the active view filter (and the active search when there is one) so the table
        // is never silently narrowed. TableTitle renders its caption as markup, so the operator's query is
        // escaped like every other dynamic value.
        string captionNote = searchQuery is null
            ? InventoryFilter.CaptionNote(viewOptions)
            : $"{InventoryFilter.CaptionNote(viewOptions)} · pesquisa: '{Markup.Escape(searchQuery)}'";
        AnsiConsole.Write(Tables.Inventory(displayed, captionNote));
        AnsiConsole.WriteLine();

        AnsiConsole.MarkupLine(
            $"[grey]Filtro activo: {Markup.Escape(InventoryFilter.Summary(viewOptions))} — " +
            $"{hidden} de {total} pacote(s) oculto(s). Altere os filtros no menu principal.[/]");

        if (searchQuery is not null)
        {
            // Active search indicator: the query and how many of the filtered packages match it.
            AnsiConsole.MarkupLine(
                $"[grey]Pesquisa activa: '{Markup.Escape(searchQuery)}' — " +
                $"{displayed.Count} de {filteredCount} pacote(s) correspondem. " +
                "Pesquise vazio ou escolha \"Limpar pesquisa\" para limpar.[/]");
        }

        // The coverage summary rides the timestamp line: one short line, and it is the same for a fresh load
        // and for the cached "last list" because it is derived from the snapshot itself.
        string coverageSummary = InventoryCoverage.Summary(displayed) is { } summary
            ? $" · {summary}"
            : string.Empty;
        AnsiConsole.MarkupLine(
            $"[grey]Lista obtida em {Markup.Escape(Tables.Timestamp(state.CapturedAt) + coverageSummary)}.[/]");

        // Only shown when some package on screen has no verified available version (out of the lookup scope,
        // or the lookup failed): those rows stay neutral in the Disponível colour and must not be read as
        // up to date.
        if (InventoryCoverage.FooterNote(displayed) is { } coverage)
        {
            AnsiConsole.MarkupLine($"[grey]{Markup.Escape(coverage)}[/]");
        }

        if (searchQuery is not null && displayed.Count == 0)
        {
            AnsiConsole.MarkupLine(
                $"[yellow]Nenhum pacote corresponde à pesquisa '{Markup.Escape(searchQuery)}' " +
                $"({displayed.Count} de {filteredCount} pacote(s)).[/]");
        }

        AnsiConsole.WriteLine();
    }

    private static void ShowInfo(string message)
    {
        AnsiConsole.WriteLine();
        Panels.Info(message);
        AnsiConsole.WriteLine();
    }

    /// <summary>
    /// Builds the operation prompt. "Voltar ao menu principal" is a visible choice and Esc is wired to the
    /// same result, so leaving the flow never depends on guessing a key. "Pesquisar na lista…" is always
    /// offered; "Limpar pesquisa" appears only while a search is active.
    /// </summary>
    internal static SelectionPrompt<InventoryAction> CreateActionPrompt(string? activeQuery = null)
    {
        bool searching = !string.IsNullOrWhiteSpace(activeQuery);

        var choices = new List<InventoryAction>
        {
            InventoryAction.Upgrade,
            InventoryAction.Uninstall,
            InventoryAction.Search,
        };
        if (searching)
        {
            choices.Add(InventoryAction.ClearSearch);
        }

        choices.Add(InventoryAction.Back);

        string hint = searching
            ? "\"Pesquisar na lista\" muda a pesquisa; \"Limpar pesquisa\" mostra a lista filtrada inteira; Esc volta ao menu principal."
            : "Actualizar ou desinstalar pacotes desta lista; Esc volta ao menu principal.";

        var prompt = new SelectionPrompt<InventoryAction>()
            .Title(
                "[bold]Operação[/]\n" +
                (searching ? $"[grey]Pesquisa activa: '{Markup.Escape(activeQuery!)}'[/]\n" : string.Empty) +
                $"[grey]{Markup.Escape(hint)}[/]")
            .PageSize(10)
            .AddChoices(choices)
            .UseConverter(ActionLabel)
            .HighlightStyle(Styles.Highlight)
            .AddCancelResult(InventoryAction.Back);

        return prompt;
    }

    /// <summary>
    /// Prompt asking for the inventory search query. A <see cref="TextPrompt{T}"/> has no Esc handling, so
    /// the prompt names both ways back to the list on the prompt itself: an empty answer clears the search,
    /// Ctrl+C cancels the prompt and keeps the current search (see <see cref="UiPrompt.TextOrCancelledAsync"/>).
    /// </summary>
    internal static TextPrompt<string> CreateSearchPrompt(string? activeQuery = null)
    {
        string title = "[bold]Pesquisar na lista[/] [grey](subsequência do nome ou id · vazio limpa a pesquisa · Ctrl+C volta à lista)[/]";
        if (!string.IsNullOrWhiteSpace(activeQuery))
        {
            title += $" [grey](pesquisa activa: '{Markup.Escape(activeQuery)}')[/]";
        }

        return new TextPrompt<string>(title + ":")
            .AllowEmpty()
            .PromptStyle(Styles.Accent);
    }

    /// <summary>
    /// Prompt asking for the checklist search query (Actualizar / Desinstalar): an empty answer keeps every
    /// candidate and Ctrl+C returns to the list. The offered packages are then narrowed with
    /// <see cref="FuzzySearch"/> before the multi-select prompt.
    /// </summary>
    internal static TextPrompt<string> CreateChecklistSearchPrompt(SoftwareOperationKind kind)
        => new TextPrompt<string>(
                $"[bold]Pesquisar pacotes a {Verb(kind)}[/] " +
                "[grey](subsequência do nome ou id · vazio mostra todos · Ctrl+C volta à lista)[/]:")
            .AllowEmpty()
            .PromptStyle(Styles.Accent);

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
        IReadOnlyList<SoftwareItem> candidates = SelectionCandidates(items, kind);
        var prompt = new MultiSelectionPrompt<SoftwareItem>()
            .Title(
                $"[bold]Seleccione os pacotes a {Verb(kind)} ({candidates.Count})[/]\n" +
                "[grey]Esc volta à lista (a lista mantém-se, sem recarregar).[/]")
            .NotRequired()
            .PageSize(25)
            .UseConverter(ChoiceLabels.Installed)
            .HighlightStyle(Styles.Highlight)
            .AddChoices(candidates)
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
        InventoryAction.Search => "Pesquisar na lista…",
        InventoryAction.ClearSearch => "Limpar pesquisa",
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
