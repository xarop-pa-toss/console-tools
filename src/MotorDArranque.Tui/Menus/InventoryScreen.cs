using Microsoft.Extensions.Logging;
using MotorDArranque.Core.Results;
using MotorDArranque.Core.Software;
using MotorDArranque.Core.Tools;
using MotorDArranque.Tui.Presentation;
using MotorDArranque.Tui.Rendering;
using MotorDArranque.Tui.Utils;
using Spectre.Console;

namespace MotorDArranque.Tui.Menus;

/// <summary>
/// Local inventory flow: load the inventory through Core (progress rendered here, never in Core), show it
/// as a Spectre table, then let the operator upgrade or uninstall a selection.
/// </summary>
/// <remarks>
/// Everything happens inside this one flow — there is no recursion back into the inventory from an
/// operations menu, which is what the old <c>ListagemProgramas</c>/<c>ProgOpsMenu</c> pair did. The flow
/// returns a single <see cref="UiResult"/>; the main menu renders it once.
/// </remarks>
public sealed class InventoryScreen(
    ISoftwareTool softwareTool,
    PackageOperations packageOperations,
    ILogger<InventoryScreen> logger)
{
    private enum InventoryAction
    {
        Upgrade,
        Uninstall,
        Back,
    }

    /// <summary>Runs the inventory flow.</summary>
    public async Task<UiResult> RunAsync(CancellationToken cancellationToken = default)
    {
        OperationResult<SoftwareState> inventory = await LoadAsync(cancellationToken);
        SoftwareState? state = inventory.Value;
        if (!inventory.IsSuccess || state is null)
        {
            return UiResult.Failure(ErrorText.Describe(inventory.Error, "Não foi possível obter a lista de programas."));
        }

        IReadOnlyList<SoftwareItem> items = state.Items;
        logger.LogInformation(
            "Inventory: {Count} package(s), {Updates} with an update available.",
            items.Count,
            items.Count(item => item.UpdateAvailable));

        if (items.Count == 0)
        {
            return UiResult.Ok("Não foram encontrados programas instalados pelo WinGet.");
        }

        AnsiConsole.WriteLine();
        AnsiConsole.Write(Tables.Inventory(items));
        AnsiConsole.WriteLine();

        InventoryAction action = AnsiConsole.Prompt(
            new SelectionPrompt<InventoryAction>()
                .Title("[bold]Operação[/]")
                .PageSize(10)
                .AddChoices(InventoryAction.Upgrade, InventoryAction.Uninstall, InventoryAction.Back)
                .UseConverter(ActionLabel)
                .HighlightStyle(Styles.Highlight));

        if (action == InventoryAction.Back)
        {
            return UiResult.Nothing();
        }

        SoftwareOperationKind kind = ToKind(action);

        List<SoftwareItem> selected = AnsiConsole.Prompt(
            new MultiSelectionPrompt<SoftwareItem>()
                .Title($"[bold]Seleccione os pacotes a {Verb(kind)}[/]")
                .NotRequired()
                .PageSize(25)
                .UseConverter(ChoiceLabel)
                .HighlightStyle(Styles.Highlight)
                .AddChoices(items));

        if (selected.Count == 0)
        {
            logger.LogInformation("Inventory: nothing selected for {Kind}.", kind);
            return UiResult.Nothing();
        }

        if (!AnsiConsole.Confirm($"Confirmar {Verb(kind)} de {selected.Count} pacote(s)?"))
        {
            logger.LogInformation("Inventory: {Kind} cancelled by the operator.", kind);
            return UiResult.Nothing();
        }

        IReadOnlyList<SoftwarePackageRequest> requests = selected.Select(ToRequest).ToList();
        IReadOnlyList<ItemOutcome> outcomes = await packageOperations.RunAsync(kind, requests, cancellationToken);

        return PackageOperations.Summarize(kind, outcomes);
    }

    private async Task<OperationResult<SoftwareState>> LoadAsync(CancellationToken cancellationToken)
    {
        OperationResult<SoftwareState>? result = null;

        await AnsiConsole.Progress()
            .AutoClear(false)
            .Columns(new TaskDescriptionColumn(), new ProgressBarColumn(), new PercentageColumn(), new SpinnerColumn())
            .StartAsync(async context =>
            {
                ProgressTask task = context.AddTask(
                    "A obter a lista de programas instalados...",
                    autoStart: true,
                    maxValue: 1);
                task.IsIndeterminate = true;

                var progress = new InlineProgress<ToolProgress>(report => ApplyProgress(task, report));
                result = await softwareTool.GetInventoryAsync(
                    new SoftwareInventoryOptions { ResolveAvailableVersions = true },
                    progress,
                    cancellationToken);

                task.StopTask();
            });

        return result ?? OperationResult<SoftwareState>.Failure(
            OperationErrorCode.Unknown,
            "The inventory request did not produce a result.");
    }

    private void ApplyProgress(ProgressTask task, ToolProgress report)
    {
        // Core's progress message is tool-oriented English; log it and render our own label + counts.
        // Core never writes to the console — rendering it is this method's job (D0a/D0b).
        logger.LogDebug(
            "Inventory progress: {Message} (package={PackageId} {Completed}/{Total})",
            report.Message,
            report.PackageId,
            report.Completed,
            report.Total);

        if (report.Total is > 0)
        {
            task.IsIndeterminate = false;
            task.MaxValue = report.Total.Value;
            task.Value = report.Completed ?? task.Value;
            task.Description = $"A verificar actualizações... ({report.Completed ?? 0}/{report.Total.Value})";
        }
    }

    private static string ActionLabel(InventoryAction action) => action switch
    {
        InventoryAction.Upgrade => "Actualizar",
        InventoryAction.Uninstall => "Desinstalar",
        _ => "Voltar",
    };

    private static SoftwareOperationKind ToKind(InventoryAction action) => action == InventoryAction.Upgrade
        ? SoftwareOperationKind.Upgrade
        : SoftwareOperationKind.Uninstall;

    private static string Verb(SoftwareOperationKind kind) => kind == SoftwareOperationKind.Upgrade
        ? "actualizar"
        : "desinstalar";

    private static string ChoiceLabel(SoftwareItem item)
    {
        string id = Markup.Escape(item.Id);
        string installed = Markup.Escape(Tables.VersionText(item.InstalledVersion));

        if (item is { UpdateAvailable: true, AvailableVersion: { } available })
        {
            return $"{id}  [yellow]{installed} → {Markup.Escape(available.Raw)}[/]";
        }

        return $"{id}  [grey]{installed}[/]";
    }

    private static SoftwarePackageRequest ToRequest(SoftwareItem item) => new()
    {
        Id = item.Id,
        Source = string.IsNullOrWhiteSpace(item.Source) ? null : item.Source,
    };
}
