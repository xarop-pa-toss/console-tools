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

/// <summary>
/// "Instalar programa": search the winget catalog, queue the picked programs in a list (deduplicated by
/// id, case-insensitive) and install the list through <see cref="PackageOperations"/> when the operator
/// confirms.
/// </summary>
/// <remarks>
/// <para>
/// Replaces the old "type the package id" prompt: the operator no longer needs to know the id — they
/// search the catalog (<see cref="ISoftwareCatalog"/>), multi-select results and see the queue in a table
/// before installing. The queue is the same pure <see cref="PackageBuilder"/> model the package builder
/// uses (add / dedupe / remove, no I/O), and each queued entry becomes a
/// <see cref="SoftwarePackageRequest"/> with a null version, so the Core adapter installs the latest
/// available version.
/// </para>
/// <para>
/// Both long steps stay cancellable (Ctrl+C / "q" on the live status): a cancelled search returns to the
/// queue with the picks intact; a cancelled install batch keeps the outcomes of the packages that already
/// completed and is summarized honestly by <see cref="PackageOperations.Summarize(SoftwareOperationKind, PackageBatchResult)"/>.
/// An empty queue never reaches the install confirm: with nothing queued the flow only offers the search
/// prompt, and a blank query leaves for the main menu.
/// </para>
/// <para>
/// Every prompt goes through <see cref="UiPrompt"/>, so Esc and Ctrl+C always map to cancel/back: the
/// search text prompt returns to the previous step, the step / selection / remove prompts take their
/// cancel result, and the install confirm cancels to "no" (back to the queue). Ctrl+C never exits the app.
/// </para>
/// </remarks>
public sealed class InstallScreen(
    ISoftwareCatalog catalog,
    PackageOperations packageOperations,
    OperationCanceller canceller,
    ILogger<InstallScreen> logger)
{
    internal enum InstallStep
    {
        Search,
        Install,
        Remove,
        Cancel,
    }

    /// <summary>Result of one visit to the search prompt, used to decide whether the flow stays or leaves.</summary>
    internal enum SearchOutcome
    {
        /// <summary>Blank query: the operator left the search prompt without searching.</summary>
        Back,

        /// <summary>The search ran (results added, empty, failed or cancelled) and the flow continues.</summary>
        Done,
    }

    /// <summary>Runs the install flow until the operator installs the list, cancels or leaves.</summary>
    public async Task<UiResult> RunAsync(CancellationToken cancellationToken = default)
    {
        var queue = new PackageBuilder();

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (queue.Packages.Count == 0)
            {
                // Nothing queued yet: the search prompt is the entry point, and a blank query leaves the
                // flow (no empty install prompt is ever shown).
                if (await SearchAndAddAsync(queue, cancellationToken) == SearchOutcome.Back)
                {
                    logger.LogInformation("Install: left without any program queued.");
                    return UiResult.Nothing();
                }

                continue;
            }

            RenderQueue(queue.Packages);
            InstallStep step = UiPrompt.Select(canceller, CreateStepPrompt(queue.Packages.Count));
            switch (step)
            {
                case InstallStep.Search:
                    await SearchAndAddAsync(queue, cancellationToken);
                    break;

                case InstallStep.Remove:
                    RemoveFromQueue(queue);
                    break;

                case InstallStep.Install:
                    if (!await UiPrompt.ConfirmAsync(
                            canceller,
                            $"Instalar {queue.Packages.Count} programa(s) da lista?",
                            cancellationToken: cancellationToken))
                    {
                        logger.LogInformation("Install: installation declined; back to the list.");
                        break;
                    }

                    return await InstallQueueAsync(queue, cancellationToken);

                default:
                    logger.LogInformation("Install: cancelled with {Count} program(s) queued.", queue.Packages.Count);
                    return UiResult.Nothing();
            }
        }
    }

    /// <summary>Prompt asking for the catalog search text; the empty answer is the visible way back.</summary>
    internal static TextPrompt<string> CreateSearchPrompt() => new TextPrompt<string>(
            "[bold]Pesquisar programa no catálogo do WinGet[/] (vazio para voltar):")
        .AllowEmpty()
        .PromptStyle(Styles.Accent);

    /// <summary>Builds the queue menu prompt: the queued count rides the title and the install entry.</summary>
    internal static SelectionPrompt<InstallStep> CreateStepPrompt(int queuedCount)
    {
        var prompt = new SelectionPrompt<InstallStep>()
            .Title(
                $"[bold]Lista de instalação: {queuedCount} programa(s)[/]\n" +
                "[grey]Procure mais programas, instale a lista ou cancele; Esc cancela.[/]")
            .PageSize(10)
            .AddChoices(InstallStep.Search, InstallStep.Install, InstallStep.Remove, InstallStep.Cancel)
            .UseConverter(step => StepLabel(step, queuedCount))
            .HighlightStyle(Styles.Highlight)
            .AddCancelResult(InstallStep.Cancel);

        return prompt;
    }

    /// <summary>Multi-select prompt over catalog results; Esc returns to the queue without adding anything.</summary>
    internal static MultiSelectionPrompt<SoftwareSearchResult> CreateSearchSelectionPrompt(
        IReadOnlyList<SoftwareSearchResult> results)
    {
        ArgumentNullException.ThrowIfNull(results);

        var prompt = new MultiSelectionPrompt<SoftwareSearchResult>()
            .Title(
                "[bold]Seleccione os programas a adicionar à lista de instalação[/]\n" +
                "[grey]Esc volta à lista sem adicionar nada.[/]")
            .NotRequired()
            .PageSize(20)
            .UseConverter(ChoiceLabels.SearchResult)
            .HighlightStyle(Styles.Highlight)
            .AddChoices(results)
            .AddCancelResult(new List<SoftwareSearchResult>());

        prompt.InstructionsText = "[grey]Espaço = marcar/desmarcar · Enter = confirmar · Esc = voltar[/]";

        return prompt;
    }

    /// <summary>
    /// Selection prompt over the queued packages, returning the index of the entry to remove, or <c>-1</c>
    /// when Esc leaves the queue unchanged.
    /// </summary>
    internal static SelectionPrompt<int> CreateRemovePrompt(IReadOnlyList<PackageRequirement> packages)
    {
        ArgumentNullException.ThrowIfNull(packages);

        var prompt = new SelectionPrompt<int>()
            .Title(
                "[bold]Remover programa da lista de instalação[/]\n" +
                "[grey]Esc volta à lista sem remover nada.[/]")
            .PageSize(15)
            .AddChoices(Enumerable.Range(0, packages.Count))
            .UseConverter(index => ChoiceLabels.QueueEntry(packages[index]))
            .HighlightStyle(Styles.Highlight)
            .AddCancelResult(-1);

        return prompt;
    }

    /// <summary>Prompt label for a queue step; the install entry carries the queued count.</summary>
    internal static string StepLabel(InstallStep step, int queuedCount) => step switch
    {
        InstallStep.Search => "Procurar e adicionar programa",
        InstallStep.Install => $"Instalar a lista ({queuedCount} programa(s))",
        InstallStep.Remove => "Remover programa da lista",
        _ => "Cancelar",
    };

    private async Task<SearchOutcome> SearchAndAddAsync(PackageBuilder queue, CancellationToken cancellationToken)
    {
        // A TextPrompt has no Esc handling, so the empty answer is the visible way back to the queue menu
        // (or to the main menu when nothing is queued yet); Ctrl+C cancels the prompt through UiPrompt and
        // yields the same empty answer.
        string query = await UiPrompt.TextAsync(canceller, CreateSearchPrompt(), cancellationToken);

        string trimmed = query.Trim();
        if (trimmed.Length == 0)
        {
            return SearchOutcome.Back;
        }

        OperationResult<IReadOnlyList<SoftwareSearchResult>> search;
        try
        {
            search = await CatalogSearch.RunAsync(catalog, canceller, trimmed, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Cancelled search: the queue keeps the programs already picked.
            logger.LogInformation("Install: search '{Query}' cancelled by the operator; queue kept.", trimmed);
            AnsiConsole.WriteLine();
            Panels.Info("Pesquisa cancelada. A lista de instalação mantém os programas já escolhidos.");
            AnsiConsole.WriteLine();
            return SearchOutcome.Done;
        }

        if (!search.IsSuccess || search.Value is null)
        {
            AnsiConsole.WriteLine();
            Panels.Error(ErrorText.Describe(search.Error, "Não foi possível pesquisar no catálogo do WinGet."));
            AnsiConsole.WriteLine();
            return SearchOutcome.Done;
        }

        IReadOnlyList<SoftwareSearchResult> results = search.Value;
        if (results.Count == 0)
        {
            AnsiConsole.WriteLine();
            Panels.Info($"Sem resultados no catálogo para '{trimmed}'.");
            AnsiConsole.WriteLine();
            return SearchOutcome.Done;
        }

        logger.LogInformation("Install: search '{Query}' returned {Count} result(s).", trimmed, results.Count);

        List<SoftwareSearchResult> selected = UiPrompt.MultiSelect(canceller, CreateSearchSelectionPrompt(results));
        if (selected.Count == 0)
        {
            logger.LogInformation("Install: nothing picked from the results for '{Query}'.", trimmed);
            return SearchOutcome.Done;
        }

        int added = queue.AddSearchResults(selected);
        ShowAdded(added, selected.Count - added);
        return SearchOutcome.Done;
    }

    private void RemoveFromQueue(PackageBuilder queue)
    {
        int index = UiPrompt.Select(canceller, CreateRemovePrompt(queue.Packages));
        if (index < 0 || index >= queue.Packages.Count)
        {
            return;
        }

        string id = queue.Packages[index].Id;
        if (!queue.Remove(id))
        {
            return;
        }

        logger.LogInformation("Install: removed '{PackageId}' from the queue.", id);
        AnsiConsole.WriteLine();
        Panels.Info($"Removido da lista: {id}");
        AnsiConsole.WriteLine();
    }

    private async Task<UiResult> InstallQueueAsync(PackageBuilder queue, CancellationToken cancellationToken)
    {
        IReadOnlyList<SoftwarePackageRequest> requests = queue.Packages
            .Select(package => new SoftwarePackageRequest
            {
                Id = package.Id,
                // Catalog picks carry no version: null asks Core for the latest available version.
                Version = package.Version,
                Source = package.Source,
            })
            .ToList();

        logger.LogInformation("Install: installing {Count} queued program(s).", requests.Count);

        PackageBatchResult batch = await packageOperations.RunAsync(
            SoftwareOperationKind.Install,
            requests,
            cancellationToken);

        return PackageOperations.Summarize(SoftwareOperationKind.Install, batch);
    }

    private static void RenderQueue(IReadOnlyList<PackageRequirement> packages)
    {
        AnsiConsole.WriteLine();
        AnsiConsole.Write(Tables.PackageDraft(packages, "Programas a instalar"));
        AnsiConsole.WriteLine();
    }

    private static void ShowAdded(int added, int duplicates)
    {
        AnsiConsole.WriteLine();
        Panels.Info(duplicates > 0
            ? $"Adicionado(s) {added} programa(s) à lista ({duplicates} já estavam na lista)."
            : $"Adicionado(s) {added} programa(s) à lista.");
        AnsiConsole.WriteLine();
    }
}
