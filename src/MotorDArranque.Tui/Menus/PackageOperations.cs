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
/// Runs package-level operations through the Core software tool, one package at a time, while a Spectre
/// status line shows which package is being processed.
/// </summary>
/// <remarks>
/// <para>
/// Every requested package that runs to completion produces one <see cref="ItemOutcome"/>: a Core failure
/// for one package never hides the result of the others. The tool is only ever called through
/// <see cref="ISoftwareTool"/> — the TUI has no winget command line of its own.
/// </para>
/// <para>
/// The batch runs inside an <see cref="OperationScope"/>: Ctrl+C or "q" cancels it (the status text carries
/// the cancel hint) and the batch stops between packages — or mid-package, where Core's process runner
/// kills the child tree. Cancellation keeps the outcomes already produced and returns a
/// <see cref="PackageBatchResult"/> with <see cref="PackageBatchResult.Cancelled"/> set; the interrupted
/// package is neither a success nor a failure. A cancelled batch is announced nowhere: the outcome table
/// for the packages that did complete is returned silently, with no cancellation message.
/// </para>
/// </remarks>
public sealed class PackageOperations(
    ISoftwareTool softwareTool,
    OperationCanceller canceller,
    ILogger<PackageOperations> logger)
{
    /// <summary>
    /// Executes <paramref name="kind"/> for each request and returns the per-item outcomes with the
    /// requested count and whether the operator cancelled the batch before it finished.
    /// </summary>
    public async Task<PackageBatchResult> RunAsync(
        SoftwareOperationKind kind,
        IReadOnlyList<SoftwarePackageRequest> requests,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(requests);

        if (requests.Count == 0)
        {
            return PackageBatchResult.Empty;
        }

        PackageBatchResult batch = PackageBatchResult.Empty;

        await AnsiConsole.Status()
            .Spinner(Spinner.Known.Dots)
            .StartAsync(StatusText(kind), async context =>
            {
                await using OperationScope scope = canceller.Begin(cancellationToken);
                batch = await RunBatchAsync(
                    kind,
                    requests,
                    scope.Token,
                    request => context.Status = StatusText(kind, request.Id));
            });

        return batch;
    }

    /// <summary>
    /// Processes <paramref name="requests"/> in order, stopping at the first cancellation (already
    /// requested before a package starts, or raised by the tool while a package runs). Outcomes produced
    /// before the cancellation are kept; the interrupted package gets no outcome.
    /// </summary>
    internal async Task<PackageBatchResult> RunBatchAsync(
        SoftwareOperationKind kind,
        IReadOnlyList<SoftwarePackageRequest> requests,
        CancellationToken cancellationToken,
        Action<SoftwarePackageRequest>? onPackageStarted = null)
    {
        var outcomes = new List<ItemOutcome>(requests.Count);
        bool cancelled = false;

        foreach (SoftwarePackageRequest request in requests)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                cancelled = true;
                break;
            }

            onPackageStarted?.Invoke(request);

            try
            {
                OperationResult<SoftwareOperationResult> result = await SendAsync(kind, request, cancellationToken);
                outcomes.Add(ToOutcome(kind, request.Id, result));
            }
            catch (OperationCanceledException)
            {
                // The operator cancelled while this package was running: Core killed the child process,
                // there is no outcome for this package, and the remaining packages are not started.
                cancelled = true;
                break;
            }
        }

        if (cancelled)
        {
            logger.LogInformation(
                "{Operation} batch cancelled by the operator: {Completed} of {Total} package(s) completed.",
                kind,
                outcomes.Count,
                requests.Count);
        }

        return new PackageBatchResult
        {
            Outcomes = outcomes,
            Requested = requests.Count,
            Cancelled = cancelled,
        };
    }

    /// <summary>
    /// Builds the flow result for a batch whose outcomes are already known to be complete (no cancellation).
    /// </summary>
    public static UiResult Summarize(SoftwareOperationKind kind, IReadOnlyList<ItemOutcome> outcomes)
    {
        ArgumentNullException.ThrowIfNull(outcomes);
        return Summarize(kind, new PackageBatchResult { Outcomes = outcomes, Requested = outcomes.Count });
    }

    /// <summary>
    /// Builds the flow result for a batch: per-item outcomes plus a summary line telling the operator how
    /// many packages succeeded and how many failed. A cancelled batch is not a failure and carries no
    /// cancellation notice — the operator cancelled, so the flow returns silently like Esc: the outcomes of
    /// the packages that already completed are still returned so the outcome table renders, and nothing is
    /// shown when none completed.
    /// </summary>
    public static UiResult Summarize(SoftwareOperationKind kind, PackageBatchResult batch)
    {
        ArgumentNullException.ThrowIfNull(batch);

        IReadOnlyList<ItemOutcome> outcomes = batch.Outcomes;
        int succeeded = outcomes.Count(outcome => outcome.Succeeded);
        int failed = outcomes.Count - succeeded;
        string action = ActionNoun(kind);

        if (batch.Cancelled)
        {
            // Silent return: the completed outcomes render their table (with the usual pause), and a batch
            // cancelled before any package completed has nothing to show — no message, no pause.
            return outcomes.Count == 0
                ? UiResult.Nothing()
                : new UiResult { ItemOutcomes = outcomes };
        }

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

    /// <summary>Live status text for a batch: escaped for Spectre markup, carrying the cancel hint.</summary>
    internal static string StatusText(SoftwareOperationKind kind, string? packageId = null)
    {
        string text = packageId is null
            ? $"A {Verb(kind)}..."
            : $"A {Verb(kind)} {packageId}...";
        return Markup.Escape(OperationCanceller.WithHint(text));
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
