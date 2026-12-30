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
/// "Criar pacote": builds a <see cref="PackageManifest"/> by pick-and-choose — programs installed on this PC
/// and/or results from a winget catalog search — then asks for a package name and writes the manifest JSON
/// into <see cref="AppPaths.ManifestsDirectory"/> through <see cref="ManifestFile"/>.
/// </summary>
/// <remarks>
/// <para>
/// The builder loops until the operator saves or cancels, so a failed load, an empty search or a duplicate
/// pick only produces feedback and keeps the picks already made. Core does the work (inventory through
/// <see cref="InventoryLoader"/>, catalog search through <see cref="ISoftwareCatalog"/>); the accumulation
/// and dedup rules live in <see cref="PackageBuilder"/>. Installed programs are shown through the same
/// filter mode the operator chose for the inventory view (installed-by / managed-by WinGet-Loja), so the
/// builder and the list agree; the updates-only toggle is an inventory-table refinement and is not applied.
/// Cancelling a load or a search (Ctrl+C / "q" on the live status) returns to the builder menu with the
/// picks already made intact.
/// </para>
/// <para>
/// Every prompt goes through <see cref="UiPrompt"/>, so Esc / Ctrl+C cancel it and return to the previous
/// step — the builder menu, or the builder with the picks intact — and Ctrl+C never exits the app. A prompt
/// cancelled at the "Nome do pacote" step abandons the save and returns to the builder menu.
/// </para>
/// </remarks>
public sealed class PackageBuilderScreen(
    InventoryLoader loader,
    ISoftwareCatalog catalog,
    InventoryViewOptions viewOptions,
    OperationCanceller canceller,
    ILogger<PackageBuilderScreen> logger)
{
    internal enum BuilderStep
    {
        AddInstalled,
        AddFromSearch,
        Save,
        Cancel,
    }

    /// <summary>Runs the package builder flow and returns the outcome of saving (or cancelling).</summary>
    public async Task<UiResult> RunAsync(CancellationToken cancellationToken = default)
    {
        var builder = new PackageBuilder();

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            BuilderStep step = UiPrompt.Select(canceller, CreateStepPrompt(builder.Packages.Count));
            switch (step)
            {
                case BuilderStep.AddInstalled:
                    await AddInstalledAsync(builder, cancellationToken);
                    break;

                case BuilderStep.AddFromSearch:
                    await AddFromSearchAsync(builder, cancellationToken);
                    break;

                case BuilderStep.Save:
                    if (builder.Packages.Count == 0)
                    {
                        AnsiConsole.WriteLine();
                        Panels.Warning("O pacote ainda não tem programas: adicione pelo menos um antes de guardar.");
                        AnsiConsole.WriteLine();
                        continue;
                    }

                    UiResult? saved = await SaveAsync(builder, cancellationToken);
                    if (saved is not null)
                    {
                        return saved;
                    }

                    // Ctrl+C at the package-name prompt: back to the builder menu, picks intact.
                    break;

                default:
                    logger.LogInformation(
                        "Package builder: cancelled with {Count} package(s) picked.",
                        builder.Packages.Count);
                    return UiResult.Nothing();
            }
        }
    }

    /// <summary>Builds the builder menu prompt; the picked count is the visible state of the draft.</summary>
    internal static SelectionPrompt<BuilderStep> CreateStepPrompt(int packageCount)
    {
        var prompt = new SelectionPrompt<BuilderStep>()
            .Title(
                $"[bold]Pacote em construção: {packageCount} programa(s)[/]\n" +
                "[grey]Escolha de onde adicionar programas, guarde o pacote ou cancele; Esc cancela.[/]")
            .PageSize(10)
            .AddChoices(BuilderStep.AddInstalled, BuilderStep.AddFromSearch, BuilderStep.Save, BuilderStep.Cancel)
            .UseConverter(StepLabel)
            .HighlightStyle(Styles.Highlight)
            .AddCancelResult(BuilderStep.Cancel);

        return prompt;
    }

    /// <summary>Multi-select prompt over installed programs; Esc returns to the builder unchanged.</summary>
    /// <summary>Prompt asking for the catalog search text; the empty answer is the visible way back.</summary>
    internal static TextPrompt<string> CreateSearchPrompt() => new TextPrompt<string>(
            "[bold]Pesquisar no catálogo do WinGet[/] (vazio para voltar):")
        .AllowEmpty()
        .PromptStyle(Styles.Accent);

    /// <summary>Prompt asking for the package name; empty answers are rejected, Ctrl+C abandons the save.</summary>
    internal static TextPrompt<string> CreateNamePrompt() => new TextPrompt<string>("[bold]Nome do pacote[/]:")
        .PromptStyle(Styles.Accent)
        .Validate(value => string.IsNullOrWhiteSpace(value)
            ? ValidationResult.Error("Indique um nome para o pacote.")
            : ValidationResult.Success());

    internal static MultiSelectionPrompt<SoftwareItem> CreateInstalledSelectionPrompt(IReadOnlyList<SoftwareItem> items)
    {
        var prompt = new MultiSelectionPrompt<SoftwareItem>()
            .Title(
                "[bold]Seleccione os programas instalados a adicionar ao pacote[/]\n" +
                "[grey]Esc volta ao construtor sem adicionar nada.[/]")
            .NotRequired()
            .PageSize(25)
            .UseConverter(ChoiceLabels.Installed)
            .HighlightStyle(Styles.Highlight)
            .AddChoices(items)
            .AddCancelResult(new List<SoftwareItem>());

        prompt.InstructionsText = "[grey]Espaço = marcar/desmarcar · Enter = confirmar · Esc = voltar[/]";

        return prompt;
    }

    /// <summary>Multi-select prompt over catalog results; Esc returns to the builder unchanged.</summary>
    internal static MultiSelectionPrompt<SoftwareSearchResult> CreateSearchSelectionPrompt(
        IReadOnlyList<SoftwareSearchResult> results)
    {
        var prompt = new MultiSelectionPrompt<SoftwareSearchResult>()
            .Title(
                "[bold]Seleccione os pacotes do catálogo a adicionar ao pacote[/]\n" +
                "[grey]Esc volta ao construtor sem adicionar nada.[/]")
            .NotRequired()
            .PageSize(20)
            .UseConverter(ChoiceLabels.SearchResult)
            .HighlightStyle(Styles.Highlight)
            .AddChoices(results)
            .AddCancelResult(new List<SoftwareSearchResult>());

        prompt.InstructionsText = "[grey]Espaço = marcar/desmarcar · Enter = confirmar · Esc = voltar[/]";

        return prompt;
    }

    private async Task AddInstalledAsync(PackageBuilder builder, CancellationToken cancellationToken)
    {
        OperationResult<SoftwareState> loaded;
        try
        {
            loaded = await loader.LoadFullAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Cancelled inventory load: back to the builder menu with the picks already made intact.
            logger.LogInformation("Package builder: inventory load cancelled by the operator; picks kept.");
            AnsiConsole.WriteLine();
            Panels.Info("Carregamento cancelado. O pacote em construção mantém as escolhas já feitas.");
            AnsiConsole.WriteLine();
            return;
        }

        if (!loaded.IsSuccess || loaded.Value is null)
        {
            AnsiConsole.WriteLine();
            Panels.Error(ErrorText.Describe(loaded.Error, "Não foi possível obter a lista de programas instalados."));
            AnsiConsole.WriteLine();
            return;
        }

        // The builder honours the active filter mode so its list agrees with the inventory view, but not the
        // "só com actualizações" toggle — that refines the inventory table, it is not a package-source rule,
        // and it must not shrink what can be picked into a package.
        IReadOnlyList<SoftwareItem> items =
            InventoryFilter.Apply(loaded.Value.Items, viewOptions.Mode, hasAvailableUpdatesOnly: false).Items;
        if (items.Count == 0)
        {
            AnsiConsole.WriteLine();
            Panels.Warning(
                $"Não há programas instalados para escolher com o filtro actual ({InventoryFilter.ModeName(viewOptions.Mode)}).");
            AnsiConsole.WriteLine();
            return;
        }

        List<SoftwareItem> selected = UiPrompt.MultiSelect(canceller, CreateInstalledSelectionPrompt(items));
        if (selected.Count == 0)
        {
            logger.LogInformation("Package builder: nothing picked from the installed programs.");
            return;
        }

        int added = builder.AddInstalled(selected);
        ShowAdded(added, selected.Count - added);
    }

    private async Task AddFromSearchAsync(PackageBuilder builder, CancellationToken cancellationToken)
    {
        // A TextPrompt has no Esc handling, so the empty answer is the visible way back to the builder menu;
        // Ctrl+C cancels the prompt through UiPrompt and yields the same empty answer.
        string query = await UiPrompt.TextAsync(canceller, CreateSearchPrompt(), cancellationToken);

        if (string.IsNullOrWhiteSpace(query))
        {
            return;
        }

        string trimmed = query.Trim();
        OperationResult<IReadOnlyList<SoftwareSearchResult>> search;
        try
        {
            search = await CatalogSearch.RunAsync(catalog, canceller, trimmed, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Cancelled search: back to the builder menu with the picks already made intact.
            logger.LogInformation("Package builder: search '{Query}' cancelled by the operator; picks kept.", trimmed);
            AnsiConsole.WriteLine();
            Panels.Info("Pesquisa cancelada. O pacote em construção mantém as escolhas já feitas.");
            AnsiConsole.WriteLine();
            return;
        }

        if (!search.IsSuccess || search.Value is null)
        {
            AnsiConsole.WriteLine();
            Panels.Error(ErrorText.Describe(search.Error, "Não foi possível pesquisar no catálogo do WinGet."));
            AnsiConsole.WriteLine();
            return;
        }

        IReadOnlyList<SoftwareSearchResult> results = search.Value;
        if (results.Count == 0)
        {
            AnsiConsole.WriteLine();
            Panels.Info($"Sem resultados no catálogo para '{trimmed}'.");
            AnsiConsole.WriteLine();
            return;
        }

        logger.LogInformation("Package builder: search '{Query}' returned {Count} result(s).", trimmed, results.Count);

        List<SoftwareSearchResult> selected = UiPrompt.MultiSelect(canceller, CreateSearchSelectionPrompt(results));
        if (selected.Count == 0)
        {
            logger.LogInformation("Package builder: nothing picked from the search results for '{Query}'.", trimmed);
            return;
        }

        int added = builder.AddSearchResults(selected);
        ShowAdded(added, selected.Count - added);
    }

    /// <summary>
    /// Saves the draft: prompts for the package name and writes the manifest. Returns <c>null</c> when the
    /// operator cancelled the name prompt (Esc / Ctrl+C), so the caller returns to the builder menu.
    /// </summary>
    private async Task<UiResult?> SaveAsync(PackageBuilder builder, CancellationToken cancellationToken)
    {
        AnsiConsole.WriteLine();
        AnsiConsole.Write(Tables.PackageDraft(builder.Packages));
        AnsiConsole.WriteLine();

        string name = await UiPrompt.TextAsync(canceller, CreateNamePrompt(), cancellationToken);
        if (string.IsNullOrWhiteSpace(name))
        {
            logger.LogInformation("Package builder: save cancelled at the name prompt; picks kept.");
            return null;
        }

        PackageManifest manifest = builder.ToManifest(name.Trim());

        try
        {
            Directory.CreateDirectory(AppPaths.ManifestsDirectory);
            string path = Path.Combine(
                AppPaths.ManifestsDirectory,
                ManifestFile.FileNameFor(manifest.Name, DateTime.Now));
            await File.WriteAllTextAsync(path, ManifestFile.Serialize(manifest), cancellationToken);

            logger.LogInformation(
                "Package builder: wrote {Count} package(s) to {Path}.",
                manifest.Packages.Count,
                path);
            return UiResult.Ok($"Pacote '{manifest.Name}' guardado com {manifest.Packages.Count} programa(s) em {path}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "Package builder: could not write the manifest file.");
            return UiResult.Failure($"Não foi possível guardar o pacote: {ex.Message}");
        }
    }

    private static void ShowAdded(int added, int duplicates)
    {
        AnsiConsole.WriteLine();
        if (duplicates > 0)
        {
            Panels.Info($"Adicionado(s) {added} programa(s) ao pacote ({duplicates} já estavam no pacote).");
        }
        else
        {
            Panels.Info($"Adicionado(s) {added} programa(s) ao pacote.");
        }

        AnsiConsole.WriteLine();
    }

    private static string StepLabel(BuilderStep step) => step switch
    {
        BuilderStep.AddInstalled => "Adicionar dos programas instalados neste PC",
        BuilderStep.AddFromSearch => "Procurar no catálogo do WinGet",
        BuilderStep.Save => "Guardar pacote (manifesto JSON)",
        _ => "Cancelar",
    };
}
