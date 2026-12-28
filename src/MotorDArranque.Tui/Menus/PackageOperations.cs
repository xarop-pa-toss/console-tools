using Microsoft.Extensions.Logging;
using MotorDArranque.Core.Results;
using MotorDArranque.Core.Software;
using MotorDArranque.Core.Tools;
using MotorDArranque.Tui.Presentation;
using MotorDArranque.Tui.Utils;
using Spectre.Console;

namespace MotorDArranque.Tui.Menus;

/// <summary>
/// Runs package-level operations through the Core software tool, one package at a time, while a Spectre
/// status line shows which package is being processed.
/// </summary>
/// <remarks>
/// Every requested package produces one <see cref="ItemOutcome"/>: a Core failure for one package never
/// hides the result of the others. The tool is only ever called through <see cref="ISoftwareTool"/> — the
/// TUI has no winget command line of its own.
/// </remarks>
public sealed class PackageOperations(ISoftwareTool softwareTool, ILogger<PackageOperations> logger)
{
    /// <summary>Executes <paramref name="kind"/> for each request and returns one outcome per request.</summary>
    public async Task<IReadOnlyList<ItemOutcome>> RunAsync(
        SoftwareOperationKind kind,
        IReadOnlyList<SoftwarePackageRequest> requests,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(requests);

        if (requests.Count == 0)
        {
            return Array.Empty<ItemOutcome>();
        }

        var outcomes = new List<ItemOutcome>(requests.Count);

        await AnsiConsole.Status()
            .Spinner(Spinner.Known.Dots)
            .StartAsync($"A {Verb(kind)}...", async context =>
            {
                foreach (SoftwarePackageRequest request in requests)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    context.Status = Markup.Escape($"A {Verb(kind)} {request.Id}...");

                    OperationResult<SoftwareOperationResult> result = await SendAsync(kind, request, cancellationToken);
                    outcomes.Add(ToOutcome(kind, request.Id, result));
                }
            });

        return outcomes;
    }

    /// <summary>
    /// Builds the flow result for a finished batch: per-item outcomes plus a summary line telling the
    /// operator how many packages succeeded and how many failed.
    /// </summary>
    public static UiResult Summarize(SoftwareOperationKind kind, IReadOnlyList<ItemOutcome> outcomes)
    {
        ArgumentNullException.ThrowIfNull(outcomes);

        int succeeded = outcomes.Count(outcome => outcome.Succeeded);
        int failed = outcomes.Count - succeeded;
        string action = ActionNoun(kind);

        if (failed == 0)
        {
            return new UiResult
            {
                Information = $"{action} concluída: {succeeded} de {outcomes.Count} pacote(s) com sucesso.",
                ItemOutcomes = outcomes,
            };
        }

        return new UiResult
        {
            Succeeded = false,
            Error = $"{action}: {failed} de {outcomes.Count} pacote(s) falharam.",
            Information = $"{succeeded} de {outcomes.Count} pacote(s) com sucesso.",
            ItemOutcomes = outcomes,
        };
    }

    private Task<OperationResult<SoftwareOperationResult>> SendAsync(
        SoftwareOperationKind kind,
        SoftwarePackageRequest request,
        CancellationToken cancellationToken)
        => kind switch
        {
            SoftwareOperationKind.Install => softwareTool.InstallAsync(request, progress: null, cancellationToken),
            SoftwareOperationKind.Uninstall => softwareTool.UninstallAsync(request, progress: null, cancellationToken),
            SoftwareOperationKind.Upgrade => softwareTool.UpgradeAsync(request, progress: null, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unsupported software operation kind."),
        };

    private ItemOutcome ToOutcome(SoftwareOperationKind kind, string id, OperationResult<SoftwareOperationResult> result)
    {
        if (result.IsSuccess)
        {
            logger.LogInformation("{Operation} {PackageId}: succeeded.", kind, id);
            return new ItemOutcome { Id = id, Succeeded = true, Detail = result.Value?.Message };
        }

        string detail = ErrorText.Describe(result.Error, "Erro desconhecido.");
        logger.LogWarning("{Operation} {PackageId}: failed: {Detail}", kind, id, detail);
        return new ItemOutcome { Id = id, Succeeded = false, Detail = detail };
    }

    private static string Verb(SoftwareOperationKind kind) => kind switch
    {
        SoftwareOperationKind.Install => "instalar",
        SoftwareOperationKind.Uninstall => "desinstalar",
        SoftwareOperationKind.Upgrade => "actualizar",
        _ => "processar",
    };

    private static string ActionNoun(SoftwareOperationKind kind) => kind switch
    {
        SoftwareOperationKind.Install => "Instalação",
        SoftwareOperationKind.Uninstall => "Desinstalação",
        SoftwareOperationKind.Upgrade => "Actualização",
        _ => "Operação",
    };
}
