using Microsoft.Extensions.Logging;
using MotorDArranque.Core.Results;
using MotorDArranque.Core.Software;
using MotorDArranque.Core.Tools;
using MotorDArranque.Tui.Cancellation;
using MotorDArranque.Tui.Presentation;
using MotorDArranque.Tui.Utils;
using Spectre.Console;

namespace MotorDArranque.Tui.Menus;

/// <summary>
/// "Pacotes de Programas": export the installed software as a manifest file, import a manifest back through
/// Core's <see cref="ISoftwareTool.ExportManifestAsync"/> / <see cref="ISoftwareTool.ImportManifestAsync"/>,
/// and create a manifest by pick-and-choose via <see cref="PackageBuilderScreen"/>.
/// </summary>
/// <remarks>
/// <para>
/// Export and import are long winget operations: each runs inside an <see cref="OperationScope"/> with the
/// cancel hint in its status line, so Ctrl+C or "q" cancels the winget child (Core's process runner kills
/// the tree) and the cancellation surfaces as the main menu's "Operação cancelada." notice.
/// </para>
/// <para>
/// Every prompt goes through <see cref="UiPrompt"/>: the submenu maps Esc / Ctrl+C to "Voltar", the import
/// path prompt returns to the menu, and the import confirm cancels to "no" — Ctrl+C never exits the app.
/// </para>
/// </remarks>
public sealed class PackagesScreen(
    ISoftwareTool softwareTool,
    PackageBuilderScreen packageBuilderScreen,
    OperationCanceller canceller,
    ILogger<PackagesScreen> logger)
{
    private enum PackagesAction
    {
        Export,
        Import,
        Create,
        Back,
    }

    /// <summary>Runs the packages submenu and returns the outcome of the chosen action.</summary>
    public async Task<UiResult> RunAsync(CancellationToken cancellationToken = default)
    {
        PackagesAction action = UiPrompt.Select(
            canceller,
            new SelectionPrompt<PackagesAction>()
                .Title(
                    "[bold]Pacotes de Programas[/]\n" +
                    "[grey]Use ↑/↓ para escolher e Enter para confirmar; Esc volta ao menu principal.[/]")
                .PageSize(10)
                .AddChoices(PackagesAction.Export, PackagesAction.Import, PackagesAction.Create, PackagesAction.Back)
                .UseConverter(ActionLabel)
                .HighlightStyle(Styles.Highlight)
                .AddCancelResult(PackagesAction.Back));

        return action switch
        {
            PackagesAction.Export => await ExportAsync(cancellationToken),
            PackagesAction.Import => await ImportAsync(cancellationToken),
            PackagesAction.Create => await packageBuilderScreen.RunAsync(cancellationToken),
            _ => UiResult.Nothing(),
        };
    }

    private async Task<UiResult> ExportAsync(CancellationToken cancellationToken)
    {
        OperationResult<PackageManifest> exported = await AnsiConsole.Status()
            .Spinner(Spinner.Known.Dots)
            .StartAsync(
                Markup.Escape(OperationCanceller.WithHint("A exportar o manifesto...")),
                async _ =>
                {
                    await using OperationScope scope = canceller.Begin(cancellationToken);
                    return await softwareTool.ExportManifestAsync(progress: null, cancellationToken: scope.Token);
                });

        if (!exported.IsSuccess || exported.Value is null)
        {
            return UiResult.Failure(ErrorText.Describe(exported.Error, "Não foi possível exportar o manifesto."));
        }

        PackageManifest manifest = exported.Value;

        try
        {
            Directory.CreateDirectory(AppPaths.ManifestsDirectory);
            string path = Path.Combine(AppPaths.ManifestsDirectory, $"manifest-{DateTime.Now:yyyyMMdd-HHmmss}.json");
            await File.WriteAllTextAsync(path, ManifestFile.Serialize(manifest), cancellationToken);

            logger.LogInformation("Export: wrote {Count} package(s) to {Path}.", manifest.Packages.Count, path);
            return UiResult.Ok($"Manifesto exportado com {manifest.Packages.Count} pacote(s) para {path}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "Export: could not write the manifest file.");
            return UiResult.Failure($"Não foi possível escrever o manifesto: {ex.Message}");
        }
    }

    private async Task<UiResult> ImportAsync(CancellationToken cancellationToken)
    {
        // Ctrl+C cancels the path prompt through UiPrompt and returns the empty answer: back to the menu.
        string path = await UiPrompt.TextAsync(
            canceller,
            new TextPrompt<string>("[bold]Caminho do ficheiro de manifesto[/]:")
                .PromptStyle(Styles.Accent)
                .Validate(value => File.Exists(value)
                    ? ValidationResult.Success()
                    : ValidationResult.Error("Ficheiro não encontrado.")),
            cancellationToken);
        if (string.IsNullOrWhiteSpace(path))
        {
            logger.LogInformation("Import: cancelled at the path prompt.");
            return UiResult.Nothing();
        }

        string json;
        try
        {
            json = await File.ReadAllTextAsync(path, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "Import: could not read {Path}.", path);
            return UiResult.Failure($"Não foi possível ler o ficheiro: {ex.Message}");
        }

        OperationResult<PackageManifest> parsed = ManifestFile.Parse(json);
        if (!parsed.IsSuccess || parsed.Value is null)
        {
            return UiResult.Failure(ErrorText.Describe(parsed.Error, "O ficheiro não contém um manifesto válido."));
        }

        PackageManifest manifest = parsed.Value;
        if (manifest.Packages.Count == 0)
        {
            return UiResult.Ok("O manifesto não contém pacotes; nada a importar.");
        }

        if (!await UiPrompt.ConfirmAsync(
                canceller,
                $"Importar {manifest.Packages.Count} pacote(s) de [bold]{Markup.Escape(path)}[/]?",
                cancellationToken: cancellationToken))
        {
            logger.LogInformation("Import: cancelled by the operator.");
            return UiResult.Nothing();
        }

        OperationResult imported = await AnsiConsole.Status()
            .Spinner(Spinner.Known.Dots)
            .StartAsync(
                Markup.Escape(OperationCanceller.WithHint("A importar o manifesto...")),
                async _ =>
                {
                    await using OperationScope scope = canceller.Begin(cancellationToken);
                    return await softwareTool.ImportManifestAsync(manifest, progress: null, cancellationToken: scope.Token);
                });

        if (!imported.IsSuccess)
        {
            return UiResult.Failure(ErrorText.Describe(imported.Error, "Não foi possível importar o manifesto."));
        }

        logger.LogInformation("Import: imported {Count} package(s) from {Path}.", manifest.Packages.Count, path);
        return UiResult.Ok($"Manifesto importado: {manifest.Packages.Count} pacote(s).");
    }

    private static string ActionLabel(PackagesAction action) => action switch
    {
        PackagesAction.Export => "Exportar manifesto dos pacotes instalados",
        PackagesAction.Import => "Importar manifesto (instalar pacotes)",
        PackagesAction.Create => "Criar pacote (escolher programas instalados ou do catálogo)",
        _ => "Voltar",
    };
}
